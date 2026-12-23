using FluentValidation;
using TaskManagement.Application.Auth;
using TaskManagement.Application.Common;
using TaskManagement.Domain.Entities;

namespace TaskManagement.Application.Tasks;

internal static class TaskValidationRules
{
    public const int RowVersionBytes = 8;

    public static readonly DateTimeOffset MinDueDate = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset MaxDueDate = new(2100, 12, 31, 23, 59, 59, TimeSpan.Zero);

    /// <summary>Descriptions may contain line breaks and tabs, but no other control characters.</summary>
    public static bool IsSafeMultilineText(string? value) =>
        value is null || !value.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t'));

    /// <summary>A SQL Server rowversion is 8 bytes, sent as Base64.</summary>
    public static bool IsRowVersion(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 16)
        {
            return false;
        }

        Span<byte> buffer = stackalloc byte[12];
        return Convert.TryFromBase64String(value, buffer, out var written) && written == RowVersionBytes;
    }

    public static bool IsInDueDateRange(DateTimeOffset? value) =>
        value is null || (value >= MinDueDate && value <= MaxDueDate);

    public static void TaskFields<T>(
        AbstractValidator<T> validator,
        Func<T, string> title,
        Func<T, string?> description,
        Func<T, DateTimeOffset?> dueDate,
        Func<T, Guid?> categoryId,
        Func<T, Guid?> assignedToId)
    {
        validator.RuleFor(r => title(r))
            .Cascade(CascadeMode.Stop)
            .Must(t => !string.IsNullOrWhiteSpace(t)).WithMessage("Title is required.")
            .Must(t => t.Trim().Length <= TaskItem.TitleMaxLength)
            .WithMessage($"Title must be at most {TaskItem.TitleMaxLength} characters.")
            .Must(AuthValidationRules.HasNoControlCharacters).WithMessage("Title contains invalid characters.")
            .OverridePropertyName("Title");

        validator.RuleFor(r => description(r))
            .Must(d => d is null || d.Trim().Length <= TaskItem.DescriptionMaxLength)
            .WithMessage($"Description must be at most {TaskItem.DescriptionMaxLength} characters.")
            .Must(IsSafeMultilineText).WithMessage("Description contains invalid characters.")
            .OverridePropertyName("Description");

        validator.RuleFor(r => dueDate(r))
            .Must(IsInDueDateRange)
            .WithMessage($"Due date must be between {MinDueDate:yyyy-MM-dd} and {MaxDueDate:yyyy-MM-dd}.")
            .OverridePropertyName("DueDate");

        validator.RuleFor(r => categoryId(r))
            .NotEqual(Guid.Empty).WithMessage("Category id is not valid.")
            .OverridePropertyName("CategoryId");

        validator.RuleFor(r => assignedToId(r))
            .NotEqual(Guid.Empty).WithMessage("Assignee id is not valid.")
            .OverridePropertyName("AssignedToId");
    }
}

public sealed class CreateTaskRequestValidator : AbstractValidator<CreateTaskRequest>
{
    public CreateTaskRequestValidator()
    {
        TaskValidationRules.TaskFields(this, r => r.Title, r => r.Description, r => r.DueDate, r => r.CategoryId, r => r.AssignedToId);

        // IsInEnum also blocks numeric values such as 7 that the JSON enum converter would accept.
        RuleFor(r => r.Status).IsInEnum().WithMessage("Status must be Pending, InProgress or Completed.");
        RuleFor(r => r.Priority).IsInEnum().WithMessage("Priority must be Low, Medium or High.");
    }
}

public sealed class UpdateTaskRequestValidator : AbstractValidator<UpdateTaskRequest>
{
    public UpdateTaskRequestValidator()
    {
        TaskValidationRules.TaskFields(this, r => r.Title, r => r.Description, r => r.DueDate, r => r.CategoryId, r => r.AssignedToId);

        RuleFor(r => r.Status)
            .NotNull().WithMessage("Status is required.")
            .IsInEnum().WithMessage("Status must be Pending, InProgress or Completed.");
        RuleFor(r => r.Priority)
            .NotNull().WithMessage("Priority is required.")
            .IsInEnum().WithMessage("Priority must be Low, Medium or High.");
        RuleFor(r => r.RowVersion)
            .Must(TaskValidationRules.IsRowVersion).WithMessage("RowVersion is required and must be the value from the task.");
    }
}

public sealed class UpdateTaskStatusRequestValidator : AbstractValidator<UpdateTaskStatusRequest>
{
    public UpdateTaskStatusRequestValidator()
    {
        RuleFor(r => r.Status)
            .NotNull().WithMessage("Status is required.")
            .IsInEnum().WithMessage("Status must be Pending, InProgress or Completed.");
        RuleFor(r => r.RowVersion)
            .Must(TaskValidationRules.IsRowVersion).WithMessage("RowVersion is required and must be the value from the task.");
    }
}

public sealed class TaskListQueryValidator : AbstractValidator<TaskListQuery>
{
    public TaskListQueryValidator()
    {
        Paging.AddPagingRules(this, q => q.Page, q => q.PageSize);

        RuleFor(q => q.Search)
            .MaximumLength(TaskListQuery.MaxSearchLength)
            .WithMessage($"Search must be at most {TaskListQuery.MaxSearchLength} characters.")
            .Must(AuthValidationRules.HasNoControlCharacters).WithMessage("Search contains invalid characters.");

        RuleFor(q => q.Status).IsInEnum();
        RuleFor(q => q.Priority).IsInEnum();

        RuleFor(q => q.SortBy)
            .Must(TaskSortFields.IsKnown)
            .WithMessage($"SortBy must be one of: {string.Join(", ", TaskSortFields.All)}.");

        RuleFor(q => q.SortDir)
            .Must(d => d is null
                || d.Equals(TaskListQuery.Ascending, StringComparison.OrdinalIgnoreCase)
                || d.Equals(TaskListQuery.Descending, StringComparison.OrdinalIgnoreCase))
            .WithMessage("SortDir must be 'asc' or 'desc'.");

        RuleFor(q => q.DueTo)
            .Must((q, dueTo) => q.DueFrom is null || dueTo is null || q.DueFrom <= dueTo)
            .WithMessage("DueTo must not be before DueFrom.");
    }
}
