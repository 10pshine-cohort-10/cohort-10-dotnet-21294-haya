using FluentValidation;
using TaskManagement.Application.Auth;

namespace TaskManagement.Application.Users;

public sealed class UserListQueryValidator : AbstractValidator<UserListQuery>
{
    public UserListQueryValidator()
    {
        RuleFor(q => q.Page)
            .InclusiveBetween(1, UserListQuery.MaxPage)
            .WithMessage($"Page must be between 1 and {UserListQuery.MaxPage}.");

        RuleFor(q => q.PageSize)
            .InclusiveBetween(1, UserListQuery.MaxPageSize)
            .WithMessage($"Page size must be between 1 and {UserListQuery.MaxPageSize}.");

        RuleFor(q => q.Search)
            .MaximumLength(UserListQuery.MaxSearchLength)
            .WithMessage($"Search must be at most {UserListQuery.MaxSearchLength} characters.")
            .Must(AuthValidationRules.HasNoControlCharacters)
            .WithMessage("Search contains invalid characters.");
    }
}

public sealed class ChangeRoleRequestValidator : AbstractValidator<ChangeRoleRequest>
{
    public ChangeRoleRequestValidator()
    {
        // IsInEnum also blocks numeric values such as 5 that the JSON enum converter would otherwise accept.
        RuleFor(r => r.Role)
            .NotNull().WithMessage("Role is required.")
            .IsInEnum().WithMessage("Role must be 'User' or 'Admin'.");
    }
}
