using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using TaskManagement.Application.Common;
using TaskManagement.Application.Tasks;
using TaskManagement.Domain.Entities;
using TaskManagement.Domain.Enums;
using TaskManagement.IntegrationTests.Infrastructure;

namespace TaskManagement.IntegrationTests;

public class TasksTests(TestApiFactory factory) : IClassFixture<TestApiFactory>
{
    private const string TasksUrl = "/api/v1/tasks";
    private static readonly Guid WorkCategoryId = new("0b8f6a1e-5c2d-4f8a-9e3b-1a2b3c4d5e01");

    // ---------- Create ----------

    [Fact]
    public async Task Create_ByUser_UsesDefaults_AndRecordsTheOwner()
    {
        var user = await factory.SeedAsync();

        var response = await factory.CreateClientFor(user).PostAsJsonAsync(TasksUrl, new { title = "  Write report  " });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var task = await response.ReadAsync<TaskDto>();
        Assert.Equal($"/api/v1/tasks/{task.Id}", response.Headers.Location?.AbsolutePath);
        Assert.Equal("Write report", task.Title);
        Assert.Equal(TaskItemStatus.Pending, task.Status);
        Assert.Equal(TaskPriority.Medium, task.Priority);
        Assert.Equal(user.Id, task.CreatedBy.Id);
        Assert.Null(task.AssignedTo);
        Assert.False(string.IsNullOrEmpty(task.RowVersion));

        var stored = await LoadAsync(task.Id);
        Assert.Equal(user.Id, stored.CreatedBy);
    }

    [Fact]
    public async Task Create_IgnoresOwnerFieldsSentInTheBody()
    {
        var user = await factory.SeedAsync();
        var other = await factory.SeedAsync();

        var response = await factory.CreateClientFor(user).PostAsJsonAsync(TasksUrl, new
        {
            title = "Over-posting attempt",
            createdById = other.Id,
            isDeleted = true,
        });

        var task = await response.ReadAsync<TaskDto>();
        Assert.Equal(user.Id, task.CreatedBy.Id);
        Assert.False((await LoadAsync(task.Id)).IsDeleted);
    }

