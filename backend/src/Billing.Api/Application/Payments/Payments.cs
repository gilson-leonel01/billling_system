using Billing.Application.Common;
using Billing.Domain.Aggregates;
using Billing.Domain.Common;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Billing.Application.Payments;

public sealed record AllocationInput(Guid InvoiceId, decimal Amount);
public sealed record PaymentDto(Guid Id, Guid CustomerId, decimal Amount, string Currency, string Method, string? Reference,
    DateOnly ReceivedOn, decimal Unallocated, IReadOnlyList<AllocationInput> Allocations);

public sealed record CreatePayment(Guid CustomerId, decimal Amount, string Method, string? Reference, DateOnly ReceivedOn, List<AllocationInput>? Allocations) : IRequest<Result<PaymentDto>>;
public sealed record AllocatePayment(Guid PaymentId, List<AllocationInput> Allocations) : IRequest<Result<PaymentDto>>;

public sealed class CreatePaymentValidator : AbstractValidator<CreatePayment>
{
    public CreatePaymentValidator()
    {
        RuleFor(x => x.CustomerId).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Method).Must(m => Enum.TryParse<PaymentMethod>(m, true, out _)).WithMessage("Método inválido");
        RuleForEach(x => x.Allocations).ChildRules(a => a.RuleFor(x => x.Amount).GreaterThan(0));
    }
}

public sealed class PaymentHandlers(IAppDbContext db, ICurrentUser user, ITransaction tx, TimeProvider clock) :
    IRequestHandler<CreatePayment, Result<PaymentDto>>, IRequestHandler<AllocatePayment, Result<PaymentDto>>
{
    private static PaymentDto ToDto(Payment p) => new(p.Id, p.CustomerId, p.Amount, p.Currency, p.Method.ToString(), p.Reference,
        p.ReceivedOn, p.Unallocated, p.Allocations.Select(a => new AllocationInput(a.InvoiceId, a.Amount)).ToList());

    private async Task<Result<PaymentDto>> AllocateAll(Payment p, IEnumerable<AllocationInput> allocations, CancellationToken ct)
    {
        foreach (var a in allocations)
        {
            var inv = await db.Invoices.Include(i => i.Lines).FirstOrDefaultAsync(i => i.Id == a.InvoiceId, ct);
            if (inv is null) return Result<PaymentDto>.Fail("INVOICE_NOT_FOUND", $"Factura não encontrada: {a.InvoiceId}");
            var r = p.Allocate(inv, a.Amount);
            if (!r.IsOk) return Result<PaymentDto>.Fail(r.Error!);
        }
        await db.SaveChangesAsync(ct);
        return Result<PaymentDto>.Ok(ToDto(p));
    }

    public Task<Result<PaymentDto>> Handle(CreatePayment r, CancellationToken ct) => tx.RunAsync(async () =>
    {
        if (!await db.Customers.AnyAsync(c => c.Id == r.CustomerId, ct)) return Result<PaymentDto>.Fail("CUSTOMER_NOT_FOUND", "Cliente não encontrado");
        var currency = await db.Tenants.Where(t => t.Id == user.TenantId).Select(t => t.Currency).FirstAsync(ct);
        var p = Payment.Register(user.TenantId, r.CustomerId, r.Amount, currency, Enum.Parse<PaymentMethod>(r.Method, true), r.Reference, r.ReceivedOn, clock.GetUtcNow());
        db.Payments.Add(p);
        return await AllocateAll(p, r.Allocations ?? new(), ct);
    }, x => x.IsOk, ct);

    public Task<Result<PaymentDto>> Handle(AllocatePayment r, CancellationToken ct) => tx.RunAsync(async () =>
    {
        var p = await db.Payments.Include(x => x.Allocations).FirstOrDefaultAsync(x => x.Id == r.PaymentId, ct);
        if (p is null) return Result<PaymentDto>.Fail("PAYMENT_NOT_FOUND", "Pagamento não encontrado");
        return await AllocateAll(p, r.Allocations, ct);
    }, x => x.IsOk, ct);
}
