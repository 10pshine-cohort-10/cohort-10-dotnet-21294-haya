using System.ComponentModel.DataAnnotations;
using TaskManagement.Infrastructure.Options;

namespace TaskManagement.UnitTests.Persistence;

public class SeedAdminSettingsTests
{
    [Fact]
    public void EmptySettings_AreValid_AndNotConfigured()
    {
        var settings = new SeedAdminSettings();

        Assert.Empty(Validate(settings));
        Assert.False(settings.IsConfigured);
    }

    [Fact]
    public void CompleteSettings_AreValid()
    {
        var settings = new SeedAdminSettings { Email = "admin@example.test", UserName = "admin", Password = "long-enough-pass" };

        Assert.Empty(Validate(settings));
        Assert.True(settings.IsConfigured);
    }

    [Fact]
    public void HalfFilledSettings_AreInvalid()
    {
        var settings = new SeedAdminSettings { Email = "admin@example.test" };

        Assert.NotEmpty(Validate(settings));
    }

    [Theory]
    [InlineData("not-an-email", "admin", "long-enough-pass")]
    [InlineData("admin@example.test", "admin", "short")]
    public void InvalidValues_AreRejected_WithoutEchoingThePassword(string email, string userName, string password)
    {
        var settings = new SeedAdminSettings { Email = email, UserName = userName, Password = password };

        var results = Validate(settings);

        Assert.NotEmpty(results);
        Assert.DoesNotContain(results, r => r.ErrorMessage!.Contains(password, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("alice@example.test")] // would look like another account's e-mail
    [InlineData("ab")]                 // too short
    [InlineData("has space")]
    public void InvalidUserNames_AreRejected(string userName)
    {
        var settings = new SeedAdminSettings { Email = "admin@example.test", UserName = userName, Password = "long-enough-pass" };

        Assert.Contains(Validate(settings), r => r.MemberNames.Contains(nameof(SeedAdminSettings.UserName)));
    }

    [Fact]
    public void PasswordLongerThanTheLoginLimit_IsRejected()
    {
        var password = new string('x', 129);
        var settings = new SeedAdminSettings { Email = "admin@example.test", UserName = "admin", Password = password };

        var results = Validate(settings);

        Assert.Contains(results, r => r.MemberNames.Contains(nameof(SeedAdminSettings.Password)));
        Assert.DoesNotContain(results, r => r.ErrorMessage!.Contains(password, StringComparison.Ordinal));
    }

    [Fact]
    public void TooLongFullName_IsRejected()
    {
        var settings = new SeedAdminSettings
        {
            FullName = new string('A', 101),
            Email = "admin@example.test",
            UserName = "admin",
            Password = "long-enough-pass",
        };

        Assert.Contains(Validate(settings), r => r.MemberNames.Contains(nameof(SeedAdminSettings.FullName)));
    }

    private static List<ValidationResult> Validate(SeedAdminSettings settings) =>
        [.. settings.Validate(new ValidationContext(settings))];
}
