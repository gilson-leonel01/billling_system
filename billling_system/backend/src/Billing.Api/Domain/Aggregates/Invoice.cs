using Billing.Domain.Common;
using Billing.Domain.Events;
using Billing.Domain.ValueObjects;

namespace Billing.Domain.Aggregates;

public enum InvoiceStatus { Draft, Issued, PartiallyPaid, Paid, Cancelled, Overdue }

public sealed class InvoiceLine
{
    public Guid Id { get; private set; }
    public string Description { get; private set; } = "";
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal DiscountPercent { get; private set; }
    public decimal TaxPercent { get; private set; }
    private InvoiceLine() { }

    public InvoiceLine(string description, decimal quantity, decimal unitPrice, decimal discountPercent, decimal taxPercent)
    {
        if (string.IsNullOrWhiteSpace(description)) throw new ArgumentException("Description required");
        if (quantity <= 0) throw new ArgumentException("Quantity must be positive");
        if (unitPrice < 0) throw new ArgumentException("Price cannot be negative");
        if (discountPercent is < 0 or > 100 || taxPercent is < 0 or > 100) throw new ArgumentException("Percent out of range");
        Id = Guid.NewGuid(); Description = description; Quantity = quantity; UnitPrice = unitPrice; DiscountPercent = discountPercent; TaxPercent = taxPercent;
    }

    // Rounding: each line net and tax rounded to 2dp (AwayFromZero); invoice total = sum of rounded lines.
    public decimal Net => Math.Round(Quantity * UnitPrice * (1 - DiscountPercent / 100m), 2, MidpointRounding.AwayFromZero);
    public decimal Tax => Math.Round(Net * TaxPercent / 100m, 2, MidpointRounding.AwayFromZero);
}

public sealed class Invoice : AggregateRoot
{
    private readonly List<InvoiceLine> _lines = new();
    public Guid CustomerId { get; private set; }
    public string Series { get; private set; } = "FT";
    public string? Number { get; private set; }
    public string Currency { get; private set; } = "AOA";
    public InvoiceStatus Status { get; private set; }
    public DateOnly? IssueDate { get; private set; }
    public DateOnly DueDate { get; private set; }
    public decimal PaidAmount { get; private set; }
    public string? CancelReason { get; private set; }
    public IReadOnlyList<InvoiceLine> Lines => _lines;
    private Invoice() { }

    public static Invoice Draft(Guid tenantId, Guid customerId, string series, string currency, DateOnly dueDate, IEnumerable<InvoiceLine> lines)
    {
        var inv = new Invoice { Id = Guid.NewGuid(), TenantId = tenantId, CustomerId = customerId, Series = series, Currency = currency, DueDate = dueDate, Status = InvoiceStatus.Draft };
        inv._lines.AddRange(lines);
        if (inv._lines.Count == 0) throw new ArgumentException("At least one line");
        return inv;
    }

    public Money Net => new(_lines.Sum(l => l.Net), Currency);
    public Money Tax => new(_lines.Sum(l => l.Tax), Currency);
    public Money Total => Net.Add(Tax);
    public Money Outstanding => Total.Subtract(new Money(PaidAmount, Currency));

    public Result<string> Issue(InvoiceNumber number, DateOnly today, DateTimeOffset now)
    {
        if (Status != InvoiceStatus.Draft) return Result<string>.Fail("INVALID_STATE", "Só rascunhos podem ser emitidos");
        if (DueDate < today) return Result<string>.Fail("VALIDATION_FAILED", "Data de vencimento anterior à emissão");
        Number = number.ToString(); IssueDate = today; Status = InvoiceStatus.Issued;
        Raise(new InvoiceIssued(TenantId, Id, Number, now));
        return Result<string>.Ok(Number);
    }

    public Result<InvoiceStatus> Cancel(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 3) return Result<InvoiceStatus>.Fail("VALIDATION_FAILED", "Motivo obrigatório");
        if (Status is InvoiceStatus.Cancelled or InvoiceStatus.Paid or InvoiceStatus.PartiallyPaid)
            return Result<InvoiceStatus>.Fail("INVALID_STATE", "Factura não pode ser anulada neste estado");
        Status = InvoiceStatus.Cancelled; CancelReason = reason.Trim();
        return Result<InvoiceStatus>.Ok(Status);
    }

    public Result<InvoiceStatus> ApplyPayment(decimal amount)
    {
        if (Status is not (InvoiceStatus.Issued or InvoiceStatus.PartiallyPaid or InvoiceStatus.Overdue))
            return Result<InvoiceStatus>.Fail("INVALID_STATE", "Factura não aceita pagamentos");
        if (amount <= 0 || amount > Outstanding.Amount) return Result<InvoiceStatus>.Fail("VALIDATION_FAILED", "Valor alocado inválido");
        PaidAmount += amount;
        Status = Outstanding.Amount == 0 ? InvoiceStatus.Paid : InvoiceStatus.PartiallyPaid;
        return Result<InvoiceStatus>.Ok(Status);
    }

    public bool MarkOverdue(DateOnly today, DateTimeOffset now)
    {
        if (Status is not (InvoiceStatus.Issued or InvoiceStatus.PartiallyPaid) || DueDate >= today) return false;
        Status = InvoiceStatus.Overdue;
        Raise(new InvoiceOverdue(TenantId, Id, now));
        return true;
    }
}
