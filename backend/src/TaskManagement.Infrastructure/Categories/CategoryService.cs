using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TaskManagement.Application.Abstractions;
using TaskManagement.Application.Categories;
using TaskManagement.Application.Common;
using TaskManagement.Domain.Entities;
using TaskManagement.Infrastructure.Logging;
using TaskManagement.Infrastructure.Persistence;

namespace TaskManagement.Infrastructure.Categories;

/// <summary>
/// Category list for everyone and admin maintenance. Deleted categories are hidden by the global query filter,
/// and names are unique among active categories (case-insensitive, enforced by a filtered unique index too).
/// </summary>
internal sealed class CategoryService(
    AppDbContext dbContext,
    ICurrentUser currentUser,
    ILogger<CategoryService> logger) : ICategoryService
{
    private readonly AppDbContext _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    private readonly ICurrentUser _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));
    private readonly ILogger<CategoryService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task<IReadOnlyList<CategoryDto>> ListAsync(CancellationToken cancellationToken) =>
        await _dbContext.Categories
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CategoryDto(c.Id, c.Name))
            .ToListAsync(cancellationToken);

    public async Task<OperationResult<CategoryDto>> CreateAsync(CategoryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var name = request.Name.Trim();
        if (await NameIsTakenAsync(name, exceptId: null, cancellationToken))
        {
            return OperationResult.Failure<CategoryDto>(OperationError.Conflict);
        }

        var category = new Category { Id = Guid.NewGuid(), Name = name };
        _dbContext.Categories.Add(category);
        if (!await TrySaveAsync(cancellationToken))
        {
            return OperationResult.Failure<CategoryDto>(OperationError.Conflict);
        }

        InfrastructureLog.CategoryCreated(_logger, category.Id, _currentUser.UserId);
        return OperationResult.Success(new CategoryDto(category.Id, category.Name));
    }

    public async Task<OperationResult<CategoryDto>> UpdateAsync(
        Guid id, CategoryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var category = await _dbContext.Categories.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (category is null)
        {
            return OperationResult.Failure<CategoryDto>(OperationError.NotFound);
        }

        var name = request.Name.Trim();
        if (await NameIsTakenAsync(name, exceptId: id, cancellationToken))
        {
            return OperationResult.Failure<CategoryDto>(OperationError.Conflict);
        }

        category.Name = name;
        if (!await TrySaveAsync(cancellationToken))
        {
            return OperationResult.Failure<CategoryDto>(OperationError.Conflict);
        }

        InfrastructureLog.CategoryUpdated(_logger, category.Id, _currentUser.UserId);
        return OperationResult.Success(new CategoryDto(category.Id, category.Name));
    }

    public async Task<OperationResult<bool>> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var category = await _dbContext.Categories.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (category is null)
        {
            return OperationResult.Failure<bool>(OperationError.NotFound);
        }

        // Active tasks keep pointing at their category; deleting it would silently remove it from those tasks.
        if (await _dbContext.Tasks.AnyAsync(t => t.CategoryId == id, cancellationToken))
        {
            return OperationResult.Failure<bool>(OperationError.Conflict);
        }

        // The audit interceptor turns this into a soft delete.
        _dbContext.Categories.Remove(category);
        await _dbContext.SaveChangesAsync(cancellationToken);

        InfrastructureLog.CategoryDeleted(_logger, category.Id, _currentUser.UserId);
        return OperationResult.Success(true);
    }

    // The database collation is case-insensitive, so "work" and "Work" count as the same name.
    private Task<bool> NameIsTakenAsync(string name, Guid? exceptId, CancellationToken cancellationToken) =>
        _dbContext.Categories.AnyAsync(c => c.Name == name && c.Id != exceptId, cancellationToken);

    /// <summary>Saves; returns false when a parallel request took the same name first.</summary>
    private async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (SqlErrors.IsUniqueViolation(exception))
        {
            _dbContext.ChangeTracker.Clear();
            return false;
        }
    }
}
