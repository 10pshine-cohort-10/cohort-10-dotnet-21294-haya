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
