using FluentValidation;
using Magaza.Domain;
using Microsoft.EntityFrameworkCore;

namespace Magaza.Application.Carts;

public sealed record CartItemDto(
    Guid Id, Guid VariantId, Guid ProductId, string Slug, string Name, string Size, string Color,
    string? Image, decimal UnitPrice, int Quantity, int Available, decimal LineTotal, string? Problem);

public sealed record CartDto(
    Guid Id, IReadOnlyList<CartItemDto> Items, int ItemCount, decimal Subtotal, string? CouponCode,
    string? CouponError, decimal Discount, decimal ShippingFee, decimal FreeShippingThreshold,
    decimal RemainingForFreeShipping, decimal Total);

public sealed record AddToCartRequest(Guid VariantId, int Quantity);
public sealed record UpdateCartItemRequest(int Quantity);
public sealed record ApplyCouponRequest(string Code);

public sealed class AddToCartValidator : AbstractValidator<AddToCartRequest>
{
    public AddToCartValidator()
    {
        RuleFor(x => x.VariantId).NotEmpty().WithMessage("Beden/renk seçiniz.");
        RuleFor(x => x.Quantity).InclusiveBetween(1, 20).WithMessage("Adet 1 ile 20 arasında olmalı.");
    }
}

public sealed record Totals(decimal Subtotal, decimal Discount, decimal Shipping, decimal Total, string? CouponError, Coupon? Coupon);

public static class Pricing
{
    public static Totals Calculate(decimal subtotal, Coupon? coupon, StoreSettings settings, DateTime now)
    {
        string? error = null;
        decimal discount = 0;
        if (coupon != null)
        {
            error = coupon.Validate(subtotal, now);
            if (error == null) discount = coupon.DiscountFor(subtotal);
            else coupon = null;
        }
        var afterDiscount = subtotal - discount;
        var shipping = subtotal == 0 ? 0 : Order.ShippingFor(afterDiscount, settings.FreeShippingThreshold, settings.ShippingFee);
        return new Totals(subtotal, discount, shipping, Money.Round(afterDiscount + shipping), error, coupon);
    }
}

public sealed class CartService(IAppDbContext db, ICurrentUser user, IFileStorage storage, TimeProvider clock)
{
    private const int MaxLines = 50;

    /// <summary>Kullanıcı girişliyse kendi sepeti, değilse çerezdeki misafir sepeti. Yoksa null.</summary>
    private async Task<Cart?> FindAsync(Guid? guestCartId, CancellationToken ct)
    {
        if (user.UserId is { } uid)
            return await db.Carts.Include(c => c.Items).FirstOrDefaultAsync(c => c.UserId == uid, ct);
        if (guestCartId is { } gid)
            return await db.Carts.Include(c => c.Items).FirstOrDefaultAsync(c => c.Id == gid && c.UserId == null, ct);
        return null;
    }

    private async Task<Cart> FindOrCreateAsync(Guid? guestCartId, CancellationToken ct)
    {
        var cart = await FindAsync(guestCartId, ct);
        if (cart != null) return cart;
        cart = new Cart { UserId = user.UserId, UpdatedAt = Now };
        db.Carts.Add(cart);
        return cart;
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<CartDto> GetAsync(Guid? guestCartId, CancellationToken ct)
    {
        var cart = await FindAsync(guestCartId, ct);
        return cart == null ? await EmptyAsync(ct) : await ToDtoAsync(cart, ct);
    }

    /// <summary>
    /// Aynı kullanıcı iki sekmeden aynı anda ilk ürünü eklerse iki istek de sepet (veya aynı satır)
    /// oluşturmaya çalışır; biri tekil kısıta takılır. O durumda güncel sepeti yeniden okuyup bir kez daha deneriz.
    /// </summary>
    public async Task<CartDto> AddAsync(Guid? guestCartId, AddToCartRequest req, CancellationToken ct)
    {
        try { return await AddCoreAsync(guestCartId, req, ct); }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            return await AddCoreAsync(guestCartId, req, ct);
        }
    }

