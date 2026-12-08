using Microsoft.EntityFrameworkCore;
using TaskManagement.Application.Abstractions;
using TaskManagement.Domain.Entities;
using TaskManagement.Infrastructure.Persistence;
using TaskManagement.Infrastructure.Persistence.Interceptors;

namespace TaskManagement.UnitTests.Persistence;

public class AuditSaveChangesInterceptorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid UserId = Guid.NewGuid();

    [Fact]
    public void AddedEntity_GetsCreatedAtAndCreatedBy()
    {
        using var db = CreateContext();
        var task = new TaskItem { Title = "New" };
        db.Tasks.Add(task);

        CreateInterceptor().ApplyAuditRules(db);

        Assert.Equal(Now, task.CreatedAt);
        Assert.Equal(UserId, task.CreatedBy);
        Assert.Null(task.UpdatedAt);
    }

    [Fact]
    public void ModifiedEntity_GetsUpdatedFields_AndCannotChangeCreationData()
    {
        using var db = CreateContext();
        var task = new TaskItem { Id = Guid.NewGuid(), Title = "Old", CreatedAt = Now.AddDays(-1) };
        db.Tasks.Attach(task);
        task.Title = "Changed";
        task.CreatedAt = Now; // attempted tampering
        db.ChangeTracker.DetectChanges();

        CreateInterceptor().ApplyAuditRules(db);

        var entry = db.Entry(task);
        Assert.Equal(Now, task.UpdatedAt);
        Assert.Equal(UserId, task.UpdatedBy);
        Assert.False(entry.Property(t => t.CreatedAt).IsModified);
        Assert.False(entry.Property(t => t.CreatedBy).IsModified);
    }

    [Fact]
    public void DeletedSoftDeletableEntity_IsTurnedIntoSoftDelete()
    {
        using var db = CreateContext();
        var category = new Category { Id = Guid.NewGuid(), Name = "Old" };
        db.Categories.Attach(category);
        db.Categories.Remove(category);

        CreateInterceptor().ApplyAuditRules(db);

        Assert.Equal(EntityState.Modified, db.Entry(category).State);
        Assert.True(category.IsDeleted);
        Assert.Equal(Now, category.DeletedAt);
        Assert.Equal(UserId, category.DeletedBy);
    }

    [Fact]
    public void AnonymousChanges_HaveNoUserId()
    {
        using var db = CreateContext();
        var task = new TaskItem { Title = "System" };
        db.Tasks.Add(task);

        new AuditSaveChangesInterceptor(new FixedCurrentUser(null), new FixedTimeProvider(Now)).ApplyAuditRules(db);

        Assert.Null(task.CreatedBy);
        Assert.Equal(Now, task.CreatedAt);
    }

    // The model is built and changes are tracked in memory; no database connection is opened.
    private static AppDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=unit-test-no-connection;Database=None")
            .Options);

    private static AuditSaveChangesInterceptor CreateInterceptor() =>
        new(new FixedCurrentUser(UserId), new FixedTimeProvider(Now));

    private sealed class FixedCurrentUser(Guid? userId) : ICurrentUser
    {
        public Guid? UserId { get; } = userId;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
