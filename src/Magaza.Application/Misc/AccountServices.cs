using FluentValidation;
using Magaza.Application.Catalog;
using Magaza.Application.Orders;
using Magaza.Domain;
using Microsoft.EntityFrameworkCore;

namespace Magaza.Application.Misc;

/// <summary>Müşterinin adresleri. Her sorgu UserId ile sınırlandırılır.</summary>
public sealed class AddressService(IAppDbContext db, ICurrentUser user)
{
    public async Task<IReadOnlyList<AddressDto>> ListAsync(CancellationToken ct)
    {
        var uid = user.RequireUserId();
        return await db.Addresses.AsNoTracking().Where(a => a.UserId == uid).OrderBy(a => a.Title)
            .Select(a => new AddressDto(a.Id, a.Title, a.FullName, a.Phone, a.City, a.District, a.Line, a.PostalCode)).ToListAsync(ct);
    }

    public async Task<AddressDto> SaveAsync(Guid? id, AddressInput input, CancellationToken ct)
    {
        var uid = user.RequireUserId();
        Address a;
        if (id is { } x)
            a = await db.Addresses.FirstOrDefaultAsync(o => o.Id == x && o.UserId == uid, ct) ?? throw new NotFoundException("Adres bulunamadı.");
        else
        {
            if (await db.Addresses.CountAsync(o => o.UserId == uid, ct) >= 20) throw new ConflictException("En fazla 20 adres kaydedebilirsiniz.");
            a = new Address { UserId = uid, Title = "", FullName = "", Phone = "", City = "", District = "", Line = "" };
            db.Addresses.Add(a);
        }
        a.Title = input.Title.Trim(); a.FullName = input.FullName.Trim(); a.Phone = input.Phone.Trim();
        a.City = input.City.Trim(); a.District = input.District.Trim(); a.Line = input.Line.Trim(); a.PostalCode = input.PostalCode?.Trim();
        await db.SaveChangesAsync(ct);
        return new AddressDto(a.Id, a.Title, a.FullName, a.Phone, a.City, a.District, a.Line, a.PostalCode);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var uid = user.RequireUserId();
        var n = await db.Addresses.Where(a => a.Id == id && a.UserId == uid).ExecuteDeleteAsync(ct);
        if (n == 0) throw new NotFoundException("Adres bulunamadı.");
    }
}

public sealed class FavoriteService(IAppDbContext db, ICurrentUser user, CatalogService catalog, TimeProvider clock)
{
    public async Task<IReadOnlyList<Guid>> IdsAsync(CancellationToken ct)
    {
        var uid = user.RequireUserId();
        return await db.Favorites.AsNoTracking().Where(f => f.UserId == uid).Select(f => f.ProductId).ToListAsync(ct);
    }

    /// <summary>Favori ürün kartları, en son eklenen önce.</summary>
    public async Task<IReadOnlyList<ProductCardDto>> CardsAsync(CancellationToken ct)
    {
        var uid = user.RequireUserId();
        var ids = await db.Favorites.AsNoTracking().Where(f => f.UserId == uid).OrderByDescending(f => f.CreatedAt).Select(f => f.ProductId).ToListAsync(ct);
        return await catalog.CardsAsync(ids, ct);
    }

    public async Task AddAsync(Guid productId, CancellationToken ct)
    {
        var uid = user.RequireUserId();
        if (!await db.Products.AnyAsync(p => p.Id == productId && p.IsActive, ct)) throw new NotFoundException("Ürün bulunamadı.");
        if (await db.Favorites.AnyAsync(f => f.UserId == uid && f.ProductId == productId, ct)) return;
        db.Favorites.Add(new Favorite { UserId = uid, ProductId = productId, CreatedAt = clock.GetUtcNow().UtcDateTime });
        await db.SaveChangesAsync(ct);
    }

    public async Task RemoveAsync(Guid productId, CancellationToken ct)
    {
        var uid = user.RequireUserId();
        await db.Favorites.Where(f => f.UserId == uid && f.ProductId == productId).ExecuteDeleteAsync(ct);
    }
}

// ---------------------------------------------------------------------- kupon

public sealed record CouponInput(string Code, CouponType Type, decimal Value, decimal MinOrderTotal, DateTime? StartsAt, DateTime? EndsAt, int? UsageLimit, bool IsActive);
public sealed record CouponDto(Guid Id, string Code, CouponType Type, decimal Value, decimal MinOrderTotal, DateTime? StartsAt, DateTime? EndsAt,
    int? UsageLimit, int UsedCount, bool IsActive, DateTime CreatedAt);

public sealed class CouponInputValidator : AbstractValidator<CouponInput>
{
    public CouponInputValidator()
    {
        RuleFor(x => x.Code).NotEmpty().Matches("^[A-Za-z0-9_-]{3,30}$").WithMessage("Kod 3-30 karakter; harf, rakam, - veya _ içerebilir.");
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.Value).GreaterThan(0);
        RuleFor(x => x.Value).LessThanOrEqualTo(100).When(x => x.Type == CouponType.Yuzde).WithMessage("Yüzde 100'ü geçemez.");
        RuleFor(x => x.MinOrderTotal).GreaterThanOrEqualTo(0);
        RuleFor(x => x.EndsAt).GreaterThan(x => x.StartsAt).When(x => x.StartsAt.HasValue && x.EndsAt.HasValue).WithMessage("Bitiş, başlangıçtan sonra olmalı.");
        RuleFor(x => x.UsageLimit).GreaterThan(0).When(x => x.UsageLimit.HasValue);
    }
}

