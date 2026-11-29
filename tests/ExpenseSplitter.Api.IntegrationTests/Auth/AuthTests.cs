using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using ExpenseSplitter.Api.Features.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using ExpenseSplitter.Api.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ExpenseSplitter.Api.IntegrationTests.Auth;

[Collection(ApiCollection.Name)]
public class AuthTests(ApiFactory api) : IntegrationTest(api)
{
    private const string Password = "correct-horse-battery";

    // ---------- register ----------

    [Fact]
    public async Task Register_creates_account_and_returns_201()
    {
        var response = await RegisterAsync("Ania@Example.pl", "Ania", Password);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<Register.Response>();
        Assert.Equal("ania@example.pl", body!.Email);
        Assert.Equal("Ania", body.DisplayName);
    }

    [Fact]
    public async Task Register_stores_only_a_hash_never_the_password()
    {
        await RegisterAsync("ania@example.pl", "Ania", Password);

        await using var scope = Api.Services.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.SingleAsync();
        Assert.DoesNotContain(Password, user.PasswordHash);
        Assert.True(user.PasswordHash.Length > 40);
    }

    [Fact]
    public async Task Register_with_taken_email_returns_409_even_with_different_case()
    {
        await RegisterAsync("ania@example.pl", "Ania", Password);

        var response = await RegisterAsync("ANIA@example.pl", "Druga Ania", Password);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal("Email already registered", problem!.Title);
    }

    [Fact]
    public async Task Register_with_invalid_data_returns_400_listing_each_bad_field()
    {
        var response = await RegisterAsync("not-an-email", "", "short");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Contains("Email", problem!.Errors.Keys, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("DisplayName", problem.Errors.Keys, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("Password", problem.Errors.Keys, StringComparer.OrdinalIgnoreCase);
    }

    // ---------- login ----------

    [Fact]
    public async Task Login_returns_token_that_opens_me()
    {
        await RegisterAsync("ania@example.pl", "Ania", Password);

        var token = await LoginAsync("ania@example.pl", Password);
        var me = await GetMeAsync(token);

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var body = await me.Content.ReadFromJsonAsync<GetMe.Response>();
        Assert.Equal("ania@example.pl", body!.Email);
    }

    [Fact]
    public async Task Login_with_wrong_password_and_with_unknown_email_give_the_same_401()
    {
        await RegisterAsync("ania@example.pl", "Ania", Password);

        var wrongPassword = await Client.PostAsJsonAsync("/auth/login", new { email = "ania@example.pl", password = "wrong-password" });
        var unknownEmail = await Client.PostAsJsonAsync("/auth/login", new { email = "nobody@example.pl", password = Password });

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        var a = await wrongPassword.Content.ReadFromJsonAsync<ProblemDetails>();
        var b = await unknownEmail.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal(a!.Title, b!.Title);
        Assert.Equal(a.Detail, b.Detail);
    }

    [Fact]
    public async Task Login_with_broken_hash_in_database_returns_401_not_500()
    {
        await RegisterAsync("ania@example.pl", "Ania", Password);
        await using (var scope = Api.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.ExecuteSqlRawAsync("UPDATE users SET password_hash = 'not-base64!'");
        }

        var response = await Client.PostAsJsonAsync("/auth/login", new { email = "ania@example.pl", password = Password });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ---------- the access token ----------

    [Fact]
    public async Task Me_without_token_returns_401_problem()
    {
        var response = await Client.GetAsync("/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Token_stops_working_after_15_minutes()
    {
        await RegisterAsync("ania@example.pl", "Ania", Password);
        var token = await LoginAsync("ania@example.pl", Password);

        Api.Time.Advance(TimeSpan.FromMinutes(14));
        Assert.Equal(HttpStatusCode.OK, (await GetMeAsync(token)).StatusCode);

        Api.Time.Advance(TimeSpan.FromMinutes(2)); // 16 min after login (> 15 min + 30 s tolerance)
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetMeAsync(token)).StatusCode);
    }

    [Fact]
    public async Task Token_signed_with_another_key_is_rejected()
    {
        var forged = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "expense-splitter-api",
            Audience = "expense-splitter-api",
            Expires = Api.Time.GetUtcNow().AddMinutes(10).UtcDateTime,
            NotBefore = Api.Time.GetUtcNow().UtcDateTime,
            Claims = new Dictionary<string, object> { ["sub"] = Guid.NewGuid().ToString() },
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes("attacker-key-attacker-key-attacker-key-123")),
                SecurityAlgorithms.HmacSha256),
        });

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetMeAsync(forged)).StatusCode);
    }

    [Fact]
    public async Task Unsigned_token_alg_none_is_rejected()
    {
        var unsigned = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "expense-splitter-api",
            Audience = "expense-splitter-api",
            Expires = Api.Time.GetUtcNow().AddMinutes(10).UtcDateTime,
            NotBefore = Api.Time.GetUtcNow().UtcDateTime,
            Claims = new Dictionary<string, object> { ["sub"] = Guid.NewGuid().ToString() },
        });

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetMeAsync(unsigned)).StatusCode);
    }

    // ---------- helpers ----------

    private Task<HttpResponseMessage> RegisterAsync(string email, string displayName, string password) =>
        Client.PostAsJsonAsync("/auth/register", new { email, displayName, password });

    private async Task<string> LoginAsync(string email, string password)
    {
        var response = await Client.PostAsJsonAsync("/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Login.Response>())!.AccessToken;
    }

    private Task<HttpResponseMessage> GetMeAsync(string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return Client.SendAsync(request);
    }
}
