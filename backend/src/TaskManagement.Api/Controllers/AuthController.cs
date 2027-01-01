using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TaskManagement.Api.Extensions;
using TaskManagement.Api.Options;
using TaskManagement.Api.Security;
using TaskManagement.Application.Abstractions;
using TaskManagement.Application.Auth;

namespace TaskManagement.Api.Controllers;

/// <summary>
/// Registration, login, token refresh, logout and password change.
/// Endpoints that check a password use the strict "auth" rate limit (brute-force protection).
/// Refresh and logout use the global limit: their 512-bit tokens cannot be guessed, and a strict limit
/// would break normal use with several open tabs.
/// </summary>
[ApiController]
[Route("api/v1/auth")]
[Produces("application/json")]
public sealed class AuthController(IAuthService authService) : ControllerBase
{
    /// <summary>One message for every login failure, so attackers cannot tell which part was wrong.</summary>
    public const string InvalidCredentialsMessage =
        "Invalid user name/e-mail or password, or the account is temporarily locked.";

    public const string InvalidSessionMessage = "Your session has expired. Please log in again.";

    private readonly IAuthService _authService = authService ?? throw new ArgumentNullException(nameof(authService));

    [HttpPost("register")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [AllowAnonymous]
    [ProducesResponseType<UserProfile>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register(
        RegisterRequest request,
        [FromServices] IValidator<RegisterRequest> validator,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(validator);

        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        var result = await _authService.RegisterAsync(request, cancellationToken);
        if (!result.Succeeded)
        {
            return Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "An account with this e-mail or user name already exists.");
        }

        return StatusCode(StatusCodes.Status201Created, result.Value);
    }

    [HttpPost("login")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [AllowAnonymous]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login(
        LoginRequest request,
        [FromServices] IValidator<LoginRequest> validator,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(validator);

        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        var result = await _authService.LoginAsync(request, HttpContext.GetClientIp(), cancellationToken);
        if (!result.Succeeded)
        {
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: InvalidCredentialsMessage);
        }

        return SessionResponse(result.Value!);
    }

    /// <summary>Exchanges the refresh token cookie for a new access token and a new (rotated) refresh token.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Refresh(CancellationToken cancellationToken)
    {
        if (!RefreshTokenCookie.HasCsrfHeader(Request))
        {
            return MissingCsrfHeader();
        }

        var refreshToken = RefreshTokenCookie.Read(Request);
        if (refreshToken is null)
        {
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: InvalidSessionMessage);
        }

        var result = await _authService.RefreshAsync(refreshToken, HttpContext.GetClientIp(), cancellationToken);
        if (!result.Succeeded)
        {
            RefreshTokenCookie.Delete(Response);
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: InvalidSessionMessage);
        }

        return SessionResponse(result.Value!);
    }

    /// <summary>Ends the current session. Works even when the access token has already expired.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        if (!RefreshTokenCookie.HasCsrfHeader(Request))
        {
            return MissingCsrfHeader();
        }

        await _authService.LogoutAsync(RefreshTokenCookie.Read(Request), cancellationToken);
        RefreshTokenCookie.Delete(Response);
        return NoContent();
    }

    /// <summary>Changes the password of the logged-in user and logs out every session.</summary>
    [HttpPost("change-password")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ChangePassword(
        ChangePasswordRequest request,
        [FromServices] IValidator<ChangePasswordRequest> validator,
        [FromServices] ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unauthorized();
        }

        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        var result = await _authService.ChangePasswordAsync(userId, request, cancellationToken);
        switch (result.Error)
        {
            case AuthError.None:
                // Only clear the browser's refresh cookie if it belongs to this user. Another account may have
                // signed in later in the same browser; its cookie (and session) must not be touched.
                if (await _authService.IsRefreshTokenOwnedByAsync(RefreshTokenCookie.Read(Request), userId, cancellationToken))
                {
                    RefreshTokenCookie.Delete(Response);
                }

                return NoContent();
            case AuthError.IncorrectCurrentPassword:
                return FieldError("currentPassword", "Current password is incorrect.");
            case AuthError.PasswordContainsPersonalInfo:
                return FieldError("newPassword", "Password must not contain your user name or e-mail.");
            default:
                return Unauthorized();
        }
    }

    private OkObjectResult SessionResponse(AuthSession session)
    {
        RefreshTokenCookie.Append(Response, session.RefreshToken, session.RefreshTokenExpiresAt);
        return Ok(new AuthResponse(
            session.AccessToken.Token,
            AuthResponse.BearerTokenType,
            session.AccessToken.ExpiresAt,
            session.User));
    }

    private ObjectResult MissingCsrfHeader() =>
        Problem(
            statusCode: StatusCodes.Status403Forbidden,
            title: $"The {RefreshTokenCookie.CsrfHeaderName} header is required.");

    private ActionResult FieldError(string field, string message)
    {
        ModelState.AddModelError(field, message);
        return ValidationProblem(ModelState);
    }

    private ActionResult ValidationFailed(ValidationResult validation)
    {
        foreach (var error in validation.Errors)
        {
            ModelState.AddModelError(ToCamelCase(error.PropertyName), error.ErrorMessage);
        }

        return ValidationProblem(ModelState);
    }

    private static string ToCamelCase(string name) =>
        string.IsNullOrEmpty(name) ? name : char.ToLowerInvariant(name[0]) + name[1..];
}

/// <summary>Body returned by login and refresh. The refresh token is only ever sent as an HttpOnly cookie.</summary>
public sealed record AuthResponse(string AccessToken, string TokenType, DateTimeOffset ExpiresAt, UserProfile User)
{
    public const string BearerTokenType = "Bearer";
}
