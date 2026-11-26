using Magaza.Application;
using Magaza.Application.Products;
using Magaza.Domain;
using Magaza.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SkiaSharp;

namespace Magaza.Infrastructure.Services;

public sealed class StorageOptions
{
    /// <summary>Dosyaların yazılacağı klasör.</summary>
    public string Root { get; set; } = "data/media";
    /// <summary>Tarayıcının dosyalara erişeceği adres öneki. CDN'e geçişte yalnızca bu değişir.</summary>
    public string PublicBaseUrl { get; set; } = "/media";
}

/// <summary>Yerel disk depolama. S3 uyumlu servise geçmek için IFileStorage'ın başka bir uygulaması yazılır.</summary>
public sealed class LocalFileStorage(IOptions<StorageOptions> options) : IFileStorage
{
    private readonly string _root = Path.GetFullPath(options.Value.Root);

    private string PathFor(string key)
    {
        var full = Path.GetFullPath(Path.Combine(_root, key.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(_root, StringComparison.Ordinal)) throw new ArgumentException("Geçersiz dosya anahtarı.");
        return full;
    }

    public async Task SaveAsync(string key, Stream content, string contentType, CancellationToken ct = default)
    {
        var path = PathFor(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        await using (var fs = File.Create(tmp)) await content.CopyToAsync(fs, ct);
        File.Move(tmp, path, overwrite: true);
    }

    public Task DeleteAsync(string key, CancellationToken ct = default)
    {
        var path = PathFor(key);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    public string PublicUrl(string key) => $"{options.Value.PublicBaseUrl.TrimEnd('/')}/{key}";
}

/// <summary>SkiaSharp (MIT lisanslı) ile 3:4 kırpma + WebP üretimi.</summary>
public sealed class SkiaImageProcessor : IImageProcessor
{
    public const int MaxInputBytes = 15 * 1024 * 1024;

    public IReadOnlyList<ImageVariant> Process(Stream input)
    {
        using var ms = new MemoryStream();
        input.CopyTo(ms);
        if (ms.Length > MaxInputBytes) throw new DomainException("Görsel en fazla 15 MB olabilir.");
        ms.Position = 0;

        using var codec = SKCodec.Create(ms) ?? throw new DomainException("Görsel okunamadı.");
        using var decoded = SKBitmap.Decode(codec) ?? throw new DomainException("Görsel okunamadı.");
        using var src = ApplyOrientation(decoded, codec.EncodedOrigin);

        // Ortadan 3:4 kırp (ürün fotoğrafları için standart oran).
        var targetRatio = 3f / 4f;
        var w = src.Width; var h = src.Height;
        SKRectI crop = w / (float)h > targetRatio
            ? new SKRectI((w - (int)(h * targetRatio)) / 2, 0, (w - (int)(h * targetRatio)) / 2 + (int)(h * targetRatio), h)
            : new SKRectI(0, (h - (int)(w / targetRatio)) / 2, w, (h - (int)(w / targetRatio)) / 2 + (int)(w / targetRatio));

        var result = new List<ImageVariant>();
        foreach (var width in ImageSizes.Widths)
        {
            var tw = Math.Min(width, crop.Width);
            var th = (int)Math.Round(tw / targetRatio);
            using var surface = SKSurface.Create(new SKImageInfo(tw, th, SKColorType.Rgba8888, SKAlphaType.Premul));
            surface.Canvas.Clear(SKColors.White);
            using var image = SKImage.FromBitmap(src);
            surface.Canvas.DrawImage(image, SKRect.Create(crop.Left, crop.Top, crop.Width, crop.Height), SKRect.Create(0, 0, tw, th),
                new SKSamplingOptions(SKCubicResampler.Mitchell));
            using var snapshot = surface.Snapshot();
            using var data = snapshot.Encode(SKEncodedImageFormat.Webp, 82);
            result.Add(new ImageVariant(width.ToString(), tw, data.ToArray(), "image/webp", ".webp"));
        }
        return result;
    }

    private static SKBitmap ApplyOrientation(SKBitmap bmp, SKEncodedOrigin origin)
    {
        if (origin == SKEncodedOrigin.TopLeft) return bmp.Copy();
        var rotate = origin is SKEncodedOrigin.RightTop or SKEncodedOrigin.LeftBottom;
        var outBmp = new SKBitmap(rotate ? bmp.Height : bmp.Width, rotate ? bmp.Width : bmp.Height);
        using var c = new SKCanvas(outBmp);
        switch (origin)
        {
            case SKEncodedOrigin.BottomRight: c.RotateDegrees(180, bmp.Width / 2f, bmp.Height / 2f); break;
            case SKEncodedOrigin.RightTop: c.Translate(outBmp.Width, 0); c.RotateDegrees(90); break;
            case SKEncodedOrigin.LeftBottom: c.Translate(0, outBmp.Height); c.RotateDegrees(270); break;
        }
        c.DrawBitmap(bmp, 0, 0);
        return outBmp;
    }
}

/// <summary>Geliştirme ortamı: e-postalar gönderilmez, konsola/loga yazılır.</summary>
public sealed class ConsoleEmailSender(ILogger<ConsoleEmailSender> log) : IEmailSender
{
    public Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default)
    {
        log.LogWarning("\n===== E-POSTA =====\nKime: {To}\nKonu: {Subject}\n{Body}\n===================", to, subject, htmlBody);
        return Task.CompletedTask;
    }
}

public sealed class CashOnDeliveryProvider : IPaymentProvider
{
    public OnlinePaymentMethod Method => OnlinePaymentMethod.KapidaOdeme;
    public string DisplayName => "Kapıda ödeme (nakit veya kart)";
    public OrderStatus InitialStatus => OrderStatus.Hazirlaniyor;
    public Task<PaymentInstructions?> InitiateAsync(Order order, StoreSettings settings, CancellationToken ct = default) =>
        Task.FromResult<PaymentInstructions?>(null);
}

public sealed class BankTransferProvider : IPaymentProvider
{
    public OnlinePaymentMethod Method => OnlinePaymentMethod.Havale;
    public string DisplayName => "Havale / EFT";
    public OrderStatus InitialStatus => OrderStatus.OdemeBekleniyor;
    public Task<PaymentInstructions?> InitiateAsync(Order order, StoreSettings s, CancellationToken ct = default) =>
        Task.FromResult<PaymentInstructions?>(new PaymentInstructions(
            "Havale / EFT bilgileri",
            $"Alıcı: {s.BankAccountName}\nIBAN: {FormatIban(s.Iban)}\nTutar: {order.Total:N2} ₺\nAçıklama: {order.Number}\n" +
            $"Ödemeniz {s.BankTransferExpiryHours} saat içinde ulaşmazsa sipariş otomatik iptal edilir."));

    private static string FormatIban(string iban) =>
        string.Join(' ', Enumerable.Range(0, (iban.Length + 3) / 4).Select(i => iban.Substring(i * 4, Math.Min(4, iban.Length - i * 4))));
}

public sealed class UserDirectory(AppDbContext db) : IUserDirectory
{
    public async Task<IReadOnlyDictionary<Guid, UserInfo>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        if (ids.Count == 0) return new Dictionary<Guid, UserInfo>();
        var arr = ids.Distinct().ToArray();
        return await db.Users.AsNoTracking().Where(u => arr.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => new UserInfo(u.Id, u.Email ?? "", u.FullName, u.PhoneNumber), ct);
    }
}
