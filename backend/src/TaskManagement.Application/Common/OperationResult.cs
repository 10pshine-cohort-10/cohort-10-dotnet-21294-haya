namespace TaskManagement.Application.Common;

/// <summary>Expected, non-exceptional failures of a business operation. The API maps each one to a status code.</summary>
public enum OperationError
{
    None = 0,

    /// <summary>The item does not exist, is deleted, or the caller is not allowed to see it (404).</summary>
    NotFound,

    /// <summary>The caller can see the item but is not allowed to do this (403).</summary>
    Forbidden,

    /// <summary>The item was changed by someone else since the caller loaded it (409).</summary>
    ConcurrencyConflict,

    /// <summary>The operation conflicts with existing data, e.g. a duplicate name or an item still in use (409).</summary>
    Conflict,

    /// <summary>The chosen category does not exist (400).</summary>
    InvalidCategory,

    /// <summary>The chosen assignee does not exist (400).</summary>
    InvalidAssignee,
}

/// <summary>Either a value or an <see cref="OperationError"/>.</summary>
public sealed class OperationResult<T>
{
    internal OperationResult(T? value, OperationError error)
    {
        Value = value;
        Error = error;
    }

    public T? Value { get; }

    public OperationError Error { get; }

    public bool Succeeded => Error == OperationError.None;
}

public static class OperationResult
{
    public static OperationResult<T> Success<T>(T value) => new(value, OperationError.None);

    public static OperationResult<T> Failure<T>(OperationError error) =>
        error == OperationError.None
            ? throw new ArgumentException("A failure needs an error.", nameof(error))
            : new OperationResult<T>(default, error);
}
