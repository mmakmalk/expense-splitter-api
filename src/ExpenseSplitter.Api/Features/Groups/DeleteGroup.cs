using System.Security.Claims;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Api.Features.Groups;

/// <summary>
/// DELETE /groups/{id}: only the creator may delete a group (ADR-0010).
/// Other members get 403 (they can see the group, so hiding it makes no sense); outsiders get 404.
/// </summary>
public static class DeleteGroup
{
    public static void Map(IEndpointRouteBuilder group) =>
        group.MapDelete("/{id:guid}", HandleAsync).RequireAuthorization();

    public static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
    {
        if (principal.GetUserId() is not { } userId)
        {
            return GroupQueries.InvalidToken();
        }

        var group = await db.Groups.AsNoTracking().Include(g => g.Members)
            .SingleOrDefaultAsync(g => g.Id == id && g.Members.Any(m => m.UserId == userId), ct);
        if (group is null)
        {
            return GroupQueries.NotFound();
        }

        if (!group.CanBeDeletedBy(userId))
        {
            return TypedResults.Problem("Only the person who created the group can delete it.", statusCode: StatusCodes.Status403Forbidden, title: "Not allowed");
        }

        // Members are removed by the database (ON DELETE CASCADE).
        await db.Groups.Where(g => g.Id == id).ExecuteDeleteAsync(ct);
        return TypedResults.NoContent();
    }
}
