using System.Net;
using System.Net.Http.Json;
using ExpenseSplitter.Api.Features.Balances;
using ExpenseSplitter.Api.Features.Groups;
using ExpenseSplitter.Api.Features.Settlements;
using ExpenseSplitter.Api.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace ExpenseSplitter.Api.IntegrationTests.Settlements;

[Collection(ApiCollection.Name)]
public class SettlementsTests(ApiFactory api) : IntegrationTest(api)
{
    private string _ania = "";
    private string _bartek = "";
    private string _celina = "";
    private Guid _aniaId;
    private Guid _bartekId;
    private Guid _celinaId;
    private Guid _groupId;

    [Fact]
    public async Task Celina_pays_Ania_and_everyone_is_settled()
    {
        await GivenBoardExampleAsync(); // Ania +150, Bartek 0, Celina -150

        var response = await RecordAsync(_celina, _celinaId, _aniaId, 150m);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var settlement = (await response.Content.ReadFromJsonAsync<SettlementDetails>())!;
        Assert.Equal((_celinaId, _aniaId, 150m, _celinaId), (settlement.FromUserId, settlement.ToUserId, settlement.Amount, settlement.RecordedByUserId));
        var balances = await GetBalancesAsync(_ania);
        Assert.All(balances.Balances, b => Assert.Equal(0m, b.Net));
        Assert.Empty(balances.Transfers);
    }

    [Fact]
    public async Task The_receiver_can_record_it_too_and_partial_payments_count()
    {
        await GivenBoardExampleAsync();

        Assert.Equal(HttpStatusCode.Created, (await RecordAsync(_ania, _celinaId, _aniaId, 50m)).StatusCode);

        var balances = await GetBalancesAsync(_ania);
        Assert.Equal([100m, 0m, -100m], balances.Balances.Select(b => b.Net));
        Assert.Equal(100m, Assert.Single(balances.Transfers).Amount);
    }

    [Fact]
    public async Task Someone_not_involved_cannot_record_it()
    {
        await GivenBoardExampleAsync();

        var response = await RecordAsync(_bartek, _celinaId, _aniaId, 150m);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(-150m, (await GetBalancesAsync(_ania)).Balances.Single(b => b.UserId == _celinaId).Net);
    }

