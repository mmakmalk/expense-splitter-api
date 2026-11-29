using System.Security.Claims;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Api.Features.Groups;

/// <summary>GET /groups: the groups the caller is a member of, newest first.</summary>
public static class ListMyGroups
{
    public sealed record Item(Guid Id, string Name, int MemberCount, DateTimeOffset CreatedAt);

    public static void Map(IEndpointRouteBuilder group) =>
        group.MapGet("/", HandleAsync).RequireAuthorization();

    public static async Task<Results<Ok<List<Item>>, ProblemHttpResult>> HandleAsync(
        ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
    {
        if (principal.GetUserId() is not { } userId)
        {
            return GroupQueries.InvalidToken();
        }

        var groups = await db.Groups.AsNoTracking()
            .Where(g => g.Members.Any(m => m.UserId == userId))
            .OrderByDescending(g => g.CreatedAt)
            .ThenByDescending(g => g.Id) // UUID v7 is time-ordered: a stable order for groups created in the same instant
            .Select(g => new Item(g.Id, g.Name, g.Members.Count, g.CreatedAt))
            .ToListAsync(ct);

        return TypedResults.Ok(groups);
    }
}
