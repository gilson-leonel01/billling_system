using System.IdentityModel.Tokens.Jwt;
using Billing.Domain.Common;
using Billing.Infrastructure.Database;
using Microsoft.AspNetCore.Mvc;
using Serilog.Context;

namespace Billing.Presentation.Middlewares;

public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public async Task Invoke(HttpContext ctx)
    {
        var cid = ctx.Request.Headers["X-Correlation-Id"].FirstOrDefault();
        if (!Guid.TryParse(cid, out _)) cid = Guid.NewGuid().ToString();
        ctx.TraceIdentifier = cid;
        ctx.Response.Headers["X-Correlation-Id"] = cid;
        using (LogContext.PushProperty("correlationId", cid)) await next(ctx);
    }
}

public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task Invoke(HttpContext ctx)
    {
        var h = ctx.Response.Headers;
        h["X-Content-Type-Options"] = "nosniff"; h["X-Frame-Options"] = "DENY"; h["Referrer-Policy"] = "no-referrer";
        h["Strict-Transport-Security"] = "max-age=31536000";
        if (!ctx.Request.Path.StartsWithSegments("/swagger")) h["Content-Security-Policy"] = "default-src 'none'";
        return next(ctx);
    }
}

/// <summary>Tenant comes only from the validated JWT — never from headers or body (prevents IDOR across tenants).</summary>
public sealed class TenantResolverMiddleware(RequestDelegate next)
{
    public Task Invoke(HttpContext ctx, TenantScope scope)
    {
        if (ctx.User.Identity?.IsAuthenticated == true)
        {
            if (Guid.TryParse(ctx.User.FindFirst("tid")?.Value, out var t)) scope.TenantId = t;
            if (Guid.TryParse(ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var u)) scope.UserId = u;
        }
        using (LogContext.PushProperty("tenantId", scope.TenantId)) return next(ctx);
    }
}

public sealed class ErrorMiddleware(RequestDelegate next, ILogger<ErrorMiddleware> log)
{
    public async Task Invoke(HttpContext ctx)
    {
        try { await next(ctx); }
        catch (Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
        { await Problems.Write(ctx, 409, "VERSION_CONFLICT", "Recurso alterado em simultâneo"); }
        catch (FluentValidation.ValidationException ex)
        { await Problems.Write(ctx, 422, "VALIDATION_FAILED", ex.Message); }
        catch (Exception ex)
        {
            log.LogError(ex, "unhandled_exception");
            await Problems.Write(ctx, 500, "INTERNAL_ERROR", "Erro inesperado");
        }
    }
}

public static class Problems
{
    public static ProblemDetails Create(HttpContext ctx, int status, string code, string detail)
    {
        var p = new ProblemDetails
        {
            Type = $"https://billing.local/problems/{code.ToLowerInvariant().Replace('_', '-')}", Title = code, Status = status,
            Detail = detail, Instance = ctx.Request.Path
        };
        p.Extensions["code"] = code; p.Extensions["traceId"] = ctx.TraceIdentifier;
        return p;
    }

    public static Task Write(HttpContext ctx, int status, string code, string detail)
    {
        ctx.Response.StatusCode = status;
        return ctx.Response.WriteAsJsonAsync(Create(ctx, status, code, detail), (System.Text.Json.JsonSerializerOptions?)null, "application/problem+json");
    }

    public static int StatusOf(DomainError e) => e.Code switch
    {
        "VALIDATION_FAILED" => 422,
        "INVALID_CREDENTIALS" or "INVALID_TOKEN" => 401,
        "ACCOUNT_LOCKED" => 423,
        _ when e.IsNotFound => 404,
        _ when e.IsConflict => 409,
        _ => 400
    };
}

public abstract class ApiController : ControllerBase
{
    protected IActionResult Reply<T>(Result<T> r, int okStatus = 200)
    {
        if (r.IsOk) return okStatus == 204 ? NoContent() : StatusCode(okStatus, r.Value);
        var status = Problems.StatusOf(r.Error!);
        return new ObjectResult(Problems.Create(HttpContext, status, r.Error!.Code, r.Error.Message)) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
