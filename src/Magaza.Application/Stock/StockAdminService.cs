using Magaza.Domain;
using Microsoft.EntityFrameworkCore;

namespace Magaza.Application.Stock;

public sealed record ReceiveLine(Guid VariantId, int Quantity);
public sealed record ReceiveRequest(IReadOnlyList<ReceiveLine> Lines, string? Reference, string? Note);
public sealed record CountLine(Guid VariantId, int CountedStock);
public sealed record CountRequest(IReadOnlyList<CountLine> Lines, string? Note);
public sealed record AdjustRequest(Guid VariantId, int NewStock, string Note);

public sealed record StockMovementDto(Guid Id, DateTime CreatedAt, string ProductName, string Size, string Color, string Barcode,
    StockMovementType Type, string TypeText, int Quantity, int StockAfter, string? Reference, string? Note, string? User);

public sealed record LowStockDto(Guid VariantId, Guid ProductId, string ProductName, string Size, string Color, string Barcode, int Stock);

public sealed record CountResultDto(int Lines, int Changed, int TotalDelta);

public sealed class StockAdminService(IAppDbContext db, StockService stock, IUserDirectory users)
{
    public async Task<int> ReceiveAsync(ReceiveRequest req, CancellationToken ct)
    {
        var lines = req.Lines.Where(l => l.Quantity > 0).GroupBy(l => l.VariantId)
            .Select(g => new ReceiveLine(g.Key, g.Sum(x => x.Quantity))).OrderBy(l => l.VariantId).ToList();
        if (lines.Count == 0) throw new DomainException("Kabul edilecek ürün yok.");
        await db.RunAsync(stock, async () =>
        {
            foreach (var l in lines) await stock.IncreaseAsync(l.VariantId, l.Quantity, StockMovementType.MalKabul, req.Reference, req.Note, ct);
            return true;
        }, ct);
        return lines.Sum(l => l.Quantity);
    }

    /// <summary>Sayım: okutulan/girilen gerçek adetlerle stok eşitlenir, fark hareket olarak yazılır.</summary>
    public async Task<CountResultDto> CountAsync(CountRequest req, CancellationToken ct)
    {
        var lines = req.Lines.GroupBy(l => l.VariantId).Select(g => g.Last()).OrderBy(l => l.VariantId).ToList();
        var before = await db.Variants.AsNoTracking().Where(v => lines.Select(l => l.VariantId).Contains(v.Id))
            .ToDictionaryAsync(v => v.Id, v => v.Stock, ct);
        var changed = 0; var delta = 0;
        await db.RunAsync(stock, async () =>
        {
            foreach (var l in lines)
            {
                var old = before.GetValueOrDefault(l.VariantId);
                var now = await stock.SetAsync(l.VariantId, l.CountedStock, StockMovementType.Sayim, req.Note ?? "Sayım", ct);
                if (now != old) { changed++; delta += now - old; }
            }
            return true;
        }, ct);
        return new CountResultDto(lines.Count, changed, delta);
    }

    public async Task<int> AdjustAsync(AdjustRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Note)) throw new DomainException("Düzeltme için açıklama zorunlu (ör. hasarlı, kayıp).");
        return await db.RunAsync(stock, () => stock.SetAsync(req.VariantId, req.NewStock, StockMovementType.Duzeltme, req.Note.Trim(), ct), ct);
    }

    public async Task<PagedResult<StockMovementDto>> MovementsAsync(Guid? variantId, Guid? productId, StockMovementType? type,
        DateTime? from, DateTime? to, int? page, int? size, CancellationToken ct)
    {
        var (p, s) = Paging.Normalize(page, size, 200);
        var q = db.StockMovements.AsNoTracking();
        if (variantId is { } v) q = q.Where(m => m.VariantId == v);
        if (productId is { } pid) q = q.Where(m => m.Variant!.ProductId == pid);
        if (type is { } t) q = q.Where(m => m.Type == t);
        if (from is { } f) q = q.Where(m => m.CreatedAt >= f);
        if (to is { } tt) q = q.Where(m => m.CreatedAt < tt);
        var result = await q.OrderByDescending(m => m.CreatedAt)
            .Select(m => new { m.Id, m.CreatedAt, m.Variant!.Product!.Name, m.Variant.Size, m.Variant.Color, m.Variant.Barcode, m.Type, m.Quantity, m.StockAfter, m.Reference, m.Note, m.UserId })
            .ToPagedAsync(p, s, ct);
        var userIds = result.Items.Where(i => i.UserId.HasValue).Select(i => i.UserId!.Value).Distinct().ToArray();
        var names = await users.GetAsync(userIds, ct);
        return new PagedResult<StockMovementDto>(result.Items.Select(m => new StockMovementDto(m.Id, m.CreatedAt, m.Name, m.Size, m.Color, m.Barcode,
            m.Type, Texts.Of(m.Type), m.Quantity, m.StockAfter, m.Reference, m.Note,
            m.UserId is { } u && names.TryGetValue(u, out var n) ? n.FullName : null)).ToList(), result.Page, result.PageSize, result.Total);
    }

    public async Task<IReadOnlyList<LowStockDto>> LowStockAsync(CancellationToken ct)
    {
        var threshold = await db.Settings.AsNoTracking().Select(s => s.LowStockThreshold).FirstAsync(ct);
        return await db.Variants.AsNoTracking().Where(v => v.Stock <= threshold && v.Product!.IsActive)
            .OrderBy(v => v.Stock).ThenBy(v => v.Product!.Name)
            .Select(v => new LowStockDto(v.Id, v.ProductId, v.Product!.Name, v.Size, v.Color, v.Barcode, v.Stock))
            .Take(500).ToListAsync(ct);
    }
}
