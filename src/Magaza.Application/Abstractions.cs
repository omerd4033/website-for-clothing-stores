using Magaza.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Magaza.Application;

public interface IAppDbContext
{
    DbSet<Category> Categories { get; }
    DbSet<Brand> Brands { get; }
    DbSet<Product> Products { get; }
    DbSet<ProductImage> ProductImages { get; }
    DbSet<ProductVariant> Variants { get; }
    DbSet<StockMovement> StockMovements { get; }
    DbSet<Favorite> Favorites { get; }
    DbSet<Coupon> Coupons { get; }
    DbSet<Cart> Carts { get; }
    DbSet<CartItem> CartItems { get; }
    DbSet<Address> Addresses { get; }
    DbSet<Order> Orders { get; }
    DbSet<OrderLine> OrderLines { get; }
    DbSet<Sale> Sales { get; }
    DbSet<SaleLine> SaleLines { get; }
    DbSet<SaleReturn> SaleReturns { get; }
    DbSet<StoreSettings> Settings { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DatabaseFacade Database { get; }
    Microsoft.EntityFrameworkCore.ChangeTracking.ChangeTracker ChangeTracker { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
    Task<long> NextSequenceAsync(string name, CancellationToken ct = default);
}

public interface ICurrentUser
{
    Guid? UserId { get; }
    string? Email { get; }
    bool IsInRole(string role);
    string? Ip { get; }
    bool IsAdmin => IsInRole(Roles.Yonetici);
    bool IsStaff => IsInRole(Roles.Yonetici) || IsInRole(Roles.Kasiyer);
    Guid RequireUserId() => UserId ?? throw new UnauthorizedException();
}

public interface IFileStorage
{
    Task SaveAsync(string key, Stream content, string contentType, CancellationToken ct = default);
    Task DeleteAsync(string key, CancellationToken ct = default);
    /// <summary>Tarayıcının erişebileceği URL ("/media/..." veya CDN adresi).</summary>
    string PublicUrl(string key);
}

public sealed record ImageVariant(string Suffix, int Width, byte[] Data, string ContentType, string Extension);

public interface IImageProcessor
{
    /// <summary>Görseli 3:4 oranına kırpıp birkaç genişlikte WebP olarak üretir.</summary>
    IReadOnlyList<ImageVariant> Process(Stream input);
}

public sealed record PaymentInstructions(string Title, string Description);

/// <summary>Ödeme sağlayıcı soyutlaması. İleride iyzico/PayTR bu arayüzle eklenir.</summary>
public interface IPaymentProvider
{
    OnlinePaymentMethod Method { get; }
    string DisplayName { get; }
    /// <summary>Sipariş oluşturulurken ilk durum.</summary>
    OrderStatus InitialStatus { get; }
    Task<PaymentInstructions?> InitiateAsync(Order order, StoreSettings settings, CancellationToken ct = default);
}

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default);
}

public sealed record StockUpdate(Guid VariantId, Guid ProductId, int Stock);
public sealed record NewOrderNotice(Guid Id, string Number, decimal Total, string Customer, DateTime CreatedAt);

public interface IRealtimeNotifier
{
    Task StockChangedAsync(IReadOnlyCollection<StockUpdate> updates, CancellationToken ct = default);
    Task NewOrderAsync(NewOrderNotice notice, CancellationToken ct = default);
    Task OrderChangedAsync(Guid orderId, Guid userId, OrderStatus status, CancellationToken ct = default);
    Task LowStockAsync(IReadOnlyCollection<StockUpdate> updates, CancellationToken ct = default);
}

public sealed record UserInfo(Guid Id, string Email, string FullName, string? Phone);

/// <summary>Identity kullanıcılarına Application katmanından erişim (Identity'ye bağımlı olmadan).</summary>
public interface IUserDirectory
{
    Task<IReadOnlyDictionary<Guid, UserInfo>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);
}

public interface ICatalogCacheInvalidator
{
    Task InvalidateAsync(CancellationToken ct = default);
}

public class NotFoundException(string message = "Kayıt bulunamadı.") : Exception(message);
public class UnauthorizedException(string message = "Giriş yapmanız gerekiyor.") : Exception(message);
public class ConflictException(string message) : Exception(message);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total)
{
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(Total / (double)PageSize);
}

public static class Paging
{
    public static (int page, int size) Normalize(int? page, int? size, int max = 100)
        => (Math.Max(1, page ?? 1), Math.Clamp(size ?? 24, 1, max));

    public static async Task<PagedResult<T>> ToPagedAsync<T>(this IQueryable<T> q, int page, int size, CancellationToken ct)
    {
        var total = await q.CountAsync(ct);
        var items = await q.Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return new PagedResult<T>(items, page, size, total);
    }
}
