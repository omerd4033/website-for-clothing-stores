using System.Security.Claims;
using FluentValidation;
using Magaza.Application;
using Magaza.Domain;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Magaza.Api.Infrastructure;

public sealed class HttpCurrentUser(IHttpContextAccessor http) : ICurrentUser
{
    private ClaimsPrincipal? P => http.HttpContext?.User;

    public Guid? UserId => Guid.TryParse(P?.FindFirstValue(ClaimTypes.NameIdentifier) ?? P?.FindFirstValue("sub"), out var id) ? id : null;
    public string? Email => P?.FindFirstValue(ClaimTypes.Email) ?? P?.FindFirstValue("email");
    public bool IsInRole(string role) => P?.IsInRole(role) ?? false;
    public string? Ip => http.HttpContext?.Connection.RemoteIpAddress?.ToString();
}

public static class Policies
{
    /// <summary>Yalnızca Yönetici: kullanıcılar, ayarlar, maliyet, kâr, raporlar.</summary>
    public const string Yonetim = nameof(Yonetim);
    /// <summary>Yönetici + Kasiyer: satış, stok görüntüleme, mal kabul, sipariş hazırlama.</summary>
    public const string Personel = nameof(Personel);
    /// <summary>Giriş yapmış herhangi bir kullanıcı.</summary>
    public const string Uye = nameof(Uye);
}

/// <summary>Tüm hataları Türkçe ProblemDetails'e çevirir; iç ayrıntı sızdırmaz.</summary>
public sealed class ProblemExceptionHandler(IProblemDetailsService problems, ILogger<ProblemExceptionHandler> log) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception ex, CancellationToken ct)
    {
        var (status, title, errors) = ex switch
        {
            ValidationException v => (400, "Lütfen bilgileri kontrol edin.",
                v.Errors.GroupBy(e => Camel(e.PropertyName)).ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray())),
            NotFoundException => (404, ex.Message, null),
            UnauthorizedException => (401, ex.Message, null),
            ConflictException => (409, ex.Message, null),
            DomainException => (400, ex.Message, null),
            DbUpdateConcurrencyException => (409, "Kayıt siz düzenlerken başka biri tarafından değiştirildi. Sayfayı yenileyip tekrar deneyin.", null),
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } =>
                (409, "Bu kayıt zaten mevcut.", null),
            PostgresException { SqlState: PostgresErrorCodes.CheckViolation } or DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.CheckViolation } } =>
                (409, "İşlem stok veya limit kuralını ihlal ediyor.", null),
            BadHttpRequestException b => (b.StatusCode, "Geçersiz istek.", null),
            OperationCanceledException when ctx.RequestAborted.IsCancellationRequested => (499, "İstek iptal edildi.", null),
            _ => (500, "Beklenmeyen bir hata oluştu. Lütfen tekrar deneyin.", (Dictionary<string, string[]>?)null),
        };
        if (status >= 500) log.LogError(ex, "İşlenmeyen hata {Path}", ctx.Request.Path);
        else log.LogInformation("İstek reddedildi {Status} {Path}: {Message}", status, ctx.Request.Path, title);

        ctx.Response.StatusCode = status;
        var pd = new ProblemDetails { Status = status, Title = title };
        if (errors != null) pd.Extensions["errors"] = errors;
        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = ctx, ProblemDetails = pd, Exception = ex });
    }

    private static string Camel(string s) => string.IsNullOrEmpty(s) ? s : char.ToLowerInvariant(s[0]) + s[1..];
}

/// <summary>Uç noktaya gelen gövdeyi FluentValidation ile doğrular.</summary>
public sealed class ValidationFilter<T>(IValidator<T> validator) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var arg = ctx.Arguments.OfType<T>().FirstOrDefault();
        if (arg != null) await validator.ValidateAndThrowAsync(arg, ctx.HttpContext.RequestAborted);
        return await next(ctx);
    }
}

public static class EndpointExtensions
{
    public static RouteHandlerBuilder Validate<T>(this RouteHandlerBuilder b) => b.AddEndpointFilter<ValidationFilter<T>>();
}

public sealed class OutputCacheInvalidator(IOutputCacheStore store) : ICatalogCacheInvalidator
{
    public const string Tag = "catalog";
    public async Task InvalidateAsync(CancellationToken ct = default) => await store.EvictByTagAsync(Tag, ct);
}

public static class Dates
{
    /// <summary>İstemciden gelen yerel (İstanbul) günü UTC aralık başlangıcına çevirir.</summary>
    public static DateTime? FromLocal(DateOnly? d) => d is { } x ? Magaza.Application.Reports.ReportService.ToUtc(x) : null;
    public static DateTime? ToLocalExclusive(DateOnly? d) => d is { } x ? Magaza.Application.Reports.ReportService.ToUtc(x.AddDays(1)) : null;
}
