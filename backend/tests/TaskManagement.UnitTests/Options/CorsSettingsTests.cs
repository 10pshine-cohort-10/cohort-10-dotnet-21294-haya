using System.ComponentModel.DataAnnotations;
using TaskManagement.Api.Options;

namespace TaskManagement.UnitTests.Options;

public class CorsSettingsTests
{
    [Theory]
    [InlineData("http://localhost:5173")]
    [InlineData("https://app.example.com")]
    [InlineData("https://app.example.com:8443")]
    public void IsValidOrigin_AcceptsAbsoluteHttpOrigins(string origin)
    {
        Assert.True(CorsSettings.IsValidOrigin(origin));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("*")]
    [InlineData("https://*.example.com")]
    [InlineData("https://app.example.com/")]
    [InlineData("https://app.example.com/path")]
    [InlineData("https://app.example.com?x=1")]
    [InlineData("ftp://app.example.com")]
    [InlineData("app.example.com")]
    [InlineData("https://app.example.com:443")]
    [InlineData("http://localhost:80")]
    [InlineData("https://alice@app.example.com")]
    public void IsValidOrigin_RejectsWildcardsPathsAndInvalidValues(string? origin)
    {
        Assert.False(CorsSettings.IsValidOrigin(origin));
    }

    [Fact]
    public void Validate_FailsWhenNoOriginConfigured()
    {
        var settings = new CorsSettings();

        var results = Validate(settings);

        Assert.Single(results);
    }

    [Fact]
    public void Validate_FailsWhenOriginListIsNull()
    {
        var settings = new CorsSettings { AllowedOrigins = null! };

        var results = Validate(settings);

        Assert.Single(results);
    }

    [Fact]
    public void Validate_ReportsEveryInvalidOrigin()
    {
        var settings = new CorsSettings { AllowedOrigins = ["https://ok.example.com", "*", "https://bad.example.com/x"] };

        var results = Validate(settings);

        Assert.Equal(2, results.Count);
    }

    [Fact]
    public void Validate_SucceedsForValidOrigins()
    {
        var settings = new CorsSettings { AllowedOrigins = ["http://localhost:5173"] };

        Assert.Empty(Validate(settings));
    }

    private static List<ValidationResult> Validate(CorsSettings settings)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(settings, new ValidationContext(settings), results, validateAllProperties: true);
        return results;
    }
}
