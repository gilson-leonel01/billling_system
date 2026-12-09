using Billing.Domain.Common;
using Billing.Domain.Events;

namespace Billing.Domain.Aggregates;

public enum PaymentMethod { Transfer, Cash, Multicaixa, Reference }

public sealed class PaymentAllocation
{
    public Guid Id { get; private set; }
    public Guid InvoiceId { get; private set; }
    public decimal Amount { get; private set; }
    private PaymentAllocation() { }
    public PaymentAllocation(Guid invoiceId, decimal amount) { Id = Guid.NewGuid(); InvoiceId = invoiceId; Amount = amount; }
}

public sealed class Payment : AggregateRoot
{
    private readonly List<PaymentAllocation> _allocations = new();
    public Guid CustomerId { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = "AOA";
    public PaymentMethod Method { get; private set; }
    public string? Reference { get; private set; }
    public DateOnly ReceivedOn { get; private set; }
    public IReadOnlyList<PaymentAllocation> Allocations => _allocations;
    public decimal Unallocated => Amount - _allocations.Sum(a => a.Amount);
    private Payment() { }

    public static Payment Register(Guid tenantId, Guid customerId, decimal amount, string currency, PaymentMethod method, string? reference, DateOnly receivedOn, DateTimeOffset now)
    {
        if (amount <= 0) throw new ArgumentException("Amount must be positive");
        var p = new Payment { Id = Guid.NewGuid(), TenantId = tenantId, CustomerId = customerId, Amount = Math.Round(amount, 2), Currency = currency, Method = method, Reference = reference, ReceivedOn = receivedOn };
        p.Raise(new PaymentReceived(tenantId, p.Id, p.Amount, now));
        return p;
    }

    /// <summary>Allocates to an invoice of the same customer/currency; invoice enforces outstanding limit.</summary>
    public Result<decimal> Allocate(Invoice invoice, decimal amount)
    {
        if (invoice.CustomerId != CustomerId) return Result<decimal>.Fail("VALIDATION_FAILED", "Factura de outro cliente");
        if (invoice.Currency != Currency) return Result<decimal>.Fail("VALIDATION_FAILED", "Moeda diferente");
        if (amount > Unallocated) return Result<decimal>.Fail("VALIDATION_FAILED", "Valor excede o não alocado");
        var r = invoice.ApplyPayment(amount);
        if (!r.IsOk) return Result<decimal>.Fail(r.Error!);
        _allocations.Add(new PaymentAllocation(invoice.Id, amount));
        return Result<decimal>.Ok(Unallocated);
    }
}
