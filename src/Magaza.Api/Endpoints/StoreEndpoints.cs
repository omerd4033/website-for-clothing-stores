using Magaza.Api.Infrastructure;
using Magaza.Application;
using Magaza.Application.Carts;
using Magaza.Application.Catalog;
using Magaza.Application.Misc;
using Magaza.Application.Orders;
using Microsoft.AspNetCore.Mvc;

namespace Magaza.Api.Endpoints;

public static class StoreEndpoints
{
    public const string CartCookie = "cart_id";
    public const string CatalogCachePolicy = "katalog";

    public static void Map(WebApplication app)
    {
        // ---------------------------------------------------------------- katalog (cache'li)
        var catalog = app.MapGroup("/api/catalog").WithTags("Katalog");

        catalog.MapGet("/categories", (CatalogService s, CancellationToken ct) => s.CategoriesAsync(ct)).CacheOutput(CatalogCachePolicy);
        catalog.MapGet("/brands", (CatalogService s, CancellationToken ct) => s.BrandsAsync(ct)).CacheOutput(CatalogCachePolicy);
        catalog.MapGet("/settings", (SettingsService s, CancellationToken ct) => s.PublicAsync(ct)).CacheOutput(CatalogCachePolicy);

        catalog.MapGet("/products", ([AsParameters] CatalogQueryParams q, CatalogService s, CancellationToken ct) =>
            s.ListAsync(new CatalogQuery(q.Category, q.Q, Split(q.Sizes), Split(q.Colors), Split(q.Brands), q.MinPrice, q.MaxPrice, q.Sort,
                q.InStock ?? false, q.Page, q.PageSize), ct))
            .CacheOutput(CatalogCachePolicy);

        catalog.MapGet("/products/{slug}", (string slug, CatalogService s, CancellationToken ct) => s.DetailAsync(slug, ct))
            .CacheOutput(CatalogCachePolicy);

        catalog.MapGet("/sitemap", (CatalogService s, CancellationToken ct) => s.SlugsForSitemapAsync(ct)).CacheOutput(CatalogCachePolicy);

        // Canlı uç: stok ve fiyat asla cache'lenmez.
        catalog.MapGet("/live", (string ids, CatalogService s, CancellationToken ct) =>
            s.LiveAsync(ids.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => Guid.TryParse(x, out var g) ? g : Guid.Empty)
                .Where(g => g != Guid.Empty).Distinct().ToArray(), ct));

        // ---------------------------------------------------------------- sepet (girişsiz de çalışır)
        var cart = app.MapGroup("/api/cart").WithTags("Sepet");

        cart.MapGet("/", (HttpContext http, CartService s, CancellationToken ct) => s.GetAsync(GuestCart(http), ct));
        cart.MapPost("/items", async (AddToCartRequest req, HttpContext http, CartService s, CancellationToken ct) =>
            Remember(http, await s.AddAsync(GuestCart(http), req, ct))).Validate<AddToCartRequest>();
        cart.MapPut("/items/{itemId:guid}", async (Guid itemId, UpdateCartItemRequest req, HttpContext http, CartService s, CancellationToken ct) =>
            await s.UpdateAsync(GuestCart(http), itemId, req.Quantity, ct));
        cart.MapDelete("/items/{itemId:guid}", async (Guid itemId, HttpContext http, CartService s, CancellationToken ct) =>
            await s.UpdateAsync(GuestCart(http), itemId, 0, ct));
        cart.MapPost("/coupon", async (ApplyCouponRequest req, HttpContext http, CartService s, CancellationToken ct) =>
            await s.ApplyCouponAsync(GuestCart(http), req.Code, ct));
        cart.MapDelete("/coupon", async (HttpContext http, CartService s, CancellationToken ct) =>
            await s.ApplyCouponAsync(GuestCart(http), null, ct));
        // Girişten hemen sonra çağrılır: misafir sepeti hesaba aktarılır, çerez silinir.
        cart.MapPost("/merge", async (HttpContext http, CartService s, CancellationToken ct) =>
        {
            var dto = await s.MergeAsync(GuestCart(http), ct);
            http.Response.Cookies.Delete(CartCookie);
            return dto;
        }).RequireAuthorization(Policies.Uye);