    private async Task<CartDto> AddCoreAsync(Guid? guestCartId, AddToCartRequest req, CancellationToken ct)
    {
        var variant = await db.Variants.AsNoTracking().Where(v => v.Id == req.VariantId && v.Product!.IsActive)
            .Select(v => new { v.Id, v.Stock }).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Ürün bulunamadı.");

        var cart = await FindOrCreateAsync(guestCartId, ct);
        var item = cart.Items.FirstOrDefault(i => i.VariantId == req.VariantId);
        var desired = (item?.Quantity ?? 0) + req.Quantity;
        if (variant.Stock <= 0) throw new ConflictException("Bu beden tükendi.");
        if (desired > variant.Stock) throw new ConflictException($"Bu üründen en fazla {variant.Stock} adet alabilirsiniz.");

        if (item == null)
        {
            if (cart.Items.Count >= MaxLines) throw new ConflictException("Sepetinizde çok fazla ürün var.");
            cart.Items.Add(new CartItem { CartId = cart.Id, VariantId = req.VariantId, Quantity = req.Quantity });
        }
        else item.Quantity = desired;

        cart.UpdatedAt = Now;
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(cart, ct);
    }

    public async Task<CartDto> UpdateAsync(Guid? guestCartId, Guid itemId, int quantity, CancellationToken ct)
    {
        var cart = await FindAsync(guestCartId, ct) ?? throw new NotFoundException("Sepet bulunamadı.");
        var item = cart.Items.FirstOrDefault(i => i.Id == itemId) ?? throw new NotFoundException("Ürün sepette değil.");
        if (quantity <= 0) cart.Items.Remove(item);
        else
        {
            var stock = await db.Variants.AsNoTracking().Where(v => v.Id == item.VariantId).Select(v => v.Stock).FirstAsync(ct);
            if (quantity > stock) throw new ConflictException($"Bu üründen en fazla {stock} adet alabilirsiniz.");
            item.Quantity = Math.Min(quantity, 20);
        }
        cart.UpdatedAt = Now;
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(cart, ct);
    }

    public async Task<CartDto> ApplyCouponAsync(Guid? guestCartId, string? code, CancellationToken ct)
    {
        var cart = await FindAsync(guestCartId, ct) ?? throw new NotFoundException("Sepetiniz boş.");
        if (string.IsNullOrWhiteSpace(code)) cart.CouponCode = null;
        else
        {
            var normalized = code.Trim().ToUpperInvariant();
            var exists = await db.Coupons.AsNoTracking().AnyAsync(c => c.Code == normalized, ct);
            if (!exists) throw new ConflictException("Kupon kodu bulunamadı.");
            cart.CouponCode = normalized;
        }
        cart.UpdatedAt = Now;
        await db.SaveChangesAsync(ct);
        var dto = await ToDtoAsync(cart, ct);
        if (dto.CouponError != null && code != null) throw new ConflictException(dto.CouponError);
        return dto;
    }

    /// <summary>Girişten sonra misafir sepetini kullanıcının sepetine birleştirir.</summary>
    public async Task<CartDto> MergeAsync(Guid? guestCartId, CancellationToken ct)
    {
        var uid = user.RequireUserId();
        var mine = await db.Carts.Include(c => c.Items).FirstOrDefaultAsync(c => c.UserId == uid, ct);
        var guest = guestCartId is { } gid
            ? await db.Carts.Include(c => c.Items).FirstOrDefaultAsync(c => c.Id == gid && c.UserId == null, ct)
            : null;

        if (guest == null) return mine == null ? await EmptyAsync(ct) : await ToDtoAsync(mine, ct);
        if (mine == null)
        {
            guest.UserId = uid; // misafir sepeti doğrudan kullanıcıya geçer
            guest.UpdatedAt = Now;
            await db.SaveChangesAsync(ct);
            return await ToDtoAsync(guest, ct);
        }

        var ids = guest.Items.Select(i => i.VariantId).ToArray();
        var stocks = await db.Variants.AsNoTracking().Where(v => ids.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Stock, ct);
        foreach (var gi in guest.Items)
        {
            var existing = mine.Items.FirstOrDefault(i => i.VariantId == gi.VariantId);
            var stock = stocks.GetValueOrDefault(gi.VariantId);
            if (existing != null) existing.Quantity = Math.Min(Math.Max(existing.Quantity, gi.Quantity), Math.Max(stock, existing.Quantity));
            else mine.Items.Add(new CartItem { CartId = mine.Id, VariantId = gi.VariantId, Quantity = Math.Max(1, Math.Min(gi.Quantity, stock)) });
        }
        mine.CouponCode ??= guest.CouponCode;
        mine.UpdatedAt = Now;
        db.Carts.Remove(guest);
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(mine, ct);
    }

