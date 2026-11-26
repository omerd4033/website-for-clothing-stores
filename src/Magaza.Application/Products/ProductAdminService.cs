using FluentValidation;
using Magaza.Application.Stock;
using Magaza.Domain;
using Microsoft.EntityFrameworkCore;

namespace Magaza.Application.Products;

public sealed record VariantInput(Guid? Id, string Size, string Color, string? Barcode, int InitialStock);

public sealed record ProductInput(string Name, string? Description, Guid CategoryId, Guid? BrandId, decimal Price,
    decimal? CompareAtPrice, decimal Cost, bool IsActive, IReadOnlyList<VariantInput> Variants);

public sealed class ProductInputValidator : AbstractValidator<ProductInput>
{
    public ProductInputValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150).WithName("Ürün adı");
        RuleFor(x => x.Description).MaximumLength(5000);
        RuleFor(x => x.CategoryId).NotEmpty().WithMessage("Kategori seçiniz.");
        RuleFor(x => x.Price).GreaterThan(0).WithMessage("Fiyat sıfırdan büyük olmalı.");
        RuleFor(x => x.Cost).GreaterThanOrEqualTo(0).WithMessage("Maliyet negatif olamaz.");
        RuleFor(x => x.CompareAtPrice).GreaterThan(x => x.Price).When(x => x.CompareAtPrice.HasValue)
            .WithMessage("Eski fiyat, satış fiyatından büyük olmalı.");
        RuleFor(x => x.Variants).NotEmpty().WithMessage("En az bir beden/renk ekleyin.");
        RuleForEach(x => x.Variants).ChildRules(v =>
        {
            v.RuleFor(x => x.Size).NotEmpty().MaximumLength(20).WithName("Beden");
            v.RuleFor(x => x.Color).NotEmpty().MaximumLength(40).WithName("Renk");
            v.RuleFor(x => x.Barcode).Matches(@"^\d{8,14}$").When(x => !string.IsNullOrWhiteSpace(x.Barcode))
                .WithMessage("Barkod 8-14 haneli rakamlardan oluşmalı.");
            v.RuleFor(x => x.InitialStock).InclusiveBetween(0, 100000);
        });
        RuleFor(x => x.Variants).Must(vs => vs.Select(v => (v.Size.Trim().ToUpperInvariant(), v.Color.Trim().ToLowerInvariant())).Distinct().Count() == vs.Count)
            .WithMessage("Aynı beden/renk iki kez eklenmiş.");
    }
}

public sealed record AdminVariantDto(Guid Id, string Size, string Color, string Barcode, int Stock);
public sealed record AdminImageDto(Guid Id, string Base, string Alt, int SortOrder);

/// <summary>Cost yalnızca Yönetici için doldurulur; Kasiyer'e null gider ve JSON'a hiç yazılmaz.</summary>
public sealed record AdminProductDto(Guid Id, string Name, string Slug, string Description, Guid CategoryId, Guid? BrandId,
    decimal Price, decimal? CompareAtPrice, decimal? Cost, bool IsActive, DateTime CreatedAt,
    IReadOnlyList<AdminVariantDto> Variants, IReadOnlyList<AdminImageDto> Images);

public sealed record AdminProductRow(Guid Id, string Name, string Slug, string? Brand, string Category, decimal Price, decimal? Cost,
    int TotalStock, int VariantCount, bool IsActive, string? Image, bool LowStock);

public sealed record AdminProductQuery(string? Q, Guid? CategoryId, bool? LowStock, bool? Inactive, int? Page, int? PageSize);

public sealed record LabelDto(string ProductName, string? Brand, string Size, string Color, string Barcode, decimal Price);

public sealed record CategoryInput(string Name, Guid? ParentId, int SortOrder);
public sealed record BrandInput(string Name);

