using System.Security.Claims;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Api.Features.Expenses;

/// <summary>GET /groups/{groupId}/expenses/{id}: one expense with its shares. Members only.</summary>
public static class GetExpense
{
    public static void Map(IEndpointRouteBuilder group) =>
        group.MapGet("/{id:guid}", HandleAsync).RequireAuthorization();

    public static async Task<Results<Ok<ExpenseDetails>, ProblemHttpResult>> HandleAsync(
        Guid groupId, Guid id, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
    {
        if (principal.GetUserId() is not { } userId)
        {
            return ExpenseQueries.InvalidToken();
        }

        if (!await ExpenseQueries.IsMemberAsync(db, groupId, userId, ct))
        {
            return ExpenseQueries.GroupNotFound();
        }

        // Both ids must match: an expense id from another group gives 404, never that group's data.
        var expense = await db.Expenses.AsNoTracking().WithShares()
            .SingleOrDefaultAsync(e => e.Id == id && e.GroupId == groupId, ct);

        return expense is null ? ExpenseQueries.ExpenseNotFound() : TypedResults.Ok(ExpenseDetails.From(expense));
    }
}
