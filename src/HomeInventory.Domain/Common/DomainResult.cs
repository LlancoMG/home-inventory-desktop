namespace HomeInventory.Domain.Common;

public sealed record DomainError(string Code, string Message);

public sealed class DomainResult<T>
{
    private DomainResult(T? value, DomainError? error)
    {
        Value = value;
        Error = error;
    }

    public bool IsSuccess => Error is null;

    public T? Value { get; }

    public DomainError? Error { get; }

    public static DomainResult<T> Success(T value) => new(value, null);

    public static DomainResult<T> Failure(string code, string message) => new(default, new DomainError(code, message));
}
