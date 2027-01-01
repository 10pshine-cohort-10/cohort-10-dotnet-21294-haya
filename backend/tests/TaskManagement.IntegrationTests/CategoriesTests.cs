using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using TaskManagement.Application.Categories;
using TaskManagement.Domain.Enums;
using TaskManagement.IntegrationTests.Infrastructure;

namespace TaskManagement.IntegrationTests;

public class CategoriesTests(TestApiFactory factory) : IClassFixture<TestApiFactory>
{
    private const string CategoriesUrl = "/api/v1/categories";

    [Fact]
    public async Task List_ShowsTheDefaultCategories_ToEveryLoggedInUser()
    {
        var user = await factory.SeedAsync();

        var response = await factory.CreateClientFor(user).GetAsync(CategoriesUrl);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var names = (await response.ReadAsync<List<CategoryDto>>()).Select(c => c.Name).ToList();
        Assert.Contains("Work", names);
        Assert.Contains("Personal", names);
        Assert.Contains("Study", names);
        Assert.Equal(names.Order(StringComparer.OrdinalIgnoreCase), names);
    }

    [Fact]
    public async Task List_RequiresLogin()
    {
        var response = await factory.CreateClient().GetAsync(CategoriesUrl);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task NormalUser_CannotCreateRenameOrDelete()
    {
        var user = await factory.SeedAsync();
        var client = factory.CreateClientFor(user);
        var someId = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(CategoriesUrl, new { name = "Hobby" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"{CategoriesUrl}/{someId}", new { name = "Hobby" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync($"{CategoriesUrl}/{someId}")).StatusCode);
    }

    [Fact]
    public async Task Admin_CreatesRenamesAndDeletesACategory()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var client = factory.CreateClientFor(admin);
        var name = NewName();

        var create = await client.PostAsJsonAsync(CategoriesUrl, new { name = $"  {name}  " });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var category = await create.ReadAsync<CategoryDto>();
        Assert.Equal(name, category.Name);

        var rename = await client.PutAsJsonAsync($"{CategoriesUrl}/{category.Id}", new { name = $"{name}-2" });
        Assert.Equal(HttpStatusCode.OK, rename.StatusCode);
        Assert.Equal($"{name}-2", (await rename.ReadAsync<CategoryDto>()).Name);

        var delete = await client.DeleteAsync($"{CategoriesUrl}/{category.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        var list = await (await client.GetAsync(CategoriesUrl)).ReadAsync<List<CategoryDto>>();
        Assert.DoesNotContain(list, c => c.Id == category.Id);

        await using var db = factory.CreateRawDbContext();
        var stored = await db.Categories.IgnoreQueryFilters().SingleAsync(c => c.Id == category.Id);
        Assert.True(stored.IsDeleted);
        Assert.Equal(admin.Id, stored.DeletedBy);
    }

    [Fact]
    public async Task Names_AreUnique_IgnoringCase_ButADeletedNameCanBeReused()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var client = factory.CreateClientFor(admin);
        var name = NewName();

        var first = await (await client.PostAsJsonAsync(CategoriesUrl, new { name })).ReadAsync<CategoryDto>();
        var duplicate = await client.PostAsJsonAsync(CategoriesUrl, new { name = name.ToUpperInvariant() });
        var renameToWork = await client.PutAsJsonAsync($"{CategoriesUrl}/{first.Id}", new { name = "work" });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, renameToWork.StatusCode);

        await client.DeleteAsync($"{CategoriesUrl}/{first.Id}");
        var reused = await client.PostAsJsonAsync(CategoriesUrl, new { name });
        Assert.Equal(HttpStatusCode.Created, reused.StatusCode);
    }

    [Fact]
    public async Task Rename_ToTheSameName_IsAllowed()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var client = factory.CreateClientFor(admin);
        var name = NewName();
        var category = await (await client.PostAsJsonAsync(CategoriesUrl, new { name })).ReadAsync<CategoryDto>();

        var response = await client.PutAsJsonAsync($"{CategoriesUrl}/{category.Id}", new { name });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Delete_IsRefused_WhileTasksUseTheCategory()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var client = factory.CreateClientFor(admin);
        var category = await (await client.PostAsJsonAsync(CategoriesUrl, new { name = NewName() })).ReadAsync<CategoryDto>();
        var task = await client.PostAsJsonAsync("/api/v1/tasks", new { title = "Uses it", categoryId = category.Id });
        Assert.Equal(HttpStatusCode.Created, task.StatusCode);

        var response = await client.DeleteAsync($"{CategoriesUrl}/{category.Id}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task UnknownCategory_ReturnsNotFound()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var client = factory.CreateClientFor(admin);

        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync($"{CategoriesUrl}/{Guid.NewGuid()}", new { name = NewName() })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"{CategoriesUrl}/{Guid.NewGuid()}")).StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("tab\tname")]
    [InlineData("123456789012345678901234567890123456789012345678901")] // 51 characters
    public async Task InvalidNames_AreRejected(string name)
    {
        var admin = await factory.SeedAsync(UserRole.Admin);

        var response = await factory.CreateClientFor(admin).PostAsJsonAsync(CategoriesUrl, new { name });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task DeletedCategory_CannotBeUsedForNewTasks()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var client = factory.CreateClientFor(admin);
        var category = await (await client.PostAsJsonAsync(CategoriesUrl, new { name = NewName() })).ReadAsync<CategoryDto>();
        await client.DeleteAsync($"{CategoriesUrl}/{category.Id}");

        var response = await client.PostAsJsonAsync("/api/v1/tasks", new { title = "x", categoryId = category.Id });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static string NewName() => $"cat-{Guid.NewGuid():N}"[..20];
}
