namespace Magaza.Domain;

public abstract class Entity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
}

public interface IAuditable
{
    DateTime CreatedAt { get; set; }
    DateTime? UpdatedAt { get; set; }
}

public sealed class DomainException(string message) : Exception(message);

public static class Roles
{
    public const string Yonetici = "Yonetici";
    public const string Kasiyer = "Kasiyer";
    public const string Musteri = "Musteri";
    public static readonly string[] All = [Yonetici, Kasiyer, Musteri];
}

public static class Money
{
    /// <summary>Kuruş hassasiyetinde, bankacı yuvarlaması yerine "yarımı yukarı" yuvarlama.</summary>
    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}

public static class Search
{
    /// <summary>"Gömlek İPEK" → "gomlek ipek". Hem kayıtta hem sorguda aynı fonksiyon kullanılır.</summary>
    public static string Normalize(string? text) =>
        string.IsNullOrWhiteSpace(text) ? "" : Slug.From(text).Replace('-', ' ');
}

public static class Sizes
{
    private static readonly string[] Letter = ["XXS", "XS", "S", "M", "L", "XL", "XXL", "3XL", "4XL"];

    /// <summary>Bedenleri doğal sırada dizmek için anahtar: harf bedenler, sonra sayısal, sonra diğerleri.</summary>
    public static (int group, decimal value, string raw) Key(string size)
    {
        var i = Array.IndexOf(Letter, size.ToUpperInvariant());
        if (i >= 0) return (0, i, size);
        if (decimal.TryParse(size.Replace(',', '.'), System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out var n)) return (1, n, size);
        return (2, 0, size);
    }

    public static IEnumerable<string> Order(IEnumerable<string> sizes) => sizes.Distinct().OrderBy(Key);
}

public static class Slug
{
    private static readonly Dictionary<char, string> Map = new()
    {
        ['ç'] = "c", ['Ç'] = "c", ['ğ'] = "g", ['Ğ'] = "g", ['ı'] = "i", ['I'] = "i", ['İ'] = "i",
        ['ö'] = "o", ['Ö'] = "o", ['ş'] = "s", ['Ş'] = "s", ['ü'] = "u", ['Ü'] = "u",
    };

    public static string From(string text)
    {
        var sb = new System.Text.StringBuilder(text.Length);
        var dash = false;
        foreach (var ch in text.Trim())
        {
            if (Map.TryGetValue(ch, out var r)) { sb.Append(r); dash = false; }
            else if (char.IsAsciiLetterOrDigit(ch)) { sb.Append(char.ToLowerInvariant(ch)); dash = false; }
            else if (!dash && sb.Length > 0) { sb.Append('-'); dash = true; }
        }
        return sb.ToString().Trim('-');
    }
}
