using System.Globalization;
using Billing.Application.Common;
using Billing.Domain.Aggregates;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Billing.Application.Payments;

public sealed record StatementLine(int Line, DateOnly Date, decimal Amount, string Reference);
public sealed record Suggestion(StatementLine Statement, Guid? InvoiceId, string? InvoiceNumber, Guid? CustomerId, string Confidence);
public sealed record ImportResult(IReadOnlyList<Suggestion> Suggestions, IReadOnlyList<string> Errors);

/// <summary>CSV: date(yyyy-MM-dd);amount;reference — header optional.</summary>
public sealed record ImportStatement(string Csv) : IRequest<ImportResult>;

public sealed class ReconciliationHandler(IAppDbContext db) : IRequestHandler<ImportStatement, ImportResult>
{
    public async Task<ImportResult> Handle(ImportStatement r, CancellationToken ct)
    {
        var errors = new List<string>(); var lines = new List<StatementLine>();
        var rows = r.Csv.Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < rows.Length; i++)
        {
            var cols = rows[i].Split(';');
            if (i == 0 && cols[0].Trim().Equals("date", StringComparison.OrdinalIgnoreCase)) continue;
            if (cols.Length < 3 || !DateOnly.TryParseExact(cols[0].Trim(), "yyyy-MM-dd", out var d)
                || !decimal.TryParse(cols[1].Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var amt) || amt <= 0)
            { errors.Add($"Linha {i + 1}: formato inválido"); continue; }
            lines.Add(new StatementLine(i + 1, d, amt, cols[2].Trim()));
        }
        var open = await db.Invoices.AsNoTracking().Include(x => x.Lines)
            .Where(x => x.Status == InvoiceStatus.Issued || x.Status == InvoiceStatus.PartiallyPaid || x.Status == InvoiceStatus.Overdue)
            .ToListAsync(ct);
        var suggestions = lines.Select(l =>
        {
            var byRef = open.FirstOrDefault(x => x.Number != null && l.Reference.Contains(x.Number, StringComparison.OrdinalIgnoreCase));
            if (byRef is not null) return new Suggestion(l, byRef.Id, byRef.Number, byRef.CustomerId, "HIGH");
            var byAmount = open.Where(x => x.Outstanding.Amount == l.Amount).ToList();
            return byAmount.Count == 1
                ? new Suggestion(l, byAmount[0].Id, byAmount[0].Number, byAmount[0].CustomerId, "MEDIUM")
                : new Suggestion(l, null, null, null, "NONE");
        }).ToList();
        return new ImportResult(suggestions, errors);
    }
}
