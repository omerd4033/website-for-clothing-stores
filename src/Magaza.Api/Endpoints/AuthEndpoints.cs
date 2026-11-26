using System.Text;
using FluentValidation;
using Magaza.Api.Infrastructure;
using Magaza.Application;
using Magaza.Application.Carts;
using Magaza.Domain;
using Magaza.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Magaza.Api.Endpoints;

public sealed record RegisterRequest(string Email, string Password, string FullName);
public sealed record LoginRequest(string Email, string Password);
public sealed record ForgotPasswordRequest(string Email);
public sealed record ResetPasswordRequest(string Email, string Token, string NewPassword);
public sealed record ConfirmEmailRequest(Guid UserId, string Token);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record UpdateProfileRequest(string FullName, string? Phone);

public sealed record MeDto(Guid Id, string Email, string FullName, string? Phone, bool EmailConfirmed, IReadOnlyList<string> Roles);
public sealed record AuthResponse(string AccessToken, DateTime ExpiresAt, MeDto User);

public sealed class RegisterValidator : AbstractValidator<RegisterRequest>
{
    public RegisterValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256).WithMessage("Geçerli bir e-posta adresi giriniz.");
        RuleFor(x => x.Password).NotEmpty().MinimumLength(10).WithMessage("Şifre en az 10 karakter olmalı.");
        RuleFor(x => x.FullName).NotEmpty().MinimumLength(3).MaximumLength(100).WithMessage("Adınızı ve soyadınızı giriniz.");
    }
}

public static class AuthEndpoints
{
    public const string RefreshCookie = "rt";
    public const string LoginRateLimit = "giris";

