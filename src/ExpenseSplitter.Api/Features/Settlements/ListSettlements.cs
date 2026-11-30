using System.Security.Claims;
using ExpenseSplitter.Api.Features.Expenses;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Api.Features.Settlements;

/// <summary>GET /groups/{groupId}/settlements: all recorded repayments, newest first. Members only.</summary>
public static class ListSettlements
{
    public static void Map(IEndpointRouteBuilder group) =>
        group.MapGet("/", HandleAsync).RequireAuthorization();

    public static async Task<Results<Ok<List<SettlementDetails>>, ProblemHttpResult>> HandleAsync(
        Guid groupId, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
    {
        if (principal.GetUserId() is not { } userId)
        {
            return ExpenseQueries.InvalidToken();
        }

        if (!await ExpenseQueries.IsMemberAsync(db, groupId, userId, ct))
        {
            return ExpenseQueries.GroupNotFound();
        }

        var settlements = await db.Settlements.AsNoTracking()
            .Where(s => s.GroupId == groupId)
            .OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id)
            .ToListAsync(ct);

        return TypedResults.Ok(settlements.Select(SettlementDetails.From).ToList());
    }
}
