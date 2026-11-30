using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ExpenseSplitter.Api.Features.Expenses;
using ExpenseSplitter.Api.Features.Groups;
using ExpenseSplitter.Api.IntegrationTests.Infrastructure;
using ExpenseSplitter.Domain;
using ExpenseSplitter.Domain.Expenses;
using Microsoft.AspNetCore.Mvc;

namespace ExpenseSplitter.Api.IntegrationTests.Expenses;

[Collection(ApiCollection.Name)]
public class ExpensesTests(ApiFactory api) : IntegrationTest(api)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private string _ania = "";
    private string _bartek = "";
    private Guid _aniaId;
    private Guid _bartekId;
    private Guid _celinaId;
    private GroupDetails _trip = null!;

    // ---------- POST /groups/{groupId}/expenses ----------

    [Fact]
    public async Task Equal_split_of_100_for_three_gives_33_34_33_33_33_33()
    {
        await GivenTripWithAniaBartekCelinaAsync();

        var response = await AddExpenseAsync(_ania, new
        {
            description = "Pizza", amount = 100.00m, paidByUserId = _aniaId, splitMethod = "equal",
            participants = new[] { new { userId = _aniaId }, new { userId = _bartekId }, new { userId = _celinaId } },
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var expense = (await response.Content.ReadFromJsonAsync<ExpenseDetails>(Json))!;
        Assert.Equal($"/groups/{_trip.Id}/expenses/{expense.Id}", response.Headers.Location?.ToString());
        Assert.Equal(100.00m, expense.Amount);
        Assert.Equal("PLN", expense.Currency);
        Assert.Equal(SplitMethod.Equal, expense.SplitMethod);
        Assert.Equal([33.34m, 33.33m, 33.33m], expense.Shares.Select(s => s.Amount));
        Assert.Equal(_aniaId, expense.CreatedByUserId);
    }

    [Fact]
    public async Task Exact_percent_and_shares_splits_work()
    {
        await GivenTripWithAniaBartekCelinaAsync();

        var exact = await ReadAsync(await AddExpenseAsync(_ania, new
        {
            description = "Bilety", amount = 120m, paidByUserId = _aniaId, splitMethod = "exact",
            participants = new object[] { new { userId = _aniaId, amount = 40m }, new { userId = _bartekId, amount = 80m } },
        }));
        var percent = await ReadAsync(await AddExpenseAsync(_ania, new
        {
            description = "Hotel", amount = 300m, paidByUserId = _bartekId, splitMethod = "percent",
            participants = new object[] { new { userId = _aniaId, weight = 50 }, new { userId = _bartekId, weight = 25 }, new { userId = _celinaId, weight = 25 } },
        }));
        var shares = await ReadAsync(await AddExpenseAsync(_bartek, new
        {
            description = "Obiad", amount = 100m, paidByUserId = _bartekId, splitMethod = "shares",
            participants = new object[] { new { userId = _aniaId, weight = 2 }, new { userId = _bartekId, weight = 1 } },
        }));

        Assert.Equal([40m, 80m], exact.Shares.Select(s => s.Amount));
        Assert.Equal([150m, 75m, 75m], percent.Shares.Select(s => s.Amount));
        Assert.Equal([66.67m, 33.33m], shares.Shares.Select(s => s.Amount));
        Assert.Equal([2, 1], shares.Shares.Select(s => s.Weight!.Value));
    }

    [Fact]
    public async Task Group_in_euro_records_expenses_in_euro()
    {
        await GivenTripWithAniaBartekCelinaAsync(currency: "eur");

        var expense = await ReadAsync(await AddExpenseAsync(_ania, EqualExpense(10m, _aniaId, _aniaId)));

        Assert.Equal("EUR", _trip.Currency);
        Assert.Equal("EUR", expense.Currency);
    }

    [Fact]
    public async Task Missing_fields_return_400_listing_them()
    {
        await GivenTripWithAniaBartekCelinaAsync();

        var response = await AddExpenseAsync(_ania, new { description = "", participants = Array.Empty<object>() });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!;
        foreach (var field in new[] { "Description", "Amount", "PaidByUserId", "SplitMethod", "Participants" })
        {
            Assert.Contains(field, problem.Errors.Keys, StringComparer.OrdinalIgnoreCase);
        }
    }

    // Amounts as text, parsed to decimal: money never goes through double (CLAUDE.md, ADR-0011).
    [Theory]
    [InlineData("10.001")]   // fraction of a grosz
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("100000000.01")]
    public async Task Bad_amounts_return_400(string amount)
    {
        await GivenTripWithAniaBartekCelinaAsync();

        var response = await AddExpenseAsync(_ania, EqualExpense(decimal.Parse(amount, CultureInfo.InvariantCulture), _aniaId, _aniaId));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Business_rule_errors_return_400_with_a_readable_reason()
    {
        await GivenTripWithAniaBartekCelinaAsync();

        var response = await AddExpenseAsync(_ania, new
        {
            description = "Bilety", amount = 120m, paidByUserId = _aniaId, splitMethod = "exact",
            participants = new object[] { new { userId = _aniaId, amount = 40m }, new { userId = _bartekId, amount = 70m } },
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<ProblemDetails>())!;
        Assert.Equal("Invalid expense", problem.Title);
        Assert.Contains("110.00 PLN", problem.Detail);
    }

    [Fact]
    public async Task Payer_or_participant_outside_the_group_is_rejected()
    {
        await GivenTripWithAniaBartekCelinaAsync();
        await CreateUserAndLoginAsync("obcy@example.pl");
        var outsiderId = await UserIdAsync("obcy@example.pl");

        var outsiderPays = await AddExpenseAsync(_ania, EqualExpense(10m, outsiderId, _aniaId));
        var outsiderShares = await AddExpenseAsync(_ania, EqualExpense(10m, _aniaId, outsiderId));

        Assert.Equal(HttpStatusCode.BadRequest, outsiderPays.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, outsiderShares.StatusCode);
    }

    [Fact]
    public async Task Unknown_split_method_returns_400()
    {
        await GivenTripWithAniaBartekCelinaAsync();

        var response = await AddExpenseAsync(_ania, new
        {
            description = "X", amount = 10m, paidByUserId = _aniaId, splitMethod = "randomly",
            participants = new[] { new { userId = _aniaId } },
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Null_participant_or_numeric_split_method_return_400_not_500()
    {
        await GivenTripWithAniaBartekCelinaAsync();

        var nullParticipant = await AddExpenseAsync(_ania, new
        {
            description = "X", amount = 10m, paidByUserId = _aniaId, splitMethod = "equal", participants = new object?[] { null },
        });
        var numericMethod = await AddExpenseAsync(_ania, new
        {
            description = "X", amount = 10m, paidByUserId = _aniaId, splitMethod = 1, participants = new[] { new { userId = _aniaId } },
        });

        Assert.Equal(HttpStatusCode.BadRequest, nullParticipant.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, numericMethod.StatusCode);
    }

    [Fact]
    public async Task Weight_is_not_stored_for_an_equal_split()
    {
        await GivenTripWithAniaBartekCelinaAsync();

        var expense = await ReadAsync(await AddExpenseAsync(_ania, new
        {
            description = "X", amount = 100m, paidByUserId = _aniaId, splitMethod = "equal",
            participants = new object[] { new { userId = _aniaId, weight = 90 }, new { userId = _bartekId, weight = 10 } },
        }));

        Assert.Equal([50m, 50m], expense.Shares.Select(s => s.Amount));
        Assert.All(expense.Shares, s => Assert.Null(s.Weight));
    }

    // ---------- who can see / add ----------

    [Fact]
    public async Task Outsider_cannot_add_list_or_read_expenses()
    {
        await GivenTripWithAniaBartekCelinaAsync();
        var created = await ReadAsync(await AddExpenseAsync(_ania, EqualExpense(10m, _aniaId, _aniaId)));
        var outsider = await CreateUserAndLoginAsync("obcy@example.pl");
        var outsiderId = await UserIdAsync("obcy@example.pl");

        Assert.Equal(HttpStatusCode.NotFound, (await AddExpenseAsync(outsider, EqualExpense(10m, outsiderId, outsiderId))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/groups/{_trip.Id}/expenses", outsider)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/groups/{_trip.Id}/expenses/{created.Id}", outsider)).StatusCode);
    }

    [Fact]
    public async Task Expense_id_from_another_group_gives_404()
    {
        await GivenTripWithAniaBartekCelinaAsync();
        var created = await ReadAsync(await AddExpenseAsync(_ania, EqualExpense(10m, _aniaId, _aniaId)));
        var otherGroup = (await (await SendAsync(HttpMethod.Post, "/groups", _ania, new { name = "Inna" })).Content.ReadFromJsonAsync<GroupDetails>())!;

        var response = await SendAsync(HttpMethod.Get, $"/groups/{otherGroup.Id}/expenses/{created.Id}", _ania);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Expense not found", (await response.Content.ReadFromJsonAsync<ProblemDetails>())!.Title);
    }

    [Fact]
    public async Task Every_expenses_endpoint_requires_login()
    {
        var groupId = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Post, $"/groups/{groupId}/expenses", null, new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, $"/groups/{groupId}/expenses", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, $"/groups/{groupId}/expenses/{Guid.NewGuid()}", null)).StatusCode);
    }

    // ---------- GET list / one ----------

    [Fact]
    public async Task Any_member_sees_all_expenses_newest_first()
    {
        await GivenTripWithAniaBartekCelinaAsync();
        await AddExpenseAsync(_ania, EqualExpense(10m, _aniaId, _aniaId, "Pierwszy"));
        Api.Time.Advance(TimeSpan.FromMinutes(1));
        await AddExpenseAsync(_bartek, EqualExpense(20m, _bartekId, _bartekId, "Drugi"));

        var list = (await (await SendAsync(HttpMethod.Get, $"/groups/{_trip.Id}/expenses", _ania)).Content.ReadFromJsonAsync<List<ExpenseDetails>>(Json))!;

        Assert.Equal(["Drugi", "Pierwszy"], list.Select(e => e.Description));
    }

    [Fact]
    public async Task Get_one_returns_the_same_as_create()
    {
        await GivenTripWithAniaBartekCelinaAsync();
        var created = await ReadAsync(await AddExpenseAsync(_ania, EqualExpense(10m, _aniaId, _aniaId)));

        var fetched = (await (await SendAsync(HttpMethod.Get, $"/groups/{_trip.Id}/expenses/{created.Id}", _bartek)).Content.ReadFromJsonAsync<ExpenseDetails>(Json))!;

        Assert.Equal(created.Description, fetched.Description);
        Assert.Equal(created.Shares, fetched.Shares);
    }

    [Fact]
    public async Task Deleting_the_group_deletes_its_expenses()
    {
        await GivenTripWithAniaBartekCelinaAsync();
        await AddExpenseAsync(_ania, EqualExpense(10m, _aniaId, _aniaId));

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/groups/{_trip.Id}", _ania)).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/groups/{_trip.Id}/expenses", _ania)).StatusCode);
    }

    // ---------- PUT /groups/{groupId}/expenses/{id} (step 6c) ----------

    [Fact]
    public async Task Author_can_change_amount_payer_and_split()
    {
        await GivenTripWithAniaBartekCelinaAsync();
        var created = await ReadAsync(await AddExpenseAsync(_ania, EqualExpense(10m, _aniaId, _aniaId)));
        Api.Time.Advance(TimeSpan.FromMinutes(5));

        var response = await SendAsync(HttpMethod.Put, $"/groups/{_trip.Id}/expenses/{created.Id}", _ania, new
        {
            description = "Kawa i ciastko", amount = 30m, paidByUserId = _bartekId, splitMethod = "shares", version = created.Version,
            participants = new object[] { new { userId = _celinaId, weight = 2 }, new { userId = _bartekId, weight = 1 } },
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var changed = (await response.Content.ReadFromJsonAsync<ExpenseDetails>(Json))!;
        Assert.Equal("Kawa i ciastko", changed.Description);
        Assert.Equal(_bartekId, changed.PaidByUserId);
        Assert.Equal([_celinaId, _bartekId], changed.Shares.Select(s => s.UserId));
        Assert.Equal([20m, 10m], changed.Shares.Select(s => s.Amount));
        Assert.Equal(created.CreatedAt, changed.CreatedAt);
        Assert.Equal(Api.Time.GetUtcNow().ToStoragePrecision(), changed.UpdatedAt);

        // The change is really stored, not only returned.
        var reloaded = (await (await SendAsync(HttpMethod.Get, $"/groups/{_trip.Id}/expenses/{created.Id}", _bartek)).Content.ReadFromJsonAsync<ExpenseDetails>(Json))!;
        Assert.Equal(changed.Shares, reloaded.Shares);
    }

    [Fact]
    public async Task Other_member_cannot_change_or_delete_and_outsider_gets_404()
    {
        await GivenTripWithAniaBartekCelinaAsync();
        var created = await ReadAsync(await AddExpenseAsync(_ania, EqualExpense(10m, _aniaId, _aniaId)));
        var outsider = await CreateUserAndLoginAsync("obcy@example.pl");
        var url = $"/groups/{_trip.Id}/expenses/{created.Id}";
        var change = EqualExpense(99m, _bartekId, _bartekId);

        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Put, url, _bartek, change)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Delete, url, _bartek)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Put, url, outsider, change)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Delete, url, outsider)).StatusCode);

        // Nothing changed.
        var still = (await (await SendAsync(HttpMethod.Get, url, _ania)).Content.ReadFromJsonAsync<ExpenseDetails>(Json))!;
        Assert.Equal(10m, still.Amount);
    }

    [Fact]
    public async Task Invalid_change_returns_400_and_keeps_the_expense()
    {
        await GivenTripWithAniaBartekCelinaAsync();
        var created = await ReadAsync(await AddExpenseAsync(_ania, EqualExpense(10m, _aniaId, _aniaId)));
        var url = $"/groups/{_trip.Id}/expenses/{created.Id}";

        var badSplit = await SendAsync(HttpMethod.Put, url, _ania, new
        {
            description = "X", amount = 10m, paidByUserId = _aniaId, splitMethod = "percent", version = created.Version,
            participants = new[] { new { userId = _aniaId, weight = 50 } },
        });
        var missingFields = await SendAsync(HttpMethod.Put, url, _ania, new { description = "X" });

        Assert.Equal(HttpStatusCode.BadRequest, badSplit.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missingFields.StatusCode);
        var still = (await (await SendAsync(HttpMethod.Get, url, _ania)).Content.ReadFromJsonAsync<ExpenseDetails>(Json))!;
        Assert.Equal("Kawa", still.Description);
        Assert.Null(still.UpdatedAt);
    }

    [Fact]
    public async Task Changing_an_expense_through_another_groups_url_gives_404()
    {
        await GivenTripWithAniaBartekCelinaAsync();
        var created = await ReadAsync(await AddExpenseAsync(_ania, EqualExpense(10m, _aniaId, _aniaId)));
        var otherGroup = (await (await SendAsync(HttpMethod.Post, "/groups", _ania, new { name = "Inna" })).Content.ReadFromJsonAsync<GroupDetails>())!;

        var response = await SendAsync(HttpMethod.Put, $"/groups/{otherGroup.Id}/expenses/{created.Id}", _ania, EqualExpense(5m, _aniaId, _aniaId));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ---------- decision 15A: edits from an old copy ----------

    [Fact]
    public async Task Edit_from_an_old_copy_returns_409_and_keeps_the_newer_change()
    {
        await GivenTripWithAniaBartekCelinaAsync();
        var created = await ReadAsync(await AddExpenseAsync(_ania, EqualExpense(10m, _aniaId, _aniaId)));
        var url = $"/groups/{_trip.Id}/expenses/{created.Id}";

        // Tab 1 and tab 2 both opened the expense at `created.Version`. Tab 1 saves first:
        var tab1 = await SendAsync(HttpMethod.Put, url, _ania, EqualExpense(30m, _aniaId, _aniaId, version: created.Version));
        Assert.Equal(HttpStatusCode.OK, tab1.StatusCode);
        var afterTab1 = (await tab1.Content.ReadFromJsonAsync<ExpenseDetails>(Json))!;
        Assert.NotEqual(created.Version, afterTab1.Version);

        // Tab 2 still holds the old version:
        var tab2 = await SendAsync(HttpMethod.Put, url, _ania, EqualExpense(99m, _aniaId, _aniaId, version: created.Version));

        Assert.Equal(HttpStatusCode.Conflict, tab2.StatusCode);
        Assert.Equal("Expense changed", (await tab2.Content.ReadFromJsonAsync<ProblemDetails>())!.Title);
        var stored = (await (await SendAsync(HttpMethod.Get, url, _ania)).Content.ReadFromJsonAsync<ExpenseDetails>(Json))!;
        Assert.Equal(30m, stored.Amount); // tab 1's change survived

        // After reloading (new version) tab 2 can save.
        var retry = await SendAsync(HttpMethod.Put, url, _ania, EqualExpense(99m, _aniaId, _aniaId, version: stored.Version));
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
    }

    [Fact]
    public async Task Change_without_version_returns_400()
    {
        await GivenTripWithAniaBartekCelinaAsync();
        var created = await ReadAsync(await AddExpenseAsync(_ania, EqualExpense(10m, _aniaId, _aniaId)));

        var response = await SendAsync(HttpMethod.Put, $"/groups/{_trip.Id}/expenses/{created.Id}", _ania, EqualExpense(30m, _aniaId, _aniaId));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("version", (await response.Content.ReadFromJsonAsync<ProblemDetails>())!.Detail);
    }

    // ---------- DELETE /groups/{groupId}/expenses/{id} (step 6c) ----------

    [Fact]
    public async Task Author_can_delete_and_it_is_gone_for_everyone()
    {
        await GivenTripWithAniaBartekCelinaAsync();
        var created = await ReadAsync(await AddExpenseAsync(_ania, EqualExpense(10m, _aniaId, _aniaId)));
        var url = $"/groups/{_trip.Id}/expenses/{created.Id}";

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, url, _ania)).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, url, _bartek)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Delete, url, _ania)).StatusCode);
        var list = (await (await SendAsync(HttpMethod.Get, $"/groups/{_trip.Id}/expenses", _ania)).Content.ReadFromJsonAsync<List<ExpenseDetails>>(Json))!;
        Assert.Empty(list);
    }

    [Fact]
    public async Task Change_and_delete_require_login()
    {
        var url = $"/groups/{Guid.NewGuid()}/expenses/{Guid.NewGuid()}";

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Put, url, null, new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Delete, url, null)).StatusCode);
    }

    // ---------- helpers ----------

    private async Task GivenTripWithAniaBartekCelinaAsync(string? currency = null)
    {
        _ania = await CreateUserAndLoginAsync("ania@example.pl");
        _bartek = await CreateUserAndLoginAsync("bartek@example.pl");
        await CreateUserAndLoginAsync("celina@example.pl");

        var created = await SendAsync(HttpMethod.Post, "/groups", _ania, new { name = "Wyjazd", currency });
        _trip = (await created.Content.ReadFromJsonAsync<GroupDetails>())!;
        await SendAsync(HttpMethod.Post, $"/groups/{_trip.Id}/members", _ania, new { email = "bartek@example.pl" });
        var full = await SendAsync(HttpMethod.Post, $"/groups/{_trip.Id}/members", _ania, new { email = "celina@example.pl" });
        _trip = (await full.Content.ReadFromJsonAsync<GroupDetails>())!;

        _aniaId = _trip.Members.Single(m => m.Email == "ania@example.pl").UserId;
        _bartekId = _trip.Members.Single(m => m.Email == "bartek@example.pl").UserId;
        _celinaId = _trip.Members.Single(m => m.Email == "celina@example.pl").UserId;
    }

    private async Task<Guid> UserIdAsync(string email)
    {
        var token = (await (await Client.PostAsJsonAsync("/auth/login", new { email, password = DefaultPassword }))
            .Content.ReadFromJsonAsync<ExpenseSplitter.Api.Features.Auth.TokenResponse>())!.AccessToken;
        var me = await SendAsync(HttpMethod.Get, "/auth/me", token);
        return (await me.Content.ReadFromJsonAsync<ExpenseSplitter.Api.Features.Auth.GetMe.Response>())!.Id;
    }

    private static object EqualExpense(decimal amount, Guid paidBy, Guid participant, string description = "Kawa", uint? version = null) => new
    {
        description, amount, paidByUserId = paidBy, splitMethod = "equal", version,
        participants = new[] { new { userId = participant } },
    };

    private Task<HttpResponseMessage> AddExpenseAsync(string token, object body) =>
        SendAsync(HttpMethod.Post, $"/groups/{_trip?.Id ?? Guid.NewGuid()}/expenses", token, body);

    private static async Task<ExpenseDetails> ReadAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ExpenseDetails>(Json))!;
    }
}
