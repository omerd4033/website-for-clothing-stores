namespace Magaza.Domain;

public class Category : Entity
{
    public required string Name { get; set; }
    public required string Slug { get; set; }
    public Guid? ParentId { get; set; }
    public Category? Parent { get; set; }
    public int SortOrder { get; set; }
}

public class Brand : Entity
{
    public required string Name { get; set; }
    public required string Slug { get; set; }
}

public class Product : Entity, IAuditable
{
    public required string Name { get; set; }
    public required string Slug { get; set; }
    public string Description { get; set; } = "";
    public Guid CategoryId { get; set; }
    public Category? Category { get; set; }
    public Guid? BrandId { get; set; }
    public Brand? Brand { get; set; }

    /// <summary>KDV dahil satış fiyatı.</summary>
    public decimal Price { get; set; }
    /// <summary>İndirim öncesi fiyat (üstü çizili gösterilir).</summary>
    public decimal? CompareAtPrice { get; set; }
    /// <summary>Birim maliyet. Yalnızca Yönetici görür.</summary>
    public decimal Cost { get; set; }

    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    /// <summary>Arama için Türkçe karakterleri sadeleştirilmiş, küçük harfli metin (trigram index'li).</summary>
    public string SearchText { get; set; } = "";

    public void RefreshSearchText(string? brand, string? category) =>
        SearchText = Search.Normalize(string.Join(' ', new[] { Name, brand, category }
            .Concat(Variants.Select(v => v.Color).Distinct()).Where(s => !string.IsNullOrWhiteSpace(s))));

    public List<ProductImage> Images { get; set; } = [];
    public List<ProductVariant> Variants { get; set; } = [];
}

public class ProductImage : Entity
{
    public Guid ProductId { get; set; }
    /// <summary>Depolama anahtarı (boyut son eki olmadan). Örn: products/0193.../ab12cd</summary>
    public required string Key { get; set; }
    public string Alt { get; set; } = "";
    public int SortOrder { get; set; }
}

public class ProductVariant : Entity
{
    public Guid ProductId { get; set; }
    public Product? Product { get; set; }
    public required string Size { get; set; }
    public required string Color { get; set; }
    /// <summary>EAN-13 veya üreticinin barkodu. Benzersiz.</summary>
    public required string Barcode { get; set; }
    public int Stock { get; set; }
    /// <summary>PostgreSQL xmin – iyimser eşzamanlılık belirteci.</summary>
    public uint Version { get; set; }
}

public enum StockMovementType
{
    MalKabul = 1,
    MagazaSatis = 2,
    MagazaIade = 3,
    OnlineSiparis = 4,
    OnlineIptal = 5,
    OnlineIade = 6,
    Sayim = 7,
    Duzeltme = 8,
}

public class StockMovement : Entity
{
    public Guid VariantId { get; set; }
    public ProductVariant? Variant { get; set; }
    public StockMovementType Type { get; set; }
    /// <summary>İşaretli miktar: giriş pozitif, çıkış negatif.</summary>
    public int Quantity { get; set; }
    public int StockAfter { get; set; }
    public string? Reference { get; set; }
    public string? Note { get; set; }
    public Guid? UserId { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class Favorite
{
    public Guid UserId { get; set; }
    public Guid ProductId { get; set; }
    public Product? Product { get; set; }
    public DateTime CreatedAt { get; set; }
}
