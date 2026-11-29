using System.Net.Http.Headers;
using System.Net.Http.Json;
using ExpenseSplitter.Api.Features.Auth;

namespace ExpenseSplitter.Api.IntegrationTests.Infrastructure;

/// <summary>
/// All integration test classes share one ApiFactory (one database container).
/// xUnit runs classes in the same collection one after another, so tests never clean the database under each other.
/// </summary>
[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "Api";
}

/// <summary>
/// Base class for integration tests: gives an HttpClient and starts each test with an empty database.
/// Usage: <c>[Collection(ApiCollection.Name)] public class GroupsTests(ApiFactory api) : IntegrationTest(api)</c>
/// </summary>
public abstract class IntegrationTest(ApiFactory api) : IAsyncLifetime
{
    protected const string DefaultPassword = "correct-horse-battery";

    protected ApiFactory Api { get; } = api;

    protected HttpClient Client { get; } = api.CreateClient();

    public Task InitializeAsync() => Api.ResetDatabaseAsync();

    public Task DisposeAsync()
    {
        Client.Dispose();
        return Task.CompletedTask;
    }

    /// <summary>Registers an account (display name = part before '@') and returns its access token.</summary>
    protected async Task<string> CreateUserAndLoginAsync(string email)
    {
        (await Client.PostAsJsonAsync("/auth/register", new { email, displayName = email.Split('@')[0], password = DefaultPassword }))
            .EnsureSuccessStatusCode();
        var login = await Client.PostAsJsonAsync("/auth/login", new { email, password = DefaultPassword });
        login.EnsureSuccessStatusCode();
        return (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
    }

    /// <summary>Sends a request as the given user (token = null → no Authorization header).</summary>
    protected Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return Client.SendAsync(request);
    }
}
