using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using ExpenseSplitter.Domain.Amounts;
using ExpenseSplitter.Domain.Groups;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ExpenseSplitter.Api.Features.Groups;

/// <summary>POST /groups: creates a group. The caller becomes its creator and first member.</summary>
public static class CreateGroup
{
    /// <param name="Currency">Optional ISO code, e.g. "EUR". Default "PLN". One currency per group (ADR-0011).</param>
    public sealed record Request(
        [property: Required, MaxLength(Group.NameMaxLength)] string Name,
        [property: MaxLength(Currency.CodeLength)] string? Currency = null);

    public static void Map(IEndpointRouteBuilder group) =>
        group.MapPost("/", HandleAsync).RequireAuthorization();

    public static async Task<Results<Created<GroupDetails>, ProblemHttpResult>> HandleAsync(
        Request request, ClaimsPrincipal principal, AppDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (principal.GetUserId() is not { } userId)
        {
            return GroupQueries.InvalidToken();
        }

        Currency? currency = null;
        if (request.Currency is not null)
        {
            try
            {
                currency = Currency.Of(request.Currency);
            }
            catch (ArgumentException)
            {
                return TypedResults.Problem("Currency must be a three-letter code, e.g. PLN or EUR.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid data");
            }
        }

        Group created;
        try
        {
            created = Group.Create(request.Name, userId, time.GetUtcNow(), currency);
        }
        catch (ArgumentException)
        {
            // Passed [Required] but is only spaces.
            return TypedResults.Problem("The group name is empty.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid data");
        }

        db.Groups.Add(created);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            // Valid token, but the account behind it no longer exists.
            return GroupQueries.InvalidToken();
        }

        var details = await GroupQueries.LoadForMemberAsync(db, created.Id, userId, ct);
        return details is null
            ? GroupQueries.NotFound() // deleted again in the same instant
            : TypedResults.Created($"/groups/{created.Id}", details);
    }
}