    [Fact]
    public async Task Invalid_repayments_return_400()
    {
        await GivenBoardExampleAsync();
        var outsider = await CreateUserAndLoginAsync("obcy@example.pl");
        var outsiderId = await UserIdAsync(outsider);

        var toSelf = await RecordAsync(_ania, _aniaId, _aniaId, 10m);
        var zero = await RecordAsync(_ania, _aniaId, _bartekId, 0m);
        var tooPrecise = await RecordAsync(_ania, _aniaId, _bartekId, 10.001m);
        var toOutsider = await RecordAsync(_ania, _aniaId, outsiderId, 10m);
        var missing = await SendAsync(HttpMethod.Post, $"/groups/{_groupId}/settlements", _ania, new { amount = 10m });

        Assert.Equal(HttpStatusCode.BadRequest, toSelf.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, zero.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooPrecise.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, toOutsider.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal("Invalid repayment", (await toSelf.Content.ReadFromJsonAsync<ProblemDetails>())!.Title);
    }

    [Fact]
    public async Task List_shows_repayments_to_members_only()
    {
        await GivenBoardExampleAsync();
        await RecordAsync(_celina, _celinaId, _aniaId, 50m);
        Api.Time.Advance(TimeSpan.FromMinutes(1));
        await RecordAsync(_celina, _celinaId, _aniaId, 100m);
        var outsider = await CreateUserAndLoginAsync("obcy@example.pl");

        var list = (await (await SendAsync(HttpMethod.Get, $"/groups/{_groupId}/settlements", _bartek)).Content.ReadFromJsonAsync<List<SettlementDetails>>())!;

        Assert.Equal([100m, 50m], list.Select(s => s.Amount)); // newest first
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/groups/{_groupId}/settlements", outsider)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await RecordAsync(outsider, _celinaId, _aniaId, 1m)).StatusCode);
    }

    [Fact]
    public async Task Receiver_can_delete_a_fake_repayment_and_the_debt_comes_back()
    {
        await GivenBoardExampleAsync();
        // Celina claims she paid, but she didn't.
        var fake = (await (await RecordAsync(_celina, _celinaId, _aniaId, 150m)).Content.ReadFromJsonAsync<SettlementDetails>())!;
        var url = $"/groups/{_groupId}/settlements/{fake.Id}";

        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Delete, url, _bartek)).StatusCode); // not involved
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, url, _ania)).StatusCode);   // decision 18A
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Delete, url, _ania)).StatusCode);

        Assert.Equal(-150m, (await GetBalancesAsync(_ania)).Balances.Single(b => b.UserId == _celinaId).Net);
    }

    [Fact]
    public async Task Recorder_can_delete_their_own_mistake()
    {
        await GivenBoardExampleAsync();
        var mistake = (await (await RecordAsync(_celina, _celinaId, _aniaId, 1500m)).Content.ReadFromJsonAsync<SettlementDetails>())!;

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/groups/{_groupId}/settlements/{mistake.Id}", _celina)).StatusCode);
        Assert.Equal(-150m, (await GetBalancesAsync(_ania)).Balances.Single(b => b.UserId == _celinaId).Net);
    }

    [Fact]
    public async Task Giver_can_delete_a_repayment_the_receiver_recorded()
    {
        await GivenBoardExampleAsync();
        var recordedByAnia = (await (await RecordAsync(_ania, _celinaId, _aniaId, 150m)).Content.ReadFromJsonAsync<SettlementDetails>())!;

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/groups/{_groupId}/settlements/{recordedByAnia.Id}", _celina)).StatusCode);
        Assert.Equal(-150m, (await GetBalancesAsync(_ania)).Balances.Single(b => b.UserId == _celinaId).Net);
    }

    [Fact]
    public async Task Every_settlements_endpoint_requires_login()
    {
        var url = $"/groups/{Guid.NewGuid()}/settlements";

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Post, url, null, new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, url, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Delete, $"{url}/{Guid.NewGuid()}", null)).StatusCode);
    }

    // ---------- helpers ----------

    /// <summary>Ania paid 300 (hotel), Bartek 150 (food), both split equally → Ania +150, Bartek 0, Celina -150.</summary>
    private async Task GivenBoardExampleAsync()
    {
        _ania = await CreateUserAndLoginAsync("ania@example.pl");
        _bartek = await CreateUserAndLoginAsync("bartek@example.pl");
        _celina = await CreateUserAndLoginAsync("celina@example.pl");

        _groupId = (await (await SendAsync(HttpMethod.Post, "/groups", _ania, new { name = "Wyjazd" })).Content.ReadFromJsonAsync<GroupDetails>())!.Id;
        await SendAsync(HttpMethod.Post, $"/groups/{_groupId}/members", _ania, new { email = "bartek@example.pl" });
        var full = (await (await SendAsync(HttpMethod.Post, $"/groups/{_groupId}/members", _ania, new { email = "celina@example.pl" })).Content.ReadFromJsonAsync<GroupDetails>())!;
        _aniaId = full.Members.Single(m => m.Email == "ania@example.pl").UserId;
        _bartekId = full.Members.Single(m => m.Email == "bartek@example.pl").UserId;
        _celinaId = full.Members.Single(m => m.Email == "celina@example.pl").UserId;

        await AddEqualExpenseAsync(_ania, "Hotel", 300m, _aniaId);
        await AddEqualExpenseAsync(_bartek, "Jedzenie", 150m, _bartekId);
    }

    private async Task AddEqualExpenseAsync(string token, string description, decimal amount, Guid paidBy)
    {
        var response = await SendAsync(HttpMethod.Post, $"/groups/{_groupId}/expenses", token, new
        {
            description, amount, paidByUserId = paidBy, splitMethod = "equal",
            participants = new[] { new { userId = _aniaId }, new { userId = _bartekId }, new { userId = _celinaId } },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private Task<HttpResponseMessage> RecordAsync(string token, Guid from, Guid to, decimal amount) =>
        SendAsync(HttpMethod.Post, $"/groups/{_groupId}/settlements", token, new { fromUserId = from, toUserId = to, amount });

    private async Task<GetBalances.Response> GetBalancesAsync(string token) =>
        (await (await SendAsync(HttpMethod.Get, $"/groups/{_groupId}/balances", token)).Content.ReadFromJsonAsync<GetBalances.Response>())!;

    private async Task<Guid> UserIdAsync(string token) =>
        (await (await SendAsync(HttpMethod.Get, "/auth/me", token)).Content.ReadFromJsonAsync<ExpenseSplitter.Api.Features.Auth.GetMe.Response>())!.Id;
}
