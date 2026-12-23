using FluentValidation;
using TaskManagement.Application.Auth;
using TaskManagement.Application.Common;
using TaskManagement.Domain.Entities;

namespace TaskManagement.Application.Categories;

public sealed record CategoryDto(Guid Id, string Name);

/// <summary>Body of POST and PUT /categories.</summary>
public sealed record CategoryRequest(string Name);

public interface ICategoryService
{
    /// <summary>All active categories, sorted by name.</summary>
    Task<IReadOnlyList<CategoryDto>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Fails with <see cref="OperationError.Conflict"/> when an active category already has the name.</summary>
    Task<OperationResult<CategoryDto>> CreateAsync(CategoryRequest request, CancellationToken cancellationToken);

    Task<OperationResult<CategoryDto>> UpdateAsync(Guid id, CategoryRequest request, CancellationToken cancellationToken);

    /// <summary>Soft delete. Fails with <see cref="OperationError.Conflict"/> while active tasks still use it.</summary>
    Task<OperationResult<bool>> DeleteAsync(Guid id, CancellationToken cancellationToken);
}

public sealed class CategoryRequestValidator : AbstractValidator<CategoryRequest>
{
    public CategoryRequestValidator()
    {
        RuleFor(r => r.Name)
            .Cascade(CascadeMode.Stop)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("Name is required.")
            .Must(n => n.Trim().Length <= Category.NameMaxLength)
            .WithMessage($"Name must be at most {Category.NameMaxLength} characters.")
            .Must(AuthValidationRules.HasNoControlCharacters).WithMessage("Name contains invalid characters.");
    }
}
