using TaskManagement.Domain.Entities;

namespace TaskManagement.Infrastructure.Persistence.Seeding;

/// <summary>Categories created by the initial migration. Ids and dates are fixed so the migration is stable.</summary>
internal static class DefaultCategories
{
    private static readonly DateTimeOffset SeededAt = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    public static readonly Guid WorkId = new("0b8f6a1e-5c2d-4f8a-9e3b-1a2b3c4d5e01");
    public static readonly Guid PersonalId = new("0b8f6a1e-5c2d-4f8a-9e3b-1a2b3c4d5e02");
    public static readonly Guid StudyId = new("0b8f6a1e-5c2d-4f8a-9e3b-1a2b3c4d5e03");

    public static IReadOnlyList<Category> All =>
    [
        new() { Id = WorkId, Name = "Work", CreatedAt = SeededAt },
        new() { Id = PersonalId, Name = "Personal", CreatedAt = SeededAt },
        new() { Id = StudyId, Name = "Study", CreatedAt = SeededAt },
    ];
}
