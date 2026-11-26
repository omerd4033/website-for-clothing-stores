using System.Security.Claims;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using FluentValidation;
using Magaza.Api.Endpoints;
using Magaza.Api.Infrastructure;
using Magaza.Api.Realtime;
using Magaza.Application;
using Magaza.Application.Carts;
using Magaza.Domain;
using Magaza.Infrastructure;
using Magaza.Infrastructure.Data;
using Magaza.Infrastructure.Identity;
using Magaza.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;
// Derleme sırasında OpenAPI belgesi üretilirken (GetDocument) veritabanına dokunulmaz.
var isBuildTimeDoc = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";

builder.Host.UseSerilog((ctx, lc) => lc
    .ReadFrom.Configuration(ctx.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}"));

// ------------------------------------------------------------------ servisler
builder.Services.AddInfrastructure(cfg);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddSingleton<IRealtimeNotifier, SignalRNotifier>();
builder.Services.AddSingleton<ICatalogCacheInvalidator, OutputCacheInvalidator>();
builder.Services.AddValidatorsFromAssemblyContaining<AddToCartValidator>();
builder.Services.AddValidatorsFromAssemblyContaining<RegisterValidator>();
builder.Services.AddMemoryCache();

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    o.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    // Sayılar her zaman JSON sayısı: OpenAPI şemasında "number | string" yerine "number" üretilir.
    o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
});
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ProblemExceptionHandler>();

// ------------------------------------------------------------------ kimlik doğrulama
var jwt = cfg.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
if (jwt.Key.Length < 32 && !isBuildTimeDoc) throw new InvalidOperationException("Jwt:Key en az 32 karakter olmalı (ortam değişkeni Jwt__Key).");
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = jwt.Issuer, ValidAudience = jwt.Audience,
        IssuerSigningKey = TokenService.SigningKey(jwt.Key.PadRight(32, '_')),
        ValidateIssuer = true, ValidateAudience = true, ValidateLifetime = true, ValidateIssuerSigningKey = true,
        ClockSkew = TimeSpan.FromSeconds(30),
        NameClaimType = "name", RoleClaimType = ClaimTypes.Role,
    };
    o.Events = new JwtBearerEvents
    {
        // SignalR WebSocket bağlantısında token sorgu dizesinden gelir.
        OnMessageReceived = ctx =>
        {
            var token = ctx.Request.Query["access_token"];
            if (!string.IsNullOrEmpty(token) && ctx.HttpContext.Request.Path.StartsWithSegments("/hubs")) ctx.Token = token;
            return Task.CompletedTask;
        },
        // Rolü değişen / pasifleştirilen kullanıcının eski token'ı en geç 1 dakika içinde geçersiz olur.
        OnTokenValidated = async ctx =>
        {
            var sub = ctx.Principal?.FindFirstValue("sub");
            var stamp = ctx.Principal?.FindFirstValue("stamp");
            if (!Guid.TryParse(sub, out var uid)) { ctx.Fail("Geçersiz token"); return; }
            var cache = ctx.HttpContext.RequestServices.GetRequiredService<IMemoryCache>();
            var current = await cache.GetOrCreateAsync($"stamp:{uid}", async e =>
            {
                e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
                var db = ctx.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                return await db.Users.AsNoTracking().Where(u => u.Id == uid && u.IsActive).Select(u => u.SecurityStamp).FirstOrDefaultAsync();
            });
            if (current == null || current != stamp) ctx.Fail("Oturum geçersiz");
        },
    };
});

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.Yonetim, p => p.RequireAuthenticatedUser().RequireRole(Roles.Yonetici))
    .AddPolicy(Policies.Personel, p => p.RequireAuthenticatedUser().RequireRole(Roles.Yonetici, Roles.Kasiyer))
    .AddPolicy(Policies.Uye, p => p.RequireAuthenticatedUser());

