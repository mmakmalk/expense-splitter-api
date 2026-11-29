using System.Net;
using System.Net.Http.Json;
using ExpenseSplitter.Api.Features.Groups;
using ExpenseSplitter.Api.IntegrationTests.Infrastructure;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using ExpenseSplitter.Domain.Groups;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ExpenseSplitter.Api.IntegrationTests.Groups;

[Collection(ApiCollection.Name)]
public class GroupsTests(ApiFactory api) : IntegrationTest(api)
{
    // ---------- POST /groups ----------

    [Fact]
    public async Task Create_group_makes_the_creator_its_first_member()
    {
        var ania = await CreateUserAndLoginAsync("ania@example.pl");

        var response = await SendAsync(HttpMethod.Post, "/groups", ania, new { name = "  Wyjazd w góry " });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var group = (await response.Content.ReadFromJsonAsync<GroupDetails>())!;
        Assert.Equal("Wyjazd w góry", group.Name);
        Assert.Equal($"/groups/{group.Id}", response.Headers.Location?.ToString());
        var member = Assert.Single(group.Members);
        Assert.Equal("ania@example.pl", member.Email);
        Assert.Equal(member.UserId, group.CreatedByUserId);
    }

    [Fact]
    public async Task Create_group_with_empty_or_too_long_name_returns_400()
    {
        var ania = await CreateUserAndLoginAsync("ania@example.pl");

        var empty = await SendAsync(HttpMethod.Post, "/groups", ania, new { name = "" });
        var tooLong = await SendAsync(HttpMethod.Post, "/groups", ania, new { name = new string('x', Group.NameMaxLength + 1) });
        var onlySpaces = await SendAsync(HttpMethod.Post, "/groups", ania, new { name = "   " });

        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Contains("Name", (await empty.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors.Keys, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, onlySpaces.StatusCode);
    }

    [Fact]
    public async Task Create_group_with_valid_token_of_a_deleted_account_returns_401_not_500()
    {
        var ania = await CreateUserAndLoginAsync("ania@example.pl");
        await using (var scope = Api.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlRawAsync("DELETE FROM users");
        }

        var response = await SendAsync(HttpMethod.Post, "/groups", ania, new { name = "Wyjazd" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Every_groups_endpoint_requires_login()
    {
        var id = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Post, "/groups", null, new { name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "/groups", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, $"/groups/{id}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Post, $"/groups/{id}/members", null, new { email = "a@b.pl" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Delete, $"/groups/{id}", null)).StatusCode);
    }

    // ---------- GET /groups, GET /groups/{id} ----------

    [Fact]
    public async Task List_shows_only_my_groups()
    {
        var ania = await CreateUserAndLoginAsync("ania@example.pl");
        var bartek = await CreateUserAndLoginAsync("bartek@example.pl");
        await CreateGroupAsync(ania, "Wyjazd w góry");
        await CreateGroupAsync(bartek, "Mieszkanie");

        var response = await SendAsync(HttpMethod.Get, "/groups", ania);

        var groups = (await response.Content.ReadFromJsonAsync<List<ListMyGroups.Item>>())!;
        var only = Assert.Single(groups);
        Assert.Equal("Wyjazd w góry", only.Name);
        Assert.Equal(1, only.MemberCount);
    }

    [Fact]
    public async Task Outsider_gets_404_for_an_existing_group_same_as_for_a_missing_one()
    {
        var ania = await CreateUserAndLoginAsync("ania@example.pl");
        var outsider = await CreateUserAndLoginAsync("obcy@example.pl");
        var group = await CreateGroupAsync(ania, "Wyjazd w góry");

        var existing = await SendAsync(HttpMethod.Get, $"/groups/{group.Id}", outsider);
        var missing = await SendAsync(HttpMethod.Get, $"/groups/{Guid.NewGuid()}", outsider);

        Assert.Equal(HttpStatusCode.NotFound, existing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(
            (await existing.Content.ReadFromJsonAsync<ProblemDetails>())!.Detail,
            (await missing.Content.ReadFromJsonAsync<ProblemDetails>())!.Detail);
    }

    // ---------- POST /groups/{id}/members ----------

    [Fact]
    public async Task Any_member_can_add_people_by_email()
    {
        var ania = await CreateUserAndLoginAsync("ania@example.pl");
        var bartek = await CreateUserAndLoginAsync("bartek@example.pl");
        await CreateUserAndLoginAsync("celina@example.pl");
        var group = await CreateGroupAsync(ania, "Wyjazd w góry");

        var byAnia = await SendAsync(HttpMethod.Post, $"/groups/{group.Id}/members", ania, new { email = "Bartek@Example.pl" });
        var byBartek = await SendAsync(HttpMethod.Post, $"/groups/{group.Id}/members", bartek, new { email = "celina@example.pl" });

        Assert.Equal(HttpStatusCode.OK, byAnia.StatusCode);
        Assert.Equal(HttpStatusCode.OK, byBartek.StatusCode); // all members are equal (decision 10A)
        var details = (await byBartek.Content.ReadFromJsonAsync<GroupDetails>())!;
        Assert.Equal(["ania", "bartek", "celina"], details.Members.Select(m => m.DisplayName).Order());
    }

    [Fact]
    public async Task Added_person_sees_the_group_in_their_list()
    {
        var ania = await CreateUserAndLoginAsync("ania@example.pl");
        var bartek = await CreateUserAndLoginAsync("bartek@example.pl");
        var group = await CreateGroupAsync(ania, "Wyjazd w góry");
        await SendAsync(HttpMethod.Post, $"/groups/{group.Id}/members", ania, new { email = "bartek@example.pl" });

        var list = (await (await SendAsync(HttpMethod.Get, "/groups", bartek)).Content.ReadFromJsonAsync<List<ListMyGroups.Item>>())!;

        Assert.Equal(group.Id, Assert.Single(list).Id);
    }

    [Fact]
    public async Task Adding_someone_twice_returns_409()
    {
        var ania = await CreateUserAndLoginAsync("ania@example.pl");
        await CreateUserAndLoginAsync("bartek@example.pl");
        var group = await CreateGroupAsync(ania, "Wyjazd w góry");
        await SendAsync(HttpMethod.Post, $"/groups/{group.Id}/members", ania, new { email = "bartek@example.pl" });

        var again = await SendAsync(HttpMethod.Post, $"/groups/{group.Id}/members", ania, new { email = "bartek@example.pl" });
        var self = await SendAsync(HttpMethod.Post, $"/groups/{group.Id}/members", ania, new { email = "ania@example.pl" });

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, self.StatusCode);
    }

    [Fact]
    public async Task Adding_an_email_without_account_returns_404_user_not_found()
    {
        var ania = await CreateUserAndLoginAsync("ania@example.pl");
        var group = await CreateGroupAsync(ania, "Wyjazd w góry");

        var response = await SendAsync(HttpMethod.Post, $"/groups/{group.Id}/members", ania, new { email = "babcia@example.pl" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("User not found", (await response.Content.ReadFromJsonAsync<ProblemDetails>())!.Title);
    }

    [Fact]
    public async Task Outsider_cannot_add_people_to_someone_elses_group()
    {
        var ania = await CreateUserAndLoginAsync("ania@example.pl");
        var outsider = await CreateUserAndLoginAsync("obcy@example.pl");
        var group = await CreateGroupAsync(ania, "Wyjazd w góry");

        var response = await SendAsync(HttpMethod.Post, $"/groups/{group.Id}/members", outsider, new { email = "obcy@example.pl" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var asAnia = (await (await SendAsync(HttpMethod.Get, $"/groups/{group.Id}", ania)).Content.ReadFromJsonAsync<GroupDetails>())!;
        Assert.Single(asAnia.Members);
    }

    [Fact]
    public async Task Add_member_with_invalid_email_returns_400()
    {
        var ania = await CreateUserAndLoginAsync("ania@example.pl");
        var group = await CreateGroupAsync(ania, "Wyjazd w góry");

        var response = await SendAsync(HttpMethod.Post, $"/groups/{group.Id}/members", ania, new { email = "not-an-email" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ---------- DELETE /groups/{id} ----------

    [Fact]
    public async Task Only_the_creator_can_delete_the_group()
    {
        var ania = await CreateUserAndLoginAsync("ania@example.pl");
        var bartek = await CreateUserAndLoginAsync("bartek@example.pl");
        var outsider = await CreateUserAndLoginAsync("obcy@example.pl");
        var group = await CreateGroupAsync(ania, "Wyjazd w góry");
        await SendAsync(HttpMethod.Post, $"/groups/{group.Id}/members", ania, new { email = "bartek@example.pl" });

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Delete, $"/groups/{group.Id}", outsider)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Delete, $"/groups/{group.Id}", bartek)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/groups/{group.Id}", ania)).StatusCode);

        // Gone for everybody, members included.
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/groups/{group.Id}", ania)).StatusCode);
        Assert.Empty((await (await SendAsync(HttpMethod.Get, "/groups", bartek)).Content.ReadFromJsonAsync<List<ListMyGroups.Item>>())!);
    }

    // ---------- helpers ----------

    private async Task<GroupDetails> CreateGroupAsync(string token, string name)
    {
        var response = await SendAsync(HttpMethod.Post, "/groups", token, new { name });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<GroupDetails>())!;
    }
}
