using TaskManagement.Application.Common;
using TaskManagement.Application.Users;
using TaskManagement.Domain.Enums;

namespace TaskManagement.UnitTests.Users;

public class UserValidatorsTests
{
    private readonly UserListQueryValidator _listValidator = new();
    private readonly ChangeRoleRequestValidator _roleValidator = new();

    [Fact]
    public void ListQuery_DefaultsAreValid() =>
        Assert.True(_listValidator.Validate(new UserListQuery()).IsValid);

    [Theory]
    [InlineData(1, 1)]
    [InlineData(10_000, 100)]
    public void ListQuery_AcceptsBoundaryValues(int page, int pageSize) =>
        Assert.True(_listValidator.Validate(new UserListQuery { Page = page, PageSize = pageSize }).IsValid);

    [Theory]
    [InlineData(0, 20, nameof(UserListQuery.Page))]
    [InlineData(-1, 20, nameof(UserListQuery.Page))]
    [InlineData(10_001, 20, nameof(UserListQuery.Page))]
    [InlineData(1, 0, nameof(UserListQuery.PageSize))]
    [InlineData(1, 101, nameof(UserListQuery.PageSize))]
    public void ListQuery_RejectsOutOfRangePaging(int page, int pageSize, string property)
    {
        var result = _listValidator.Validate(new UserListQuery { Page = page, PageSize = pageSize });

        Assert.Contains(result.Errors, e => e.PropertyName == property);
    }

    [Theory]
    [InlineData("a\u0000b")]
    [InlineData("line\nbreak")]
    public void ListQuery_RejectsControlCharactersInSearch(string search) =>
        Assert.False(_listValidator.Validate(new UserListQuery { Search = search }).IsValid);

    [Fact]
    public void ListQuery_RejectsTooLongSearch()
    {
        Assert.True(_listValidator.Validate(new UserListQuery { Search = new string('a', 100) }).IsValid);
        Assert.False(_listValidator.Validate(new UserListQuery { Search = new string('a', 101) }).IsValid);
    }

    [Theory]
    [InlineData(UserRole.User)]
    [InlineData(UserRole.Admin)]
    public void ChangeRole_AcceptsKnownRoles(UserRole role) =>
        Assert.True(_roleValidator.Validate(new ChangeRoleRequest(role)).IsValid);

    [Fact]
    public void ChangeRole_RejectsMissingRole() =>
        Assert.False(_roleValidator.Validate(new ChangeRoleRequest(null)).IsValid);

    [Fact]
    public void ChangeRole_RejectsUndefinedEnumValue() =>
        Assert.False(_roleValidator.Validate(new ChangeRoleRequest((UserRole)5)).IsValid);

    [Theory]
    [InlineData(0, 20, 0)]
    [InlineData(1, 20, 1)]
    [InlineData(20, 20, 1)]
    [InlineData(21, 20, 2)]
    public void PagedResult_CalculatesTotalPages(int totalCount, int pageSize, int expectedPages) =>
        Assert.Equal(expectedPages, new PagedResult<int>([], 1, pageSize, totalCount).TotalPages);
}
