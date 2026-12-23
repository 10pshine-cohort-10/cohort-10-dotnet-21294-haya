using TaskManagement.Application.Categories;
using TaskManagement.Application.Tasks;
using TaskManagement.Domain.Enums;

namespace TaskManagement.UnitTests.Tasks;

public class TaskValidatorsTests
{
    private const string ValidRowVersion = "AAAAAAAAB9E="; // 8 bytes

    private readonly CreateTaskRequestValidator _create = new();
    private readonly UpdateTaskRequestValidator _update = new();
    private readonly UpdateTaskStatusRequestValidator _status = new();
    private readonly TaskListQueryValidator _list = new();
    private readonly CategoryRequestValidator _category = new();

    [Fact]
    public void Create_AcceptsMinimalRequest() =>
        Assert.True(_create.Validate(new CreateTaskRequest("Title", null, null, null, null, null, null)).IsValid);

    [Theory]
    [InlineData("line 1\nline 2", true)]
    [InlineData("tab\tand\r\nbreaks", true)]
    [InlineData("bell\u0007", false)]
    [InlineData("nul\u0000", false)]
    public void Create_AllowsLineBreaksButNoOtherControlCharactersInDescription(string description, bool valid) =>
        Assert.Equal(valid, _create.Validate(new CreateTaskRequest("Title", description, null, null, null, null, null)).IsValid);

    [Fact]
    public void Create_RejectsUndefinedEnumValues()
    {
        var result = _create.Validate(new CreateTaskRequest("Title", null, (TaskItemStatus)9, (TaskPriority)9, null, null, null));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateTaskRequest.Status));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateTaskRequest.Priority));
    }

    [Theory]
    [InlineData(1999, false)]
    [InlineData(2000, true)]
    [InlineData(2100, true)]
    [InlineData(2101, false)]
    public void Create_LimitsDueDateToASaneRange(int year, bool valid)
    {
        var due = new DateTimeOffset(year, 6, 1, 0, 0, 0, TimeSpan.Zero);

        Assert.Equal(valid, _create.Validate(new CreateTaskRequest("Title", null, null, null, null, due, null)).IsValid);
    }

    [Theory]
    [InlineData(ValidRowVersion, true)]
    [InlineData("AAAA", false)]              // 3 bytes
    [InlineData("AAAAAAAAAAAAAAAA", false)]  // 12 bytes
    [InlineData("not base64!", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Update_RequiresAnEightByteRowVersion(string? rowVersion, bool valid)
    {
        var request = new UpdateTaskRequest(
            "Title", null, TaskItemStatus.Pending, TaskPriority.Low, null, null, null, rowVersion!);

        Assert.Equal(valid, _update.Validate(request).IsValid);
    }

    [Fact]
    public void Update_RequiresStatusAndPriority()
    {
        var result = _update.Validate(new UpdateTaskRequest("Title", null, null, null, null, null, null, ValidRowVersion));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(UpdateTaskRequest.Status));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(UpdateTaskRequest.Priority));
    }

    [Fact]
    public void Status_RequiresStatusAndRowVersion()
    {
        Assert.True(_status.Validate(new UpdateTaskStatusRequest(TaskItemStatus.Completed, ValidRowVersion)).IsValid);
        Assert.False(_status.Validate(new UpdateTaskStatusRequest(null, ValidRowVersion)).IsValid);
        Assert.False(_status.Validate(new UpdateTaskStatusRequest(TaskItemStatus.Completed, "x")).IsValid);
    }

    [Theory]
    [InlineData("title")]
    [InlineData("DUEDATE")]
    [InlineData("Priority")]
    [InlineData("status")]
    [InlineData("createdAt")]
    [InlineData("updatedat")]
    [InlineData(null)]
    public void List_AcceptsWhitelistedSortFields(string? sortBy) =>
        Assert.True(_list.Validate(new TaskListQuery { SortBy = sortBy }).IsValid);

    [Theory]
    [InlineData("id")]
    [InlineData("Title DESC; DROP TABLE Tasks")]
    [InlineData("createdById")]
    public void List_RejectsOtherSortFields(string sortBy) =>
        Assert.False(_list.Validate(new TaskListQuery { SortBy = sortBy }).IsValid);

    [Theory]
    [InlineData("asc", true)]
    [InlineData("DESC", true)]
    [InlineData("random", false)]
    public void List_ValidatesSortDirection(string sortDir, bool valid) =>
        Assert.Equal(valid, _list.Validate(new TaskListQuery { SortDir = sortDir }).IsValid);

    [Fact]
    public void List_RejectsDueRangeInTheWrongOrder()
    {
        var from = new DateTimeOffset(2027, 2, 1, 0, 0, 0, TimeSpan.Zero);

        Assert.False(_list.Validate(new TaskListQuery { DueFrom = from, DueTo = from.AddDays(-1) }).IsValid);
        Assert.True(_list.Validate(new TaskListQuery { DueFrom = from, DueTo = from }).IsValid);
    }

    [Theory]
    [InlineData("Work", true)]
    [InlineData("  Padded  ", true)]
    [InlineData("", false)]
    [InlineData("new\nline", false)]
    public void Category_ValidatesName(string name, bool valid) =>
        Assert.Equal(valid, _category.Validate(new CategoryRequest(name)).IsValid);

    [Fact]
    public void Category_RejectsNullName() =>
        Assert.False(_category.Validate(new CategoryRequest(null!)).IsValid);

    [Fact]
    public void TaskStats_TotalIsTheSum() =>
        Assert.Equal(6, new TaskStats(1, 2, 3).Total);
}
