using FluentValidation;
using Magaza.Application.Stock;
using Magaza.Domain;
using Microsoft.EntityFrameworkCore;

namespace Magaza.Application.Pos;

public sealed record VariantLookupDto(Guid VariantId, Guid ProductId, string ProductName, string? Brand, string Size, string Color,
    string Barcode, decimal Price, int Stock, string? Image);

public sealed record PosLineInput(Guid VariantId, int Quantity);
public enum DiscountKind { Yok = 0, Tutar = 1, Yuzde = 2 }
public sealed record PosSaleRequest(IReadOnlyList<PosLineInput> Lines, DiscountKind DiscountKind, decimal DiscountValue,
    PosPaymentMethod PaymentMethod, decimal? CashReceived);

public sealed class PosSaleValidator : AbstractValidator<PosSaleRequest>
{
    public PosSaleValidator()
    {
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Sepet boş.");
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.VariantId).NotEmpty();
            l.RuleFor(x => x.Quantity).InclusiveBetween(1, 999);
        });
        RuleFor(x => x.DiscountValue).GreaterThanOrEqualTo(0);
        RuleFor(x => x.DiscountValue).LessThanOrEqualTo(100).When(x => x.DiscountKind == DiscountKind.Yuzde)
            .WithMessage("Yüzde indirim 100'ü geçemez.");
        RuleFor(x => x.PaymentMethod).IsInEnum();
    }
}

public sealed record SaleLineDto(Guid Id, Guid VariantId, string ProductName, string Size, string Color, string Barcode,
    decimal UnitPrice, decimal NetUnitPrice, int Quantity, int ReturnedQuantity, decimal LineTotal);
public sealed record SaleReturnDto(Guid Id, decimal RefundAmount, PosPaymentMethod RefundMethod, string? Reason, DateTime CreatedAt);

public sealed record SaleDto(Guid Id, string Number, DateTime CreatedAt, string Cashier, decimal Subtotal, decimal Discount, decimal Total,
    PosPaymentMethod PaymentMethod, string PaymentMethodText, decimal? CashReceived, decimal? Change,
    IReadOnlyList<SaleLineDto> Lines, IReadOnlyList<SaleReturnDto> Returns, ReceiptHeader Receipt);

public sealed record ReceiptHeader(string StoreName, string Address, string Phone, string Footer);

public sealed record SaleSummaryDto(Guid Id, string Number, DateTime CreatedAt, decimal Total, PosPaymentMethod PaymentMethod, int ItemCount, bool HasReturn);

public sealed record ReturnLineInput(Guid SaleLineId, int Quantity);
public sealed record PosReturnRequest(IReadOnlyList<ReturnLineInput> Lines, PosPaymentMethod RefundMethod, string? Reason);

