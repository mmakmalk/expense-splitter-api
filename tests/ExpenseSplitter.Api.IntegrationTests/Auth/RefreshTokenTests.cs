using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ExpenseSplitter.Api.Features.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using ExpenseSplitter.Api.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ExpenseSplitter.Api.IntegrationTests.Auth;

[Collection(ApiCollection.Name)]
public class RefreshTokenTests(ApiFactory api) : IntegrationTest(api)
{
    private const string Email = "ania@example.pl";
    private const string Password = "correct-horse-battery";

    [Fact]
    public async Task Login_returns_a_refresh_token_valid_for_7_days()
    {
        var tokens = await RegisterAndLoginAsync();

        Assert.False(string.IsNullOrWhiteSpace(tokens.RefreshToken));
        Assert.Equal(Api.Time.GetUtcNow().AddDays(7), tokens.RefreshTokenExpiresAt);
    }

    [Fact]
    public async Task Database_stores_only_a_hash_of_the_refresh_token()
    {
        var tokens = await RegisterAndLoginAsync();

        await using var scope = Api.Services.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<AppDbContext>().RefreshTokens.SingleAsync();
        Assert.NotEqual(tokens.RefreshToken, stored.TokenHash);
        Assert.Equal(64, stored.TokenHash.Length);
    }

    [Fact]
    public async Task Expired_access_token_can_be_replaced_without_password()
    {
        var tokens = await RegisterAndLoginAsync();
        Api.Time.Advance(TimeSpan.FromMinutes(20));
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetMeAsync(tokens.AccessToken)).StatusCode);

        var refreshed = await RefreshAsync(tokens.RefreshToken);

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var fresh = (await refreshed.Content.ReadFromJsonAsync<TokenResponse>())!;
        Assert.NotEqual(tokens.RefreshToken, fresh.RefreshToken); // rotation: a new pass every time
        Assert.Equal(HttpStatusCode.OK, (await GetMeAsync(fresh.AccessToken)).StatusCode);
    }

    [Fact]
    public async Task Using_an_old_refresh_token_again_revokes_the_whole_family()
    {
        var first = await RegisterAndLoginAsync();
        var second = (await (await RefreshAsync(first.RefreshToken)).Content.ReadFromJsonAsync<TokenResponse>())!;

        // A thief replays the first (already used) token:
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(first.RefreshToken)).StatusCode);

        // ...so the newest token stops working too: the real user must log in again.
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(second.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Other_logins_are_not_affected_by_revoking_one_family()
    {
        var phone = await RegisterAndLoginAsync();
        var laptop = await LoginAsync();

        await LogoutAsync(phone.RefreshToken);

        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(laptop.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Refresh_token_stops_working_after_7_days_without_use()
    {
        var tokens = await RegisterAndLoginAsync();

        Api.Time.Advance(TimeSpan.FromDays(7) + TimeSpan.FromMinutes(1));

        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(tokens.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Each_refresh_gives_a_fresh_7_days()
    {
        var tokens = await RegisterAndLoginAsync();

        Api.Time.Advance(TimeSpan.FromDays(6));
        var day6 = (await (await RefreshAsync(tokens.RefreshToken)).Content.ReadFromJsonAsync<TokenResponse>())!;

        Api.Time.Advance(TimeSpan.FromDays(6)); // 12 days after login, 6 after last use
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(day6.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Logout_makes_the_refresh_token_useless()
    {
        var tokens = await RegisterAndLoginAsync();

        var logout = await LogoutAsync(tokens.RefreshToken);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(tokens.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Logout_with_unknown_token_still_returns_204()
    {
        Assert.Equal(HttpStatusCode.NoContent, (await LogoutAsync("does-not-exist")).StatusCode);
    }

    [Fact]
    public async Task Unknown_or_empty_refresh_token_is_rejected()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync("does-not-exist")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await RefreshAsync("")).StatusCode);
    }

    [Fact]
    public async Task Same_token_used_twice_at_once_is_treated_as_theft()
    {
        var tokens = await RegisterAndLoginAsync();

        // A thief and the real user fire at the very same moment.
        var results = await Task.WhenAll(RefreshAsync(tokens.RefreshToken), RefreshAsync(tokens.RefreshToken));

        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.OK));
        var winner = (await results.Single(r => r.IsSuccessStatusCode).Content.ReadFromJsonAsync<TokenResponse>())!;
        // The second use was detected as reuse, so even the winner's new pass is dead.
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(winner.RefreshToken)).StatusCode);
        Assert.Equal(0, await CountActiveTokensAsync());
    }

    [Fact]
    public async Task Logout_at_the_same_moment_as_a_refresh_leaves_no_working_token()
    {
        var tokens = await RegisterAndLoginAsync();

        await Task.WhenAll(RefreshAsync(tokens.RefreshToken), LogoutAsync(tokens.RefreshToken));

        // Whichever ran first, the family must end up fully revoked.
        Assert.Equal(0, await CountActiveTokensAsync());
    }

    [Fact]
    public async Task Retrying_a_refresh_with_the_same_token_logs_the_session_out()
    {
        // Known trade-off (ADR-0009): a client that lost the response and retries looks like a thief.
        var tokens = await RegisterAndLoginAsync();
        var fresh = (await (await RefreshAsync(tokens.RefreshToken)).Content.ReadFromJsonAsync<TokenResponse>())!;

        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(tokens.RefreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(fresh.RefreshToken)).StatusCode);
    }

    private async Task<int> CountActiveTokensAsync()
    {
        await using var scope = Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.RefreshTokens.CountAsync(t => t.RevokedAt == null);
    }

    // ---------- helpers ----------

    private async Task<TokenResponse> RegisterAndLoginAsync()
    {
        (await Client.PostAsJsonAsync("/auth/register", new { email = Email, displayName = "Ania", password = Password }))
            .EnsureSuccessStatusCode();
        return await LoginAsync();
    }

    private async Task<TokenResponse> LoginAsync()
    {
        var response = await Client.PostAsJsonAsync("/auth/login", new { email = Email, password = Password });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TokenResponse>())!;
    }

    private Task<HttpResponseMessage> RefreshAsync(string refreshToken) =>
        Client.PostAsJsonAsync("/auth/refresh", new { refreshToken });

    private Task<HttpResponseMessage> LogoutAsync(string refreshToken) =>
        Client.PostAsJsonAsync("/auth/logout", new { refreshToken });

    private Task<HttpResponseMessage> GetMeAsync(string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return Client.SendAsync(request);
    }
}
