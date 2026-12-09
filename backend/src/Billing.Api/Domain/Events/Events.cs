using Billing.Domain.Common;

namespace Billing.Domain.Events;

public sealed record InvoiceIssued(Guid TenantId, Guid InvoiceId, string Number, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record InvoiceOverdue(Guid TenantId, Guid InvoiceId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record PaymentReceived(Guid TenantId, Guid PaymentId, decimal Amount, DateTimeOffset OccurredAt) : IDomainEvent;
