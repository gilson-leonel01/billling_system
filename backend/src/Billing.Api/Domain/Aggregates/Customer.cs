using Billing.Domain.Common;
using Billing.Domain.ValueObjects;

namespace Billing.Domain.Aggregates;

public sealed class Customer : AggregateRoot
{
    public string Name { get; private set; } = "";
    public TaxId TaxId { get; private set; } = null!;
    public Email? Email { get; private set; }
    public string? Phone { get; private set; }
    public Address Address { get; private set; } = null!;
    public DateTimeOffset? DeletedAt { get; private set; }
    private Customer() { }

    public static Customer Create(Guid tenantId, string name, TaxId taxId, Email? email, string? phone, Address address)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Name required");
        return new Customer { Id = Guid.NewGuid(), TenantId = tenantId, Name = name.Trim(), TaxId = taxId, Email = email, Phone = phone, Address = address.Validate() };
    }

    public void Update(string name, Email? email, string? phone, Address address)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Name required");
        Name = name.Trim(); Email = email; Phone = phone; Address = address.Validate();
    }

    public void Delete(DateTimeOffset now) => DeletedAt = now;
}