// ------------------------------------------------------------------ rate limit
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = async (ctx, ct) =>
    {
        ctx.HttpContext.Response.ContentType = "application/problem+json";
        await ctx.HttpContext.Response.WriteAsync("{\"status\":429,\"title\":\"Çok fazla deneme yaptınız. Lütfen biraz bekleyin.\"}", ct);
    };
    var perMinute = cfg.GetValue("RateLimit:LoginPerMinute", 10);
    o.AddPolicy(AuthEndpoints.LoginRateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

// ------------------------------------------------------------------ cache
var redis = cfg["Redis:Connection"];
if (!string.IsNullOrWhiteSpace(redis)) builder.Services.AddStackExchangeRedisOutputCache(o => o.Configuration = redis);
builder.Services.AddOutputCache(o =>
{
    o.AddPolicy(StoreEndpoints.CatalogCachePolicy, p => p
        .Expire(TimeSpan.FromSeconds(cfg.GetValue("Cache:CatalogSeconds", 60)))
        .SetVaryByQuery("*")
        .Tag(OutputCacheInvalidator.Tag));
});

// ------------------------------------------------------------------ SignalR (+ opsiyonel Redis backplane)
var signalr = builder.Services.AddSignalR(o => o.EnableDetailedErrors = builder.Environment.IsDevelopment())
    .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
if (!string.IsNullOrWhiteSpace(redis)) signalr.AddStackExchangeRedis(redis, o => o.Configuration.ChannelPrefix = StackExchange.Redis.RedisChannel.Literal("magaza"));
builder.Services.AddSingleton<IUserIdProvider, SubUserIdProvider>();

builder.Services.AddOpenApi(o =>
{
    o.AddDocumentTransformer((doc, _, _) =>
    {
        doc.Info.Title = "Mağaza API";
        doc.Info.Description = "Mağaza içi yönetim/kasa ve online mağaza API'si";
        return Task.CompletedTask;
    });
    // [AsParameters] sınıflarının sorgu adları camelCase olsun (bağlama zaten büyük/küçük harf duyarsız).
    o.AddOperationTransformer((op, _, _) =>
    {
        foreach (var p in op.Parameters?.OfType<Microsoft.OpenApi.OpenApiParameter>() ?? [])
            if (p.In == Microsoft.OpenApi.ParameterLocation.Query && p.Name is { Length: > 0 } n && char.IsUpper(n[0]))
                p.Name = char.ToLowerInvariant(n[0]) + n[1..];
        return Task.CompletedTask;
    });
});

builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear(); o.KnownProxies.Clear(); // Docker ağındaki ters vekil (Caddy)
});
builder.Services.AddHealthChecks();

// Şifre sıfırlama / e-posta doğrulama token'ları Data Protection anahtarlarıyla imzalanır.
// Anahtarlar kalıcı bir klasörde tutulmazsa her yeniden başlatmada eski bağlantılar geçersiz olur.
var keysPath = cfg["DataProtection:KeysPath"];
if (!string.IsNullOrWhiteSpace(keysPath))
    builder.Services.AddDataProtection().SetApplicationName("magaza").PersistKeysToFileSystem(new DirectoryInfo(keysPath));

var app = builder.Build();

// ------------------------------------------------------------------ pipeline
app.UseForwardedHeaders();
// İstek logu istisna işleyicisinin DIŞINDA: böylece 409 gibi işlenmiş hatalar gerçek durum koduyla loglanır
// (içeride olsaydı her ConflictException "500" ve Error seviyesinde görünürdü).
app.UseSerilogRequestLogging(o => o.GetLevel = (ctx, _, ex) =>
    ex != null || ctx.Response.StatusCode >= 500 ? Serilog.Events.LogEventLevel.Error
    : ctx.Request.Path.StartsWithSegments("/media") || ctx.Request.Path.StartsWithSegments("/health") ? Serilog.Events.LogEventLevel.Verbose
    : Serilog.Events.LogEventLevel.Information);
app.UseExceptionHandler();

// Görseller: içerik adresli dosya adları → 1 yıl "immutable" cache (CDN dostu).
var storage = app.Services.GetRequiredService<IOptions<StorageOptions>>().Value;
Directory.CreateDirectory(storage.Root);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(Path.GetFullPath(storage.Root)),
    RequestPath = "/media",
    OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable",
});

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseOutputCache();

app.MapOpenApi("/openapi/{documentName}.json");
if (app.Environment.IsDevelopment() || cfg.GetValue<bool>("App:SwaggerUi"))
    app.UseSwaggerUI(o => { o.SwaggerEndpoint("/openapi/v1.json", "Mağaza API v1"); o.RoutePrefix = "swagger"; });

app.MapHealthChecks("/health");
AuthEndpoints.Map(app);
StoreEndpoints.Map(app);
AdminEndpoints.Map(app);
app.MapHub<StockHub>("/hubs/stock");
app.MapHub<AdminHub>("/hubs/admin");

if (!isBuildTimeDoc)
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    await Seeder.SeedAsync(scope.ServiceProvider);
}

app.Run();

public partial class Program;
