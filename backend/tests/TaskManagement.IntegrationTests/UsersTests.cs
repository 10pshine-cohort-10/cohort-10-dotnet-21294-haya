using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TaskManagement.Domain.Entities;
using TaskManagement.Domain.Enums;
using TaskManagement.IntegrationTests.Infrastructure;

namespace TaskManagement.IntegrationTests;

public class UsersTests(TestApiFactory factory) : IClassFixture<TestApiFactory>
{
    private const string UsersUrl = "/api/v1/users";

    // ---------- GET /users/me ----------

    [Fact]
    public async Task GetMe_ReturnsOwnProfile_WithoutSensitiveFields()
    {
        var user = await factory.SeedAsync();

        var response = await factory.CreateClientFor(user).GetAsync($"{UsersUrl}/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.Equal(user.Id, json.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(user.UserName, json.RootElement.GetProperty("userName").GetString());
        Assert.Equal("User", json.RootElement.GetProperty("role").GetString());
        Assert.False(json.RootElement.TryGetProperty("passwordHash", out _));
        Assert.False(json.RootElement.TryGetProperty("accessFailedCount", out _));
    }

    [Fact]
    public async Task GetMe_ReturnsUnauthorized_ForAnonymousUser()
    {
        var response = await factory.CreateClient().GetAsync($"{UsersUrl}/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetMe_ReturnsUnauthorized_ForDeletedAccount()
    {
        var user = await factory.SeedAsync(isDeleted: true);

        var response = await factory.CreateClientFor(user).GetAsync($"{UsersUrl}/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ---------- GET /users (admin list) ----------

    [Fact]
    public async Task List_ReturnsForbidden_ForNormalUser()
    {
        var user = await factory.SeedAsync();

        var response = await factory.CreateClientFor(user).GetAsync(UsersUrl);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task List_ReturnsUnauthorized_ForAnonymousUser()
    {
        var response = await factory.CreateClient().GetAsync(UsersUrl);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task List_ReturnsForbidden_WhenTokenSaysAdminButDatabaseDoesNot()
    {
        // A forged-looking but correctly signed token: the role claim alone is not enough.
        var user = await factory.SeedAsync();
        var client = factory.CreateAuthenticatedClient(user.Id, nameof(UserRole.Admin));

        var response = await client.GetAsync(UsersUrl);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task List_ReturnsForbidden_ForAdminTokenOfUnknownUser()
    {
        var client = factory.CreateAuthenticatedClient(Guid.NewGuid(), nameof(UserRole.Admin));

        var response = await client.GetAsync(UsersUrl);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task List_SearchesAndPages_InTheDatabase()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var tag = NewTag();
        await factory.SeedAsync(fullName: $"{tag} Alpha");
        await factory.SeedAsync(fullName: $"{tag} Bravo");
        await factory.SeedAsync(fullName: $"{tag} Charlie");
        var client = factory.CreateClientFor(admin);

        using var page1 = await ReadJsonAsync(await client.GetAsync($"{UsersUrl}?search={tag}&page=1&pageSize=2"));
        using var page2 = await ReadJsonAsync(await client.GetAsync($"{UsersUrl}?search={tag.ToUpperInvariant()}&page=2&pageSize=2"));

        Assert.Equal(3, page1.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, page1.RootElement.GetProperty("totalPages").GetInt32());
        Assert.Equal(
            [$"{tag} Alpha", $"{tag} Bravo"],
            page1.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("fullName").GetString()));
        Assert.Equal(
            [$"{tag} Charlie"],
            page2.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("fullName").GetString()));
        Assert.False(page1.RootElement.GetProperty("items")[0].TryGetProperty("passwordHash", out _));
    }

    [Fact]
    public async Task List_FindsUsersByEmailOrUserName_IgnoringCase()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var user = await factory.SeedAsync();
        var client = factory.CreateClientFor(admin);

        var byUserName = await CountAsync(client, user.UserName.ToUpperInvariant());
        var byEmail = await CountAsync(client, user.Email);

        Assert.Equal(1, byUserName);
        Assert.Equal(1, byEmail);
    }

    [Fact]
    public async Task List_FindsUsersByFullName_IgnoringCase()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var marker = Guid.NewGuid().ToString("N")[..10];
        await factory.SeedAsync(fullName: $"Ada Lovelace{marker.ToUpperInvariant()}");
        var client = factory.CreateClientFor(admin);

        Assert.Equal(1, await CountAsync(client, $"lovelace{marker.ToLowerInvariant()}"));
    }

    [Fact]
    public async Task List_ExcludesDeletedUsers()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var tag = NewTag();
        await factory.SeedAsync(fullName: $"{tag} Active");
        await factory.SeedAsync(fullName: $"{tag} Deleted", isDeleted: true);

        Assert.Equal(1, await CountAsync(factory.CreateClientFor(admin), tag));
    }

    [Theory]
    [InlineData("%")]
    [InlineData("_")]
    [InlineData("[")]
    public async Task List_TreatsLikeWildcardsAsPlainText(string wildcard)
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var tag = NewTag();
        await factory.SeedAsync(fullName: $"{tag} a{wildcard}b");
        await factory.SeedAsync(fullName: $"{tag} axb");

        // If the character worked as a LIKE wildcard, "axb" would match too.
        Assert.Equal(1, await CountAsync(factory.CreateClientFor(admin), $"{tag} a{wildcard}b"));
    }

    [Theory]
    [InlineData("' OR 1=1 --")]
    [InlineData("'; DROP TABLE Users; --")]
    [InlineData("\" OR \"\"=\"")]
    public async Task List_IsNotVulnerableToSqlInjection(string payload)
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var client = factory.CreateClientFor(admin);

        var response = await client.GetAsync($"{UsersUrl}?search={Uri.EscapeDataString(payload)}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.Equal(0, json.RootElement.GetProperty("totalCount").GetInt32());

        await using var db = factory.CreateRawDbContext();
        Assert.True(await db.Users.AnyAsync());
    }

    [Theory]
    [InlineData("page=0")]
    [InlineData("page=10001")]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=101")]
    [InlineData("page=abc")]
    public async Task List_RejectsInvalidPaging(string queryString)
    {
        var admin = await factory.SeedAsync(UserRole.Admin);

        var response = await factory.CreateClientFor(admin).GetAsync($"{UsersUrl}?{queryString}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task List_RejectsTooLongSearch()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);

        var response = await factory.CreateClientFor(admin).GetAsync($"{UsersUrl}?search={new string('a', 101)}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.True(json.RootElement.GetProperty("errors").TryGetProperty("search", out _));
    }

    // ---------- PATCH /users/{id}/role ----------

    [Fact]
    public async Task ChangeRole_PromotesUser_AndRecordsWhoChangedIt()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var user = await factory.SeedAsync();

        var response = await PatchRoleAsync(factory.CreateClientFor(admin), user.Id, "Admin");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var stored = await LoadAsync(user.Id);
        Assert.Equal(UserRole.Admin, stored.Role);
        Assert.Equal(admin.Id, stored.UpdatedBy);
        Assert.NotNull(stored.UpdatedAt);

        // The promoted user can use admin endpoints with a fresh token.
        var promotedClient = factory.CreateAuthenticatedClient(user.Id, nameof(UserRole.Admin));
        Assert.Equal(HttpStatusCode.OK, (await promotedClient.GetAsync(UsersUrl)).StatusCode);
    }

    [Fact]
    public async Task ChangeRole_DemotedAdmin_LosesAccessImmediately_EvenWithOldToken()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var otherAdmin = await factory.SeedAsync(UserRole.Admin);
        var otherAdminClient = factory.CreateClientFor(otherAdmin); // token still says Admin
        Assert.Equal(HttpStatusCode.OK, (await otherAdminClient.GetAsync(UsersUrl)).StatusCode);

        var response = await PatchRoleAsync(factory.CreateClientFor(admin), otherAdmin.Id, "User");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await otherAdminClient.GetAsync(UsersUrl)).StatusCode);
    }

