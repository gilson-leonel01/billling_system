using Billing.Domain.Aggregates;
using Billing.Domain.Common;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Billing.Application.Common;

/// <summary>Unit of work + query surface. Tenant filter is applied globally by the implementation.</summary>
public interface IAppDbContext
{
    DbSet<Tenant> Tenants { get; }
    DbSet<User> Users { get; }
    DbSet<Customer> Customers { get; }
    DbSet<Invoice> Invoices { get; }
    DbSet<Payment> Payments { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public interface ICurrentUser
{
    Guid TenantId { get; }
    Guid UserId { get; }
    string Role { get; }
}

public interface IInvoiceNumberAllocator
{
    /// <summary>Must run inside the caller's transaction; locks (tenant, series, year).</summary>
    Task<long> NextAsync(Guid tenantId, string series, int year, CancellationToken ct);
}

public interface ITransaction
{
    Task<T> RunAsync<T>(Func<Task<T>> work, Func<T, bool> commitWhen, CancellationToken ct);
}

public sealed record PageMeta(int Page, int Size, long TotalElements, int TotalPages);
public sealed record Page<T>(IReadOnlyList<T> Items, PageMeta Meta)
{
    public static async Task<Page<T>> From(IQueryable<T> q, int page, int size, CancellationToken ct)
    {
        page = Math.Max(page, 0); size = Math.Clamp(size, 1, 100);
        var total = await q.LongCountAsync(ct);
        var items = await q.Skip(page * size).Take(size).ToListAsync(ct);
        return new Page<T>(items, new PageMeta(page, size, total, (int)Math.Ceiling(total / (double)size)));
    }
}

/// <summary>FluentValidation in the pipeline; failures become a Result error, not an exception.</summary>
public sealed class ValidationBehaviour<TReq, TRes>(IEnumerable<IValidator<TReq>> validators) : IPipelineBehavior<TReq, TRes>
    where TReq : notnull
{
    public async Task<TRes> Handle(TReq request, RequestHandlerDelegate<TRes> next, CancellationToken ct)
    {
        var failures = new List<string>();
        foreach (var v in validators)
            failures.AddRange((await v.ValidateAsync(request, ct)).Errors.Select(e => $"{e.PropertyName}: {e.ErrorMessage}"));
        if (failures.Count == 0)
        {
            try { return await next(); }
            catch (ArgumentException ex) when (IsResult()) { return Fail(ex.Message); }
        }
        if (IsResult()) return Fail(string.Join("; ", failures));
        throw new ValidationException(string.Join("; ", failures));
    }

    private static bool IsResult() => typeof(TRes).IsGenericType && typeof(TRes).GetGenericTypeDefinition() == typeof(Result<>);
    private static TRes Fail(string msg)
    {
        var m = typeof(TRes).GetMethod("Fail", new[] { typeof(string), typeof(string) })!;
        return (TRes)m.Invoke(null, new object[] { "VALIDATION_FAILED", msg })!;
    }
}
