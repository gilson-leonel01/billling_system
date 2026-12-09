using System.Text;
using System.Threading.RateLimiting;
using Billing.Application.Common;
using Billing.Infrastructure.Database;
using Billing.Infrastructure.Messaging;
using Billing.Infrastructure.Security;
using Billing.Presentation.Middlewares;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Formatting.Compact;

namespace Billing.Infrastructure.Configuration;

public static class CompositionRoot
{
    public static void AddBilling(this WebApplicationBuilder b)
    {
        b.Host.UseSerilog((ctx, lc) => lc.ReadFrom.Configuration(ctx.Configuration).Enrich.FromLogContext().WriteTo.Console(new RenderedCompactJsonFormatter()));
        var s = b.Services; var cfg = b.Configuration;
        var secret = cfg["Jwt:Secret"] ?? "";
        if (secret.Length < 32) throw new InvalidOperationException("Jwt:Secret must be >= 32 chars");

        s.AddSingleton(TimeProvider.System);
        s.AddHttpContextAccessor();
        s.AddScoped<TenantScope>();
        s.AddDbContext<AppDbContext>(o => o.UseNpgsql(cfg.GetConnectionString("Default")));
        s.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        s.AddScoped<ICurrentUser, CurrentUser>();
        s.AddScoped<IInvoiceNumberAllocator, InvoiceNumberAllocator>();
        s.AddScoped<ITransaction, EfTransaction>();
        s.AddScoped<IAuthService, AuthService>();

        s.AddMediatR(c => c.RegisterServicesFromAssemblyContaining<Program>());
        s.AddValidatorsFromAssemblyContaining<Program>();
        s.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehaviour<,>));

        s.AddHostedService<OutboxPublisher>();
        s.AddSingleton<OverdueInvoicesJob>();
        s.AddHostedService(sp => sp.GetRequiredService<OverdueInvoicesJob>());

        s.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
        {
            o.MapInboundClaims = false;
            o.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = cfg["Jwt:Issuer"], ValidAudience = cfg["Jwt:Issuer"], IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
                RoleClaimType = System.Security.Claims.ClaimTypes.Role, ClockSkew = TimeSpan.FromSeconds(30)
            };
        });
        s.AddAuthorization(o =>
        {
            o.AddPolicy("Write", p => p.RequireRole("Owner", "Admin", "Accountant"));
            o.AddPolicy("Admin", p => p.RequireRole("Owner", "Admin"));
        });
        s.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins((cfg["Cors:AllowedOrigins"] ?? "").Split(',', StringSplitOptions.TrimEntries))
            .AllowAnyHeader().AllowAnyMethod().WithExposedHeaders("X-Correlation-Id")));
        s.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = 429;
            o.AddFixedWindowLimiter("auth", l => { l.PermitLimit = 10; l.Window = TimeSpan.FromMinutes(1); });
        });
        s.AddControllers();
        s.AddProblemDetails();
        s.AddEndpointsApiExplorer();
        s.AddSwaggerGen(c =>
        {
            c.SwaggerDoc("v1", new OpenApiInfo { Title = "Billing API", Version = "v1" });
            c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme { Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT" });
            c.AddSecurityRequirement(new OpenApiSecurityRequirement { [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = Array.Empty<string>() });
        });
        s.AddOpenTelemetry()
            .WithTracing(t => t.AddAspNetCoreInstrumentation())
            .WithMetrics(m => m.AddAspNetCoreInstrumentation().AddPrometheusExporter());
    }

    public static void UseBilling(this WebApplication app)
    {
        using (var scope = app.Services.CreateScope())
            scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.Migrate();

        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseMiddleware<ErrorMiddleware>();
        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseSerilogRequestLogging();
        app.UseSwagger(); app.UseSwaggerUI();
        app.UseCors();
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseMiddleware<TenantResolverMiddleware>();
        app.UseAuthorization();
        app.MapControllers();
        app.MapPrometheusScrapingEndpoint("/metrics");
    }
}
