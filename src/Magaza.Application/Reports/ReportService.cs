using System.Globalization;
using System.Text;
using Magaza.Domain;
using Microsoft.EntityFrameworkCore;

namespace Magaza.Application.Reports;

public enum ReportGrouping { Gun, Hafta, Ay }

public sealed class DailyRow
{
    public DateOnly Day { get; set; }
    public string Channel { get; set; } = "";
    public decimal Revenue { get; set; }
    public decimal Cost { get; set; }
    public int Orders { get; set; }
    public int Items { get; set; }
}

public sealed record PeriodRow(string Label, DateOnly Start, decimal StoreRevenue, decimal OnlineRevenue, decimal Revenue,
    decimal Cost, decimal Profit, int Orders, int Items);

public sealed record SalesReport(DateOnly From, DateOnly To, ReportGrouping Grouping, IReadOnlyList<PeriodRow> Rows,
    decimal StoreRevenue, decimal OnlineRevenue, decimal Revenue, decimal Cost, decimal Profit, decimal Margin, int Orders, int Items,
    decimal AverageBasket);

public sealed class BestSellerRow
{
    public Guid ProductId { get; set; }
    public string Name { get; set; } = "";
    public int Quantity { get; set; }
    public decimal Revenue { get; set; }
    public decimal Profit { get; set; }
    public int StoreQuantity { get; set; }
    public int OnlineQuantity { get; set; }
}

public sealed record StockValueDto(int Units, int Variants, decimal CostValue, decimal RetailValue, IReadOnlyList<CategoryStockValue> ByCategory);
public sealed record CategoryStockValue(string Category, int Units, decimal CostValue, decimal RetailValue);

public sealed record DashboardDto(decimal TodayStore, decimal TodayOnline, int TodayOrders, int PendingOrders, int AwaitingPayment,
    int LowStockVariants, IReadOnlyList<PeriodRow> Last14Days);

public sealed class ReportService(IAppDbContext db, TimeProvider clock)
{
    public static readonly TimeZoneInfo Istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
    private static readonly CultureInfo Tr = new("tr-TR");

