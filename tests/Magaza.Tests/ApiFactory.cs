using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Magaza.Api.Endpoints;
using Magaza.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Magaza.Tests;

/// <summary>
/// Gerçek PostgreSQL üzerinde, her test sınıfı için ayrı ve geçici bir veritabanıyla API'yi ayağa kaldırır.
/// Bağlantı: MAGAZA_TEST_PG ortam değişkeni (varsayılan: localhost, postgres/postgres).
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly string BaseConnection =
        Environment.GetEnvironmentVariable("MAGAZA_TEST_PG") ?? "Host=localhost;Port=5432;Username=postgres;Password=postgres";

    private readonly string _dbName = $"magaza_test_{Guid.NewGuid():N}";
    public string ConnectionString => new NpgsqlConnectionStringBuilder(BaseConnection) { Database = _dbName, MaxPoolSize = 120 }.ConnectionString;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", ConnectionString);
        builder.UseSetting("Jwt:Key", "test-ortami-icin-en-az-otuz-iki-karakterlik-anahtar");
        builder.UseSetting("Seed:AdminEmail", "yonetici@test.local");
        builder.UseSetting("Seed:AdminPassword", "Yonetici.12345!");
        builder.UseSetting("Seed:DemoData", "true");
        builder.UseSetting("RateLimit:LoginPerMinute", "100000");
        builder.UseSetting("Storage:Root", Path.Combine(Path.GetTempPath(), _dbName));
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await using var conn = new NpgsqlConnection(BaseConnection);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_dbName}\" WITH (FORCE)", conn);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    /// <summary>Çerezleri tutan (sepet, refresh token) ve https gibi davranan istemci.</summary>
    public HttpClient NewClient() => CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });

    public async Task<HttpClient> LoginAsync(string email, string password)
    {
        var c = NewClient();
        var res = await c.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        res.EnsureSuccessStatusCode();
        var auth = await res.Content.ReadFromJsonAsync<AuthResponse>(Json);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return c;
    }

    public Task<HttpClient> AdminAsync() => LoginAsync("yonetici@test.local", "Yonetici.12345!");
    public Task<HttpClient> CashierAsync() => LoginAsync("kasa@magaza.local", "Kasa.12345!");
    public Task<HttpClient> CustomerAsync() => LoginAsync("musteri@magaza.local", "Musteri.12345!");

    public async Task<HttpClient> NewCustomerAsync()
    {
        var c = NewClient();
        var email = $"m{Guid.NewGuid():N}@test.local";
        var res = await c.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, "Gizli.Sifre123", "Test Müşteri"));
        res.EnsureSuccessStatusCode();
        var auth = await res.Content.ReadFromJsonAsync<AuthResponse>(Json);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return c;
    }
}

public static class HttpExtensions
{
    public static async Task<T> ReadAsync<T>(this HttpResponseMessage res)
    {
        if (!res.IsSuccessStatusCode)
            throw new Xunit.Sdk.XunitException($"{(int)res.StatusCode} {res.RequestMessage?.Method} {res.RequestMessage?.RequestUri}: {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<T>(ApiFactory.Json))!;
    }

    public static Task<HttpResponseMessage> PostJsonAsync<T>(this HttpClient c, string url, T body) => c.PostAsJsonAsync(url, body, ApiFactory.Json);
}
