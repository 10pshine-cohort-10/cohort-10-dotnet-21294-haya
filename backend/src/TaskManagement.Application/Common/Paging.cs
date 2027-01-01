using FluentValidation;

namespace TaskManagement.Application.Common;

/// <summary>Paging limits shared by every list endpoint. The page size cap keeps queries and responses small.</summary>
public static class Paging
{
    public const int MaxPage = 10_000;
    public const int MaxPageSize = 100;

    internal static void AddPagingRules<T>(AbstractValidator<T> validator, Func<T, int> page, Func<T, int> pageSize)
    {
        validator.RuleFor(q => page(q))
            .InclusiveBetween(1, MaxPage)
            .WithMessage($"Page must be between 1 and {MaxPage}.")
            .OverridePropertyName("Page");

        validator.RuleFor(q => pageSize(q))
            .InclusiveBetween(1, MaxPageSize)
            .WithMessage($"Page size must be between 1 and {MaxPageSize}.")
            .OverridePropertyName("PageSize");
    }
}