    public static void Map(WebApplication app)
    {
        var g = app.MapGroup("/api/auth").WithTags("Kimlik");

        g.MapPost("/register", async (RegisterRequest req, UserManager<AppUser> users, TokenService tokens, IEmailSender email,
            HttpContext http, IConfiguration cfg, TimeProvider clock, CancellationToken ct) =>
        {
            var user = new AppUser { Email = req.Email.Trim(), UserName = req.Email.Trim(), FullName = req.FullName.Trim(), CreatedAt = clock.GetUtcNow().UtcDateTime };
            var result = await users.CreateAsync(user, req.Password);
            ThrowIfFailed(result);
            await users.AddToRoleAsync(user, Roles.Musteri);
            await SendConfirmationAsync(user, users, email, cfg, ct);
            return Results.Ok(await SignInAsync(user, users, tokens, http, null, ct));
        }).Validate<RegisterRequest>().RequireRateLimiting(LoginRateLimit).Produces<AuthResponse>();

        g.MapPost("/login", async (LoginRequest req, UserManager<AppUser> users, TokenService tokens, HttpContext http, CancellationToken ct) =>
        {
            var user = await users.FindByEmailAsync(req.Email.Trim());
            // Kullanıcı yok / şifre hatalı / kilitli: aynı genel mesaj (hesap varlığını sızdırmamak için).
            const string invalid = "E-posta veya şifre hatalı.";
            if (user == null || !user.IsActive) { await Task.Delay(Random.Shared.Next(150, 300), ct); return Problem(401, invalid); }
            if (await users.IsLockedOutAsync(user)) return Problem(429, "Çok fazla hatalı deneme. 15 dakika sonra tekrar deneyin.");
            if (!await users.CheckPasswordAsync(user, req.Password))
            {
                await users.AccessFailedAsync(user);
                return Problem(401, invalid);
            }
            await users.ResetAccessFailedCountAsync(user);
            return Results.Ok(await SignInAsync(user, users, tokens, http, null, ct));
        }).RequireRateLimiting(LoginRateLimit).Produces<AuthResponse>();

        g.MapPost("/refresh", async (UserManager<AppUser> users, TokenService tokens, HttpContext http, CancellationToken ct) =>
        {
            if (!http.Request.Cookies.TryGetValue(RefreshCookie, out var raw) || string.IsNullOrEmpty(raw)) return Problem(401, "Oturum bulunamadı.");
            var consumed = await tokens.ConsumeAsync(raw, ct);
            if (consumed is not { } c) { ClearRefresh(http); return Problem(401, "Oturumunuzun süresi doldu. Lütfen tekrar giriş yapın."); }
            var user = await users.FindByIdAsync(c.userId.ToString());
            if (user == null || !user.IsActive) { ClearRefresh(http); return Problem(401, "Oturum geçersiz."); }
            return Results.Ok(await SignInAsync(user, users, tokens, http, c.token.FamilyId, ct));
        }).Produces<AuthResponse>();

        g.MapPost("/logout", async (TokenService tokens, HttpContext http, CancellationToken ct) =>
        {
            if (http.Request.Cookies.TryGetValue(RefreshCookie, out var raw) && !string.IsNullOrEmpty(raw)) await tokens.RevokeAsync(raw, ct);
            ClearRefresh(http);
            return Results.NoContent();
        });

        g.MapPost("/forgot-password", async (ForgotPasswordRequest req, UserManager<AppUser> users, IEmailSender email, IConfiguration cfg, CancellationToken ct) =>
        {
            var user = await users.FindByEmailAsync(req.Email.Trim());
            if (user is { IsActive: true })
            {
                var token = Encode(await users.GeneratePasswordResetTokenAsync(user));
                var link = $"{WebBase(cfg)}/hesap/sifre-sifirla?email={Uri.EscapeDataString(user.Email!)}&token={token}";
                await email.SendAsync(user.Email!, "Şifre sıfırlama",
                    $"<p>Merhaba {user.FullName},</p><p>Şifrenizi sıfırlamak için <a href=\"{link}\">bu bağlantıya</a> tıklayın. Bağlantı 3 saat geçerlidir.</p><p>{link}</p>", ct);
            }
            // Hesap olsun olmasın aynı yanıt: e-posta numaralandırmayı engeller.
            return Results.Ok(new { message = "Bu e-posta ile kayıtlı bir hesap varsa sıfırlama bağlantısı gönderildi." });
        }).RequireRateLimiting(LoginRateLimit);

        g.MapPost("/reset-password", async (ResetPasswordRequest req, UserManager<AppUser> users, TokenService tokens, CancellationToken ct) =>
        {
            var user = await users.FindByEmailAsync(req.Email.Trim()) ?? throw new DomainException("Bağlantının süresi dolmuş veya geçersiz.");
            ThrowIfFailed(await users.ResetPasswordAsync(user, Decode(req.Token), req.NewPassword));
            await users.UpdateSecurityStampAsync(user);
            await tokens.RevokeAllForUserAsync(user.Id, ct); // tüm cihazlardan çıkış
            await users.SetLockoutEndDateAsync(user, null);
            return Results.Ok(new { message = "Şifreniz güncellendi. Yeni şifrenizle giriş yapabilirsiniz." });
        }).RequireRateLimiting(LoginRateLimit);

        g.MapPost("/confirm-email", async (ConfirmEmailRequest req, UserManager<AppUser> users) =>
        {
            var user = await users.FindByIdAsync(req.UserId.ToString()) ?? throw new DomainException("Bağlantı geçersiz.");
            ThrowIfFailed(await users.ConfirmEmailAsync(user, Decode(req.Token)));
            return Results.Ok(new { message = "E-posta adresiniz doğrulandı." });
        });

        g.MapPost("/resend-confirmation", async (ICurrentUser me, UserManager<AppUser> users, IEmailSender email, IConfiguration cfg, CancellationToken ct) =>
        {
            var user = await users.FindByIdAsync(me.RequireUserId().ToString()) ?? throw new NotFoundException();
            if (!user.EmailConfirmed) await SendConfirmationAsync(user, users, email, cfg, ct);
            return Results.Ok(new { message = "Doğrulama e-postası gönderildi." });
        }).RequireAuthorization(Policies.Uye).RequireRateLimiting(LoginRateLimit);

        g.MapGet("/me", async (ICurrentUser me, UserManager<AppUser> users) =>
        {
            var user = await users.FindByIdAsync(me.RequireUserId().ToString()) ?? throw new UnauthorizedException();
            return await ToMeAsync(user, users);
        }).RequireAuthorization(Policies.Uye);

        g.MapPut("/me", async (UpdateProfileRequest req, ICurrentUser me, UserManager<AppUser> users) =>
        {
            if (string.IsNullOrWhiteSpace(req.FullName) || req.FullName.Trim().Length < 3) throw new DomainException("Ad soyad giriniz.");
            var user = await users.FindByIdAsync(me.RequireUserId().ToString()) ?? throw new UnauthorizedException();
            user.FullName = req.FullName.Trim();
            user.PhoneNumber = string.IsNullOrWhiteSpace(req.Phone) ? null : req.Phone.Trim();
            ThrowIfFailed(await users.UpdateAsync(user));
            return await ToMeAsync(user, users);
        }).RequireAuthorization(Policies.Uye);

        g.MapPost("/change-password", async (ChangePasswordRequest req, ICurrentUser me, UserManager<AppUser> users, TokenService tokens, HttpContext http, CancellationToken ct) =>
        {
            var user = await users.FindByIdAsync(me.RequireUserId().ToString()) ?? throw new UnauthorizedException();
            ThrowIfFailed(await users.ChangePasswordAsync(user, req.CurrentPassword, req.NewPassword));
            await tokens.RevokeAllForUserAsync(user.Id, ct);
            return Results.Ok(await SignInAsync(user, users, tokens, http, null, ct));
        }).RequireAuthorization(Policies.Uye).Produces<AuthResponse>();
    }

