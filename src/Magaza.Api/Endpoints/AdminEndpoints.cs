using Magaza.Api.Infrastructure;
using Magaza.Application;
using Magaza.Application.Misc;
using Magaza.Application.Orders;
using Magaza.Application.Pos;
using Magaza.Application.Products;
using Magaza.Application.Reports;
using Magaza.Application.Stock;
using Magaza.Domain;
using Magaza.Infrastructure.Data;
using Magaza.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Magaza.Api.Endpoints;

public sealed record IdResponse(Guid Id);
public sealed record ReorderRequest(IReadOnlyList<Guid> Ids);
public sealed record LabelRequest(IReadOnlyList<Guid> VariantIds);
public sealed record BarcodeResponse(string Barcode);
public sealed record TrackingRequest(string? TrackingNumber);
public sealed record ReceiveResult(int Received);
public sealed record AdjustResult(int Stock);
public sealed record MessageResponse(string Message);

public sealed record UserRow(Guid Id, string Email, string FullName, string? Phone, IReadOnlyList<string> Roles, bool IsActive, bool EmailConfirmed, DateTime CreatedAt);
public sealed record CreateStaffRequest(string Email, string FullName, string Password, string Role);
public sealed record UpdateUserRequest(string FullName, IReadOnlyList<string> Roles, bool IsActive);
public sealed record CustomerRow(Guid Id, string Email, string FullName, string? Phone, DateTime CreatedAt, int OrderCount, decimal TotalSpent, DateTime? LastOrderAt);

