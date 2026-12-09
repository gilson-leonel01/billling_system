using System.Text.Json;
using Billing.Application.Common;
using Billing.Domain.Aggregates;
using Billing.Domain.Common;
using Billing.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Database;

public sealed class RefreshToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid FamilyId { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class OutboxMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? TenantId { get; set; }
    public string EventType { get; set; } = "";
    public string Payload { get; set; } = "{}";
    public string Status { get; set; } = "PENDING";
    public int Attempts { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? PublishedAt { get; set; }
}

public sealed class AuditEntry
{
    public long Id { get; set; }
    public Guid? TenantId { get; set; }
    public string EntityType { get; set; } = "";
    public Guid EntityId { get; set; }
    public string Action { get; set; } = "";
    public Guid? ActorId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Holds the request's tenant (null for anonymous calls such as login).</summary>
public sealed class TenantScope
{
    public Guid? TenantId { get; set; }
    public Guid? UserId { get; set; }
}

public sealed class AppDbContext(DbContextOptions<AppDbContext> options, TenantScope scope) : DbContext(options), IAppDbContext
{
    private Guid CurrentTenant => scope.TenantId ?? Guid.Empty;

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();
    public DbSet<AuditEntry> Audit => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Tenant>(e =>
        {
            e.ToTable("tenants"); e.HasKey(x => x.Id); e.Ignore(x => x.Events); e.Ignore(x => x.TenantId);
            e.Property(x => x.Id).HasColumnName("id"); e.Property(x => x.Name).HasColumnName("name");
            e.Property(x => x.Slug).HasColumnName("slug"); e.Property(x => x.Currency).HasColumnName("currency");
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<User>(e =>
        {
            e.ToTable("users"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id"); e.Property(x => x.TenantId).HasColumnName("tenant_id");
            e.Property(x => x.Email).HasColumnName("email"); e.Property(x => x.Name).HasColumnName("name");
            e.Property(x => x.PasswordHash).HasColumnName("password_hash"); e.Property(x => x.Role).HasColumnName("role");
            e.Property(x => x.FailedAttempts).HasColumnName("failed_attempts"); e.Property(x => x.LockedUntil).HasColumnName("locked_until");
            e.HasQueryFilter(x => x.TenantId == CurrentTenant);
        });
        b.Entity<RefreshToken>(e =>
        {
            e.ToTable("refresh_tokens"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id"); e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.FamilyId).HasColumnName("family_id"); e.Property(x => x.TokenHash).HasColumnName("token_hash");
            e.Property(x => x.ExpiresAt).HasColumnName("expires_at"); e.Property(x => x.RevokedAt).HasColumnName("revoked_at");
        });
        b.Entity<Customer>(e =>
        {
            e.ToTable("customers"); e.HasKey(x => x.Id); e.Ignore(x => x.Events);
            e.Property(x => x.Id).HasColumnName("id"); e.Property(x => x.TenantId).HasColumnName("tenant_id");
            e.Property(x => x.Name).HasColumnName("name");
            e.Property(x => x.TaxId).HasColumnName("tax_id").HasConversion(v => v.Value, s => new TaxId(s));
            e.Property(x => x.Email).HasColumnName("email").HasConversion(v => v!.Value, s => new Email(s));
            e.Property(x => x.Phone).HasColumnName("phone"); e.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            e.OwnsOne(x => x.Address, a =>
            {
                a.Property(p => p.Line1).HasColumnName("address_line1"); a.Property(p => p.Line2).HasColumnName("address_line2");
                a.Property(p => p.City).HasColumnName("address_city"); a.Property(p => p.Country).HasColumnName("address_country");
            });
            e.Property(x => x.Version).IsRowVersion();
            e.HasQueryFilter(x => x.TenantId == CurrentTenant);
        });
        b.Entity<Invoice>(e =>
        {
            e.ToTable("invoices"); e.HasKey(x => x.Id); e.Ignore(x => x.Events);
            e.Ignore(x => x.Net); e.Ignore(x => x.Tax); e.Ignore(x => x.Total); e.Ignore(x => x.Outstanding);
            e.Property(x => x.Id).HasColumnName("id"); e.Property(x => x.TenantId).HasColumnName("tenant_id");
            e.Property(x => x.CustomerId).HasColumnName("customer_id"); e.Property(x => x.Series).HasColumnName("series");
            e.Property(x => x.Number).HasColumnName("number"); e.Property(x => x.Currency).HasColumnName("currency");
            e.Property(x => x.Status).HasColumnName("status").HasConversion<string>();
            e.Property(x => x.IssueDate).HasColumnName("issue_date"); e.Property(x => x.DueDate).HasColumnName("due_date");
            e.Property(x => x.PaidAmount).HasColumnName("paid_amount"); e.Property(x => x.CancelReason).HasColumnName("cancel_reason");
            e.Property(x => x.Version).IsRowVersion();
            e.HasMany(x => x.Lines).WithOne().HasForeignKey("invoice_id").OnDelete(DeleteBehavior.Cascade);
            e.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
            e.HasQueryFilter(x => x.TenantId == CurrentTenant);
        });
        b.Entity<InvoiceLine>(e =>
        {
            e.ToTable("invoice_lines"); e.HasKey(x => x.Id); e.Ignore(x => x.Net); e.Ignore(x => x.Tax);
            e.Property(x => x.Id).HasColumnName("id"); e.Property(x => x.Description).HasColumnName("description");
            e.Property(x => x.Quantity).HasColumnName("quantity"); e.Property(x => x.UnitPrice).HasColumnName("unit_price");
            e.Property(x => x.DiscountPercent).HasColumnName("discount_percent"); e.Property(x => x.TaxPercent).HasColumnName("tax_percent");
        });
        b.Entity<Payment>(e =>
        {
            e.ToTable("payments"); e.HasKey(x => x.Id); e.Ignore(x => x.Events); e.Ignore(x => x.Unallocated);
            e.Property(x => x.Id).HasColumnName("id"); e.Property(x => x.TenantId).HasColumnName("tenant_id");
            e.Property(x => x.CustomerId).HasColumnName("customer_id"); e.Property(x => x.Amount).HasColumnName("amount");
            e.Property(x => x.Currency).HasColumnName("currency"); e.Property(x => x.Method).HasColumnName("method").HasConversion<string>();
            e.Property(x => x.Reference).HasColumnName("reference"); e.Property(x => x.ReceivedOn).HasColumnName("received_on");
            e.Property(x => x.Version).IsRowVersion();
            e.HasMany(x => x.Allocations).WithOne().HasForeignKey("payment_id").OnDelete(DeleteBehavior.Cascade);
            e.Navigation(x => x.Allocations).UsePropertyAccessMode(PropertyAccessMode.Field);
            e.HasQueryFilter(x => x.TenantId == CurrentTenant);
        });
        b.Entity<PaymentAllocation>(e =>
        {
            e.ToTable("payment_allocations"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id"); e.Property(x => x.InvoiceId).HasColumnName("invoice_id"); e.Property(x => x.Amount).HasColumnName("amount");
        });
        b.Entity<OutboxMessage>(e =>
        {
            e.ToTable("outbox_messages"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id"); e.Property(x => x.TenantId).HasColumnName("tenant_id");
            e.Property(x => x.EventType).HasColumnName("event_type"); e.Property(x => x.Payload).HasColumnName("payload").HasColumnType("jsonb");
            e.Property(x => x.Status).HasColumnName("status"); e.Property(x => x.Attempts).HasColumnName("attempts");
            e.Property(x => x.CreatedAt).HasColumnName("created_at"); e.Property(x => x.PublishedAt).HasColumnName("published_at");
        });
        b.Entity<AuditEntry>(e =>
        {
            e.ToTable("audit_log"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id"); e.Property(x => x.TenantId).HasColumnName("tenant_id");
            e.Property(x => x.EntityType).HasColumnName("entity_type"); e.Property(x => x.EntityId).HasColumnName("entity_id");
            e.Property(x => x.Action).HasColumnName("action"); e.Property(x => x.ActorId).HasColumnName("actor_id");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
        });
    }

    /// <summary>Domain events -> outbox and audit rows, in the same transaction as the state change.</summary>
    public override async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        foreach (var entry in ChangeTracker.Entries<AggregateRoot>().ToList())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
                Audit.Add(new AuditEntry { TenantId = entry.Entity.TenantId == Guid.Empty ? null : entry.Entity.TenantId, EntityType = entry.Entity.GetType().Name,
                    EntityId = entry.Entity.Id, Action = entry.State.ToString(), ActorId = scope.UserId });
            foreach (var ev in entry.Entity.Events)
                Outbox.Add(new OutboxMessage { TenantId = ev.TenantId, EventType = ev.GetType().Name, Payload = JsonSerializer.Serialize(ev, ev.GetType()) });
            entry.Entity.ClearEvents();
        }
        return await base.SaveChangesAsync(ct);
    }
}