    [Fact]
    public async Task Create_UserCannotAssignTaskToSomeoneElse()
    {
        var user = await factory.SeedAsync();
        var other = await factory.SeedAsync();

        var response = await factory.CreateClientFor(user).PostAsJsonAsync(TasksUrl, new
        {
            title = "Not allowed",
            assignedToId = other.Id,
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await using var db = factory.CreateRawDbContext();
        Assert.False(await db.Tasks.AnyAsync(t => t.AssignedToId == other.Id));
    }

    [Fact]
    public async Task Create_UserMayAssignTaskToThemselves()
    {
        var user = await factory.SeedAsync();

        var response = await factory.CreateClientFor(user).PostAsJsonAsync(TasksUrl, new
        {
            title = "Mine",
            assignedToId = user.Id,
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Create_AdminAssignsTaskToAnyUser()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var user = await factory.SeedAsync();

        var response = await factory.CreateClientFor(admin).PostAsJsonAsync(TasksUrl, new
        {
            title = "For the user",
            priority = "High",
            categoryId = WorkCategoryId,
            dueDate = "2027-01-15T09:00:00+05:00",
            assignedToId = user.Id,
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var task = await response.ReadAsync<TaskDto>();
        Assert.Equal(user.Id, task.AssignedTo?.Id);
        Assert.Equal("Work", task.Category?.Name);
        Assert.Equal(TaskPriority.High, task.Priority);
    }

    [Fact]
    public async Task Create_RejectsUnknownCategoryAndAssignee()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var deletedUser = await factory.SeedAsync(isDeleted: true);
        var client = factory.CreateClientFor(admin);

        var badCategory = await client.PostAsJsonAsync(TasksUrl, new { title = "x", categoryId = Guid.NewGuid() });
        var badAssignee = await client.PostAsJsonAsync(TasksUrl, new { title = "x", assignedToId = deletedUser.Id });

        Assert.Equal(HttpStatusCode.BadRequest, badCategory.StatusCode);
        Assert.True(await HasErrorAsync(badCategory, "categoryId"));
        Assert.Equal(HttpStatusCode.BadRequest, badAssignee.StatusCode);
        Assert.True(await HasErrorAsync(badAssignee, "assignedToId"));
    }

    [Theory]
    [InlineData("""{"title":""}""", "title")]
    [InlineData("""{"title":"   "}""", "title")]
    [InlineData("""{"title":"bad\u0000title"}""", "title")]
    [InlineData("""{"title":"ok","description":"bad\u0007text"}""", "description")]
    [InlineData("""{"title":"ok","status":7}""", "status")]
    [InlineData("""{"title":"ok","priority":"Urgent"}""", null)]
    [InlineData("""{"title":"ok","dueDate":"1900-01-01T00:00:00Z"}""", "dueDate")]
    [InlineData("""{"title":"ok","categoryId":"00000000-0000-0000-0000-000000000000"}""", "categoryId")]
    public async Task Create_RejectsInvalidInput(string body, string? field)
    {
        var user = await factory.SeedAsync();
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        var response = await factory.CreateClientFor(user).PostAsync(TasksUrl, content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        if (field is not null)
        {
            Assert.True(await HasErrorAsync(response, field), $"expected an error for {field}");
        }
    }

    [Fact]
    public async Task Create_RejectsTooLongTitleAndDescription()
    {
        var user = await factory.SeedAsync();
        var client = factory.CreateClientFor(user);

        var longTitle = await client.PostAsJsonAsync(TasksUrl, new { title = new string('t', 201) });
        var longDescription = await client.PostAsJsonAsync(TasksUrl, new { title = "ok", description = new string('d', 2001) });
        var multiline = await client.PostAsJsonAsync(TasksUrl, new { title = "ok", description = "line 1\r\nline 2\tend" });

        Assert.Equal(HttpStatusCode.BadRequest, longTitle.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, longDescription.StatusCode);
        Assert.Equal(HttpStatusCode.Created, multiline.StatusCode);
    }

    [Fact]
    public async Task Tasks_RequireLogin()
    {
        var anonymous = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(TasksUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"{TasksUrl}/stats")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync(TasksUrl, new { title = "x" })).StatusCode);
    }

    // ---------- Read and object-level access (IDOR) ----------

    [Fact]
    public async Task OtherUser_CannotReadUpdateOrDeleteMyTask()
    {
        var owner = await factory.SeedAsync();
        var attacker = await factory.SeedAsync();
        var task = await CreateTaskAsync(owner, new { title = "Private" });
        var attackerClient = factory.CreateClientFor(attacker);

        var read = await attackerClient.GetAsync($"{TasksUrl}/{task.Id}");
        var update = await attackerClient.PutAsJsonAsync($"{TasksUrl}/{task.Id}", UpdateBody(task, title: "Hacked"));
        var status = await attackerClient.PatchAsJsonAsync($"{TasksUrl}/{task.Id}/status", new { status = "Completed", rowVersion = task.RowVersion });
        var delete = await attackerClient.DeleteAsync($"{TasksUrl}/{task.Id}");

        // 404, not 403: the attacker cannot even learn that the task exists.
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, status.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);

        var stored = await LoadAsync(task.Id);
        Assert.Equal("Private", stored.Title);
        Assert.Equal(TaskItemStatus.Pending, stored.Status);
        Assert.False(stored.IsDeleted);
    }

    [Fact]
    public async Task OtherUsersTasks_DoNotAppearInMyList()
    {
        var owner = await factory.SeedAsync();
        var other = await factory.SeedAsync();
        var tag = NewTag();
        await CreateTaskAsync(owner, new { title = $"{tag} owner" });
        await CreateTaskAsync(other, new { title = $"{tag} other" });

        var page = await ListAsync(owner, $"search={tag}");

        Assert.Equal([$"{tag} owner"], page.Items.Select(t => t.Title));
    }

    [Fact]
    public async Task User_SeesTasksAssignedToThem_AndCanOnlyChangeTheirStatus()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var user = await factory.SeedAsync();
        var task = await CreateTaskAsync(admin, new { title = "Assigned work", assignedToId = user.Id });
        var userClient = factory.CreateClientFor(user);

        var read = await userClient.GetAsync($"{TasksUrl}/{task.Id}");
        var edit = await userClient.PutAsJsonAsync($"{TasksUrl}/{task.Id}", UpdateBody(task, title: "Renamed"));
        var delete = await userClient.DeleteAsync($"{TasksUrl}/{task.Id}");
        var status = await userClient.PatchAsJsonAsync(
            $"{TasksUrl}/{task.Id}/status", new { status = "InProgress", rowVersion = task.RowVersion });

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, edit.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        Assert.Equal(TaskItemStatus.InProgress, (await status.ReadAsync<TaskDto>()).Status);

        var stored = await LoadAsync(task.Id);
        Assert.Equal("Assigned work", stored.Title);
        Assert.Equal(user.Id, stored.UpdatedBy);
    }

    [Fact]
    public async Task Admin_SeesAndChangesEveryTask()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var user = await factory.SeedAsync();
        var task = await CreateTaskAsync(user, new { title = "User task" });
        var adminClient = factory.CreateClientFor(admin);

        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync($"{TasksUrl}/{task.Id}")).StatusCode);
        var update = await adminClient.PutAsJsonAsync($"{TasksUrl}/{task.Id}", UpdateBody(task, title: "Checked by admin", assignedToId: admin.Id));
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        Assert.Equal(admin.Id, (await update.ReadAsync<TaskDto>()).AssignedTo?.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await adminClient.DeleteAsync($"{TasksUrl}/{task.Id}")).StatusCode);
    }

    [Fact]
    public async Task UserRoleInTokenIsNotTrusted_ForSeeingAllTasks()
    {
        var owner = await factory.SeedAsync();
        var user = await factory.SeedAsync();
        var task = await CreateTaskAsync(owner, new { title = "Owner only" });

        // Correctly signed token that claims Admin, but the database says User.
        var client = factory.CreateAuthenticatedClient(user.Id, nameof(UserRole.Admin));

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{TasksUrl}/{task.Id}")).StatusCode);
    }

    [Fact]
    public async Task Get_ReturnsNotFound_ForUnknownOrMalformedId()
    {
        var user = await factory.SeedAsync();
        var client = factory.CreateClientFor(user);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{TasksUrl}/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{TasksUrl}/1%20OR%201=1")).StatusCode);
    }

    // ---------- Update and concurrency ----------

    [Fact]
    public async Task Owner_UpdatesTask_AndGetsANewRowVersion()
    {
        var user = await factory.SeedAsync();
        var task = await CreateTaskAsync(user, new { title = "Draft" });

        var response = await factory.CreateClientFor(user).PutAsJsonAsync(
            $"{TasksUrl}/{task.Id}", UpdateBody(task, title: "Final", status: "Completed", priority: "Low"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.ReadAsync<TaskDto>();
        Assert.Equal("Final", updated.Title);
        Assert.Equal(TaskItemStatus.Completed, updated.Status);
        Assert.Equal(TaskPriority.Low, updated.Priority);
        Assert.NotEqual(task.RowVersion, updated.RowVersion);
        Assert.NotNull(updated.UpdatedAt);
    }

    [Fact]
    public async Task Update_WithStaleRowVersion_ReturnsConflict_AndKeepsTheOtherChange()
    {
        var user = await factory.SeedAsync();
        var task = await CreateTaskAsync(user, new { title = "Original" });
        var client = factory.CreateClientFor(user);

        var first = await client.PutAsJsonAsync($"{TasksUrl}/{task.Id}", UpdateBody(task, title: "First edit"));
        var second = await client.PutAsJsonAsync($"{TasksUrl}/{task.Id}", UpdateBody(task, title: "Second edit"));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("First edit", (await LoadAsync(task.Id)).Title);
    }

    [Fact]
    public async Task ParallelUpdates_WithTheSameRowVersion_OnlyOneWins()
    {
        var user = await factory.SeedAsync();
        var task = await CreateTaskAsync(user, new { title = "Race" });
        var client = factory.CreateClientFor(user);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(i =>
            client.PutAsJsonAsync($"{TasksUrl}/{task.Id}", UpdateBody(task, title: $"Edit {i}"))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
    }

    [Fact]
    public async Task ParallelSavesThatChangeNothing_WithTheSameRowVersion_OnlyOneWins()
    {
        var user = await factory.SeedAsync();
        var task = await CreateTaskAsync(user, new { title = "Unchanged" });
        var client = factory.CreateClientFor(user);

        // Every request sends the stored values, so without a forced guarded UPDATE no save would detect the others.
        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            client.PutAsJsonAsync($"{TasksUrl}/{task.Id}", UpdateBody(task))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
    }

    [Fact]
    public async Task DeleteAndStatusChangeAtTheSameTime_EndWithoutServerErrors()
    {
        var user = await factory.SeedAsync();
        var client = factory.CreateClientFor(user);

        for (var round = 0; round < 5; round++)
        {
            var task = await CreateTaskAsync(user, new { title = $"Race {round}" });

            var delete = client.DeleteAsync($"{TasksUrl}/{task.Id}");
            var status = client.PatchAsJsonAsync(
                $"{TasksUrl}/{task.Id}/status", new { status = "Completed", rowVersion = task.RowVersion });
            await Task.WhenAll(delete, status);

            // A delete that loses the race reports 409 instead of failing with 500.
            Assert.Contains((await delete).StatusCode, new[] { HttpStatusCode.NoContent, HttpStatusCode.Conflict });
            Assert.Contains((await status).StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict, HttpStatusCode.NotFound });
        }
    }

    [Fact]
    public async Task Owner_CannotReassignTheirTask_OnlyAdminsAssign()
    {
        var user = await factory.SeedAsync();
        var other = await factory.SeedAsync();
        var task = await CreateTaskAsync(user, new { title = "Mine" });

        var response = await factory.CreateClientFor(user).PutAsJsonAsync(
            $"{TasksUrl}/{task.Id}", UpdateBody(task, assignedToId: other.Id));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Null((await LoadAsync(task.Id)).AssignedToId);
    }

    [Theory]
    [InlineData("not-base64!")]
    [InlineData("AAAA")]
    [InlineData("")]
    public async Task Update_RejectsInvalidRowVersion(string rowVersion)
    {
        var user = await factory.SeedAsync();
        var task = await CreateTaskAsync(user, new { title = "x" });

        var response = await factory.CreateClientFor(user).PutAsJsonAsync(
            $"{TasksUrl}/{task.Id}", UpdateBody(task) with { RowVersion = rowVersion });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(await HasErrorAsync(response, "rowVersion"));
    }

    // ---------- Delete ----------

    [Fact]
    public async Task Delete_IsSoft_AndHidesTheTask()
    {
        var user = await factory.SeedAsync();
        var task = await CreateTaskAsync(user, new { title = "Old" });
        var client = factory.CreateClientFor(user);

        var delete = await client.DeleteAsync($"{TasksUrl}/{task.Id}");

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{TasksUrl}/{task.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"{TasksUrl}/{task.Id}")).StatusCode);

        var stored = await LoadAsync(task.Id);
        Assert.True(stored.IsDeleted);
        Assert.Equal(user.Id, stored.DeletedBy);
        Assert.NotNull(stored.DeletedAt);
    }

    // ---------- List: search, filters, sorting, paging ----------

    [Fact]
    public async Task List_SearchesFiltersAndPages_InTheDatabase()
    {
        var user = await factory.SeedAsync();
        var tag = NewTag();
        await CreateTaskAsync(user, new { title = $"{tag} one", priority = "High", status = "InProgress", categoryId = WorkCategoryId });
        await CreateTaskAsync(user, new { title = $"{tag} two", priority = "High", status = "InProgress" });
        await CreateTaskAsync(user, new { title = "other", description = $"mentions {tag}", priority = "Low" });

        var bySearch = await ListAsync(user, $"search={tag}");
        var byFilters = await ListAsync(user, $"search={tag}&status=InProgress&priority=High");
        var byCategory = await ListAsync(user, $"search={tag}&categoryId={WorkCategoryId}");
        var paged = await ListAsync(user, $"search={tag}&sortBy=title&page=2&pageSize=2");

        Assert.Equal(3, bySearch.TotalCount);
        Assert.Equal(2, byFilters.TotalCount);
        Assert.Equal([$"{tag} one"], byCategory.Items.Select(t => t.Title));
        Assert.Equal(2, paged.TotalPages);
        Assert.Single(paged.Items);
    }

    [Fact]
    public async Task List_SortsPriorityAndStatusByMeaning_NotAlphabetically()
    {
        var user = await factory.SeedAsync();
        var tag = NewTag();
        await CreateTaskAsync(user, new { title = $"{tag} medium", priority = "Medium", status = "Completed" });
        await CreateTaskAsync(user, new { title = $"{tag} low", priority = "Low", status = "Pending" });
        await CreateTaskAsync(user, new { title = $"{tag} high", priority = "High", status = "InProgress" });

        var byPriority = await ListAsync(user, $"search={tag}&sortBy=priority&sortDir=desc");
        var byStatus = await ListAsync(user, $"search={tag}&sortBy=STATUS&sortDir=asc");

        Assert.Equal([TaskPriority.High, TaskPriority.Medium, TaskPriority.Low], byPriority.Items.Select(t => t.Priority));
        Assert.Equal(
            [TaskItemStatus.Pending, TaskItemStatus.InProgress, TaskItemStatus.Completed],
            byStatus.Items.Select(t => t.Status));
    }

    [Fact]
    public async Task List_SortsByDueDate_WithUndatedTasksLast_AndFiltersByDueRange()
    {
        var user = await factory.SeedAsync();
        var tag = NewTag();
        await CreateTaskAsync(user, new { title = $"{tag} none" });
        await CreateTaskAsync(user, new { title = $"{tag} late", dueDate = "2027-03-01T00:00:00Z" });
        await CreateTaskAsync(user, new { title = $"{tag} soon", dueDate = "2027-01-01T00:00:00Z" });

        var ascending = await ListAsync(user, $"search={tag}&sortBy=dueDate");
        var descending = await ListAsync(user, $"search={tag}&sortBy=dueDate&sortDir=desc");
        var inRange = await ListAsync(user, $"search={tag}&dueFrom=2026-12-31T00:00:00Z&dueTo=2027-02-01T00:00:00Z");

        Assert.Equal([$"{tag} soon", $"{tag} late", $"{tag} none"], ascending.Items.Select(t => t.Title));
        Assert.Equal([$"{tag} late", $"{tag} soon", $"{tag} none"], descending.Items.Select(t => t.Title));
        Assert.Equal([$"{tag} soon"], inRange.Items.Select(t => t.Title));
    }

    [Theory]
    [InlineData("sortBy=Title;DROP TABLE Tasks")]
    [InlineData("sortBy=PasswordHash")]
    [InlineData("sortDir=sideways")]
    [InlineData("pageSize=101")]
    [InlineData("page=0")]
    [InlineData("status=Archived")]
    [InlineData("dueFrom=2027-02-01&dueTo=2027-01-01")]
    public async Task List_RejectsInvalidQueries(string queryString)
    {
        var user = await factory.SeedAsync();

        var response = await factory.CreateClientFor(user).GetAsync($"{TasksUrl}?{queryString}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("' OR 1=1 --")]
    [InlineData("%")]
    [InlineData("_")]
    public async Task List_TreatsSearchAsPlainText(string search)
    {
        var user = await factory.SeedAsync();
        await CreateTaskAsync(user, new { title = "ordinary task" });

        var page = await ListAsync(user, $"search={Uri.EscapeDataString(search)}");

        Assert.Equal(0, page.TotalCount);
    }

    // ---------- Stats ----------

    [Fact]
    public async Task Stats_CountOwnAndAssignedTasks_ButNotDeletedOrOthers()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var user = await factory.SeedAsync();
        var other = await factory.SeedAsync();
        await CreateTaskAsync(user, new { title = "a" });
        await CreateTaskAsync(user, new { title = "b", status = "Completed" });
        await CreateTaskAsync(admin, new { title = "c", status = "InProgress", assignedToId = user.Id });
        var deleted = await CreateTaskAsync(user, new { title = "d" });
        await factory.CreateClientFor(user).DeleteAsync($"{TasksUrl}/{deleted.Id}");
        await CreateTaskAsync(other, new { title = "e" });

        var response = await factory.CreateClientFor(user).GetAsync($"{TasksUrl}/stats");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stats = await response.ReadAsync<TaskStats>();
        Assert.Equal(new TaskStats(Pending: 1, InProgress: 1, Completed: 1), stats);
        using var json = await response.ReadDocumentAsync();
        Assert.Equal(3, json.RootElement.GetProperty("total").GetInt32());
    }

    private static string NewTag() => $"tag{Guid.NewGuid():N}"[..15];

    private static UpdateTaskRequest UpdateBody(
        TaskDto task,
        string? title = null,
        string? status = null,
        string? priority = null,
        Guid? assignedToId = null) =>
        new(
            title ?? task.Title,
            task.Description,
            status is null ? task.Status : Enum.Parse<TaskItemStatus>(status),
            priority is null ? task.Priority : Enum.Parse<TaskPriority>(priority),
            task.Category?.Id,
            task.DueDate,
            assignedToId ?? task.AssignedTo?.Id,
            task.RowVersion);

    private async Task<TaskDto> CreateTaskAsync(User user, object body)
    {
        var response = await factory.CreateClientFor(user).PostAsJsonAsync(TasksUrl, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsync<TaskDto>();
    }

    private async Task<PagedResult<TaskDto>> ListAsync(User user, string queryString)
    {
        var response = await factory.CreateClientFor(user).GetAsync($"{TasksUrl}?{queryString}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadAsync<PagedResult<TaskDto>>();
    }

    private async Task<TaskItem> LoadAsync(Guid taskId)
    {
        await using var db = factory.CreateRawDbContext();
        return await db.Tasks.IgnoreQueryFilters().AsNoTracking().SingleAsync(t => t.Id == taskId);
    }

    private static async Task<bool> HasErrorAsync(HttpResponseMessage response, string field)
    {
        using var json = await response.ReadDocumentAsync();
        return json.RootElement.TryGetProperty("errors", out var errors) && errors.TryGetProperty(field, out _);
    }
}
