using TaskManagement.Application.Auth;

namespace TaskManagement.UnitTests.Auth;

public class AuthValidatorsTests
{
    private const string StrongPassword = "Correct-Horse-Battery-9";

    private readonly RegisterRequestValidator _register = new();
    private readonly LoginRequestValidator _login = new();
    private readonly ChangePasswordRequestValidator _changePassword = new();

    [Fact]
    public void Register_AcceptsValidRequest()
    {
        var result = _register.Validate(new RegisterRequest("Haya Amir", "haya@example.com", "haya.amir", StrongPassword));

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("plainaddress")]
    [InlineData("a@b")]
    [InlineData("a @example.com")]
    [InlineData("Name <a@example.com>")]
    public void Register_RejectsInvalidEmails(string email)
    {
        var result = _register.Validate(new RegisterRequest("Name", email, "valid_name", StrongPassword));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(RegisterRequest.Email));
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("has space")]
    [InlineData("name@domain")]
    [InlineData("<script>")]
    [InlineData("name\n")]
    public void Register_RejectsInvalidUserNames(string userName)
    {
        var result = _register.Validate(new RegisterRequest("Name", "a@example.com", userName, StrongPassword));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(RegisterRequest.UserName));
    }

    [Fact]
    public void Register_RejectsTooLongUserName()
    {
        var result = _register.Validate(new RegisterRequest("Name", "a@example.com", new string('a', 51), StrongPassword));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(RegisterRequest.UserName));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Bad\u0000Name")]
    public void Register_RejectsInvalidFullNames(string fullName)
    {
        var result = _register.Validate(new RegisterRequest(fullName, "a@example.com", "valid_name", StrongPassword));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(RegisterRequest.FullName));
    }

    [Fact]
    public void Register_RejectsTooLongFullName()
    {
        var result = _register.Validate(new RegisterRequest(new string('a', 101), "a@example.com", "valid_name", StrongPassword));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(RegisterRequest.FullName));
    }

    [Theory]
    [InlineData("Short-1")]
    [InlineData("password1234")]
    [InlineData("PASSWORD1234")]
    [InlineData("abababababababab")]
    [InlineData("valid_name-Strong-9")]
    [InlineData("mailbox-Strong-Pass-9")]
    public void Register_RejectsWeakPasswords(string password)
    {
        var result = _register.Validate(new RegisterRequest("Name", "mailbox@example.com", "valid_name", password));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(RegisterRequest.Password));
    }

    [Fact]
    public void Register_RejectsTooLongPassword()
    {
        var password = "Aa1-" + new string('x', PasswordRules.MaxLength);

        var result = _register.Validate(new RegisterRequest("Name", "a@example.com", "valid_name", password));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(RegisterRequest.Password));
    }

    [Fact]
    public void Login_DoesNotApplyThePasswordPolicy()
    {
        // Existing accounts may have older passwords; the policy must not be revealed at login.
        var result = _login.Validate(new LoginRequest("someone", "short"));

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("", "password")]
    [InlineData("someone", "")]
    public void Login_RequiresBothFields(string login, string password)
    {
        Assert.False(_login.Validate(new LoginRequest(login, password)).IsValid);
    }

    [Fact]
    public void ChangePassword_RejectsSamePassword()
    {
        var result = _changePassword.Validate(new ChangePasswordRequest(StrongPassword, StrongPassword));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(ChangePasswordRequest.NewPassword));
    }

    [Fact]
    public void ChangePassword_AcceptsStrongNewPassword()
    {
        Assert.True(_changePassword.Validate(new ChangePasswordRequest("old-password", StrongPassword)).IsValid);
    }

    [Theory]
    [InlineData("my-haya-password", "haya", null, true)]
    [InlineData("my-HAYA-password", "haya", null, true)]
    [InlineData("contains-mailbox-1", null, "mailbox@example.com", true)]
    [InlineData("short-ab-name-123", "ab", null, false)]
    [InlineData("unrelated-phrase-1", "haya", "haya@example.com", false)]
    public void PasswordRules_DetectPersonalInfo(string password, string? userName, string? email, bool expected)
    {
        Assert.Equal(expected, PasswordRules.ContainsPersonalInfo(password, userName, email));
    }

    [Fact]
    public void AuthResult_FailureWithoutError_Throws()
    {
        Assert.Throws<ArgumentException>(() => AuthResult.Failure<bool>(AuthError.None));
    }
}
