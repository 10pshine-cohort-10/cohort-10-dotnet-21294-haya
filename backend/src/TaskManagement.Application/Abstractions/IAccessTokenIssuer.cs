using TaskManagement.Application.Auth;
using TaskManagement.Domain.Entities;

namespace TaskManagement.Application.Abstractions;

/// <summary>Creates signed access tokens (JWT) for authenticated users.</summary>
public interface IAccessTokenIssuer
{
    AccessToken Issue(User user);
}