    public static DateTime ToUtc(DateOnly localDay) =>
        TimeZoneInfo.ConvertTimeToUtc(localDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), Istanbul);

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Istanbul).DateTime);

    private async Task<List<DailyRow>> DailyAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var f = ToUtc(from);
        var t = ToUtc(to.AddDays(1));
        return await db.Database.SqlQuery<DailyRow>($"""
            SELECT d AS "Day", ch AS "Channel", SUM(rev) AS "Revenue", SUM(cost) AS "Cost",
                   SUM(cnt)::int AS "Orders", SUM(items)::int AS "Items"
            FROM (
                SELECT (s."CreatedAt" AT TIME ZONE 'Europe/Istanbul')::date AS d, 'magaza' AS ch, s."Total" AS rev,
                       COALESCE((SELECT SUM(l."UnitCost" * l."Quantity") FROM "SaleLines" l WHERE l."SaleId" = s."Id"), 0) AS cost,
                       1 AS cnt,
                       COALESCE((SELECT SUM(l."Quantity") FROM "SaleLines" l WHERE l."SaleId" = s."Id"), 0) AS items
                FROM "Sales" s WHERE s."CreatedAt" >= {f} AND s."CreatedAt" < {t}
                UNION ALL
                SELECT (r."CreatedAt" AT TIME ZONE 'Europe/Istanbul')::date, 'magaza', -r."RefundAmount",
                       -COALESCE((SELECT SUM(x."Cost") FROM "SaleReturnLines" x WHERE x."SaleReturnId" = r."Id"), 0),
                       0,
                       -COALESCE((SELECT SUM(x."Quantity") FROM "SaleReturnLines" x WHERE x."SaleReturnId" = r."Id"), 0)
                FROM "SaleReturns" r WHERE r."CreatedAt" >= {f} AND r."CreatedAt" < {t}
                UNION ALL
                SELECT (o."CreatedAt" AT TIME ZONE 'Europe/Istanbul')::date, 'online', o."Subtotal" - o."Discount",
                       COALESCE((SELECT SUM(l."UnitCost" * l."Quantity") FROM "OrderLines" l WHERE l."OrderId" = o."Id"), 0),
                       1,
                       COALESCE((SELECT SUM(l."Quantity") FROM "OrderLines" l WHERE l."OrderId" = o."Id"), 0)
                FROM "Orders" o
                WHERE o."CreatedAt" >= {f} AND o."CreatedAt" < {t} AND o."Status" NOT IN (5, 6)
            ) x
            GROUP BY d, ch
            ORDER BY d
            """).ToListAsync(ct);
    }

    public async Task<SalesReport> SalesAsync(DateOnly from, DateOnly to, ReportGrouping grouping, CancellationToken ct)
    {
        if (to < from) (from, to) = (to, from);
        if (to.DayNumber - from.DayNumber > 800) throw new DomainException("En fazla ~2 yıllık rapor alınabilir.");
        var daily = await DailyAsync(from, to, ct);

        DateOnly Bucket(DateOnly d) => grouping switch
        {
            ReportGrouping.Hafta => d.AddDays(-(((int)d.DayOfWeek + 6) % 7)), // Pazartesi başlangıç
            ReportGrouping.Ay => new DateOnly(d.Year, d.Month, 1),
            _ => d,
        };
        string Label(DateOnly d) => grouping switch
        {
            ReportGrouping.Hafta => $"{d.ToString("d MMM", Tr)} haftası",
            ReportGrouping.Ay => d.ToString("MMMM yyyy", Tr),
            _ => d.ToString("d MMM ddd", Tr),
        };

        // Satış olmayan günler de grafikte görünsün diye tüm dönemleri üret.
        var buckets = new SortedDictionary<DateOnly, List<DailyRow>>();
        for (var d = from; d <= to; d = d.AddDays(1)) buckets.TryAdd(Bucket(d), []);
        foreach (var r in daily) buckets[Bucket(r.Day)].Add(r);

        var rows = buckets.Select(b =>
        {
            var store = b.Value.Where(x => x.Channel == "magaza").Sum(x => x.Revenue);
            var online = b.Value.Where(x => x.Channel == "online").Sum(x => x.Revenue);
            var cost = b.Value.Sum(x => x.Cost);
            return new PeriodRow(Label(b.Key), b.Key, store, online, store + online, cost, store + online - cost,
                b.Value.Sum(x => x.Orders), b.Value.Sum(x => x.Items));
        }).ToList();

        var revenue = rows.Sum(r => r.Revenue);
        var totalCost = rows.Sum(r => r.Cost);
        var orders = rows.Sum(r => r.Orders);
        return new SalesReport(from, to, grouping, rows, rows.Sum(r => r.StoreRevenue), rows.Sum(r => r.OnlineRevenue), revenue,
            totalCost, revenue - totalCost, revenue == 0 ? 0 : Math.Round((revenue - totalCost) / revenue * 100, 1),
            orders, rows.Sum(r => r.Items), orders == 0 ? 0 : Money.Round(revenue / orders));
    }

    public async Task<IReadOnlyList<BestSellerRow>> BestSellersAsync(DateOnly from, DateOnly to, int take, CancellationToken ct)
    {
        var f = ToUtc(from);
        var t = ToUtc(to.AddDays(1));
        take = Math.Clamp(take, 1, 200);
        return await db.Database.SqlQuery<BestSellerRow>($"""
            SELECT "ProductId", MAX(name) AS "Name", SUM(qty)::int AS "Quantity", SUM(rev) AS "Revenue", SUM(rev - cost) AS "Profit",
                   SUM(CASE WHEN ch = 'magaza' THEN qty ELSE 0 END)::int AS "StoreQuantity",
                   SUM(CASE WHEN ch = 'online' THEN qty ELSE 0 END)::int AS "OnlineQuantity"
            FROM (
                SELECT l."ProductId", l."ProductName" AS name, 'magaza' AS ch,
                       l."Quantity" - l."ReturnedQuantity" AS qty,
                       l."NetUnitPrice" * (l."Quantity" - l."ReturnedQuantity") AS rev,
                       l."UnitCost" * (l."Quantity" - l."ReturnedQuantity") AS cost
                FROM "SaleLines" l JOIN "Sales" s ON s."Id" = l."SaleId"
                WHERE s."CreatedAt" >= {f} AND s."CreatedAt" < {t}
                UNION ALL
                SELECT l."ProductId", l."ProductName", 'online', l."Quantity", l."UnitPrice" * l."Quantity", l."UnitCost" * l."Quantity"
                FROM "OrderLines" l JOIN "Orders" o ON o."Id" = l."OrderId"
                WHERE o."CreatedAt" >= {f} AND o."CreatedAt" < {t} AND o."Status" NOT IN (5, 6)
            ) x
            GROUP BY "ProductId"
            HAVING SUM(qty) > 0
            ORDER BY SUM(qty) DESC, SUM(rev) DESC
            LIMIT {take}
            """).ToListAsync(ct);
    }

    public async Task<StockValueDto> StockValueAsync(CancellationToken ct)
    {
        var rows = await db.Variants.AsNoTracking().Where(v => v.Stock > 0)
            .GroupBy(v => v.Product!.Category!.Name)
            .Select(g => new CategoryStockValue(g.Key, g.Sum(v => v.Stock), g.Sum(v => v.Stock * v.Product!.Cost), g.Sum(v => v.Stock * v.Product!.Price)))
            .ToListAsync(ct);
        var variants = await db.Variants.CountAsync(v => v.Stock > 0, ct);
        return new StockValueDto(rows.Sum(r => r.Units), variants, rows.Sum(r => r.CostValue), rows.Sum(r => r.RetailValue),
            rows.OrderByDescending(r => r.CostValue).ToList());
    }

    public async Task<DashboardDto> DashboardAsync(CancellationToken ct)
    {
        var today = Today;
        var report = await SalesAsync(today.AddDays(-13), today, ReportGrouping.Gun, ct);
        var todayRow = report.Rows[^1];
        var threshold = await db.Settings.AsNoTracking().Select(s => s.LowStockThreshold).FirstAsync(ct);
        var pending = await db.Orders.CountAsync(o => o.Status == OrderStatus.Hazirlaniyor, ct);
        var awaiting = await db.Orders.CountAsync(o => o.Status == OrderStatus.OdemeBekleniyor, ct);
        var low = await db.Variants.CountAsync(v => v.Stock <= threshold && v.Product!.IsActive, ct);
        return new DashboardDto(todayRow.StoreRevenue, todayRow.OnlineRevenue, todayRow.Orders, pending, awaiting, low, report.Rows);
    }

    // ------------------------------------------------------------------ CSV

    /// <summary>Excel'in Türkçe ayarlarında doğru açılması için ';' ayraç ve UTF-8 BOM kullanılır.</summary>
    public static byte[] ToCsv(IEnumerable<string[]> rows)
    {
        var sb = new StringBuilder();
        foreach (var r in rows) sb.AppendLine(string.Join(';', r.Select(Escape)));
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())];

        static string Escape(string v)
        {
            // CSV/formül enjeksiyonuna karşı: =,+,-,@ ile başlayan metinlerin başına ' eklenir.
            if (v.Length > 0 && "=+-@".Contains(v[0]) && !decimal.TryParse(v, NumberStyles.Number, Tr, out _)) v = "'" + v;
            return v.Contains(';') || v.Contains('"') || v.Contains('\n') ? $"\"{v.Replace("\"", "\"\"")}\"" : v;
        }
    }

    public static string N(decimal d) => d.ToString("0.00", Tr);

    public static byte[] SalesCsv(SalesReport r) => ToCsv(
        new[] { new[] { "Dönem", "Mağaza ciro", "Online ciro", "Toplam ciro", "Maliyet", "Kâr", "İşlem", "Adet" } }
        .Concat(r.Rows.Select(x => new[] { x.Label, N(x.StoreRevenue), N(x.OnlineRevenue), N(x.Revenue), N(x.Cost), N(x.Profit), x.Orders.ToString(), x.Items.ToString() }))
        .Append(["TOPLAM", N(r.StoreRevenue), N(r.OnlineRevenue), N(r.Revenue), N(r.Cost), N(r.Profit), r.Orders.ToString(), r.Items.ToString()]));

    public static byte[] BestSellersCsv(IEnumerable<BestSellerRow> rows) => ToCsv(
        new[] { new[] { "Ürün", "Adet", "Mağaza adet", "Online adet", "Ciro", "Kâr" } }
        .Concat(rows.Select(x => new[] { x.Name, x.Quantity.ToString(), x.StoreQuantity.ToString(), x.OnlineQuantity.ToString(), N(x.Revenue), N(x.Profit) })));
}
