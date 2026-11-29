using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using ExpenseSplitter.Domain.Users;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ExpenseSplitter.Api.Features.Groups;

/// <summary>
/// POST /groups/{id}/members: adds a person (by the email of their account) to the group.
/// Any member may do it: all members are equal (ADR-0010).
/// </summary>
public static class AddMember
{
    public sealed record Request(
        [property: Required, EmailAddress, MaxLength(User.EmailMaxLength)] string Email);

    public static void Map(IEndpointRouteBuilder group) =>
        group.MapPost("/{id:guid}/members", HandleAsync).RequireAuthorization();

    public static async Task<Results<Ok<GroupDetails>, ProblemHttpResult>> HandleAsync(
        Guid id, Request request, ClaimsPrincipal principal, AppDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (principal.GetUserId() is not { } userId)
        {
            return GroupQueries.InvalidToken();
        }

        var group = await db.Groups.Include(g => g.Members)
            .SingleOrDefaultAsync(g => g.Id == id && g.Members.Any(m => m.UserId == userId), ct);
        if (group is null)
        {
            return GroupQueries.NotFound();
        }

        var email = User.NormalizeEmail(request.Email);
        var newMemberId = await db.Users.Where(u => u.Email == email).Select(u => (Guid?)u.Id).SingleOrDefaultAsync(ct);
        if (newMemberId is null)
        {
            // Every member needs an account (decision 9A).
            return TypedResults.Problem("No account uses this email. Ask the person to register first.", statusCode: StatusCodes.Status404NotFound, title: "User not found");
        }

        if (!group.AddMember(newMemberId.Value, time.GetUtcNow()))
        {
            return AlreadyMember();
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return AlreadyMember(); // someone added the same person a moment earlier
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            return GroupQueries.NotFound(); // the group was deleted a moment earlier
        }

        // 200, not 201: the group already existed, we only changed it.
        var details = await GroupQueries.LoadForMemberAsync(db, id, userId, ct);
        return details is null ? GroupQueries.NotFound() : TypedResults.Ok(details);
    }

    private static ProblemHttpResult AlreadyMember() =>
        TypedResults.Problem("This person is already in the group.", statusCode: StatusCodes.Status409Conflict, title: "Already a member");
}