    public void Clear(Cart cart)
    {
        db.CartItems.RemoveRange(cart.Items);
        cart.Items.Clear();
        cart.CouponCode = null;
        cart.UpdatedAt = Now;
    }

    public async Task<Cart?> LoadForCheckoutAsync(CancellationToken ct)
    {
        var uid = user.RequireUserId();
        return await db.Carts.Include(c => c.Items).FirstOrDefaultAsync(c => c.UserId == uid, ct);
    }

    private async Task<CartDto> EmptyAsync(CancellationToken ct)
    {
        var s = await db.Settings.AsNoTracking().FirstAsync(ct);
        return new CartDto(Guid.Empty, [], 0, 0, null, null, 0, 0, s.FreeShippingThreshold, s.FreeShippingThreshold, 0);
    }

    public async Task<CartDto> ToDtoAsync(Cart cart, CancellationToken ct)
    {
        var settings = await db.Settings.AsNoTracking().FirstAsync(ct);
        var ids = cart.Items.Select(i => i.VariantId).ToArray();
        var info = await db.Variants.AsNoTracking().Where(v => ids.Contains(v.Id))
            .Select(v => new
            {
                v.Id, v.ProductId, v.Size, v.Color, v.Stock, v.Product!.Slug, v.Product.Name, v.Product.Price, v.Product.IsActive,
                Image = v.Product.Images.OrderBy(i => i.SortOrder).Select(i => i.Key).FirstOrDefault(),
            }).ToDictionaryAsync(v => v.Id, ct);

        var items = new List<CartItemDto>();
        foreach (var i in cart.Items.OrderBy(i => i.Id))
        {
            if (!info.TryGetValue(i.VariantId, out var v)) continue;
            string? problem = !v.IsActive ? "Ürün satıştan kaldırıldı."
                : v.Stock <= 0 ? "Tükendi."
                : i.Quantity > v.Stock ? $"Stokta yalnızca {v.Stock} adet var."
                : null;
            items.Add(new CartItemDto(i.Id, v.Id, v.ProductId, v.Slug, v.Name, v.Size, v.Color,
                v.Image == null ? null : storage.PublicUrl(v.Image), v.Price, i.Quantity, Math.Min(v.Stock, CatalogLimits.VisibleStockCap),
                v.Price * i.Quantity, problem));
        }

        var subtotal = items.Where(i => i.Problem == null).Sum(i => i.LineTotal);
        var coupon = cart.CouponCode == null ? null : await db.Coupons.AsNoTracking().FirstOrDefaultAsync(c => c.Code == cart.CouponCode, ct);
        var t = Pricing.Calculate(subtotal, coupon, settings, Now);
        var couponError = cart.CouponCode != null && coupon == null ? "Kupon bulunamadı." : t.CouponError;
        return new CartDto(cart.Id, items, items.Sum(i => i.Quantity), t.Subtotal, cart.CouponCode, couponError,
            t.Discount, t.Shipping, settings.FreeShippingThreshold,
            Math.Max(0, settings.FreeShippingThreshold - (t.Subtotal - t.Discount)), t.Total);
    }
}

public static class CatalogLimits
{
    public const int VisibleStockCap = Catalog.CatalogService.VisibleStockCap;
}
