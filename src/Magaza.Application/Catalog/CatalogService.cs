using Magaza.Domain;
using Microsoft.EntityFrameworkCore;

namespace Magaza.Application.Catalog;

public sealed record ImageDto(string Base, string Alt);
public sealed record CategoryDto(Guid Id, string Name, string Slug, Guid? ParentId, int SortOrder);
public sealed record BrandDto(Guid Id, string Name, string Slug);

public sealed record ProductCardDto(
    Guid Id, string Slug, string Name, string? Brand, decimal Price, decimal? CompareAtPrice,
    ImageDto? Image, ImageDto? HoverImage, IReadOnlyList<string> Colors, bool InStock, DateTime CreatedAt);

public sealed record VariantDto(Guid Id, string Size, string Color, int Stock);

public sealed record ProductDetailDto(
    Guid Id, string Slug, string Name, string Description, string? Brand, string? BrandSlug,
    CategoryDto Category, IReadOnlyList<CategoryDto> Breadcrumb, decimal Price, decimal? CompareAtPrice,
    IReadOnlyList<ImageDto> Images, IReadOnlyList<VariantDto> Variants, IReadOnlyList<ProductCardDto> Similar);

public sealed record LiveStockDto(Guid ProductId, decimal Price, decimal? CompareAtPrice, IReadOnlyList<VariantDto> Variants);

public sealed record CatalogQuery(
    string? Category = null, string? Q = null, string[]? Sizes = null, string[]? Colors = null,
    string[]? Brands = null, decimal? MinPrice = null, decimal? MaxPrice = null, string? Sort = null,
    bool InStockOnly = false, int? Page = null, int? PageSize = null);

public sealed record FacetsDto(IReadOnlyList<string> Sizes, IReadOnlyList<string> Colors, IReadOnlyList<BrandDto> Brands, decimal MinPrice, decimal MaxPrice);

public sealed record CatalogPage(PagedResult<ProductCardDto> Products, FacetsDto Facets, CategoryDto? Category);

public sealed class CatalogService(IAppDbContext db, IFileStorage storage)
{
    /// <summary>Müşteriye gösterilen stok üst sınırı – rakiplere tam stok bilgisini vermemek için.</summary>
    public const int VisibleStockCap = 10;

