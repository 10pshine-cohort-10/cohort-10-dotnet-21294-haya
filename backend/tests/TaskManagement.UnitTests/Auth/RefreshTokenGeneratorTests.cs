using TaskManagement.Infrastructure.Security;

namespace TaskManagement.UnitTests.Auth;

public class RefreshTokenGeneratorTests
{
    [Fact]
    public void CreateToken_IsLongRandomAndUrlSafe()
    {
        var tokens = Enumerable.Range(0, 100).Select(_ => RefreshTokenGenerator.CreateToken()).ToList();

        Assert.Equal(100, tokens.Distinct().Count());
        Assert.All(tokens, t =>
        {
            Assert.True(t.Length >= 80);
            Assert.True(t.Length <= RefreshTokenGenerator.MaxTokenLength);
            Assert.DoesNotContain('+', t);
            Assert.DoesNotContain('/', t);
            Assert.DoesNotContain('=', t);
        });
    }

    [Fact]
    public void Hash_IsDeterministic_AndNeverTheTokenItself()
    {
        var token = RefreshTokenGenerator.CreateToken();

        var hash = RefreshTokenGenerator.Hash(token);

        Assert.Equal(hash, RefreshTokenGenerator.Hash(token));
        Assert.NotEqual(token, hash);
        Assert.Equal(64, hash.Length);
        Assert.NotEqual(hash, RefreshTokenGenerator.Hash(token + "x"));
    }
}
