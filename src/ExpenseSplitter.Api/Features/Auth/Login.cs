using System.ComponentModel.DataAnnotations;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using ExpenseSplitter.Domain.Users;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Api.Features.Auth;

/// <summary>POST /auth/login: email + password → access token (JWT, 15 min).</summary>
public static class Login
{
    public sealed record Request(
        [property: Required, MaxLength(User.EmailMaxLength)] string Email,
        [property: Required, MaxLength(Register.PasswordMaxLength)] string Password);

    public sealed record Response(string AccessToken, DateTimeOffset AccessTokenExpiresAt, string TokenType = "Bearer");

    public static void Map(IEndpointRouteBuilder group) =>
        group.MapPost("/login", HandleAsync).AllowAnonymous();

    public static async Task<Results<Ok<Response>, ProblemHttpResult>> HandleAsync(
        Request request, AppDbContext db, PasswordHashing passwords, AccessTokenIssuer tokens, CancellationToken ct)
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
            await db.SaveChangesAsync(ct);
        }

        var token = tokens.Create(user);
        return TypedResults.Ok(new Response(token.Token, token.ExpiresAt));
    }

    // Same answer for "no such email" and "wrong password": don't reveal which accounts exist.
    private static ProblemHttpResult InvalidCredentials() =>
        TypedResults.Problem("Email or password is incorrect.", statusCode: StatusCodes.Status401Unauthorized, title: "Invalid credentials");
}
