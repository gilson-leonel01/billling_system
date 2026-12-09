using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Billing.Application.Common;
using Billing.Domain.Aggregates;
using Billing.Domain.Common;
using Billing.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace Billing.Infrastructure.Security;

public sealed record AuthTokens(string AccessToken, string RefreshToken, int ExpiresIn, string TokenType, string Role);

public interface IAuthService
{
    Task<Result<AuthTokens>> Register(string tenantName, string slug, string email, string password, string name, CancellationToken ct);
    Task<Result<AuthTokens>> Login(string slug, string email, string password, CancellationToken ct);
    Task<Result<AuthTokens>> Refresh(string token, CancellationToken ct);
    Task Logout(string token, CancellationToken ct);
}

public sealed class CurrentUser(TenantScope scope, IHttpContextAccessor http) : ICurrentUser
{
    public Guid TenantId => scope.TenantId ?? throw new InvalidOperationException("No tenant");
    public Guid UserId => scope.UserId ?? throw new InvalidOperationException("No user");
    public string Role => http.HttpContext?.User.FindFirstValue(ClaimTypes.Role) ?? "";
}

public sealed class AuthService(AppDbContext db, IConfiguration cfg, TimeProvider clock) : IAuthService
{
    private string Secret => cfg["Jwt:Secret"]!;
    private int AccessMinutes => cfg.GetValue("Jwt:AccessMinutes", 15);
    private int RefreshDays => cfg.GetValue("Jwt:RefreshDays", 7);

    private static string Sha256(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));

    private async Task<AuthTokens> Issue(User u, Guid family, CancellationToken ct)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Secret));
        var jwt = new JwtSecurityToken(cfg["Jwt:Issuer"], cfg["Jwt:Issuer"],
            new[] { new Claim(JwtRegisteredClaimNames.Sub, u.Id.ToString()), new Claim("tid", u.TenantId.ToString()), new Claim(ClaimTypes.Role, u.Role) },
            expires: clock.GetUtcNow().AddMinutes(AccessMinutes).UtcDateTime, signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        var refresh = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        db.RefreshTokens.Add(new RefreshToken { UserId = u.Id, FamilyId = family, TokenHash = Sha256(refresh), ExpiresAt = clock.GetUtcNow().AddDays(RefreshDays) });
        await db.SaveChangesAsync(ct);
        return new AuthTokens(new JwtSecurityTokenHandler().WriteToken(jwt), refresh, AccessMinutes * 60, "Bearer", u.Role);
    }

    public async Task<Result<AuthTokens>> Register(string tenantName, string slug, string email, string password, string name, CancellationToken ct)
    {
        if (password.Length < 12) return Result<AuthTokens>.Fail("VALIDATION_FAILED", "Password com pelo menos 12 caracteres");
        if (await db.Tenants.AnyAsync(t => t.Slug == slug, ct)) return Result<AuthTokens>.Fail("TENANT_SLUG_DUPLICATE", "Slug já em uso");
        var tenant = Tenant.Create(tenantName, slug, cfg["Billing:DefaultCurrency"] ?? "AOA");
        var user = User.Create(tenant.Id, email, name, BCrypt.Net.BCrypt.HashPassword(password, 12), "Owner");
        db.Tenants.Add(tenant); db.Users.Add(user);
        return Result<AuthTokens>.Ok(await Issue(user, Guid.NewGuid(), ct));
    }

    public async Task<Result<AuthTokens>> Login(string slug, string email, string password, CancellationToken ct)
    {
        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Slug == slug, ct);
        var mail = email.Trim().ToLowerInvariant();
        var user = tenant is null ? null : await db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.TenantId == tenant.Id && u.Email == mail, ct);
        if (user is null) return Result<AuthTokens>.Fail("INVALID_CREDENTIALS", "Credenciais inválidas");
        var now = clock.GetUtcNow();
        if (user.IsLocked(now)) return Result<AuthTokens>.Fail("ACCOUNT_LOCKED", "Conta temporariamente bloqueada");
        if (!BCrypt.Net.BCrypt.Verify(password, user.PasswordHash))
        {
            user.LoginFailed(now); await db.SaveChangesAsync(ct);
            return Result<AuthTokens>.Fail("INVALID_CREDENTIALS", "Credenciais inválidas");
        }
        user.LoginSucceeded();
        return Result<AuthTokens>.Ok(await Issue(user, Guid.NewGuid(), ct));
    }

    public async Task<Result<AuthTokens>> Refresh(string token, CancellationToken ct)
    {
        var rt = await db.RefreshTokens.FirstOrDefaultAsync(r => r.TokenHash == Sha256(token), ct);
        if (rt is null) return Result<AuthTokens>.Fail("INVALID_TOKEN", "Token inválido");
        var now = clock.GetUtcNow();
        if (rt.RevokedAt is not null)   // reuse -> revoke family
        {
            await db.RefreshTokens.Where(r => r.FamilyId == rt.FamilyId && r.RevokedAt == null).ExecuteUpdateAsync(s => s.SetProperty(r => r.RevokedAt, now), ct);
            return Result<AuthTokens>.Fail("INVALID_TOKEN", "Token reutilizado; sessão revogada");
        }
        if (rt.ExpiresAt < now) return Result<AuthTokens>.Fail("INVALID_TOKEN", "Token expirado");
        rt.RevokedAt = now;
        var user = await db.Users.IgnoreQueryFilters().FirstAsync(u => u.Id == rt.UserId, ct);
        return Result<AuthTokens>.Ok(await Issue(user, rt.FamilyId, ct));
    }

    public async Task Logout(string token, CancellationToken ct) =>
        await db.RefreshTokens.Where(r => r.TokenHash == Sha256(token) && r.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.RevokedAt, clock.GetUtcNow()), ct);
}