    [Fact]
    public async Task ChangeRole_ReturnsForbidden_ForNormalUser_AndChangesNothing()
    {
        var user = await factory.SeedAsync();
        var target = await factory.SeedAsync();

        var response = await PatchRoleAsync(factory.CreateClientFor(user), target.Id, "Admin");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(UserRole.User, (await LoadAsync(target.Id)).Role);
    }

    [Fact]
    public async Task ChangeRole_UserCannotPromoteThemselves()
    {
        var user = await factory.SeedAsync();

        var response = await PatchRoleAsync(factory.CreateClientFor(user), user.Id, "Admin");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(UserRole.User, (await LoadAsync(user.Id)).Role);
    }

    [Fact]
    public async Task ChangeRole_AdminCannotChangeOwnRole()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        await factory.SeedAsync(UserRole.Admin); // not the last admin, so only the self rule applies

        var response = await PatchRoleAsync(factory.CreateClientFor(admin), admin.Id, "User");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(UserRole.Admin, (await LoadAsync(admin.Id)).Role);
    }

    [Fact]
    public async Task ChangeRole_ReturnsNotFound_ForUnknownOrDeletedUser()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var deleted = await factory.SeedAsync(isDeleted: true);
        var client = factory.CreateClientFor(admin);

        var unknown = await PatchRoleAsync(client, Guid.NewGuid(), "Admin");
        var deletedResponse = await PatchRoleAsync(client, deleted.Id, "Admin");

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deletedResponse.StatusCode);
        Assert.Equal(UserRole.User, (await LoadAsync(deleted.Id)).Role);
    }

    [Fact]
    public async Task ChangeRole_SameRole_ReturnsNoContent_WithoutUpdating()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var user = await factory.SeedAsync();

        var response = await PatchRoleAsync(factory.CreateClientFor(admin), user.Id, "User");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null((await LoadAsync(user.Id)).UpdatedBy);
    }

    [Theory]
    [InlineData("""{"role":"SuperAdmin"}""")]
    [InlineData("""{"role":5}""")]
    [InlineData("""{"role":null}""")]
    [InlineData("""{}""")]
    public async Task ChangeRole_RejectsInvalidRoles(string body)
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        var user = await factory.SeedAsync();
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        var response = await factory.CreateClientFor(admin).PatchAsync($"{UsersUrl}/{user.Id}/role", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(UserRole.User, (await LoadAsync(user.Id)).Role);
    }

    [Fact]
    public async Task ChangeRole_ReturnsNotFound_ForInvalidId()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);

        var response = await PatchRoleAsync(factory.CreateClientFor(admin), "not-a-guid", "Admin");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static string NewTag() => $"tag{Guid.NewGuid():N}"[..15];

    private static async Task<int> CountAsync(HttpClient client, string search)
    {
        var response = await client.GetAsync($"{UsersUrl}?search={Uri.EscapeDataString(search)}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("totalCount").GetInt32();
    }

    private static Task<HttpResponseMessage> PatchRoleAsync(HttpClient client, Guid userId, string role) =>
        PatchRoleAsync(client, userId.ToString(), role);

    private static Task<HttpResponseMessage> PatchRoleAsync(HttpClient client, string userId, string role) =>
        client.PatchAsJsonAsync($"{UsersUrl}/{userId}/role", new { role });

    private async Task<User> LoadAsync(Guid userId)
    {
        await using var db = factory.CreateRawDbContext();
        return await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());
}

