using Magaza.Application;
using Magaza.Domain;
using Magaza.Api.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Magaza.Api.Realtime;

/// <summary>
/// Herkese açık stok hub'ı. Müşteri sitesi yalnızca ekranındaki ürünlere abone olur
/// (Watch), böylece 100+ eşzamanlı ziyaretçiye gereksiz mesaj gitmez.
/// </summary>
public sealed class StockHub : Hub
{
    public static string ProductGroup(Guid id) => $"p:{id:N}";

    public async Task Watch(Guid[] productIds)
    {
        foreach (var id in productIds.Take(60))
            await Groups.AddToGroupAsync(Context.ConnectionId, ProductGroup(id));
    }

    public async Task Unwatch(Guid[] productIds)
    {
        foreach (var id in productIds.Take(60))
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, ProductGroup(id));
    }

    /// <summary>Müşterinin kendi sipariş güncellemeleri (giriş yaptıysa).</summary>
    public override async Task OnConnectedAsync()
    {
        if (Context.UserIdentifier is { } uid) await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(uid));
        await base.OnConnectedAsync();
    }

    public static string UserGroup(string userId) => $"u:{userId}";
}

/// <summary>Personel hub'ı: kasalar tüm stok değişikliklerini, yönetim yeni siparişleri alır.</summary>
[Authorize(Policy = Policies.Personel)]
public sealed class AdminHub : Hub
{
    public const string Staff = "staff";

    public override async Task OnConnectedAsync()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, Staff);
        await base.OnConnectedAsync();
    }
}

public sealed class SubUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) =>
        connection.User?.FindFirst("sub")?.Value ?? connection.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
}

public sealed class SignalRNotifier(IHubContext<StockHub> stockHub, IHubContext<AdminHub> adminHub, ILogger<SignalRNotifier> log) : IRealtimeNotifier
{
    public async Task StockChangedAsync(IReadOnlyCollection<StockUpdate> updates, CancellationToken ct = default)
    {
        try
        {
            // Personel tam stok görür; müşteriye üst sınırlı stok gider.
            await adminHub.Clients.Group(AdminHub.Staff).SendAsync("stock", updates, ct);
            foreach (var g in updates.GroupBy(u => u.ProductId))
                await stockHub.Clients.Group(StockHub.ProductGroup(g.Key)).SendAsync("stock",
                    g.Select(u => u with { Stock = Math.Min(u.Stock, Magaza.Application.Catalog.CatalogService.VisibleStockCap) }).ToArray(), ct);
        }
        catch (Exception ex) { log.LogWarning(ex, "Stok bildirimi gönderilemedi"); } // bildirim hatası satışı bozmamalı
    }

    public async Task NewOrderAsync(NewOrderNotice notice, CancellationToken ct = default)
    {
        try { await adminHub.Clients.Group(AdminHub.Staff).SendAsync("order", notice, ct); }
        catch (Exception ex) { log.LogWarning(ex, "Sipariş bildirimi gönderilemedi"); }
    }

    public async Task OrderChangedAsync(Guid orderId, Guid userId, OrderStatus status, CancellationToken ct = default)
    {
        try
        {
            var payload = new { orderId, status, statusText = Texts.Of(status) };
            await adminHub.Clients.Group(AdminHub.Staff).SendAsync("orderChanged", payload, ct);
            await stockHub.Clients.Group(StockHub.UserGroup(userId.ToString())).SendAsync("orderChanged", payload, ct);
        }
        catch (Exception ex) { log.LogWarning(ex, "Sipariş durum bildirimi gönderilemedi"); }
    }

    public async Task LowStockAsync(IReadOnlyCollection<StockUpdate> updates, CancellationToken ct = default)
    {
        try { await adminHub.Clients.Group(AdminHub.Staff).SendAsync("lowStock", updates, ct); }
        catch (Exception ex) { log.LogWarning(ex, "Az stok bildirimi gönderilemedi"); }
    }
}