public sealed class PosService(IAppDbContext db, ICurrentUser user, StockService stock, TimeProvider clock, IFileStorage storage, IUserDirectory users)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<VariantLookupDto> LookupAsync(string barcode, CancellationToken ct)
    {
        var code = barcode.Trim();
        var v = await db.Variants.AsNoTracking().Where(v => v.Barcode == code)
            .Select(v => new VariantLookupDto(v.Id, v.ProductId, v.Product!.Name, v.Product.Brand != null ? v.Product.Brand.Name : null,
                v.Size, v.Color, v.Barcode, v.Product.Price, v.Stock,
                v.Product.Images.OrderBy(i => i.SortOrder).Select(i => i.Key).FirstOrDefault()))
            .FirstOrDefaultAsync(ct) ?? throw new NotFoundException($"{code} barkodlu ürün bulunamadı.");
        return v with { Image = v.Image == null ? null : storage.PublicUrl(v.Image) };
    }

    public async Task<IReadOnlyList<VariantLookupDto>> SearchAsync(string q, CancellationToken ct)
    {
        var terms = Search.Normalize(q).Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(4).ToArray();
        if (terms.Length == 0) return [];
        var query = db.Variants.AsNoTracking().Where(v => v.Product!.IsActive);
        foreach (var t in terms) { var term = t; query = query.Where(v => v.Product!.SearchText.Contains(term) || v.Barcode.StartsWith(term)); }
        var rows = await query.OrderBy(v => v.Product!.Name).ThenBy(v => v.Color).Take(40)
            .Select(v => new VariantLookupDto(v.Id, v.ProductId, v.Product!.Name, v.Product.Brand != null ? v.Product.Brand.Name : null,
                v.Size, v.Color, v.Barcode, v.Product.Price, v.Stock,
                v.Product.Images.OrderBy(i => i.SortOrder).Select(i => i.Key).FirstOrDefault()))
            .ToListAsync(ct);
        return rows.Select(r => r with { Image = r.Image == null ? null : storage.PublicUrl(r.Image) }).ToList();
    }

    public async Task<SaleDto> SellAsync(PosSaleRequest req, CancellationToken ct)
    {
        var cashier = user.RequireUserId();
        // Aynı varyant iki kez okutulduysa satırları birleştir.
        var lines = req.Lines.GroupBy(l => l.VariantId).Select(g => new PosLineInput(g.Key, g.Sum(x => x.Quantity))).ToList();
        var ids = lines.Select(l => l.VariantId).ToArray();
        var variants = await db.Variants.AsNoTracking().Where(v => ids.Contains(v.Id))
            .Select(v => new { v.Id, v.ProductId, v.Size, v.Color, v.Barcode, v.Product!.Name, v.Product.Price, v.Product.Cost })
            .ToDictionaryAsync(v => v.Id, ct);
        if (variants.Count != ids.Length) throw new NotFoundException("Sepetteki bir ürün bulunamadı.");

        var subtotal = lines.Sum(l => variants[l.VariantId].Price * l.Quantity);
        var discount = Money.Round(req.DiscountKind switch
        {
            DiscountKind.Tutar => Math.Min(req.DiscountValue, subtotal),
            DiscountKind.Yuzde => subtotal * req.DiscountValue / 100m,
            _ => 0m,
        });
        var total = subtotal - discount;

        decimal? change = null;
        if (req.PaymentMethod == PosPaymentMethod.Nakit)
        {
            var received = req.CashReceived ?? total;
            if (received < total) throw new ConflictException($"Alınan nakit ({received:N2} ₺) toplamdan ({total:N2} ₺) az.");
            change = received - total;
        }

        var net = DiscountAllocator.Allocate(lines.Select(l => (variants[l.VariantId].Price, l.Quantity)).ToList(), discount);

        var sale = new Sale
        {
            Number = "",
            CashierId = cashier,
            Subtotal = subtotal,
            Discount = discount,
            Total = total,
            PaymentMethod = req.PaymentMethod,
            CashReceived = req.PaymentMethod == PosPaymentMethod.Nakit ? req.CashReceived ?? total : null,
            Change = change,
            CreatedAt = Now,
        };
        for (var i = 0; i < lines.Count; i++)
        {
            var v = variants[lines[i].VariantId];
            sale.Lines.Add(new SaleLine
            {
                SaleId = sale.Id, VariantId = v.Id, ProductId = v.ProductId, ProductName = v.Name, Size = v.Size, Color = v.Color,
                Barcode = v.Barcode, UnitPrice = v.Price, NetUnitPrice = net[i], UnitCost = v.Cost, Quantity = lines[i].Quantity,
            });
        }

        await db.RunAsync(stock, async () =>
        {
            sale.Number = $"K{Now:yy}{await db.NextSequenceAsync("sale_number", ct):D6}";
            foreach (var l in sale.Lines.OrderBy(l => l.VariantId))
                await stock.DecreaseAsync(l.VariantId, l.Quantity, StockMovementType.MagazaSatis, sale.Number, ct);
            db.Sales.Add(sale);
            return true;
        }, ct);

        return await GetAsync(sale.Id, ct);
    }

    public async Task<SaleDto> ReturnAsync(Guid saleId, PosReturnRequest req, CancellationToken ct)
    {
        var uid = user.RequireUserId();
        if (req.Lines.Count == 0 || req.Lines.Any(l => l.Quantity <= 0)) throw new DomainException("İade edilecek ürünleri seçiniz.");

        await db.RunAsync(stock, async () =>
        {
            // Aynı fişe eşzamanlı iki iade yapılamasın: fiş satırını kilitle.
            await db.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Sales" WHERE "Id" = {saleId} FOR UPDATE""", ct);
            var sale = await db.Sales.Include(s => s.Lines).FirstOrDefaultAsync(s => s.Id == saleId, ct)
                ?? throw new NotFoundException("Satış bulunamadı.");

            var ret = new SaleReturn { SaleId = sale.Id, UserId = uid, RefundMethod = req.RefundMethod, Reason = req.Reason, CreatedAt = Now };
            foreach (var input in req.Lines.GroupBy(l => l.SaleLineId).Select(g => new ReturnLineInput(g.Key, g.Sum(x => x.Quantity))))
            {
                var line = sale.Lines.FirstOrDefault(l => l.Id == input.SaleLineId) ?? throw new NotFoundException("Fiş satırı bulunamadı.");
                var remaining = line.Quantity - line.ReturnedQuantity;
                if (input.Quantity > remaining)
                    throw new ConflictException($"{line.ProductName} için en fazla {remaining} adet iade edilebilir.");
                line.ReturnedQuantity += input.Quantity;
                var amount = Money.Round(line.NetUnitPrice * input.Quantity);
                ret.Lines.Add(new SaleReturnLine { SaleReturnId = ret.Id, SaleLineId = line.Id, Quantity = input.Quantity, Amount = amount, Cost = line.UnitCost * input.Quantity });
                await stock.IncreaseAsync(line.VariantId, input.Quantity, StockMovementType.MagazaIade, sale.Number, req.Reason, ct);
            }
            ret.RefundAmount = ret.Lines.Sum(l => l.Amount);
            db.SaleReturns.Add(ret);
            return true;
        }, ct);

        return await GetAsync(saleId, ct);
    }

    public async Task<SaleDto> GetAsync(Guid id, CancellationToken ct)
    {
        var s = await db.Sales.AsNoTracking().AsSplitQuery().Include(x => x.Lines).Include(x => x.Returns)
            .FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Satış bulunamadı.");
        return await ToDtoAsync(s, ct);
    }

    public async Task<SaleDto> GetByNumberAsync(string number, CancellationToken ct)
    {
        var n = number.Trim().ToUpperInvariant();
        var s = await db.Sales.AsNoTracking().AsSplitQuery().Include(x => x.Lines).Include(x => x.Returns)
            .FirstOrDefaultAsync(x => x.Number == n, ct) ?? throw new NotFoundException("Fiş bulunamadı.");
        return await ToDtoAsync(s, ct);
    }

    /// <summary>Kasiyer yalnızca kendi satışlarını, yönetici hepsini görür.</summary>
    public async Task<PagedResult<SaleSummaryDto>> ListAsync(DateTime? from, DateTime? to, int? page, int? size, CancellationToken ct)
    {
        var (p, sz) = Paging.Normalize(page, size, 100);
        var q = db.Sales.AsNoTracking();
        if (!user.IsAdmin) { var uid = user.RequireUserId(); q = q.Where(s => s.CashierId == uid); }
        if (from is { } f) q = q.Where(s => s.CreatedAt >= f);
        if (to is { } t) q = q.Where(s => s.CreatedAt < t);
        return await q.OrderByDescending(s => s.CreatedAt)
            .Select(s => new SaleSummaryDto(s.Id, s.Number, s.CreatedAt, s.Total, s.PaymentMethod, s.Lines.Sum(l => l.Quantity), s.Returns.Any()))
            .ToPagedAsync(p, sz, ct);
    }

    private async Task<SaleDto> ToDtoAsync(Sale s, CancellationToken ct)
    {
        var settings = await db.Settings.AsNoTracking().FirstAsync(ct);
        var cashier = (await users.GetAsync([s.CashierId], ct)).TryGetValue(s.CashierId, out var u) ? u.FullName : "";
        return new SaleDto(s.Id, s.Number, s.CreatedAt, cashier, s.Subtotal, s.Discount, s.Total, s.PaymentMethod, Texts.Of(s.PaymentMethod),
            s.CashReceived, s.Change,
            s.Lines.OrderBy(l => l.ProductName).Select(l => new SaleLineDto(l.Id, l.VariantId, l.ProductName, l.Size, l.Color, l.Barcode,
                l.UnitPrice, Money.Round(l.NetUnitPrice), l.Quantity, l.ReturnedQuantity, Money.Round(l.NetUnitPrice * l.Quantity))).ToList(),
            s.Returns.OrderBy(r => r.CreatedAt).Select(r => new SaleReturnDto(r.Id, r.RefundAmount, r.RefundMethod, r.Reason, r.CreatedAt)).ToList(),
            new ReceiptHeader(settings.StoreName, settings.Address, settings.Phone, settings.ReceiptFooter));
    }
}
