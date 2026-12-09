using Billing.Domain.Common;

namespace Billing.Domain.Aggregates;

public sealed class Tenant : AggregateRoot
{
    public string Name { get; private set; } = "";
    public string Slug { get; private set; } = "";
    public string Currency { get; private set; } = "AOA";
    private Tenant() { }
    public static Tenant Create(string name, string slug, string currency) => new()
    {
        Id = Guid.NewGuid(), Name = name, Slug = slug, Currency = currency
    };
}

public sealed class User
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Email { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string PasswordHash { get; private set; } = "";
    public string Role { get; private set; } = "Viewer";
    public int FailedAttempts { get; private set; }
    public DateTimeOffset? LockedUntil { get; private set; }
    private User() { }
    public static readonly string[] Roles = { "Owner", "Admin", "Accountant", "Viewer" };
    public static User Create(Guid tenantId, string email, string name, string hash, string role) => new()
    {
        Id = Guid.NewGuid(), TenantId = tenantId, Email = new ValueObjects.Email(email).Value, Name = name, PasswordHash = hash,
        Role = Roles.Contains(role) ? role : throw new ArgumentException("Invalid role")
    };
    public bool IsLocked(DateTimeOffset now) => LockedUntil > now;
    public void LoginFailed(DateTimeOffset now) { if (++FailedAttempts >= 5) { LockedUntil = now.AddMinutes(15); FailedAttempts = 0; } }
    public void LoginSucceeded() { FailedAttempts = 0; LockedUntil = null; }
}
