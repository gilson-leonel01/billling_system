namespace Billing.Domain.Common;

public sealed record DomainError(string Code, string Message)
{
    public bool IsNotFound => Code.EndsWith("_NOT_FOUND");
    public bool IsConflict => Code.EndsWith("_DUPLICATE") || Code is "INVALID_STATE" or "VERSION_CONFLICT";
}

/// <summary>Business outcome without exceptions.</summary>
public readonly record struct Result<T>
{
    public T? Value { get; }
    public DomainError? Error { get; }
    public bool IsOk => Error is null;
    private Result(T? v, DomainError? e) { Value = v; Error = e; }
    public static Result<T> Ok(T v) => new(v, null);
    public static Result<T> Fail(string code, string message) => new(default, new DomainError(code, message));
    public static Result<T> Fail(DomainError e) => new(default, e);
    public Result<R> Map<R>(Func<T, R> f) => IsOk ? Result<R>.Ok(f(Value!)) : Result<R>.Fail(Error!);
}

public abstract class AggregateRoot
{
    private readonly List<IDomainEvent> _events = new();
    public Guid Id { get; protected set; }
    public Guid TenantId { get; protected set; }
    public uint Version { get; protected set; }
    public IReadOnlyList<IDomainEvent> Events => _events;
    protected void Raise(IDomainEvent e) => _events.Add(e);
    public void ClearEvents() => _events.Clear();
}

public interface IDomainEvent
{
    Guid TenantId { get; }
    DateTimeOffset OccurredAt { get; }
}
