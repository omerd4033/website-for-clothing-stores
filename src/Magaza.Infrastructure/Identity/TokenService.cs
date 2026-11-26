using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Magaza.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Magaza.Infrastructure.Identity;

public sealed class JwtOptions
{
    public string Issuer { get; set; } = "magaza";
    public string Audience { get; set; } = "magaza";
    /// <summary>En az 32 karakter. Canlıda ortam değişkeninden verilir.</summary>
    public string Key { get; set; } = "";
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 30;
}

public sealed record IssuedTokens(string AccessToken, DateTime AccessExpiresAt, string RefreshToken, DateTime RefreshExpiresAt);

public sealed class TokenService(AppDbContext db, IOptions<JwtOptions> options, TimeProvider clock)
{
    private JwtOptions O => options.Value;
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>Aynı refresh token'ı iki sekme aynı anda yenilerse oturumu düşürmemek için tolerans.</summary>
    private static readonly TimeSpan ReuseGrace = TimeSpan.FromSeconds(30);

    public static SymmetricSecurityKey SigningKey(string key) => new(Encoding.UTF8.GetBytes(key));

    public string CreateAccessToken(AppUser user, IEnumerable<string> roles, out DateTime expires)
    {
        expires = Now.AddMinutes(O.AccessTokenMinutes);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email ?? ""),
            new(JwtRegisteredClaimNames.Name, user.FullName),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            // Rol/şifre değişince eski token'ların geçersiz sayılabilmesi için.
            new("stamp", user.SecurityStamp ?? ""),
        };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        var token = new JwtSecurityToken(O.Issuer, O.Audience, claims, Now, expires,
            new SigningCredentials(SigningKey(O.Key), SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public async Task<IssuedTokens> IssueAsync(AppUser user, IEnumerable<string> roles, Guid? familyId, string? userAgent, CancellationToken ct)
    {
        var access = CreateAccessToken(user, roles, out var accessExp);
        var raw = Base64Url(RandomNumberGenerator.GetBytes(48));
        var rt = new RefreshToken
        {
            UserId = user.Id, TokenHash = Hash(raw), FamilyId = familyId ?? Guid.CreateVersion7(),
            CreatedAt = Now, ExpiresAt = Now.AddDays(O.RefreshTokenDays), UserAgent = userAgent?[..Math.Min(300, userAgent.Length)],
        };
        db.RefreshTokens.Add(rt);
        await db.SaveChangesAsync(ct);
        return new IssuedTokens(access, accessExp, raw, rt.ExpiresAt);
    }

    /// <summary>
    /// Refresh token döndürme (rotation). Kullanılmış bir token tekrar gelirse (çalınma şüphesi)
    /// aynı zincirdeki tüm token'lar iptal edilir.
    /// </summary>
    public async Task<(RefreshToken token, Guid userId)?> ConsumeAsync(string raw, CancellationToken ct)
    {
        var hash = Hash(raw);
        var rt = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (rt == null || rt.ExpiresAt <= Now) return null;
        if (rt.RevokedAt is { } revoked)
        {
            if (rt.ReplacedByHash == null || Now - revoked > ReuseGrace)
                await RevokeFamilyAsync(rt.FamilyId, ct);
            return null;
        }
        // Koşullu güncelleme: eşzamanlı iki yenilemeden yalnızca biri başarılı olur.
        var n = await db.RefreshTokens.Where(t => t.Id == rt.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, Now).SetProperty(t => t.ReplacedByHash, "pending"), ct);
        if (n == 0) return null;
        return (rt, rt.UserId);
    }

    public async Task RevokeAsync(string raw, CancellationToken ct)
    {
        var hash = Hash(raw);
        await db.RefreshTokens.Where(t => t.TokenHash == hash && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, Now), ct);
    }

    public Task RevokeFamilyAsync(Guid familyId, CancellationToken ct) =>
        db.RefreshTokens.Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, Now), ct);

    public Task RevokeAllForUserAsync(Guid userId, CancellationToken ct) =>
        db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, Now), ct);

    public static string Hash(string raw) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
