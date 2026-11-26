using Magaza.Application;
using Magaza.Application.Carts;
using Magaza.Application.Catalog;
using Magaza.Application.Misc;
using Magaza.Application.Orders;
using Magaza.Application.Pos;
using Magaza.Application.Products;
using Magaza.Application.Reports;
using Magaza.Application.Stock;
using Magaza.Infrastructure.Data;
using Magaza.Infrastructure.Identity;
using Magaza.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Magaza.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection s, IConfiguration cfg)
    {
        var cs = cfg.GetConnectionString("Default") ?? throw new InvalidOperationException("ConnectionStrings:Default eksik.");

        s.AddSingleton(TimeProvider.System);
        s.AddScoped<AuditInterceptor>();
        s.AddDbContext<AppDbContext>((sp, o) => o
            .UseNpgsql(cs, npg => npg.MigrationsHistoryTable("__EFMigrationsHistory"))
            .AddInterceptors(sp.GetRequiredService<AuditInterceptor>()));
        s.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        s.AddIdentityCore<AppUser>(o =>
            {
                // Güvenli şifre kuralları
                o.Password.RequiredLength = 10;
                o.Password.RequireDigit = true;
                o.Password.RequireLowercase = true;
                o.Password.RequireUppercase = true;
                o.Password.RequireNonAlphanumeric = false;
                o.Password.RequiredUniqueChars = 5;
                o.User.RequireUniqueEmail = true;
                o.SignIn.RequireConfirmedEmail = false; // doğrulanmamış hesap alışveriş yapabilir, sipariş için doğrulama istenir
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                o.Lockout.AllowedForNewUsers = true;
            })
            .AddRoles<AppRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders()
            .AddErrorDescriber<TurkishIdentityErrorDescriber>();
        s.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(3));

        s.Configure<JwtOptions>(cfg.GetSection("Jwt"));
        s.Configure<StorageOptions>(cfg.GetSection("Storage"));
        s.AddScoped<TokenService>();

        s.AddSingleton<IFileStorage, LocalFileStorage>();
        s.AddSingleton<IImageProcessor, SkiaImageProcessor>();
        s.AddSingleton<IEmailSender, ConsoleEmailSender>();
        s.AddSingleton<IPaymentProvider, CashOnDeliveryProvider>();
        s.AddSingleton<IPaymentProvider, BankTransferProvider>();
        s.AddScoped<IUserDirectory, UserDirectory>();

        // Application servisleri
        s.AddScoped<StockService>();
        s.AddScoped<StockAdminService>();
        s.AddScoped<CatalogService>();
        s.AddScoped<CartService>();
        s.AddScoped<OrderService>();
        s.AddScoped<PosService>();
        s.AddScoped<ProductAdminService>();
        s.AddScoped<ReportService>();
        s.AddScoped<AddressService>();
        s.AddScoped<FavoriteService>();
        s.AddScoped<CouponService>();
        s.AddScoped<SettingsService>();
        s.AddScoped<AuditService>();

        s.AddHostedService<MaintenanceWorker>();
        return s;
    }
}

/// <summary>Periyodik işler: süresi geçen havale siparişleri, eski misafir sepetleri, süresi dolmuş token'lar.</summary>
public sealed class MaintenanceWorker(IServiceScopeFactory scopes, ILogger<MaintenanceWorker> log, TimeProvider clock) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromSeconds(20), ct);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(10));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var orders = scope.ServiceProvider.GetRequiredService<OrderService>();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var now = clock.GetUtcNow().UtcDateTime;

                var expired = await orders.ExpireUnpaidTransfersAsync(ct);
                if (expired > 0) log.LogInformation("{Count} ödenmemiş havale siparişi iptal edildi.", expired);

                var carts = await db.Carts.Where(c => c.UserId == null && c.UpdatedAt < now.AddDays(-30)).ExecuteDeleteAsync(ct);
                var tokens = await db.RefreshTokens.Where(t => t.ExpiresAt < now.AddDays(-1)).ExecuteDeleteAsync(ct);
                if (carts + tokens > 0) log.LogInformation("Temizlik: {Carts} sepet, {Tokens} token silindi.", carts, tokens);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogError(ex, "Bakım işi hata verdi."); }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}

public sealed class TurkishIdentityErrorDescriber : IdentityErrorDescriber
{
    public override IdentityError DuplicateEmail(string email) => new() { Code = nameof(DuplicateEmail), Description = "Bu e-posta adresiyle kayıtlı bir hesap var." };
    public override IdentityError DuplicateUserName(string userName) => new() { Code = nameof(DuplicateUserName), Description = "Bu e-posta adresiyle kayıtlı bir hesap var." };
    public override IdentityError InvalidEmail(string? email) => new() { Code = nameof(InvalidEmail), Description = "Geçerli bir e-posta adresi giriniz." };
    public override IdentityError PasswordTooShort(int length) => new() { Code = nameof(PasswordTooShort), Description = $"Şifre en az {length} karakter olmalı." };
    public override IdentityError PasswordRequiresDigit() => new() { Code = nameof(PasswordRequiresDigit), Description = "Şifre en az bir rakam içermeli." };
    public override IdentityError PasswordRequiresLower() => new() { Code = nameof(PasswordRequiresLower), Description = "Şifre en az bir küçük harf içermeli." };
    public override IdentityError PasswordRequiresUpper() => new() { Code = nameof(PasswordRequiresUpper), Description = "Şifre en az bir büyük harf içermeli." };
    public override IdentityError PasswordRequiresUniqueChars(int n) => new() { Code = nameof(PasswordRequiresUniqueChars), Description = $"Şifre en az {n} farklı karakter içermeli." };
    public override IdentityError InvalidToken() => new() { Code = nameof(InvalidToken), Description = "Bağlantının süresi dolmuş veya geçersiz." };
    public override IdentityError PasswordMismatch() => new() { Code = nameof(PasswordMismatch), Description = "Mevcut şifre hatalı." };
}
