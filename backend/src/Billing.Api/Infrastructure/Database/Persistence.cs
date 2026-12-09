using Billing.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Database;

public sealed class InvoiceNumberAllocator(AppDbContext db) : IInvoiceNumberAllocator
{
    public async Task<long> NextAsync(Guid tenantId, string series, int year, CancellationToken ct)
    {
        // Upsert + row lock: concurrent issuers for the same series serialise here; rollback releases the number.
        var rows = await db.Database.SqlQuery<long>($"""
            INSERT INTO invoice_series(tenant_id, series, year, last_number) VALUES ({tenantId}, {series}, {year}, 1)
            ON CONFLICT (tenant_id, series, year) DO UPDATE SET last_number = invoice_series.last_number + 1
            RETURNING last_number AS "Value"
            """).ToListAsync(ct);
        return rows.Single();
    }
}

public sealed class EfTransaction(AppDbContext db) : ITransaction
{
    public async Task<T> RunAsync<T>(Func<Task<T>> work, Func<T, bool> commitWhen, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null) return await work();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var result = await work();
            if (commitWhen(result)) await tx.CommitAsync(ct); else await tx.RollbackAsync(ct);
            return result;
        }
        catch (DbUpdateConcurrencyException) { await tx.RollbackAsync(ct); throw; }
    }
}
