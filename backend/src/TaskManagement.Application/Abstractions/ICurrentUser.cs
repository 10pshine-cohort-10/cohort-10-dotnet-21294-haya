namespace TaskManagement.Application.Abstractions;

/// <summary>The user making the current request (null for anonymous requests and background work).</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }
}
