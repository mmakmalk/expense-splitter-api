using System.Security.Claims;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ExpenseSplitter.Api.Features.Groups;

/// <summary>GET /groups/{id}: one group with its members. Non-members get 404.</summary>
public static class GetGroup
{
    public static void Map(IEndpointRouteBuilder group) =>
        group.MapGet("/{id:guid}", HandleAsync).RequireAuthorization();

    public static async Task<Results<Ok<GroupDetails>, ProblemHttpResult>> HandleAsync(
        Guid id, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
    {
        if (principal.GetUserId() is not { } userId)
        {
            return GroupQueries.InvalidToken();
        }

        var details = await GroupQueries.LoadForMemberAsync(db, id, userId, ct);
        return details is null ? GroupQueries.NotFound() : TypedResults.Ok(details);
    }
}