/// <summary>
/// Rules that keep at least one admin. They control how many admins exist, so they use their own database.
/// </summary>
public class LastAdminTests(TestApiFactory factory) : IClassFixture<TestApiFactory>
{
    [Fact]
    public async Task OnlyAdmin_CannotDemoteThemselves()
    {
        var admin = await factory.SeedAsync(UserRole.Admin);
        await MakeOnlyAdminsAsync(admin.Id);

        var response = await PatchRoleAsync(factory.CreateClientFor(admin), admin.Id, "User");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(1, await CountAdminsAsync());
    }

    [Fact]
    public async Task TwoAdmins_DemotingEachOtherAtTheSameTime_LeaveOneAdmin()
    {
        for (var round = 0; round < 5; round++)
        {
            var first = await factory.SeedAsync(UserRole.Admin);
            var second = await factory.SeedAsync(UserRole.Admin);
            await MakeOnlyAdminsAsync(first.Id, second.Id);

            var responses = await Task.WhenAll(
                PatchRoleAsync(factory.CreateClientFor(first), second.Id, "User"),
                PatchRoleAsync(factory.CreateClientFor(second), first.Id, "User"));

            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Forbidden);
            Assert.Equal(1, await CountAdminsAsync());
        }
    }

    private async Task MakeOnlyAdminsAsync(params Guid[] adminIds)
    {
        await using var db = factory.CreateRawDbContext();
        await db.Users
            .Where(u => u.Role == UserRole.Admin && !adminIds.Contains(u.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, UserRole.User));
    }

    private async Task<int> CountAdminsAsync()
    {
        await using var db = factory.CreateRawDbContext();
        return await db.Users.CountAsync(u => u.Role == UserRole.Admin && !u.IsDeleted);
    }

    private static Task<HttpResponseMessage> PatchRoleAsync(HttpClient client, Guid userId, string role) =>
        client.PatchAsJsonAsync($"/api/v1/users/{userId}/role", new { role });
}
