using System.Security.Claims;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Api.Features.Expenses;

/// <summary>GET /groups/{groupId}/expenses: all expenses of a group, newest first. Members only (others: 404).</summary>
public static class ListExpenses
{
    public static void Map(IEndpointRouteBuilder group) =>
        group.MapGet("/", HandleAsync).RequireAuthorization();

    public static async Task<Results<Ok<List<ExpenseDetails>>, ProblemHttpResult>> HandleAsync(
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

        var expenses = await db.Expenses.AsNoTracking().WithShares()
            .Where(e => e.GroupId == groupId)
            .OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id)
            .ToListAsync(ct);

        return TypedResults.Ok(expenses.Select(ExpenseDetails.From).ToList());
    }
}