        // ---------------------------------------------------------------- hesabım (yalnızca kendi verisi)
        var me = app.MapGroup("/api/me").WithTags("Hesabım").RequireAuthorization(Policies.Uye);

        me.MapGet("/orders", (int? page, int? pageSize, OrderService s, CancellationToken ct) => s.MineAsync(page, pageSize, ct));
        me.MapGet("/orders/{id:guid}", (Guid id, OrderService s, CancellationToken ct) => s.DetailAsync(id, ownerOnly: true, ct));
        me.MapPost("/orders/{id:guid}/cancel", (Guid id, OrderService s, CancellationToken ct) => s.CancelMineAsync(id, ct));
        me.MapPost("/checkout", (CheckoutRequest req, OrderService s, CancellationToken ct) => s.CheckoutAsync(req, ct)).Validate<CheckoutRequest>();
        me.MapGet("/payment-methods", (OrderService s) => s.PaymentMethods());

        me.MapGet("/addresses", (AddressService s, CancellationToken ct) => s.ListAsync(ct));
        me.MapPost("/addresses", (AddressInput input, AddressService s, CancellationToken ct) => s.SaveAsync(null, input, ct)).Validate<AddressInput>();
        me.MapPut("/addresses/{id:guid}", (Guid id, AddressInput input, AddressService s, CancellationToken ct) => s.SaveAsync(id, input, ct)).Validate<AddressInput>();
        me.MapDelete("/addresses/{id:guid}", async (Guid id, AddressService s, CancellationToken ct) => { await s.DeleteAsync(id, ct); return Results.NoContent(); });

        me.MapGet("/favorites", (FavoriteService s, CancellationToken ct) => s.IdsAsync(ct));
        me.MapGet("/favorites/products", (FavoriteService s, CancellationToken ct) => s.CardsAsync(ct));
        me.MapPut("/favorites/{productId:guid}", async (Guid productId, FavoriteService s, CancellationToken ct) => { await s.AddAsync(productId, ct); return Results.NoContent(); });
        me.MapDelete("/favorites/{productId:guid}", async (Guid productId, FavoriteService s, CancellationToken ct) => { await s.RemoveAsync(productId, ct); return Results.NoContent(); });
    }

    public sealed class CatalogQueryParams
    {
        public string? Category { get; set; }
        public string? Q { get; set; }
        /// <summary>Virgülle ayrılmış: "S,M"</summary>
        public string? Sizes { get; set; }
        public string? Colors { get; set; }
        public string? Brands { get; set; }
        public decimal? MinPrice { get; set; }
        public decimal? MaxPrice { get; set; }
        /// <summary>yeni | fiyat-artan | fiyat-azalan | cok-satan</summary>
        public string? Sort { get; set; }
        public bool? InStock { get; set; }
        public int? Page { get; set; }
        public int? PageSize { get; set; }
    }

    private static string[]? Split(string? s) =>
        string.IsNullOrWhiteSpace(s) ? null : s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(20).ToArray();

    private static Guid? GuestCart(HttpContext http) =>
        http.Request.Cookies.TryGetValue(CartCookie, out var v) && Guid.TryParse(v, out var id) ? id : null;

    private static CartDto Remember(HttpContext http, CartDto cart)
    {
        if (http.User.Identity?.IsAuthenticated != true && cart.Id != Guid.Empty)
            http.Response.Cookies.Append(CartCookie, cart.Id.ToString(), new CookieOptions
            {
                HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, Path = "/", MaxAge = TimeSpan.FromDays(30), IsEssential = true,
            });
        return cart;
    }
}
