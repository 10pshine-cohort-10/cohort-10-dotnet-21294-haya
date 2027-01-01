using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TaskManagement.IntegrationTests.Infrastructure;

/// <summary>Endpoints that exist only in the integration test host.</summary>
[ApiController]
[AllowAnonymous]
[Route("test")]
public sealed class TestOnlyController : ControllerBase
{
    public const string SecretExceptionMessage = "Internal detail: Password=super-secret";

    [HttpGet("ping")]
    public IActionResult Ping() => Ok(new { status = "pong" });

    [HttpGet("throw")]
    public IActionResult Throw() => throw new InvalidOperationException(SecretExceptionMessage);
}

/// <summary>Protected test endpoint: no [AllowAnonymous], so the authenticated-user fallback policy applies.</summary>
[ApiController]
[Route("test/secure")]
public sealed class TestSecureController : ControllerBase
{
    [HttpGet("me")]
    public IActionResult Me() => Ok(new
    {
        userId = User.FindFirst("sub")?.Value,
        role = User.FindFirst("role")?.Value,
        isAdmin = User.IsInRole("Admin"),
    });
}