    private static async Task<AuthResponse> SignInAsync(AppUser user, UserManager<AppUser> users, TokenService tokens, HttpContext http, Guid? family, CancellationToken ct)
    {
        var roles = await users.GetRolesAsync(user);
        var issued = await tokens.IssueAsync(user, roles, family, http.Request.Headers.UserAgent.ToString(), ct);
        http.Response.Cookies.Append(RefreshCookie, issued.RefreshToken, new CookieOptions
        {
            HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, Path = "/api/auth", Expires = issued.RefreshExpiresAt, IsEssential = true,
        });
        return new AuthResponse(issued.AccessToken, issued.AccessExpiresAt, await ToMeAsync(user, users, roles));
    }

    private static async Task<MeDto> ToMeAsync(AppUser u, UserManager<AppUser> users, IList<string>? roles = null) =>
        new(u.Id, u.Email!, u.FullName, u.PhoneNumber, u.EmailConfirmed, (roles ?? await users.GetRolesAsync(u)).ToList());

    private static void ClearRefresh(HttpContext http) =>
        http.Response.Cookies.Delete(RefreshCookie, new CookieOptions { Path = "/api/auth", Secure = true, HttpOnly = true, SameSite = SameSiteMode.Lax });

    private static async Task SendConfirmationAsync(AppUser user, UserManager<AppUser> users, IEmailSender email, IConfiguration cfg, CancellationToken ct)
    {
        var token = Encode(await users.GenerateEmailConfirmationTokenAsync(user));
        var link = $"{WebBase(cfg)}/hesap/eposta-dogrula?u={user.Id}&token={token}";
        await email.SendAsync(user.Email!, "E-posta adresinizi doğrulayın",
            $"<p>Merhaba {user.FullName},</p><p>Hesabınızı doğrulamak için <a href=\"{link}\">buraya</a> tıklayın.</p><p>{link}</p>", ct);
    }

    private static string WebBase(IConfiguration cfg) => (cfg["App:WebBaseUrl"] ?? "http://localhost:3000").TrimEnd('/');
    private static string Encode(string t) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(t));
    private static string Decode(string t)
    {
        try { return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(t)); }
        catch (FormatException) { throw new DomainException("Bağlantının süresi dolmuş veya geçersiz."); }
    }

    internal static void ThrowIfFailed(IdentityResult r)
    {
        if (r.Succeeded) return;
        throw new ValidationException(r.Errors.Select(e => new FluentValidation.Results.ValidationFailure(
            e.Code.StartsWith("Password") ? "password" : e.Code.Contains("Email") || e.Code.Contains("UserName") ? "email" : "", e.Description)));
    }

    private static IResult Problem(int status, string title) => Results.Problem(statusCode: status, title: title);
}
