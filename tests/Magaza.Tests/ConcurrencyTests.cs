using System.Collections.Concurrent;
using System.Net;
using Magaza.Application;
using Magaza.Application.Carts;
using Magaza.Application.Orders;
using Magaza.Application.Pos;
using Magaza.Application.Products;
using Magaza.Application.Stock;
using Magaza.Domain;
using Microsoft.EntityFrameworkCore;

namespace Magaza.Tests;

/// <summary>
/// Fazla satışın imkânsız olduğunu gerçek PostgreSQL üzerinde, gerçekten eşzamanlı
/// HTTP istekleriyle kanıtlar.
/// </summary>
public class ConcurrencyTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private async Task<AdminVariantDto> PrepareVariantAsync(HttpClient admin, int stock, int productIndex)
    {
        var list = await (await admin.GetAsync("/api/admin/products?pageSize=50")).ReadAsync<PagedResult<AdminProductRow>>();
        var product = await (await admin.GetAsync($"/api/admin/products/{list.Items[productIndex].Id}")).ReadAsync<AdminProductDto>();
        var variant = product.Variants[0];
        (await admin.PostJsonAsync("/api/admin/stock/adjust", new AdjustRequest(variant.Id, stock, "Test hazırlığı"))).EnsureSuccessStatusCode();
        return variant;
    }

    [Fact]
    public async Task Fifty_concurrent_pos_sales_never_oversell()
    {
        var admin = await api.AdminAsync();
        var variant = await PrepareVariantAsync(admin, stock: 10, productIndex: 0);

        // 5 kasa, toplam 50 eşzamanlı satış; stokta yalnızca 10 adet var.
        var cashiers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => api.CashierAsync()));
        var start = new TaskCompletionSource();
        var results = new ConcurrentBag<HttpStatusCode>();
        var tasks = Enumerable.Range(0, 50).Select(async i =>
        {
            await start.Task;
            var res = await cashiers[i % 5].PostJsonAsync("/api/admin/pos/sales",
                new PosSaleRequest([new PosLineInput(variant.Id, 1)], DiscountKind.Yok, 0, PosPaymentMethod.Kart, null));
            results.Add(res.StatusCode);
        }).ToList();
        start.SetResult();
        await Task.WhenAll(tasks);

        Assert.Equal(10, results.Count(s => s == HttpStatusCode.OK));
        Assert.Equal(40, results.Count(s => s == HttpStatusCode.Conflict));

        var (finalStock, saleMoves, saleLines) = await api.WithDbAsync(async db => (
            await db.Variants.Where(v => v.Id == variant.Id).Select(v => v.Stock).SingleAsync(),
            await db.StockMovements.CountAsync(m => m.VariantId == variant.Id && m.Type == StockMovementType.MagazaSatis),
            await db.SaleLines.Where(l => l.VariantId == variant.Id).SumAsync(l => l.Quantity)));
        Assert.Equal(0, finalStock);
        Assert.Equal(10, saleMoves);
        Assert.Equal(10, saleLines);
    }

    [Fact]
    public async Task Two_customers_cannot_buy_the_last_item()
    {
        var admin = await api.AdminAsync();
        var variant = await PrepareVariantAsync(admin, stock: 1, productIndex: 1);

        // 20 müşteri son ürünü sepete ekliyor ve aynı anda ödemeye basıyor.
        var customers = new List<(HttpClient client, Guid addressId)>();
        for (var i = 0; i < 20; i++)
        {
            var c = await api.NewCustomerAsync();
            (await c.PostJsonAsync("/api/cart/items", new AddToCartRequest(variant.Id, 1))).EnsureSuccessStatusCode();
            var addr = await (await c.PostJsonAsync("/api/me/addresses",
                new AddressInput("Ev", "Test Müşteri", "0532 111 22 33", "İstanbul", "Kadıköy", "Moda Caddesi No 1 Daire 2", null))).ReadAsync<AddressDto>();
            customers.Add((c, addr.Id));
        }

        var start = new TaskCompletionSource();
        var results = new ConcurrentBag<HttpStatusCode>();
        var tasks = customers.Select(async x =>
        {
            await start.Task;
            var res = await x.client.PostJsonAsync("/api/me/checkout", new CheckoutRequest(x.addressId, OnlinePaymentMethod.KapidaOdeme, null));
            results.Add(res.StatusCode);
        }).ToList();
        start.SetResult();
        await Task.WhenAll(tasks);

        Assert.Equal(1, results.Count(s => s == HttpStatusCode.OK));
        Assert.Equal(19, results.Count(s => s == HttpStatusCode.Conflict));
        var (stock, orders) = await api.WithDbAsync(async db => (
            await db.Variants.Where(v => v.Id == variant.Id).Select(v => v.Stock).SingleAsync(),
            await db.OrderLines.CountAsync(l => l.VariantId == variant.Id)));
        Assert.Equal(0, stock);
        Assert.Equal(1, orders);
    }

    [Fact]
    public async Task Mixed_store_and_online_sales_respect_stock_and_cancel_restocks()
    {
        var admin = await api.AdminAsync();
        var variant = await PrepareVariantAsync(admin, stock: 5, productIndex: 2);
        var cashier = await api.CashierAsync();

        var online = new List<(HttpClient c, Guid a)>();
        for (var i = 0; i < 10; i++)
        {
            var c = await api.NewCustomerAsync();
            (await c.PostJsonAsync("/api/cart/items", new AddToCartRequest(variant.Id, 1))).EnsureSuccessStatusCode();
            var a = await (await c.PostJsonAsync("/api/me/addresses",
                new AddressInput("Ev", "Test Müşteri", "0532 111 22 33", "İzmir", "Konak", "Alsancak Mah. 1453 Sok. No 5", null))).ReadAsync<AddressDto>();
            online.Add((c, a.Id));
        }

        var start = new TaskCompletionSource();
        var ok = new ConcurrentBag<HttpResponseMessage>();
        var tasks = online.Select(async x =>
            {
                await start.Task;
                var r = await x.c.PostJsonAsync("/api/me/checkout", new CheckoutRequest(x.a, OnlinePaymentMethod.Havale, null));
                if (r.IsSuccessStatusCode) ok.Add(r);
            })
            .Concat(Enumerable.Range(0, 10).Select(async _ =>
            {
                await start.Task;
                var r = await cashier.PostJsonAsync("/api/admin/pos/sales",
                    new PosSaleRequest([new PosLineInput(variant.Id, 1)], DiscountKind.Yok, 0, PosPaymentMethod.Nakit, 5000));
                if (r.IsSuccessStatusCode) ok.Add(r);
            })).ToList();
        start.SetResult();
        await Task.WhenAll(tasks);

        Assert.Equal(5, ok.Count);
        Assert.Equal(0, await api.WithDbAsync(db => db.Variants.Where(v => v.Id == variant.Id).Select(v => v.Stock).SingleAsync()));

        // Online siparişlerden birini yönetici iptal ederse stok geri gelir.
        var anyOrder = await api.WithDbAsync(db => db.Orders.Where(o => o.Lines.Any(l => l.VariantId == variant.Id)).Select(o => (Guid?)o.Id).FirstOrDefaultAsync());
        if (anyOrder is { } oid)
        {
            (await admin.PostJsonAsync($"/api/admin/orders/{oid}/status", new ChangeOrderStatusRequest(OrderStatus.IptalEdildi, "Test", null))).EnsureSuccessStatusCode();
            Assert.Equal(1, await api.WithDbAsync(db => db.Variants.Where(v => v.Id == variant.Id).Select(v => v.Stock).SingleAsync()));
        }

        // Stok hareketleri defteri, stokla birebir tutarlı.
        var (sumMoves, current) = await api.WithDbAsync(async db => (
            await db.StockMovements.Where(m => m.VariantId == variant.Id).SumAsync(m => m.Quantity),
            await db.Variants.Where(v => v.Id == variant.Id).Select(v => v.Stock).SingleAsync()));
        Assert.Equal(current, sumMoves);
    }

    [Fact]
    public async Task Same_user_concurrent_first_add_to_cart_does_not_fail()
    {
        var admin = await api.AdminAsync();
        var v1 = await PrepareVariantAsync(admin, stock: 100, productIndex: 4);
        var c = await api.NewCustomerAsync();
        // İki sekme: henüz sepeti olmayan kullanıcı aynı anda iki ekleme yapıyor (aynı ürün dahil).
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            c.PostJsonAsync("/api/cart/items", new AddToCartRequest(v1.Id, 1))));
        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var cart = await (await c.GetAsync("/api/cart")).ReadAsync<CartDto>();
        Assert.Single(cart.Items);
        Assert.Equal(1, await api.WithDbAsync(db => db.Carts.CountAsync(x => x.Items.Any(i => i.VariantId == v1.Id))));
    }

    [Fact]
    public async Task Double_click_checkout_creates_exactly_one_order()
    {
        var admin = await api.AdminAsync();
        var v = await PrepareVariantAsync(admin, stock: 50, productIndex: 5);
        var c = await api.NewCustomerAsync();
        (await c.PostJsonAsync("/api/cart/items", new AddToCartRequest(v.Id, 2))).EnsureSuccessStatusCode();
        var a = await (await c.PostJsonAsync("/api/me/addresses",
            new AddressInput("Ev", "Test Müşteri", "0532 111 22 33", "Bursa", "Nilüfer", "Görükle Mah. 1. Sok. No 3", null))).ReadAsync<AddressDto>();

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            c.PostJsonAsync("/api/me/checkout", new CheckoutRequest(a.Id, OnlinePaymentMethod.KapidaOdeme, null))));

        Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        var orders = await (await c.GetAsync("/api/me/orders")).ReadAsync<PagedResult<OrderSummaryDto>>();
        Assert.Single(orders.Items);
        Assert.Equal(48, await api.WithDbAsync(db => db.Variants.Where(x => x.Id == v.Id).Select(x => x.Stock).SingleAsync()));
    }

    [Fact]
    public async Task Pos_return_restocks_and_cannot_exceed_sold_quantity()
    {
        var admin = await api.AdminAsync();
        var variant = await PrepareVariantAsync(admin, stock: 3, productIndex: 3);
        var cashier = await api.CashierAsync();

        var sale = await (await cashier.PostJsonAsync("/api/admin/pos/sales",
            new PosSaleRequest([new PosLineInput(variant.Id, 2)], DiscountKind.Yuzde, 10, PosPaymentMethod.Kart, null))).ReadAsync<SaleDto>();
        Assert.Equal(1, await api.WithDbAsync(db => db.Variants.Where(v => v.Id == variant.Id).Select(v => v.Stock).SingleAsync()));

        var line = sale.Lines[0];
        // Aynı satıra eşzamanlı iki iade: toplam satılan miktarı aşamaz.
        var r = await Task.WhenAll(
            cashier.PostJsonAsync($"/api/admin/pos/sales/{sale.Id}/returns", new PosReturnRequest([new ReturnLineInput(line.Id, 2)], PosPaymentMethod.Kart, "Beden uymadı")),
            cashier.PostJsonAsync($"/api/admin/pos/sales/{sale.Id}/returns", new PosReturnRequest([new ReturnLineInput(line.Id, 2)], PosPaymentMethod.Kart, "Beden uymadı")));
        Assert.Single(r, x => x.StatusCode == HttpStatusCode.OK);
        Assert.Single(r, x => x.StatusCode == HttpStatusCode.Conflict);

        var after = await r.First(x => x.IsSuccessStatusCode).ReadAsync<SaleDto>();
        Assert.Equal(sale.Total, after.Returns.Sum(x => x.RefundAmount)); // %10 indirimli tutar iade edilir
        Assert.Equal(3, await api.WithDbAsync(db => db.Variants.Where(v => v.Id == variant.Id).Select(v => v.Stock).SingleAsync()));
    }
}
