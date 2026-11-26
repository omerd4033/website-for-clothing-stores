using Magaza.Domain;
using Microsoft.EntityFrameworkCore;

namespace Magaza.Application.Stock;

public sealed class StockRow
{
    public int Stock { get; set; }
    public Guid ProductId { get; set; }
}

/// <summary>
/// Tüm stok değişikliklerinin tek giriş noktası.
///
/// Fazla satış koruması: düşüş, "stok yeterliyse düş" koşullu tek UPDATE ile yapılır.
/// PostgreSQL bu satırı kilitler ve READ COMMITTED altında koşulu kilitten sonra yeniden
/// değerlendirir; aynı anda gelen iki istekten yalnızca biri son ürünü düşebilir.
/// Çağıran taraf işlemi (sipariş/satış) aynı transaction içinde yapar ve sonra commit eder.
/// </summary>
public sealed class StockService(IAppDbContext db, ICurrentUser user, TimeProvider clock, IRealtimeNotifier notifier)
{
    private readonly Dictionary<Guid, StockUpdate> _pending = [];

    public async Task<int> DecreaseAsync(Guid variantId, int quantity, StockMovementType type, string? reference, CancellationToken ct)
    {
        if (quantity <= 0) throw new DomainException("Miktar pozitif olmalı.");
        var rows = await db.Database.SqlQuery<StockRow>($"""
            UPDATE "Variants" SET "Stock" = "Stock" - {quantity}
            WHERE "Id" = {variantId} AND "Stock" >= {quantity}
            RETURNING "Stock", "ProductId"
            """).ToListAsync(ct);

        if (rows.Count == 0)
        {
            var exists = await db.Variants.AsNoTracking().Where(v => v.Id == variantId)
                .Select(v => new { v.Stock, v.Product!.Name, v.Size, v.Color }).FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("Ürün varyantı bulunamadı.");
            throw new ConflictException(exists.Stock <= 0
                ? $"{exists.Name} ({exists.Color} / {exists.Size}) tükendi."
                : $"{exists.Name} ({exists.Color} / {exists.Size}) için yalnızca {exists.Stock} adet stok var.");
        }

        Record(variantId, rows[0], -quantity, type, reference, null);
        return rows[0].Stock;
    }

    public async Task<int> IncreaseAsync(Guid variantId, int quantity, StockMovementType type, string? reference, string? note, CancellationToken ct)
    {
        if (quantity <= 0) throw new DomainException("Miktar pozitif olmalı.");
        var rows = await db.Database.SqlQuery<StockRow>($"""
            UPDATE "Variants" SET "Stock" = "Stock" + {quantity}
            WHERE "Id" = {variantId}
            RETURNING "Stock", "ProductId"
            """).ToListAsync(ct);
        if (rows.Count == 0) throw new NotFoundException("Ürün varyantı bulunamadı.");
        Record(variantId, rows[0], quantity, type, reference, note);
        return rows[0].Stock;
    }

    /// <summary>Sayım/düzeltme: stoğu mutlak bir değere ayarlar, farkı hareket olarak yazar.</summary>
    public async Task<int> SetAsync(Guid variantId, int newStock, StockMovementType type, string? note, CancellationToken ct)
    {
        if (newStock < 0) throw new DomainException("Stok negatif olamaz.");
        // Eski değeri aynı ifadede kilitleyip okuyoruz (FOR UPDATE), böylece fark doğru hesaplanır.
        var rows = await db.Database.SqlQuery<SetRow>($"""
            WITH old AS (SELECT "Stock" FROM "Variants" WHERE "Id" = {variantId} FOR UPDATE)
            UPDATE "Variants" v SET "Stock" = {newStock}
            FROM old WHERE v."Id" = {variantId}
            RETURNING v."Stock", v."ProductId", old."Stock" AS "OldStock"
            """).ToListAsync(ct);
        if (rows.Count == 0) throw new NotFoundException("Ürün varyantı bulunamadı.");
        var r = rows[0];
        var delta = r.Stock - r.OldStock;
        if (delta != 0)
            Record(variantId, new StockRow { Stock = r.Stock, ProductId = r.ProductId }, delta, type, null, note);
        return r.Stock;
    }

    public sealed class SetRow
    {
        public int Stock { get; set; }
        public Guid ProductId { get; set; }
        public int OldStock { get; set; }
    }

    private void Record(Guid variantId, StockRow row, int delta, StockMovementType type, string? reference, string? note)
    {
        db.StockMovements.Add(new StockMovement
        {
            VariantId = variantId,
            Type = type,
            Quantity = delta,
            StockAfter = row.Stock,
            Reference = reference,
            Note = note,
            UserId = user.UserId,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        });
        _pending[variantId] = new StockUpdate(variantId, row.ProductId, row.Stock);
    }

    /// <summary>Commit sonrası çağrılır: kasalara ve siteye anlık stok bildirimi gönderir.</summary>
    public async Task PublishAsync(CancellationToken ct = default)
    {
        if (_pending.Count == 0) return;
        var updates = _pending.Values.ToArray();
        _pending.Clear();
        await notifier.StockChangedAsync(updates, ct);

        var threshold = await db.Settings.AsNoTracking().Select(s => s.LowStockThreshold).FirstOrDefaultAsync(ct);
        var low = updates.Where(u => u.Stock <= threshold).ToArray();
        if (low.Length > 0) await notifier.LowStockAsync(low, ct);
    }

    /// <summary>Transaction geri alındığında bekleyen bildirimleri at.</summary>
    public void Discard() => _pending.Clear();
}