    public async Task<IReadOnlyList<CategoryDto>> CategoriesAsync(CancellationToken ct) =>
        await db.Categories.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => new CategoryDto(c.Id, c.Name, c.Slug, c.ParentId, c.SortOrder)).ToListAsync(ct);

    public async Task<IReadOnlyList<BrandDto>> BrandsAsync(CancellationToken ct) =>
        await db.Brands.AsNoTracking().OrderBy(b => b.Name).Select(b => new BrandDto(b.Id, b.Name, b.Slug)).ToListAsync(ct);

    public async Task<CatalogPage> ListAsync(CatalogQuery query, CancellationToken ct)
    {
        var (page, size) = Paging.Normalize(query.Page, query.PageSize, 60);
        var products = db.Products.AsNoTracking().Where(p => p.IsActive);

        CategoryDto? category = null;
        if (!string.IsNullOrWhiteSpace(query.Category))
        {
            var all = await CategoriesAsync(ct);
            category = all.FirstOrDefault(c => c.Slug == query.Category) ?? throw new NotFoundException("Kategori bulunamadı.");
            var ids = Descendants(all, category.Id).ToArray();
            products = products.Where(p => ids.Contains(p.CategoryId));
        }

        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            foreach (var term in Search.Normalize(query.Q).Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(5))
            {
                var t = term;
                products = products.Where(p => p.SearchText.Contains(t));
            }
        }

        // Fasetler: kategori+arama kapsamında, diğer filtrelerden önce hesaplanır (kullanıcı seçeneği kaybolmasın).
        var facets = await FacetsAsync(products, ct);

        if (query.Brands is { Length: > 0 } brands) products = products.Where(p => p.Brand != null && brands.Contains(p.Brand.Slug));
        if (query.MinPrice is { } min) products = products.Where(p => p.Price >= min);
        if (query.MaxPrice is { } max) products = products.Where(p => p.Price <= max);

        var sizes = query.Sizes is { Length: > 0 } ? query.Sizes : null;
        var colors = query.Colors is { Length: > 0 } ? query.Colors : null;
        if (sizes != null || colors != null || query.InStockOnly)
        {
            // Seçili beden/renkte stoğu olan varyant aranır: "M beden" filtresi tükenmiş M'leri göstermesin.
            var mustHaveStock = sizes != null || query.InStockOnly;
            products = products.Where(p => p.Variants.Any(v =>
                (sizes == null || sizes.Contains(v.Size)) &&
                (colors == null || colors.Contains(v.Color)) &&
                (!mustHaveStock || v.Stock > 0)));
        }

        products = query.Sort switch
        {
            "fiyat-artan" => products.OrderBy(p => p.Price).ThenBy(p => p.Id),
            "fiyat-azalan" => products.OrderByDescending(p => p.Price).ThenBy(p => p.Id),
            "cok-satan" => products.OrderByDescending(p => db.OrderLines.Count(l => l.ProductId == p.Id)
                                                         + db.SaleLines.Count(l => l.ProductId == p.Id)).ThenBy(p => p.Id),
            _ => products.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id),
        };

        var total = await products.CountAsync(ct);
        var rows = await products.Skip((page - 1) * size).Take(size).Select(CardProjection).ToListAsync(ct);
        var cards = rows.Select(ToCard).ToList();
        return new CatalogPage(new PagedResult<ProductCardDto>(cards, page, size, total), facets, category);
    }

    private async Task<FacetsDto> FacetsAsync(IQueryable<Product> scope, CancellationToken ct)
    {
        var variants = await scope.SelectMany(p => p.Variants).Select(v => new { v.Size, v.Color }).Distinct().ToListAsync(ct);
        var brands = await scope.Where(p => p.Brand != null).Select(p => p.Brand!).Distinct()
            .OrderBy(b => b.Name).Select(b => new BrandDto(b.Id, b.Name, b.Slug)).ToListAsync(ct);
        var price = await scope.GroupBy(_ => 1).Select(g => new { Min = g.Min(p => p.Price), Max = g.Max(p => p.Price) }).FirstOrDefaultAsync(ct);
        return new FacetsDto(
            Domain.Sizes.Order(variants.Select(v => v.Size)).ToList(),
            variants.Select(v => v.Color).Distinct().Order(StringComparer.Create(new System.Globalization.CultureInfo("tr-TR"), true)).ToList(),
            brands, price?.Min ?? 0, price?.Max ?? 0);
    }

    public async Task<ProductDetailDto> DetailAsync(string slug, CancellationToken ct)
    {
        var p = await db.Products.AsNoTracking().AsSplitQuery()
            .Where(x => x.Slug == slug && x.IsActive)
            .Select(x => new
            {
                x.Id, x.Slug, x.Name, x.Description, Brand = x.Brand!.Name, BrandSlug = x.Brand.Slug,
                x.CategoryId, x.Price, x.CompareAtPrice,
                Images = x.Images.OrderBy(i => i.SortOrder).Select(i => new { i.Key, i.Alt }).ToList(),
                Variants = x.Variants.Select(v => new { v.Id, v.Size, v.Color, v.Stock }).ToList(),
            }).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Ürün bulunamadı.");

        var cats = await CategoriesAsync(ct);
        var cat = cats.First(c => c.Id == p.CategoryId);
        var crumbs = new List<CategoryDto>();
        for (var c = cat; c != null; c = c.ParentId is { } pid ? cats.FirstOrDefault(x => x.Id == pid) : null) crumbs.Insert(0, c);

        var similarRows = await db.Products.AsNoTracking()
            .Where(x => x.IsActive && x.CategoryId == p.CategoryId && x.Id != p.Id && x.Variants.Any(v => v.Stock > 0))
            .OrderByDescending(x => x.CreatedAt).Take(8).Select(CardProjection).ToListAsync(ct);

        var variants = p.Variants
            .OrderBy(v => v.Color, StringComparer.Ordinal).ThenBy(v => Domain.Sizes.Key(v.Size))
            .Select(v => new VariantDto(v.Id, v.Size, v.Color, Math.Min(v.Stock, VisibleStockCap))).ToList();

        return new ProductDetailDto(p.Id, p.Slug, p.Name, p.Description, p.Brand, p.BrandSlug, cat, crumbs,
            p.Price, p.CompareAtPrice,
            p.Images.Select(i => new ImageDto(storage.PublicUrl(i.Key), string.IsNullOrEmpty(i.Alt) ? p.Name : i.Alt)).ToList(),
            variants, similarRows.Select(ToCard).ToList());
    }

    /// <summary>Cache'lenmeyen canlı uç: stok ve fiyat.</summary>
    public async Task<IReadOnlyList<LiveStockDto>> LiveAsync(IReadOnlyCollection<Guid> productIds, CancellationToken ct)
    {
        if (productIds.Count == 0) return [];
        var ids = productIds.Take(100).ToArray();
        var rows = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.Price, p.CompareAtPrice, Variants = p.Variants.Select(v => new { v.Id, v.Size, v.Color, v.Stock }).ToList() })
            .ToListAsync(ct);
        return rows.Select(r => new LiveStockDto(r.Id, r.Price, r.CompareAtPrice,
            r.Variants.Select(v => new VariantDto(v.Id, v.Size, v.Color, Math.Min(v.Stock, VisibleStockCap))).ToList())).ToList();
    }

    /// <summary>Belirli ürünlerin kartları (favoriler gibi), verilen sırayla.</summary>
    public async Task<IReadOnlyList<ProductCardDto>> CardsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken ct)
    {
        if (productIds.Count == 0) return [];
        var ids = productIds.Take(200).ToArray();
        var rows = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id) && p.IsActive).Select(CardProjection).ToListAsync(ct);
        var order = ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        return rows.OrderBy(r => order[r.Id]).Select(ToCard).ToList();
    }

    public async Task<IReadOnlyList<string>> SlugsForSitemapAsync(CancellationToken ct) =>
        await db.Products.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.Slug).Select(p => p.Slug).ToListAsync(ct);

    // --- yardımcılar ---

    private sealed record CardRow(Guid Id, string Slug, string Name, string? Brand, decimal Price, decimal? CompareAtPrice,
        List<ImgRow> Images, List<string> Colors, bool InStock, DateTime CreatedAt);
    private sealed record ImgRow(string Key, string Alt);

    private static readonly System.Linq.Expressions.Expression<Func<Product, CardRow>> CardProjection = p => new CardRow(
        p.Id, p.Slug, p.Name, p.Brand != null ? p.Brand.Name : null, p.Price, p.CompareAtPrice,
        p.Images.OrderBy(i => i.SortOrder).Take(2).Select(i => new ImgRow(i.Key, i.Alt)).ToList(),
        p.Variants.Select(v => v.Color).Distinct().ToList(),
        p.Variants.Any(v => v.Stock > 0), p.CreatedAt);

    private ProductCardDto ToCard(CardRow r)
    {
        ImageDto? Img(int i) => r.Images.Count > i ? new ImageDto(storage.PublicUrl(r.Images[i].Key), r.Images[i].Alt is { Length: > 0 } a ? a : r.Name) : null;
        return new ProductCardDto(r.Id, r.Slug, r.Name, r.Brand, r.Price, r.CompareAtPrice, Img(0), Img(1), r.Colors, r.InStock, r.CreatedAt);
    }

    public static HashSet<Guid> Descendants(IReadOnlyList<CategoryDto> all, Guid root)
    {
        var set = new HashSet<Guid> { root };
        bool added;
        do
        {
            added = false;
            foreach (var c in all)
                if (c.ParentId is { } pid && set.Contains(pid) && set.Add(c.Id)) added = true;
        } while (added);
        return set;
    }
}
