using Billing.Application.Common;
using Billing.Domain.Aggregates;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Billing.Application.Reports;

public sealed record RevenueRow(string Period, decimal Total, int Count);
public sealed record AgingRow(string Bucket, decimal Outstanding, int Count);
public sealed record TopCustomerRow(Guid CustomerId, string Name, decimal Total);

public sealed record RevenueReport(DateOnly From, DateOnly To) : IRequest<IReadOnlyList<RevenueRow>>;
public sealed record AgingReport : IRequest<IReadOnlyList<AgingRow>>;
public sealed record TopCustomersReport(int Limit) : IRequest<IReadOnlyList<TopCustomerRow>>;

public sealed class ReportHandlers(IAppDbContext db, TimeProvider clock) :
    IRequestHandler<RevenueReport, IReadOnlyList<RevenueRow>>, IRequestHandler<AgingReport, IReadOnlyList<AgingRow>>,
    IRequestHandler<TopCustomersReport, IReadOnlyList<TopCustomerRow>>
{
    private IQueryable<Invoice> Billed => db.Invoices.AsNoTracking().Include(i => i.Lines)
        .Where(i => i.Status != InvoiceStatus.Draft && i.Status != InvoiceStatus.Cancelled);

    public async Task<IReadOnlyList<RevenueRow>> Handle(RevenueReport r, CancellationToken ct)
    {
        var list = await Billed.Where(i => i.IssueDate >= r.From && i.IssueDate <= r.To).ToListAsync(ct);
        return list.GroupBy(i => $"{i.IssueDate!.Value:yyyy-MM}").OrderBy(g => g.Key)
            .Select(g => new RevenueRow(g.Key, g.Sum(i => i.Total.Amount), g.Count())).ToList();
    }

    public async Task<IReadOnlyList<AgingRow>> Handle(AgingReport r, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var list = (await Billed.ToListAsync(ct)).Where(i => i.Outstanding.Amount > 0);
        static string Bucket(int d) => d <= 0 ? "current" : d <= 30 ? "1-30" : d <= 60 ? "31-60" : d <= 90 ? "61-90" : "90+";
        return list.GroupBy(i => Bucket(today.DayNumber - i.DueDate.DayNumber))
            .Select(g => new AgingRow(g.Key, g.Sum(i => i.Outstanding.Amount), g.Count())).OrderBy(x => x.Bucket).ToList();
    }

    public async Task<IReadOnlyList<TopCustomerRow>> Handle(TopCustomersReport r, CancellationToken ct)
    {
        var invoices = await Billed.ToListAsync(ct);
        var names = await db.Customers.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        return invoices.GroupBy(i => i.CustomerId)
            .Select(g => new TopCustomerRow(g.Key, names.GetValueOrDefault(g.Key, "?"), g.Sum(i => i.Total.Amount)))
            .OrderByDescending(x => x.Total).Take(Math.Clamp(r.Limit, 1, 50)).ToList();
    }
}
