using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using TaskManagement.Api.Security;

namespace TaskManagement.UnitTests.Security;

public class HttpCurrentUserTests
{
    [Fact]
    public void UserId_IsReadFromSubClaim()
    {
        var id = Guid.NewGuid();
        var currentUser = Create(new Claim("sub", id.ToString()));

        Assert.Equal(id, currentUser.UserId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-guid")]
    public void UserId_IsNull_WhenMissingOrInvalid(string? sub)
    {
        var currentUser = sub is null ? Create() : Create(new Claim("sub", sub));

        Assert.Null(currentUser.UserId);
    }

    [Fact]
    public void UserId_IsNull_OutsideARequest()
    {
        var currentUser = new HttpCurrentUser(new HttpContextAccessor());

        Assert.Null(currentUser.UserId);
    }

    private static HttpCurrentUser Create(params Claim[] claims)
    {
        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) };
        return new HttpCurrentUser(new HttpContextAccessor { HttpContext = httpContext });
    }
}