public static class AdminEndpoints
{
    public static void Map(WebApplication app)
    {
        var staff = app.MapGroup("/api/admin").RequireAuthorization(Policies.Personel);
        var admin = app.MapGroup("/api/admin").RequireAuthorization(Policies.Yonetim);

        // ================================================================ ürünler
        // Kasiyer listeyi ve detayı görebilir (maliyet alanı boş gelir); değişiklik yalnızca yönetici.
        var pStaff = staff.MapGroup("/products").WithTags("Yönetim: Ürünler");
        var pAdmin = admin.MapGroup("/products").WithTags("Yönetim: Ürünler");

        pStaff.MapGet("/", ([AsParameters] AdminProductQueryParams q, ProductAdminService s, CancellationToken ct) =>
            s.ListAsync(new AdminProductQuery(q.Q, q.CategoryId, q.LowStock, q.Inactive, q.Page, q.PageSize), ct));
        pStaff.MapGet("/{id:guid}", (Guid id, ProductAdminService s, CancellationToken ct) => s.GetAsync(id, ct));
        pStaff.MapPost("/labels", (LabelRequest req, ProductAdminService s, CancellationToken ct) => s.LabelsAsync(req.VariantIds, ct));

        pAdmin.MapPost("/", (ProductInput input, ProductAdminService s, CancellationToken ct) => s.CreateAsync(input, ct)).Validate<ProductInput>();
        pAdmin.MapPut("/{id:guid}", (Guid id, ProductInput input, ProductAdminService s, CancellationToken ct) => s.UpdateAsync(id, input, ct)).Validate<ProductInput>();
        pAdmin.MapDelete("/{id:guid}", async (Guid id, ProductAdminService s, CancellationToken ct) => { await s.DeleteAsync(id, ct); return Results.NoContent(); });
        pAdmin.MapPost("/{id:guid}/images", async (Guid id, IFormFile file, [FromForm] string? alt, ProductAdminService s, CancellationToken ct) =>
        {
            if (file.Length == 0) throw new DomainException("Dosya boş.");
            await using var stream = file.OpenReadStream();
            return await s.AddImageAsync(id, stream, alt, ct);
        }).DisableAntiforgery(); // JWT ile korunuyor (çerez değil), CSRF riski yok
        pAdmin.MapDelete("/{id:guid}/images/{imageId:guid}", async (Guid id, Guid imageId, ProductAdminService s, CancellationToken ct) =>
        { await s.DeleteImageAsync(id, imageId, ct); return Results.NoContent(); });
        pAdmin.MapPut("/{id:guid}/images/order", async (Guid id, ReorderRequest req, ProductAdminService s, CancellationToken ct) =>
        { await s.ReorderImagesAsync(id, req.Ids, ct); return Results.NoContent(); });
        pAdmin.MapPost("/barcode", async (ProductAdminService s, CancellationToken ct) => new BarcodeResponse(await s.NextBarcodeAsync(ct)));

        var cat = admin.MapGroup("/catalog").WithTags("Yönetim: Kategori/Marka");
        cat.MapPost("/categories", async (CategoryInput i, ProductAdminService s, CancellationToken ct) => new IdResponse(await s.SaveCategoryAsync(null, i, ct)));
        cat.MapPut("/categories/{id:guid}", async (Guid id, CategoryInput i, ProductAdminService s, CancellationToken ct) => new IdResponse(await s.SaveCategoryAsync(id, i, ct)));
        cat.MapDelete("/categories/{id:guid}", async (Guid id, ProductAdminService s, CancellationToken ct) => { await s.DeleteCategoryAsync(id, ct); return Results.NoContent(); });
        cat.MapPost("/brands", async (BrandInput i, ProductAdminService s, CancellationToken ct) => new IdResponse(await s.SaveBrandAsync(null, i, ct)));
        cat.MapPut("/brands/{id:guid}", async (Guid id, BrandInput i, ProductAdminService s, CancellationToken ct) => new IdResponse(await s.SaveBrandAsync(id, i, ct)));

        // ================================================================ stok
        var stock = staff.MapGroup("/stock").WithTags("Yönetim: Stok");
        stock.MapPost("/receive", async (ReceiveRequest req, StockAdminService s, CancellationToken ct) => new ReceiveResult(await s.ReceiveAsync(req, ct)));
        stock.MapGet("/movements", ([AsParameters] MovementQueryParams q, StockAdminService s, CancellationToken ct) =>
            s.MovementsAsync(q.VariantId, q.ProductId, q.Type, Dates.FromLocal(q.From), Dates.ToLocalExclusive(q.To), q.Page, q.PageSize, ct));
        stock.MapGet("/low", (StockAdminService s, CancellationToken ct) => s.LowStockAsync(ct));
        var stockAdmin = admin.MapGroup("/stock").WithTags("Yönetim: Stok");
        stockAdmin.MapPost("/count", (CountRequest req, StockAdminService s, CancellationToken ct) => s.CountAsync(req, ct));
        stockAdmin.MapPost("/adjust", async (AdjustRequest req, StockAdminService s, CancellationToken ct) => new AdjustResult(await s.AdjustAsync(req, ct)));

        // ================================================================ kasa
        var pos = staff.MapGroup("/pos").WithTags("Kasa");
        pos.MapGet("/lookup/{barcode}", (string barcode, PosService s, CancellationToken ct) => s.LookupAsync(barcode, ct));
        pos.MapGet("/search", (string q, PosService s, CancellationToken ct) => s.SearchAsync(q, ct));
        pos.MapPost("/sales", (PosSaleRequest req, PosService s, CancellationToken ct) => s.SellAsync(req, ct)).Validate<PosSaleRequest>();
        pos.MapGet("/sales", (DateOnly? from, DateOnly? to, int? page, int? pageSize, PosService s, CancellationToken ct) =>
            s.ListAsync(Dates.FromLocal(from), Dates.ToLocalExclusive(to), page, pageSize, ct));
        pos.MapGet("/sales/{id:guid}", (Guid id, PosService s, CancellationToken ct) => s.GetAsync(id, ct));
        pos.MapGet("/sales/by-number/{number}", (string number, PosService s, CancellationToken ct) => s.GetByNumberAsync(number, ct));
        pos.MapPost("/sales/{id:guid}/returns", (Guid id, PosReturnRequest req, PosService s, CancellationToken ct) => s.ReturnAsync(id, req, ct));

        // ================================================================ online siparişler
        var orders = staff.MapGroup("/orders").WithTags("Yönetim: Siparişler");
        orders.MapGet("/", ([AsParameters] OrderQueryParams q, OrderService s, CancellationToken ct) =>
            s.AdminListAsync(new OrderAdminQuery(q.Status, q.Q, Dates.FromLocal(q.From), Dates.ToLocalExclusive(q.To), q.Page, q.PageSize), ct));
        orders.MapGet("/{id:guid}", (Guid id, OrderService s, CancellationToken ct) => s.DetailAsync(id, ownerOnly: false, ct));
        orders.MapPost("/{id:guid}/status", (Guid id, ChangeOrderStatusRequest req, OrderService s, CancellationToken ct) => s.AdminChangeStatusAsync(id, req, ct));
        orders.MapPut("/{id:guid}/tracking", (Guid id, TrackingRequest req, OrderService s, CancellationToken ct) => s.AdminSetTrackingAsync(id, req.TrackingNumber, ct));
        orders.MapPost("/{id:guid}/paid", (Guid id, OrderService s, CancellationToken ct) => s.AdminMarkPaidAsync(id, ct));

        // ================================================================ raporlar (maliyet/kâr içerir → yalnızca yönetici)
        var reports = admin.MapGroup("/reports").WithTags("Yönetim: Raporlar");
        reports.MapGet("/dashboard", (ReportService s, CancellationToken ct) => s.DashboardAsync(ct));
        reports.MapGet("/sales", (DateOnly from, DateOnly to, ReportGrouping? group, ReportService s, CancellationToken ct) =>
            s.SalesAsync(from, to, group ?? ReportGrouping.Gun, ct));
        reports.MapGet("/sales.csv", async (DateOnly from, DateOnly to, ReportGrouping? group, ReportService s, CancellationToken ct) =>
            Results.File(ReportService.SalesCsv(await s.SalesAsync(from, to, group ?? ReportGrouping.Gun, ct)), "text/csv; charset=utf-8", $"satis-{from:yyyyMMdd}-{to:yyyyMMdd}.csv"));
        reports.MapGet("/best-sellers", (DateOnly from, DateOnly to, int? take, ReportService s, CancellationToken ct) => s.BestSellersAsync(from, to, take ?? 20, ct));
        reports.MapGet("/best-sellers.csv", async (DateOnly from, DateOnly to, int? take, ReportService s, CancellationToken ct) =>
            Results.File(ReportService.BestSellersCsv(await s.BestSellersAsync(from, to, take ?? 200, ct)), "text/csv; charset=utf-8", $"cok-satanlar-{from:yyyyMMdd}-{to:yyyyMMdd}.csv"));
        reports.MapGet("/stock-value", (ReportService s, CancellationToken ct) => s.StockValueAsync(ct));

        // ================================================================ kupon, ayar, audit
        var coupons = admin.MapGroup("/coupons").WithTags("Yönetim: Kuponlar");
        coupons.MapGet("/", (CouponService s, CancellationToken ct) => s.ListAsync(ct));
        coupons.MapPost("/", async (CouponInput i, CouponService s, CancellationToken ct) => new IdResponse(await s.SaveAsync(null, i, ct))).Validate<CouponInput>();
        coupons.MapPut("/{id:guid}", async (Guid id, CouponInput i, CouponService s, CancellationToken ct) => new IdResponse(await s.SaveAsync(id, i, ct))).Validate<CouponInput>();
        coupons.MapDelete("/{id:guid}", async (Guid id, CouponService s, CancellationToken ct) => { await s.DeleteAsync(id, ct); return Results.NoContent(); });

        var settings = admin.MapGroup("/settings").WithTags("Yönetim: Ayarlar");
        settings.MapGet("/", (SettingsService s, CancellationToken ct) => s.GetAsync(ct));
        settings.MapPut("/", (StoreSettings input, SettingsService s, CancellationToken ct) => s.SaveAsync(input, ct)).Validate<StoreSettings>();

        admin.MapGet("/audit", (string? entity, string? user, DateOnly? from, DateOnly? to, int? page, int? pageSize, AuditService s, CancellationToken ct) =>
            s.ListAsync(entity, user, Dates.FromLocal(from), Dates.ToLocalExclusive(to), page, pageSize, ct)).WithTags("Yönetim: Denetim");

        // ================================================================ kullanıcılar ve müşteriler
        var users = admin.MapGroup("/users").WithTags("Yönetim: Kullanıcılar");
        users.MapGet("/", async (string? role, string? q, int? page, int? pageSize, AppDbContext db, CancellationToken ct) =>
        {
            var (p, s) = Paging.Normalize(page, pageSize, 100);
            var query = db.Users.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(role))
            {
                var roleId = await db.Roles.Where(r => r.Name == role).Select(r => r.Id).FirstOrDefaultAsync(ct);
                query = query.Where(u => db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == roleId));
            }
            else query = query.Where(u => db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name != Roles.Musteri)));
            if (!string.IsNullOrWhiteSpace(q)) query = query.Where(u => EF.Functions.ILike(u.Email!, $"%{q}%") || EF.Functions.ILike(u.FullName, $"%{q}%"));
            var paged = await query.OrderBy(u => u.FullName).ToPagedAsync(p, s, ct);
            var ids = paged.Items.Select(u => u.Id).ToArray();
            var roles = await db.UserRoles.Where(ur => ids.Contains(ur.UserId)).Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Name })
                .ToListAsync(ct);
            return new PagedResult<UserRow>(paged.Items.Select(u => new UserRow(u.Id, u.Email!, u.FullName, u.PhoneNumber,
                roles.Where(r => r.UserId == u.Id).Select(r => r.Name!).ToList(), u.IsActive, u.EmailConfirmed, u.CreatedAt)).ToList(), paged.Page, paged.PageSize, paged.Total);
        });

        users.MapPost("/", async (CreateStaffRequest req, UserManager<AppUser> um, AppDbContext db, ICurrentUser me, TimeProvider clock) =>
        {
            if (!Roles.All.Contains(req.Role)) throw new DomainException("Geçersiz rol.");
            var u = new AppUser { Email = req.Email.Trim(), UserName = req.Email.Trim(), FullName = req.FullName.Trim(), EmailConfirmed = true, CreatedAt = clock.GetUtcNow().UtcDateTime };
            AuthEndpoints.ThrowIfFailed(await um.CreateAsync(u, req.Password));
            await um.AddToRoleAsync(u, req.Role);
            await AuditAsync(db, me, clock, "Ekleme", "Kullanici", u.Id, new { u.Email, u.FullName, Rol = req.Role });
            return new IdResponse(u.Id);
        });

        users.MapPut("/{id:guid}", async (Guid id, UpdateUserRequest req, UserManager<AppUser> um, TokenService tokens, AppDbContext db, ICurrentUser me, TimeProvider clock, CancellationToken ct) =>
        {
            var u = await um.FindByIdAsync(id.ToString()) ?? throw new NotFoundException("Kullanıcı bulunamadı.");
            if (req.Roles.Any(r => !Roles.All.Contains(r))) throw new DomainException("Geçersiz rol.");
            if (id == me.UserId && (!req.IsActive || !req.Roles.Contains(Roles.Yonetici)))
                throw new ConflictException("Kendi yönetici yetkinizi kaldıramaz veya hesabınızı pasifleştiremezsiniz.");
            var current = await um.GetRolesAsync(u);
            var before = new { u.FullName, u.IsActive, Roller = current.ToArray() };
            await um.RemoveFromRolesAsync(u, current.Except(req.Roles));
            await um.AddToRolesAsync(u, req.Roles.Except(current));
            u.FullName = req.FullName.Trim();
            u.IsActive = req.IsActive;
            AuthEndpoints.ThrowIfFailed(await um.UpdateAsync(u));
            // Rol/aktiflik değişince eski token'lar geçersiz olsun.
            await um.UpdateSecurityStampAsync(u);
            await tokens.RevokeAllForUserAsync(u.Id, ct);
            await AuditAsync(db, me, clock, "Güncelleme", "Kullanici", u.Id, new { eski = before, yeni = new { u.FullName, u.IsActive, Roller = req.Roles } });
            return Results.NoContent();
        });

        admin.MapGet("/customers", async (string? q, int? page, int? pageSize, AppDbContext db, CancellationToken ct) =>
        {
            var (p, s) = Paging.Normalize(page, pageSize, 100);
            var roleId = await db.Roles.Where(r => r.Name == Roles.Musteri).Select(r => r.Id).FirstAsync(ct);
            var query = db.Users.AsNoTracking().Where(u => db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == roleId));
            if (!string.IsNullOrWhiteSpace(q)) query = query.Where(u => EF.Functions.ILike(u.Email!, $"%{q}%") || EF.Functions.ILike(u.FullName, $"%{q}%") || (u.PhoneNumber != null && u.PhoneNumber.Contains(q)));
            return await query.OrderByDescending(u => u.CreatedAt)
                .Select(u => new CustomerRow(u.Id, u.Email!, u.FullName, u.PhoneNumber, u.CreatedAt,
                    db.Orders.Count(o => o.UserId == u.Id && o.Status != OrderStatus.IptalEdildi),
                    db.Orders.Where(o => o.UserId == u.Id && o.Status != OrderStatus.IptalEdildi && o.Status != OrderStatus.IadeEdildi).Sum(o => (decimal?)o.Total) ?? 0,
                    db.Orders.Where(o => o.UserId == u.Id).Max(o => (DateTime?)o.CreatedAt)))
                .ToPagedAsync(p, s, ct);
        }).WithTags("Yönetim: Müşteriler");
    }

    private static async Task AuditAsync(AppDbContext db, ICurrentUser me, TimeProvider clock, string action, string entity, Guid id, object changes)
    {
        db.AuditLogs.Add(new AuditLog
        {
            UserId = me.UserId, UserEmail = me.Email, Ip = me.Ip, Action = action, Entity = entity, EntityId = id.ToString(),
            Changes = System.Text.Json.JsonSerializer.Serialize(changes), CreatedAt = clock.GetUtcNow().UtcDateTime,
        });
        await db.SaveChangesAsync();
    }

    public sealed class AdminProductQueryParams
    {
        public string? Q { get; set; }
        public Guid? CategoryId { get; set; }
        public bool? LowStock { get; set; }
        public bool? Inactive { get; set; }
        public int? Page { get; set; }
        public int? PageSize { get; set; }
    }

    public sealed class MovementQueryParams
    {
        public Guid? VariantId { get; set; }
        public Guid? ProductId { get; set; }
        public StockMovementType? Type { get; set; }
        public DateOnly? From { get; set; }
        public DateOnly? To { get; set; }
        public int? Page { get; set; }
        public int? PageSize { get; set; }
    }

    public sealed class OrderQueryParams
    {
        public OrderStatus? Status { get; set; }
        public string? Q { get; set; }
        public DateOnly? From { get; set; }
        public DateOnly? To { get; set; }
        public int? Page { get; set; }
        public int? PageSize { get; set; }
    }
}
