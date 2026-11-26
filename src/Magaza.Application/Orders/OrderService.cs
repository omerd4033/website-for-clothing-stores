using Magaza.Application.Carts;
using Magaza.Application.Stock;
using Magaza.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Magaza.Application.Orders;

public sealed class OrderService(
    IAppDbContext db, ICurrentUser user, StockService stock, CartService carts, TimeProvider clock,
    IEnumerable<IPaymentProvider> paymentProviders, IRealtimeNotifier notifier, IEmailSender email,
    IFileStorage storage, IUserDirectory users, ILogger<OrderService> log)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private IPaymentProvider Provider(OnlinePaymentMethod m) =>
        paymentProviders.FirstOrDefault(p => p.Method == m) ?? throw new DomainException("Ödeme yöntemi kullanılamıyor.");

    public IReadOnlyList<PaymentMethodDto> PaymentMethods() =>
        paymentProviders.Select(p => new PaymentMethodDto(p.Method, p.DisplayName)).ToList();

    // ---------------------------------------------------------------- müşteri

    public async Task<OrderDetailDto> CheckoutAsync(CheckoutRequest req, CancellationToken ct)
    {
        var uid = user.RequireUserId();
        var cart = await carts.LoadForCheckoutAsync(ct);
        if (cart == null || cart.Items.Count == 0) throw new ConflictException("Sepetiniz boş.");

        var address = await db.Addresses.AsNoTracking().FirstOrDefaultAsync(a => a.Id == req.AddressId && a.UserId == uid, ct)
            ?? throw new NotFoundException("Adres bulunamadı.");
        var settings = await db.Settings.AsNoTracking().FirstAsync(ct);
        var provider = Provider(req.PaymentMethod);

        var ids = cart.Items.Select(i => i.VariantId).ToArray();
        var variants = await db.Variants.AsNoTracking().Where(v => ids.Contains(v.Id))
            .Select(v => new { v.Id, v.ProductId, v.Size, v.Color, v.Barcode, v.Product!.Name, v.Product.Price, v.Product.Cost, v.Product.IsActive })
            .ToDictionaryAsync(v => v.Id, ct);

        var order = new Order
        {
            Number = "",
            UserId = uid,
            Status = provider.InitialStatus,
            PaymentMethod = req.PaymentMethod,
            ShippingAddress = new AddressSnapshot
            {
                FullName = address.FullName, Phone = address.Phone, City = address.City,
                District = address.District, Line = address.Line, PostalCode = address.PostalCode,
            },
            CustomerNote = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim(),
            CreatedAt = Now,
        };

        foreach (var item in cart.Items)
        {
            if (!variants.TryGetValue(item.VariantId, out var v) || !v.IsActive)
                throw new ConflictException("Sepetinizdeki bir ürün artık satışta değil. Lütfen sepetinizi kontrol edin.");
            order.Lines.Add(new OrderLine
            {
                OrderId = order.Id, VariantId = v.Id, ProductId = v.ProductId, ProductName = v.Name, Size = v.Size,
                Color = v.Color, Barcode = v.Barcode, UnitPrice = v.Price, UnitCost = v.Cost, Quantity = item.Quantity,
            });
        }

        var subtotal = order.Lines.Sum(l => l.LineTotal);
        var coupon = cart.CouponCode == null ? null : await db.Coupons.AsNoTracking().FirstOrDefaultAsync(c => c.Code == cart.CouponCode, ct);
        var totals = Pricing.Calculate(subtotal, coupon, settings, Now);
        if (cart.CouponCode != null && totals.CouponError != null) throw new ConflictException(totals.CouponError);

        order.Subtotal = totals.Subtotal;
        order.Discount = totals.Discount;
        order.ShippingFee = totals.Shipping;
        order.Total = totals.Total;
        order.CouponCode = totals.Coupon?.Code;
        order.History.Add(new OrderStatusChange { OrderId = order.Id, Status = order.Status, UserId = uid, CreatedAt = Now, Note = "Sipariş oluşturuldu." });

        await db.RunAsync(stock, async () =>
        {
            // Sepet satırını kilitle: aynı sepetle eşzamanlı ikinci ödeme (çift tıklama, iki sekme)
            // birincinin bitmesini bekler, sonra sepeti boş bulur → ikinci sipariş oluşmaz.
            await db.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Carts" WHERE "Id" = {cart.Id} FOR UPDATE""", ct);
            var currentItems = await db.CartItems.AsNoTracking().Where(i => i.CartId == cart.Id)
                .Select(i => new { i.VariantId, i.Quantity }).ToListAsync(ct);
            var expected = cart.Items.Select(i => new { i.VariantId, i.Quantity }).ToList();
            if (currentItems.Count == 0) throw new ConflictException("Bu sepet için sipariş zaten oluşturuldu. Siparişlerim sayfasından kontrol edebilirsiniz.");
            if (currentItems.Count != expected.Count || currentItems.Except(expected).Any())
                throw new ConflictException("Sepetiniz başka bir sekmede değişti. Lütfen sepeti kontrol edip tekrar deneyin.");

            order.Number = $"MG{Now:yy}{await db.NextSequenceAsync("order_number", ct):D6}";

            // Kilit sırası sabit (Id'ye göre) → iki sipariş aynı ürünleri ters sırada kilitleyip kilitlenmez (deadlock).
            foreach (var line in order.Lines.OrderBy(l => l.VariantId))
                await stock.DecreaseAsync(line.VariantId, line.Quantity, StockMovementType.OnlineSiparis, order.Number, ct);

            if (order.CouponCode is { } code)
            {
                var ok = await db.Coupons
                    .Where(c => c.Code == code && (c.UsageLimit == null || c.UsedCount < c.UsageLimit))
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsedCount, c => c.UsedCount + 1), ct);
                if (ok == 0) throw new ConflictException("Kupon kullanım limiti doldu.");
            }

            db.Orders.Add(order);
            carts.Clear(cart);
            return true;
        }, ct);

        log.LogInformation("Sipariş oluşturuldu {Number} {Total} ₺", order.Number, order.Total);

        var instructions = await provider.InitiateAsync(order, settings, ct);
        await notifier.NewOrderAsync(new NewOrderNotice(order.Id, order.Number, order.Total, order.ShippingAddress.FullName, order.CreatedAt), ct);
        if (user.Email is { } to)
        {
            try
            {
                await email.SendAsync(to, $"Siparişiniz alındı – {order.Number}",
                    $"<p>Merhaba {order.ShippingAddress.FullName},</p><p>{order.Number} numaralı siparişiniz alındı. Toplam: {order.Total:N2} ₺</p>" +
                    (instructions != null ? $"<p><b>{instructions.Title}</b><br>{instructions.Description}</p>" : ""), ct);
            }
            catch (Exception ex) { log.LogWarning(ex, "Sipariş e-postası gönderilemedi {Number}", order.Number); }
        }

        return await DetailAsync(order.Id, ownerOnly: true, ct);
    }

    public async Task<PagedResult<OrderSummaryDto>> MineAsync(int? page, int? size, CancellationToken ct)
    {
        var uid = user.RequireUserId();
        var (p, s) = Paging.Normalize(page, size, 50);
        var q = db.Orders.AsNoTracking().Where(o => o.UserId == uid).OrderByDescending(o => o.CreatedAt)
            .Select(o => new OrderSummaryDto(o.Id, o.Number, o.Status, "", o.PaymentMethod, o.IsPaid, o.Total,
                o.Lines.Sum(l => l.Quantity), o.CreatedAt, null, null));
        var result = await q.ToPagedAsync(p, s, ct);
        return result with { Items = result.Items.Select(o => o with { StatusText = Texts.Of(o.Status) }).ToList() };
    }

    /// <summary>
    /// Sipariş detayı. ownerOnly=true iken yalnızca giriş yapan müşterinin kendi siparişi döner;
    /// başkasının siparişi için 404 verilir (varlığı bile sızdırılmaz).
    /// </summary>
    public async Task<OrderDetailDto> DetailAsync(Guid id, bool ownerOnly, CancellationToken ct)
    {
        var q = db.Orders.AsNoTracking().AsSplitQuery().Include(o => o.Lines).Include(o => o.History).Where(o => o.Id == id);
        if (ownerOnly)
        {
            var uid = user.RequireUserId();
            q = q.Where(o => o.UserId == uid);
        }
        var o = await q.FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Sipariş bulunamadı.");

        var productIds = o.Lines.Select(l => l.ProductId).Distinct().ToArray();
        var images = await db.ProductImages.AsNoTracking().Where(i => productIds.Contains(i.ProductId))
            .GroupBy(i => i.ProductId).Select(g => new { g.Key, Img = g.OrderBy(i => i.SortOrder).Select(i => i.Key).First() })
            .ToDictionaryAsync(x => x.Key, x => x.Img, ct);

        var settings = await db.Settings.AsNoTracking().FirstAsync(ct);
        var instructions = o.Status == OrderStatus.OdemeBekleniyor ? await Provider(o.PaymentMethod).InitiateAsync(o, settings, ct) : null;

        string? customerEmail = null;
        if (!ownerOnly) customerEmail = await UserEmailAsync(o.UserId, ct);

        return new OrderDetailDto(o.Id, o.Number, o.Status, Texts.Of(o.Status), o.PaymentMethod, Texts.Of(o.PaymentMethod), o.IsPaid,
            o.ShippingAddress, o.Subtotal, o.Discount, o.ShippingFee, o.Total, o.CouponCode, o.TrackingNumber, o.CustomerNote, o.CreatedAt,
            o.Lines.Select(l => new OrderLineDto(l.VariantId, l.ProductId, l.ProductName, l.Size, l.Color, l.Barcode, l.UnitPrice, l.Quantity, l.LineTotal,
                images.TryGetValue(l.ProductId, out var img) ? storage.PublicUrl(img) : null)).ToList(),
            o.History.OrderBy(h => h.CreatedAt).Select(h => new OrderHistoryDto(h.Status, Texts.Of(h.Status), h.Note, h.CreatedAt)).ToList(),
            ownerOnly ? [] : Enum.GetValues<OrderStatus>().Where(o.CanMoveTo).ToList(),
            instructions, customerEmail);
    }

    /// <summary>Müşteri, kargoya verilmemiş siparişini iptal edebilir.</summary>
    public async Task<OrderDetailDto> CancelMineAsync(Guid id, CancellationToken ct)
    {
        var uid = user.RequireUserId();
        var order = await db.Orders.Include(o => o.Lines).Include(o => o.History)
            .FirstOrDefaultAsync(o => o.Id == id && o.UserId == uid, ct) ?? throw new NotFoundException("Sipariş bulunamadı.");
        if (order.Status is not (OrderStatus.OdemeBekleniyor or OrderStatus.Hazirlaniyor))
            throw new ConflictException("Kargoya verilmiş sipariş iptal edilemez; iade talebi oluşturabilirsiniz.");
        await ChangeStatusCoreAsync(order, OrderStatus.IptalEdildi, "Müşteri iptal etti.", null, ct);
        return await DetailAsync(id, ownerOnly: true, ct);
    }

    // ---------------------------------------------------------------- yönetim

    public async Task<PagedResult<OrderSummaryDto>> AdminListAsync(OrderAdminQuery query, CancellationToken ct)
    {
        var (p, s) = Paging.Normalize(query.Page, query.PageSize, 100);
        var q = db.Orders.AsNoTracking();
        if (query.Status is { } st) q = q.Where(o => o.Status == st);
        if (query.From is { } from) q = q.Where(o => o.CreatedAt >= from);
        if (query.To is { } to) q = q.Where(o => o.CreatedAt < to);
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var term = query.Q.Trim();
            q = q.Where(o => o.Number.Contains(term.ToUpper()) || EF.Functions.ILike(o.ShippingAddress.FullName, $"%{term}%")
                             || o.ShippingAddress.Phone.Contains(term));
        }
        var result = await q.OrderByDescending(o => o.CreatedAt)
            .Select(o => new OrderSummaryDto(o.Id, o.Number, o.Status, "", o.PaymentMethod, o.IsPaid, o.Total,
                o.Lines.Sum(l => l.Quantity), o.CreatedAt, o.ShippingAddress.FullName, null))
            .ToPagedAsync(p, s, ct);
        return result with { Items = result.Items.Select(o => o with { StatusText = Texts.Of(o.Status) }).ToList() };
    }

    public async Task<OrderDetailDto> AdminChangeStatusAsync(Guid id, ChangeOrderStatusRequest req, CancellationToken ct)
    {
        var order = await db.Orders.Include(o => o.Lines).Include(o => o.History).FirstOrDefaultAsync(o => o.Id == id, ct)
            ?? throw new NotFoundException("Sipariş bulunamadı.");
        if (req.Status == OrderStatus.Kargoda && string.IsNullOrWhiteSpace(req.TrackingNumber ?? order.TrackingNumber))
            throw new ConflictException("Kargoya vermek için takip numarası giriniz.");
        await ChangeStatusCoreAsync(order, req.Status, req.Note, req.TrackingNumber, ct);
        return await DetailAsync(id, ownerOnly: false, ct);
    }

    public async Task<OrderDetailDto> AdminSetTrackingAsync(Guid id, string? tracking, CancellationToken ct)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == id, ct) ?? throw new NotFoundException("Sipariş bulunamadı.");
        order.TrackingNumber = string.IsNullOrWhiteSpace(tracking) ? null : tracking.Trim();
        order.UpdatedAt = Now;
        await db.SaveChangesAsync(ct);
        return await DetailAsync(id, ownerOnly: false, ct);
    }

    /// <summary>Havale ödemesi geldi: ödendi olarak işaretle ve hazırlamaya al.</summary>
    public async Task<OrderDetailDto> AdminMarkPaidAsync(Guid id, CancellationToken ct)
    {
        var order = await db.Orders.Include(o => o.Lines).Include(o => o.History).FirstOrDefaultAsync(o => o.Id == id, ct)
            ?? throw new NotFoundException("Sipariş bulunamadı.");
        order.IsPaid = true;
        if (order.Status == OrderStatus.OdemeBekleniyor)
            await ChangeStatusCoreAsync(order, OrderStatus.Hazirlaniyor, "Ödeme alındı.", null, ct);
        else await db.SaveChangesAsync(ct);
        return await DetailAsync(id, ownerOnly: false, ct);
    }

    private async Task ChangeStatusCoreAsync(Order order, OrderStatus next, string? note, string? tracking, CancellationToken ct)
    {
        await db.RunAsync(stock, async () =>
        {
            if (!string.IsNullOrWhiteSpace(tracking)) order.TrackingNumber = tracking.Trim();
            var restock = order.MoveTo(next, user.UserId, Now, note);
            if (next == OrderStatus.TeslimEdildi && order.PaymentMethod == OnlinePaymentMethod.KapidaOdeme) order.IsPaid = true;
            if (restock)
            {
                var type = next == OrderStatus.IptalEdildi ? StockMovementType.OnlineIptal : StockMovementType.OnlineIade;
                foreach (var l in order.Lines.OrderBy(l => l.VariantId))
                    await stock.IncreaseAsync(l.VariantId, l.Quantity, type, order.Number, note, ct);
            }
            return true;
        }, ct);
        await notifier.OrderChangedAsync(order.Id, order.UserId, order.Status, ct);
    }

    /// <summary>Arka plan işi: süresi içinde ödenmeyen havale siparişlerini iptal eder, stoğu iade eder.</summary>
    public async Task<int> ExpireUnpaidTransfersAsync(CancellationToken ct)
    {
        var hours = await db.Settings.AsNoTracking().Select(s => s.BankTransferExpiryHours).FirstAsync(ct);
        var cutoff = Now.AddHours(-hours);
        var ids = await db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.OdemeBekleniyor && o.PaymentMethod == OnlinePaymentMethod.Havale && !o.IsPaid && o.CreatedAt < cutoff)
            .Select(o => o.Id).Take(100).ToListAsync(ct);
        foreach (var id in ids)
        {
            var order = await db.Orders.Include(o => o.Lines).Include(o => o.History).FirstAsync(o => o.Id == id, ct);
            await ChangeStatusCoreAsync(order, OrderStatus.IptalEdildi, $"Ödeme {hours} saat içinde alınmadığı için otomatik iptal.", null, ct);
        }
        return ids.Count;
    }

    private async Task<string?> UserEmailAsync(Guid id, CancellationToken ct) =>
        (await users.GetAsync([id], ct)).TryGetValue(id, out var u) ? u.Email : null;
}
