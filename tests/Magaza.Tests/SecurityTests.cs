using System.Net;
using Magaza.Api.Endpoints;
using Magaza.Application;
using Magaza.Application.Carts;
using Magaza.Application.Catalog;
using Magaza.Application.Orders;
using Magaza.Application.Products;
using Magaza.Domain;

namespace Magaza.Tests;

public class SecurityTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private async Task<Guid> PlaceOrderAsync(HttpClient c)
    {
        var page = await (await c.GetAsync("/api/catalog/products?inStock=true")).ReadAsync<CatalogPage>();
        var detail = await (await c.GetAsync($"/api/catalog/products/{page.Products.Items[0].Slug}")).ReadAsync<ProductDetailDto>();
        var v = detail.Variants.First(x => x.Stock > 0);
        (await c.PostJsonAsync("/api/cart/items", new AddToCartRequest(v.Id, 1))).EnsureSuccessStatusCode();
        var a = await (await c.PostJsonAsync("/api/me/addresses",
            new AddressInput("Ev", "Ali Veli", "05321112233", "Ankara", "Çankaya", "Kızılay Mah. Atatürk Blv. No 10", "06420"))).ReadAsync<AddressDto>();
        var order = await (await c.PostJsonAsync("/api/me/checkout", new CheckoutRequest(a.Id, OnlinePaymentMethod.KapidaOdeme, null))).ReadAsync<OrderDetailDto>();
        return order.Id;
    }

    [Fact]
    public async Task Customer_cannot_see_or_cancel_another_customers_order_or_address()
    {
        var alice = await api.NewCustomerAsync();
        var bob = await api.NewCustomerAsync();
        var orderId = await PlaceOrderAsync(alice);
        var aliceAddress = (await (await alice.GetAsync("/api/me/addresses")).ReadAsync<List<AddressDto>>())[0];

        Assert.Equal(HttpStatusCode.OK, (await alice.GetAsync($"/api/me/orders/{orderId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/me/orders/{orderId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsync($"/api/me/orders/{orderId}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"/api/me/addresses/{aliceAddress.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PutAsync($"/api/me/addresses/{aliceAddress.Id}",
            System.Net.Http.Json.JsonContent.Create(new AddressInput("X", "Bob Hacker", "05321112233", "A", "B", "Bir yer sokak no 1", null)))).StatusCode);
        // Bob, Alice'in adresini kullanarak sipariş veremez (sepeti dolu olsa bile adres bulunamaz).
        var page = await (await bob.GetAsync("/api/catalog/products?inStock=true")).ReadAsync<CatalogPage>();
        var d = await (await bob.GetAsync($"/api/catalog/products/{page.Products.Items[0].Slug}")).ReadAsync<ProductDetailDto>();
        (await bob.PostJsonAsync("/api/cart/items", new AddToCartRequest(d.Variants.First(x => x.Stock > 0).Id, 1))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound,
            (await bob.PostJsonAsync("/api/me/checkout", new CheckoutRequest(aliceAddress.Id, OnlinePaymentMethod.KapidaOdeme, null))).StatusCode);
        var bobOrders = await (await bob.GetAsync("/api/me/orders")).ReadAsync<PagedResult<OrderSummaryDto>>();
        Assert.Empty(bobOrders.Items);
    }

    [Fact]
    public async Task Role_policies_are_enforced()
    {
        var anon = api.NewClient();
        var customer = await api.CustomerAsync();
        var cashier = await api.CashierAsync();
        var admin = await api.AdminAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/me/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/admin/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/admin/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/admin/orders")).StatusCode);

        // Kasiyer: satış ve stok evet; rapor, kullanıcı, ayar, ürün düzenleme hayır.
        Assert.Equal(HttpStatusCode.OK, (await cashier.GetAsync("/api/admin/products")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cashier.GetAsync("/api/admin/stock/low")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync("/api/admin/reports/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync("/api/admin/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsync("/api/admin/products/barcode", null)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/admin/reports/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Cashier_never_receives_cost()
    {
        var cashier = await api.CashierAsync();
        var admin = await api.AdminAsync();
        var listJson = await (await cashier.GetAsync("/api/admin/products")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("\"cost\"", listJson);
        var first = (await (await admin.GetAsync("/api/admin/products")).ReadAsync<PagedResult<AdminProductRow>>()).Items[0];
        Assert.NotNull(first.Cost);
        var detailJson = await (await cashier.GetAsync($"/api/admin/products/{first.Id}")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("\"cost\"", detailJson);
        // Herkese açık katalog da maliyet içermez.
        var catalogJson = await (await api.NewClient().GetAsync("/api/catalog/products")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("cost", catalogJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Login_errors_are_generic_and_lockout_after_failures()
    {
        var c = await api.NewCustomerAsync();
        var me = await (await c.GetAsync("/api/auth/me")).ReadAsync<MeDto>();
        var anon = api.NewClient();

        var unknown = await anon.PostJsonAsync("/api/auth/login", new LoginRequest("yok@test.local", "Yanlis.12345"));
        var wrong = await anon.PostJsonAsync("/api/auth/login", new LoginRequest(me.Email, "Yanlis.12345"));
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Contains("E-posta veya şifre hatalı", await unknown.Content.ReadAsStringAsync());

        for (var i = 0; i < 5; i++) await anon.PostJsonAsync("/api/auth/login", new LoginRequest(me.Email, "Yanlis.12345"));
        var locked = await anon.PostJsonAsync("/api/auth/login", new LoginRequest(me.Email, "Gizli.Sifre123"));
        Assert.Equal((HttpStatusCode)429, locked.StatusCode);
    }

    [Fact]
    public async Task Weak_passwords_are_rejected()
    {
        var res = await api.NewClient().PostJsonAsync("/api/auth/register", new RegisterRequest($"z{Guid.NewGuid():N}@test.local", "kisa", "Ad Soyad"));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        res = await api.NewClient().PostJsonAsync("/api/auth/register", new RegisterRequest($"z{Guid.NewGuid():N}@test.local", "sadecekucukharf", "Ad Soyad"));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Refresh_token_rotates_and_reuse_kills_the_session()
    {
        var c = await api.NewCustomerAsync();
        var first = await (await c.PostAsync("/api/auth/refresh", null)).ReadAsync<AuthResponse>();
        Assert.False(string.IsNullOrEmpty(first.AccessToken));
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync("/api/auth/refresh", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync("/api/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsync("/api/auth/refresh", null)).StatusCode);
    }

    [Fact]
    public async Task Guest_cart_merges_into_account_on_login()
    {
        var guest = api.NewClient();
        var page = await (await guest.GetAsync("/api/catalog/products?inStock=true")).ReadAsync<CatalogPage>();
        var detail = await (await guest.GetAsync($"/api/catalog/products/{page.Products.Items[^1].Slug}")).ReadAsync<ProductDetailDto>();
        var v = detail.Variants.First(x => x.Stock > 0);
        var cart = await (await guest.PostJsonAsync("/api/cart/items", new AddToCartRequest(v.Id, 1))).ReadAsync<CartDto>();
        Assert.Equal(1, cart.ItemCount);

        // Aynı tarayıcı (çerezler) giriş yapar ve birleştirir.
        var email = $"g{Guid.NewGuid():N}@test.local";
        var auth = await (await guest.PostJsonAsync("/api/auth/register", new RegisterRequest(email, "Gizli.Sifre123", "Misafir Kişi"))).ReadAsync<AuthResponse>();
        guest.DefaultRequestHeaders.Authorization = new("Bearer", auth.AccessToken);
        var merged = await (await guest.PostAsync("/api/cart/merge", null)).ReadAsync<CartDto>();
        Assert.Single(merged.Items);
        Assert.Equal(v.Id, merged.Items[0].VariantId);
    }

    [Fact]
    public async Task Admin_changes_are_audited()
    {
        var admin = await api.AdminAsync();
        var row = (await (await admin.GetAsync("/api/admin/products")).ReadAsync<PagedResult<AdminProductRow>>()).Items[0];
        var p = await (await admin.GetAsync($"/api/admin/products/{row.Id}")).ReadAsync<AdminProductDto>();
        var input = new ProductInput(p.Name, p.Description, p.CategoryId, p.BrandId, p.Price + 10, null, p.Cost ?? 0, p.IsActive,
            p.Variants.Select(v => new VariantInput(v.Id, v.Size, v.Color, v.Barcode, 0)).ToList());
        (await admin.PutAsync($"/api/admin/products/{p.Id}", System.Net.Http.Json.JsonContent.Create(input, options: ApiFactory.Json))).EnsureSuccessStatusCode();

        var logs = await (await admin.GetAsync("/api/admin/audit?entity=Product")).ReadAsync<PagedResult<Magaza.Application.Misc.AuditLogDto>>();
        var log = logs.Items.First(l => l.EntityId == p.Id.ToString());
        Assert.Equal("yonetici@test.local", log.UserEmail);
        Assert.Contains("Price", log.Changes);
    }
}
