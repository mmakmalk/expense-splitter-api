using System.ComponentModel.DataAnnotations;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using ExpenseSplitter.Domain.Users;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Api.Features.Auth;

/// <summary>POST /auth/login: email + password → access token (15 min) + refresh token (7 days).</summary>
public static class Login
{
    public sealed record Request(
        [property: Required, MaxLength(User.EmailMaxLength)] string Email,
        [property: Required, MaxLength(Register.PasswordMaxLength)] string Password);

    public static void Map(IEndpointRouteBuilder group) =>
        group.MapPost("/login", HandleAsync).AllowAnonymous();

    public static async Task<Results<Ok<TokenResponse>, ProblemHttpResult>> HandleAsync(
        Request request,
        AppDbContext db,
        PasswordHashing passwords,
        AccessTokenIssuer accessTokens,
        RefreshTokenIssuer refreshTokens,
        CancellationToken ct)
    {
        var email = User.NormalizeEmail(request.Email);
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == email, ct);

        if (user is null)
        {
            passwords.VerifyAgainstDummy(request.Password);
            return InvalidCredentials();
        }

        var check = passwords.Verify(user.PasswordHash, request.Password);
        if (check == PasswordCheck.Wrong)
        {
            return InvalidCredentials();
        }

        if (check == PasswordCheck.CorrectButRehashNeeded)
        {
            user.ReplacePasswordHash(passwords.Hash(request.Password));
        }

        // Every login starts a new token family (one per device/session).
        var tokens = TokenPair.Issue(user, Guid.CreateVersion7(), accessTokens, refreshTokens, db);
        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(tokens);
    }

    // Same answer for "no such email" and "wrong password": don't reveal which accounts exist.
    private static ProblemHttpResult InvalidCredentials() =>
        TypedResults.Problem("Email or password is incorrect.", statusCode: StatusCodes.Status401Unauthorized, title: "Invalid credentials");
}
