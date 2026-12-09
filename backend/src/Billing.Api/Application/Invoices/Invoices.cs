using Billing.Application.Common;
using Billing.Domain.Aggregates;
using Billing.Domain.Common;
using Billing.Domain.ValueObjects;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Billing.Application.Invoices;

public sealed record LineInput(string Description, decimal Quantity, decimal UnitPrice, decimal DiscountPercent, decimal TaxPercent);
public sealed record LineDto(Guid Id, string Description, decimal Quantity, decimal UnitPrice, decimal DiscountPercent, decimal TaxPercent, decimal Net, decimal Tax);
public sealed record InvoiceDto(Guid Id, Guid CustomerId, string Series, string? Number, string Status, string Currency,
    DateOnly? IssueDate, DateOnly DueDate, decimal Net, decimal Tax, decimal Total, decimal Paid, decimal Outstanding,
    string? CancelReason, IReadOnlyList<LineDto> Lines);

public sealed record CreateInvoice(Guid CustomerId, string? Series, DateOnly DueDate, List<LineInput> Lines) : IRequest<Result<InvoiceDto>>;
public sealed record IssueInvoice(Guid Id) : IRequest<Result<InvoiceDto>>;
public sealed record CancelInvoice(Guid Id, string Reason) : IRequest<Result<InvoiceDto>>;
public sealed record GetInvoice(Guid Id) : IRequest<Result<InvoiceDto>>;
public sealed record ListInvoices(int Page, int Size, string? Status, Guid? CustomerId) : IRequest<Page<InvoiceDto>>;

public sealed class CreateInvoiceValidator : AbstractValidator<CreateInvoice>
{
    public CreateInvoiceValidator()
    {
        RuleFor(x => x.CustomerId).NotEmpty();
        RuleFor(x => x.Series).Matches("^[A-Z]{1,5}$").When(x => x.Series is not null);
        RuleFor(x => x.Lines).NotEmpty();
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.Description).NotEmpty().MaximumLength(500);
            l.RuleFor(x => x.Quantity).GreaterThan(0);
            l.RuleFor(x => x.UnitPrice).GreaterThanOrEqualTo(0);
            l.RuleFor(x => x.DiscountPercent).InclusiveBetween(0, 100);
            l.RuleFor(x => x.TaxPercent).InclusiveBetween(0, 100);
        });
    }
}

public sealed class CancelInvoiceValidator : AbstractValidator<CancelInvoice>
{
    public CancelInvoiceValidator() => RuleFor(x => x.Reason).NotEmpty().MinimumLength(3).MaximumLength(500);
}

public static class InvoiceMap
{
    public static InvoiceDto ToDto(this Invoice i) => new(i.Id, i.CustomerId, i.Series, i.Number, i.Status.ToString(), i.Currency,
        i.IssueDate, i.DueDate, i.Net.Amount, i.Tax.Amount, i.Total.Amount, i.PaidAmount, i.Outstanding.Amount, i.CancelReason,
        i.Lines.Select(l => new LineDto(l.Id, l.Description, l.Quantity, l.UnitPrice, l.DiscountPercent, l.TaxPercent, l.Net, l.Tax)).ToList());
}

public sealed class InvoiceHandlers(IAppDbContext db, ICurrentUser user, IInvoiceNumberAllocator numbers, ITransaction tx, TimeProvider clock) :
    IRequestHandler<CreateInvoice, Result<InvoiceDto>>, IRequestHandler<IssueInvoice, Result<InvoiceDto>>,
    IRequestHandler<CancelInvoice, Result<InvoiceDto>>, IRequestHandler<GetInvoice, Result<InvoiceDto>>,
    IRequestHandler<ListInvoices, Page<InvoiceDto>>
{
    private Task<Invoice?> Load(Guid id, CancellationToken ct) => db.Invoices.Include(i => i.Lines).FirstOrDefaultAsync(i => i.Id == id, ct);
    private static Result<InvoiceDto> NotFound() => Result<InvoiceDto>.Fail("INVOICE_NOT_FOUND", "Factura não encontrada");

    public async Task<Result<InvoiceDto>> Handle(CreateInvoice r, CancellationToken ct)
    {
        if (!await db.Customers.AnyAsync(c => c.Id == r.CustomerId && c.DeletedAt == null, ct))
            return Result<InvoiceDto>.Fail("CUSTOMER_NOT_FOUND", "Cliente não encontrado");
        var currency = await db.Tenants.Where(t => t.Id == user.TenantId).Select(t => t.Currency).FirstAsync(ct);
        var inv = Invoice.Draft(user.TenantId, r.CustomerId, r.Series ?? "FT", currency, r.DueDate,
            r.Lines.Select(l => new InvoiceLine(l.Description, l.Quantity, l.UnitPrice, l.DiscountPercent, l.TaxPercent)));
        db.Invoices.Add(inv);
        await db.SaveChangesAsync(ct);
        return Result<InvoiceDto>.Ok(inv.ToDto());
    }

    /// <summary>Number allocation and status change commit together, so numbering stays gapless.</summary>
    public Task<Result<InvoiceDto>> Handle(IssueInvoice r, CancellationToken ct) => tx.RunAsync(async () =>
    {
        var inv = await Load(r.Id, ct);
        if (inv is null) return NotFound();
        if (inv.Status != InvoiceStatus.Draft) return Result<InvoiceDto>.Fail("INVALID_STATE", "Só rascunhos podem ser emitidos");
        var now = clock.GetUtcNow();
        var seq = await numbers.NextAsync(user.TenantId, inv.Series, now.Year, ct);
        var res = inv.Issue(new InvoiceNumber(inv.Series, now.Year, seq), DateOnly.FromDateTime(now.UtcDateTime), now);
        if (!res.IsOk) return Result<InvoiceDto>.Fail(res.Error!);
        await db.SaveChangesAsync(ct);
        return Result<InvoiceDto>.Ok(inv.ToDto());
    }, x => x.IsOk, ct);

    public async Task<Result<InvoiceDto>> Handle(CancelInvoice r, CancellationToken ct)
    {
        var inv = await Load(r.Id, ct);
        if (inv is null) return NotFound();
        var res = inv.Cancel(r.Reason);
        if (!res.IsOk) return Result<InvoiceDto>.Fail(res.Error!);
        await db.SaveChangesAsync(ct);
        return Result<InvoiceDto>.Ok(inv.ToDto());
    }

    public async Task<Result<InvoiceDto>> Handle(GetInvoice r, CancellationToken ct)
    {
        var inv = await Load(r.Id, ct);
        return inv is null ? NotFound() : Result<InvoiceDto>.Ok(inv.ToDto());
    }

    public async Task<Page<InvoiceDto>> Handle(ListInvoices r, CancellationToken ct)
    {
        var q = db.Invoices.AsNoTracking().Include(i => i.Lines).AsQueryable();
        if (Enum.TryParse<InvoiceStatus>(r.Status, true, out var st)) q = q.Where(i => i.Status == st);
        if (r.CustomerId is { } cid) q = q.Where(i => i.CustomerId == cid);
        var page = await Page<Invoice>.From(q.OrderByDescending(i => i.DueDate), r.Page, r.Size, ct);
        return new Page<InvoiceDto>(page.Items.Select(i => i.ToDto()).ToList(), page.Meta);
    }
}