public sealed class CouponService(IAppDbContext db, TimeProvider clock)
{
    public async Task<IReadOnlyList<CouponDto>> ListAsync(CancellationToken ct) =>
        await db.Coupons.AsNoTracking().OrderByDescending(c => c.CreatedAt)
            .Select(c => new CouponDto(c.Id, c.Code, c.Type, c.Value, c.MinOrderTotal, c.StartsAt, c.EndsAt, c.UsageLimit, c.UsedCount, c.IsActive, c.CreatedAt))
            .ToListAsync(ct);

    public async Task<Guid> SaveAsync(Guid? id, CouponInput input, CancellationToken ct)
    {
        var code = input.Code.Trim().ToUpperInvariant();
        if (await db.Coupons.AnyAsync(c => c.Code == code && c.Id != id, ct)) throw new ConflictException("Bu kupon kodu zaten var.");
        var c = id is { } x ? await db.Coupons.FirstOrDefaultAsync(o => o.Id == x, ct) ?? throw new NotFoundException() : null;
        if (c == null) { c = new Coupon { Code = code, CreatedAt = clock.GetUtcNow().UtcDateTime }; db.Coupons.Add(c); }
        else c.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        c.Code = code; c.Type = input.Type; c.Value = input.Value; c.MinOrderTotal = input.MinOrderTotal;
        c.StartsAt = input.StartsAt; c.EndsAt = input.EndsAt; c.UsageLimit = input.UsageLimit; c.IsActive = input.IsActive;
        await db.SaveChangesAsync(ct);
        return c.Id;
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var c = await db.Coupons.FirstOrDefaultAsync(o => o.Id == id, ct) ?? throw new NotFoundException();
        if (c.UsedCount > 0) { c.IsActive = false; } // kullanılmış kupon raporlarda görünsün diye silinmez
        else db.Coupons.Remove(c);
        await db.SaveChangesAsync(ct);
    }
}

// ---------------------------------------------------------------------- ayarlar

public sealed record PublicSettingsDto(string StoreName, string Phone, string Email, string Address, decimal FreeShippingThreshold, decimal ShippingFee);

public sealed class SettingsInputValidator : AbstractValidator<StoreSettings>
{
    public SettingsInputValidator()
    {
        RuleFor(x => x.StoreName).NotEmpty().MaximumLength(80);
        RuleFor(x => x.FreeShippingThreshold).GreaterThanOrEqualTo(0);
        RuleFor(x => x.ShippingFee).GreaterThanOrEqualTo(0);
        RuleFor(x => x.LowStockThreshold).InclusiveBetween(0, 1000);
        RuleFor(x => x.BankTransferExpiryHours).InclusiveBetween(1, 24 * 14);
        RuleFor(x => x.Iban).Matches(@"^TR\d{2}\s?(\d{4}\s?){5}\d{2}$").When(x => !string.IsNullOrWhiteSpace(x.Iban)).WithMessage("Geçerli bir TR IBAN giriniz.");
    }
}

public sealed class SettingsService(IAppDbContext db, ICatalogCacheInvalidator cache)
{
    public Task<StoreSettings> GetAsync(CancellationToken ct) => db.Settings.AsNoTracking().FirstAsync(ct);

    public async Task<PublicSettingsDto> PublicAsync(CancellationToken ct)
    {
        var s = await GetAsync(ct);
        return new PublicSettingsDto(s.StoreName, s.Phone, s.Email, s.Address, s.FreeShippingThreshold, s.ShippingFee);
    }

    public async Task<StoreSettings> SaveAsync(StoreSettings input, CancellationToken ct)
    {
        var s = await db.Settings.FirstAsync(ct);
        s.StoreName = input.StoreName.Trim(); s.Phone = input.Phone.Trim(); s.Email = input.Email.Trim(); s.Address = input.Address.Trim();
        s.FreeShippingThreshold = input.FreeShippingThreshold; s.ShippingFee = input.ShippingFee; s.LowStockThreshold = input.LowStockThreshold;
        s.BankAccountName = input.BankAccountName.Trim(); s.Iban = input.Iban.Replace(" ", "").ToUpperInvariant();
        s.BankTransferExpiryHours = input.BankTransferExpiryHours; s.ReceiptFooter = input.ReceiptFooter.Trim();
        await db.SaveChangesAsync(ct);
        await cache.InvalidateAsync(ct);
        return s;
    }
}

// ---------------------------------------------------------------------- audit

public sealed record AuditLogDto(long Id, DateTime CreatedAt, string? UserEmail, string Action, string Entity, string? EntityId, string? Changes, string? Ip);

public sealed class AuditService(IAppDbContext db)
{
    public async Task<PagedResult<AuditLogDto>> ListAsync(string? entity, string? user, DateTime? from, DateTime? to, int? page, int? size, CancellationToken ct)
    {
        var (p, s) = Paging.Normalize(page, size, 200);
        var q = db.AuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(entity)) q = q.Where(a => a.Entity == entity);
        if (!string.IsNullOrWhiteSpace(user)) q = q.Where(a => a.UserEmail != null && a.UserEmail.Contains(user));
        if (from is { } f) q = q.Where(a => a.CreatedAt >= f);
        if (to is { } t) q = q.Where(a => a.CreatedAt < t);
        return await q.OrderByDescending(a => a.Id)
            .Select(a => new AuditLogDto(a.Id, a.CreatedAt, a.UserEmail, a.Action, a.Entity, a.EntityId, a.Changes, a.Ip))
            .ToPagedAsync(p, s, ct);
    }
}
