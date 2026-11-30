using System.Net;
using System.Net.Http.Json;
using ExpenseSplitter.Api.Features.Balances;
using ExpenseSplitter.Api.Features.Groups;
using ExpenseSplitter.Api.IntegrationTests.Infrastructure;

namespace ExpenseSplitter.Api.IntegrationTests.Balances;

[Collection(ApiCollection.Name)]
public class BalancesTests(ApiFactory api) : IntegrationTest(api)
{
    private string _ania = "";
    private string _bartek = "";
    private Guid _aniaId;
    private Guid _bartekId;
    private Guid _celinaId;
    private Guid _groupId;

    [Fact]
    public async Task Board_example_Celina_pays_Ania_150()
    {
        await GivenTripAsync();
        // Ania paid 300 for the hotel, Bartek 150 for food, both split equally between all three.
        await AddEqualExpenseAsync(_ania, "Hotel", 300m, _aniaId);
        await AddEqualExpenseAsync(_bartek, "Jedzenie", 150m, _bartekId);

        var result = await GetBalancesAsync(_bartek);

        Assert.Equal("PLN", result.Currency);
        Assert.Equal(
            [("ania", 150m), ("bartek", 0m), ("celina", -150m)],
            result.Balances.Select(b => (b.DisplayName, b.Net)));
        var transfer = Assert.Single(result.Transfers);
        Assert.Equal((_celinaId, "celina", _aniaId, "ania", 150m),
            (transfer.FromUserId, transfer.FromDisplayName, transfer.ToUserId, transfer.ToDisplayName, transfer.Amount));
    }

    [Fact]
    public async Task Leftover_grosz_shows_up_in_the_balances()
    {
        await GivenTripAsync();
        await AddEqualExpenseAsync(_ania, "Pizza", 100m, _aniaId); // shares 33.34 (Ania) + 33.33 + 33.33

        var result = await GetBalancesAsync(_ania);

        Assert.Equal([66.66m, -33.33m, -33.33m], result.Balances.Select(b => b.Net));
        Assert.Equal(0m, result.Balances.Sum(b => b.Net));
        Assert.Equal(2, result.Transfers.Count);
        Assert.All(result.Transfers, t => Assert.Equal(_aniaId, t.ToUserId));
    }

    [Fact]
    public async Task New_group_has_everyone_at_zero_and_nothing_to_pay()
    {
        await GivenTripAsync();

        var result = await GetBalancesAsync(_ania);

        Assert.Equal(3, result.Balances.Count);
        Assert.All(result.Balances, b => Assert.Equal(0m, b.Net));
        Assert.Empty(result.Transfers);
    }

    [Fact]
    public async Task Changing_and_deleting_expenses_updates_the_balances()
    {
        await GivenTripAsync();
        var created = await AddEqualExpenseAsync(_ania, "Hotel", 300m, _aniaId);

        // Change: it was actually Bartek who paid.
        var changed = await SendAsync(HttpMethod.Put, $"/groups/{_groupId}/expenses/{created.Id}", _ania, new
        {
            description = "Hotel", amount = 300m, paidByUserId = _bartekId, splitMethod = "equal", version = created.Version,
            participants = new[] { new { userId = _aniaId }, new { userId = _bartekId }, new { userId = _celinaId } },
        });
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal([-100m, 200m, -100m], (await GetBalancesAsync(_ania)).Balances.Select(b => b.Net));

        await SendAsync(HttpMethod.Delete, $"/groups/{_groupId}/expenses/{created.Id}", _ania);

        Assert.All((await GetBalancesAsync(_ania)).Balances, b => Assert.Equal(0m, b.Net));
    }

    [Fact]
    public async Task Outsider_gets_404_and_login_is_required()
    {
        await GivenTripAsync();
        var outsider = await CreateUserAndLoginAsync("obcy@example.pl");

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/groups/{_groupId}/balances", outsider)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/groups/{Guid.NewGuid()}/balances", _ania)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, $"/groups/{_groupId}/balances", null)).StatusCode);
    }

    // ---------- helpers ----------

    private async Task GivenTripAsync()
    {
        _ania = await CreateUserAndLoginAsync("ania@example.pl");
        _bartek = await CreateUserAndLoginAsync("bartek@example.pl");
        await CreateUserAndLoginAsync("celina@example.pl");

        var group = (await (await SendAsync(HttpMethod.Post, "/groups", _ania, new { name = "Wyjazd" })).Content.ReadFromJsonAsync<GroupDetails>())!;
        _groupId = group.Id;
        await SendAsync(HttpMethod.Post, $"/groups/{_groupId}/members", _ania, new { email = "bartek@example.pl" });
        var full = (await (await SendAsync(HttpMethod.Post, $"/groups/{_groupId}/members", _ania, new { email = "celina@example.pl" })).Content.ReadFromJsonAsync<GroupDetails>())!;

        _aniaId = full.Members.Single(m => m.Email == "ania@example.pl").UserId;
        _bartekId = full.Members.Single(m => m.Email == "bartek@example.pl").UserId;
        _celinaId = full.Members.Single(m => m.Email == "celina@example.pl").UserId;
    }

    private async Task<IdOnly> AddEqualExpenseAsync(string token, string description, decimal amount, Guid paidBy)
    {
        var response = await SendAsync(HttpMethod.Post, $"/groups/{_groupId}/expenses", token, new
        {
            description, amount, paidByUserId = paidBy, splitMethod = "equal",
            participants = new[] { new { userId = _aniaId }, new { userId = _bartekId }, new { userId = _celinaId } },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<IdOnly>())!;
    }

    private async Task<GetBalances.Response> GetBalancesAsync(string token)
    {
        var response = await SendAsync(HttpMethod.Get, $"/groups/{_groupId}/balances", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<GetBalances.Response>())!;
    }

    private sealed record IdOnly(Guid Id, uint Version);
}
