using System.ComponentModel.DataAnnotations;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using ExpenseSplitter.Domain.Users;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ExpenseSplitter.Api.Features.Auth;

/// <summary>POST /auth/register: creates an account. Does not log in (call /auth/login next).</summary>
public static class Register
{
    public const int PasswordMinLength = 8;
    public const int PasswordMaxLength = 128;

    // Checked automatically before HandleAsync runs (ADR-0008). Invalid data → 400 with a list of errors.
    public sealed record Request(
        [property: Required, EmailAddress, MaxLength(User.EmailMaxLength)] string Email,
        [property: Required, MaxLength(User.DisplayNameMaxLength)] string DisplayName,
        [property: Required, MinLength(PasswordMinLength), MaxLength(PasswordMaxLength)] string Password);

    public sealed record Response(Guid Id, string Email, string DisplayName);

    public static void Map(IEndpointRouteBuilder group) =>
        group.MapPost("/register", HandleAsync).AllowAnonymous();

    public static async Task<Results<Created<Response>, ProblemHttpResult>> HandleAsync(
        Request request, AppDbContext db, PasswordHashing passwords, TimeProvider time, CancellationToken ct)
    {
        var email = User.NormalizeEmail(request.Email);
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
        {
            return EmailTaken();
        }

        User user;
        try
        {
            user = User.Create(request.Email, request.DisplayName, passwords.Hash(request.Password), time.GetUtcNow());
        }
        catch (ArgumentException)
        {
            // Rare: passed the request checks but not the domain rules (e.g. only spaces).
            return TypedResults.Problem("Email or display name is not valid.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid data");
        }

        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Two registrations with the same email at the same moment: the unique index decides.
            return EmailTaken();
        }

        return TypedResults.Created("/auth/me", new Response(user.Id, user.Email, user.DisplayName));
    }

    private static ProblemHttpResult EmailTaken() =>
        TypedResults.Problem("An account with this email already exists.", statusCode: StatusCodes.Status409Conflict, title: "Email already registered");
}