public sealed class ProductAdminService(
    IAppDbContext db, ICurrentUser user, StockService stock, TimeProvider clock, IFileStorage storage,
    IImageProcessor images, ICatalogCacheInvalidator cache)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<PagedResult<AdminProductRow>> ListAsync(AdminProductQuery query, CancellationToken ct)
    {
        var (p, s) = Paging.Normalize(query.Page, query.PageSize, 200);
        var threshold = await db.Settings.AsNoTracking().Select(x => x.LowStockThreshold).FirstAsync(ct);
        var q = db.Products.AsNoTracking();
        if (query.Inactive == true) q = q.Where(x => !x.IsActive);
        if (query.CategoryId is { } c) q = q.Where(x => x.CategoryId == c);
        if (query.LowStock == true) q = q.Where(x => x.Variants.Any(v => v.Stock <= threshold));
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var raw = query.Q.Trim();
            foreach (var t in Search.Normalize(raw).Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(5))
            {
                var term = t;
                q = q.Where(x => x.SearchText.Contains(term) || x.Variants.Any(v => v.Barcode == raw));
            }
        }
        var admin = user.IsAdmin;
        var result = await q.OrderBy(x => x.Name)
            .Select(x => new AdminProductRow(x.Id, x.Name, x.Slug, x.Brand != null ? x.Brand.Name : null, x.Category!.Name, x.Price,
                admin ? x.Cost : null, x.Variants.Sum(v => v.Stock), x.Variants.Count, x.IsActive,
                x.Images.OrderBy(i => i.SortOrder).Select(i => i.Key).FirstOrDefault(), x.Variants.Any(v => v.Stock <= threshold)))
            .ToPagedAsync(p, s, ct);
        return result with { Items = result.Items.Select(r => r with { Image = r.Image == null ? null : storage.PublicUrl(r.Image) }).ToList() };
    }

    public async Task<AdminProductDto> GetAsync(Guid id, CancellationToken ct)
    {
        var x = await db.Products.AsNoTracking().AsSplitQuery().Include(p => p.Variants).Include(p => p.Images)
            .FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException("Ürün bulunamadı.");
        return new AdminProductDto(x.Id, x.Name, x.Slug, x.Description, x.CategoryId, x.BrandId, x.Price, x.CompareAtPrice,
            user.IsAdmin ? x.Cost : null, x.IsActive, x.CreatedAt,
            x.Variants.OrderBy(v => v.Color).ThenBy(v => Sizes.Key(v.Size)).Select(v => new AdminVariantDto(v.Id, v.Size, v.Color, v.Barcode, v.Stock)).ToList(),
            x.Images.OrderBy(i => i.SortOrder).Select(i => new AdminImageDto(i.Id, storage.PublicUrl(i.Key), i.Alt, i.SortOrder)).ToList());
    }

    public async Task<AdminProductDto> CreateAsync(ProductInput input, CancellationToken ct)
    {
        var product = new Product { Name = input.Name.Trim(), Slug = "", CreatedAt = Now };
        await ApplyAsync(product, input, isNew: true, ct);
        await cache.InvalidateAsync(ct);
        return await GetAsync(product.Id, ct);
    }

    public async Task<AdminProductDto> UpdateAsync(Guid id, ProductInput input, CancellationToken ct)
    {
        var product = await db.Products.Include(p => p.Variants).FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new NotFoundException("Ürün bulunamadı.");
        await ApplyAsync(product, input, isNew: false, ct);
        await cache.InvalidateAsync(ct);
        return await GetAsync(id, ct);
    }

    private async Task ApplyAsync(Product product, ProductInput input, bool isNew, CancellationToken ct)
    {
        var category = await db.Categories.AsNoTracking().FirstOrDefaultAsync(c => c.Id == input.CategoryId, ct)
            ?? throw new NotFoundException("Kategori bulunamadı.");
        var brand = input.BrandId is { } bid
            ? await db.Brands.AsNoTracking().FirstOrDefaultAsync(b => b.Id == bid, ct) ?? throw new NotFoundException("Marka bulunamadı.")
            : null;

        product.Name = input.Name.Trim();
        product.Description = input.Description?.Trim() ?? "";
        product.CategoryId = category.Id;
        product.BrandId = brand?.Id;
        product.Price = Money.Round(input.Price);
        product.CompareAtPrice = input.CompareAtPrice is { } cap ? Money.Round(cap) : null;
        // Kasiyer bu uca zaten erişemez; yine de maliyeti yalnızca yönetici değiştirebilir.
        if (user.IsAdmin) product.Cost = Money.Round(input.Cost);
        product.IsActive = input.IsActive;
        if (!isNew) product.UpdatedAt = Now;
        if (isNew || string.IsNullOrEmpty(product.Slug)) product.Slug = await UniqueSlugAsync(product.Name, product.Id, ct);

        // Varyantlar: silinenler, güncellenenler, yeniler.
        var inputIds = input.Variants.Where(v => v.Id.HasValue).Select(v => v.Id!.Value).ToHashSet();
        var removed = product.Variants.Where(v => !inputIds.Contains(v.Id)).ToList();
        if (removed.Count > 0)
        {
            var removedIds = removed.Select(r => r.Id).ToArray();
            var used = await db.OrderLines.AnyAsync(l => removedIds.Contains(l.VariantId), ct)
                       || await db.SaleLines.AnyAsync(l => removedIds.Contains(l.VariantId), ct);
            if (used) throw new ConflictException("Satışı yapılmış bir beden/renk silinemez. Ürünü pasife alabilirsiniz.");
            foreach (var r in removed) product.Variants.Remove(r);
            db.StockMovements.RemoveRange(db.StockMovements.Where(m => removedIds.Contains(m.VariantId)));
            db.Variants.RemoveRange(removed);
        }

        var newWithStock = new List<(ProductVariant v, int qty)>();
        foreach (var vi in input.Variants)
        {
            var barcode = string.IsNullOrWhiteSpace(vi.Barcode) ? null : vi.Barcode.Trim();
            if (vi.Id is { } vid)
            {
                var v = product.Variants.FirstOrDefault(x => x.Id == vid) ?? throw new NotFoundException("Varyant bulunamadı.");
                v.Size = vi.Size.Trim().ToUpperInvariant();
                v.Color = vi.Color.Trim();
                if (barcode != null && barcode != v.Barcode) { await EnsureBarcodeFreeAsync(barcode, v.Id, ct); v.Barcode = barcode; }
            }
            else
            {
                barcode ??= await NextBarcodeAsync(ct);
                await EnsureBarcodeFreeAsync(barcode, null, ct);
                var v = new ProductVariant { ProductId = product.Id, Size = vi.Size.Trim().ToUpperInvariant(), Color = vi.Color.Trim(), Barcode = barcode, Stock = 0 };
                product.Variants.Add(v);
                if (vi.InitialStock > 0) newWithStock.Add((v, vi.InitialStock));
            }
        }

        product.RefreshSearchText(brand?.Name, category.Name);
        if (isNew) db.Products.Add(product);

        await db.RunAsync(stock, async () =>
        {
            await db.SaveChangesAsync(ct); // varyant satırları önce oluşmalı
            foreach (var (v, qty) in newWithStock)
                await stock.IncreaseAsync(v.Id, qty, StockMovementType.MalKabul, product.Slug, "Açılış stoğu", ct);
            return true;
        }, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var product = await db.Products.Include(p => p.Images).FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException();
        var sold = await db.OrderLines.AnyAsync(l => l.ProductId == id, ct) || await db.SaleLines.AnyAsync(l => l.ProductId == id, ct);
        if (sold)
        {
            product.IsActive = false; // geçmiş satış kayıtları bozulmasın diye silmek yerine pasife al
            product.UpdatedAt = Now;
            await db.SaveChangesAsync(ct);
        }
        else
        {
            var keys = product.Images.Select(i => i.Key).ToList();
            await db.StockMovements.Where(m => m.Variant!.ProductId == id).ExecuteDeleteAsync(ct);
            await db.CartItems.Where(i => i.Variant!.ProductId == id).ExecuteDeleteAsync(ct);
            await db.Favorites.Where(f => f.ProductId == id).ExecuteDeleteAsync(ct);
            db.Products.Remove(product);
            await db.SaveChangesAsync(ct);
            foreach (var k in keys) await DeleteImageFilesAsync(k, ct);
        }
        await cache.InvalidateAsync(ct);
    }

    // ------------------------------------------------------------------ görseller

    public async Task<AdminImageDto> AddImageAsync(Guid productId, Stream content, string? alt, CancellationToken ct)
    {
        var product = await db.Products.AsNoTracking().Where(p => p.Id == productId).Select(p => new { p.Id, p.Name }).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Ürün bulunamadı.");
        IReadOnlyList<ImageVariant> outputs;
        try { outputs = images.Process(content); }
        catch (Exception ex) when (ex is not OperationCanceledException) { throw new DomainException("Görsel okunamadı. JPG, PNG veya WebP yükleyin."); }

        // İçerik değişirse anahtar da değişir → CDN/tarayıcı cache'i "immutable" güvenle kullanılabilir.
        var key = $"products/{productId:N}/{Guid.CreateVersion7():N}";
        foreach (var o in outputs)
            await storage.SaveAsync($"{key}-{o.Suffix}{o.Extension}", new MemoryStream(o.Data), o.ContentType, ct);

        var order = await db.ProductImages.Where(i => i.ProductId == productId).Select(i => (int?)i.SortOrder).MaxAsync(ct) ?? -1;
        var img = new ProductImage { ProductId = productId, Key = key, Alt = alt?.Trim() ?? product.Name, SortOrder = order + 1 };
        db.ProductImages.Add(img);
        await db.SaveChangesAsync(ct);
        await cache.InvalidateAsync(ct);
        return new AdminImageDto(img.Id, storage.PublicUrl(key), img.Alt, img.SortOrder);
    }

    public async Task DeleteImageAsync(Guid productId, Guid imageId, CancellationToken ct)
    {
        var img = await db.ProductImages.FirstOrDefaultAsync(i => i.Id == imageId && i.ProductId == productId, ct) ?? throw new NotFoundException();
        db.ProductImages.Remove(img);
        await db.SaveChangesAsync(ct);
        await DeleteImageFilesAsync(img.Key, ct);
        await cache.InvalidateAsync(ct);
    }

    public async Task ReorderImagesAsync(Guid productId, IReadOnlyList<Guid> orderedIds, CancellationToken ct)
    {
        var imgs = await db.ProductImages.Where(i => i.ProductId == productId).ToListAsync(ct);
        for (var i = 0; i < orderedIds.Count; i++)
            if (imgs.FirstOrDefault(x => x.Id == orderedIds[i]) is { } img) img.SortOrder = i;
        await db.SaveChangesAsync(ct);
        await cache.InvalidateAsync(ct);
    }

    private async Task DeleteImageFilesAsync(string key, CancellationToken ct)
    {
        foreach (var w in ImageSizes.Widths) await storage.DeleteAsync($"{key}-{w}.webp", ct);
    }

    // ------------------------------------------------------------------ barkod

    public async Task<string> NextBarcodeAsync(CancellationToken ct)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var code = Ean13.FromSequence(await db.NextSequenceAsync("barcode", ct));
            if (!await db.Variants.AnyAsync(v => v.Barcode == code, ct)) return code;
        }
        throw new ConflictException("Barkod üretilemedi.");
    }

    private async Task EnsureBarcodeFreeAsync(string barcode, Guid? exceptVariant, CancellationToken ct)
    {
        if (await db.Variants.AnyAsync(v => v.Barcode == barcode && v.Id != exceptVariant, ct))
            throw new ConflictException($"{barcode} barkodu başka bir üründe kullanılıyor.");
    }

    public async Task<IReadOnlyList<LabelDto>> LabelsAsync(IReadOnlyCollection<Guid> variantIds, CancellationToken ct)
    {
        var ids = variantIds.ToArray();
        return await db.Variants.AsNoTracking().Where(v => ids.Contains(v.Id))
            .OrderBy(v => v.Product!.Name).ThenBy(v => v.Color)
            .Select(v => new LabelDto(v.Product!.Name, v.Product.Brand != null ? v.Product.Brand.Name : null, v.Size, v.Color, v.Barcode, v.Product.Price))
            .ToListAsync(ct);
    }

    // ------------------------------------------------------------------ kategori / marka

    public async Task<Guid> SaveCategoryAsync(Guid? id, CategoryInput input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Name)) throw new DomainException("Kategori adı boş olamaz.");
        var c = id is { } x ? await db.Categories.FindAsync([x], ct) ?? throw new NotFoundException() : null;
        if (input.ParentId == id && id != null) throw new DomainException("Kategori kendisinin alt kategorisi olamaz.");
        if (c == null) { c = new Category { Name = input.Name.Trim(), Slug = Slug.From(input.Name) }; db.Categories.Add(c); }
        c.Name = input.Name.Trim();
        c.Slug = Slug.From(input.Name);
        c.ParentId = input.ParentId;
        c.SortOrder = input.SortOrder;
        if (await db.Categories.AnyAsync(o => o.Slug == c.Slug && o.Id != c.Id, ct)) throw new ConflictException("Bu isimde bir kategori zaten var.");
        await db.SaveChangesAsync(ct);
        await cache.InvalidateAsync(ct);
        return c.Id;
    }

    public async Task DeleteCategoryAsync(Guid id, CancellationToken ct)
    {
        if (await db.Products.AnyAsync(p => p.CategoryId == id, ct) || await db.Categories.AnyAsync(c => c.ParentId == id, ct))
            throw new ConflictException("Bu kategoride ürün veya alt kategori var.");
        await db.Categories.Where(c => c.Id == id).ExecuteDeleteAsync(ct);
        await cache.InvalidateAsync(ct);
    }

    public async Task<Guid> SaveBrandAsync(Guid? id, BrandInput input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Name)) throw new DomainException("Marka adı boş olamaz.");
        var b = id is { } x ? await db.Brands.FindAsync([x], ct) ?? throw new NotFoundException() : null;
        if (b == null) { b = new Brand { Name = input.Name.Trim(), Slug = Slug.From(input.Name) }; db.Brands.Add(b); }
        b.Name = input.Name.Trim();
        b.Slug = Slug.From(input.Name);
        if (await db.Brands.AnyAsync(o => o.Slug == b.Slug && o.Id != b.Id, ct)) throw new ConflictException("Bu isimde bir marka zaten var.");
        await db.SaveChangesAsync(ct);
        await cache.InvalidateAsync(ct);
        return b.Id;
    }

    private async Task<string> UniqueSlugAsync(string name, Guid id, CancellationToken ct)
    {
        var baseSlug = Slug.From(name);
        if (baseSlug.Length == 0) baseSlug = "urun";
        var slug = baseSlug;
        for (var i = 2; await db.Products.AnyAsync(p => p.Slug == slug && p.Id != id, ct); i++) slug = $"{baseSlug}-{i}";
        return slug;
    }
}

public static class ImageSizes
{
    public static readonly int[] Widths = [400, 800, 1200];
}
