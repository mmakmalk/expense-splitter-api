using System.Security.Claims;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Api.Features.Expenses;

/// <summary>DELETE /groups/{groupId}/expenses/{id}: only its author (decision 14A). Others: 403, outsiders: 404.</summary>
public static class DeleteExpense
{
    public static void Map(IEndpointRouteBuilder group) =>
        group.MapDelete("/{id:guid}", HandleAsync).RequireAuthorization();

    public static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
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

        var authorId = await db.Expenses.AsNoTracking()
            .Where(e => e.Id == id && e.GroupId == groupId)
            .Select(e => (Guid?)e.CreatedByUserId)
            .SingleOrDefaultAsync(ct);

        if (authorId is null)
        {
            return ExpenseQueries.ExpenseNotFound();
        }

        if (authorId != userId)
        {
            return ExpenseQueries.NotTheAuthor();
        }

        // The author condition is repeated in the DELETE itself; shares go with it (ON DELETE CASCADE).
        var deleted = await db.Expenses
            .Where(e => e.Id == id && e.GroupId == groupId && e.CreatedByUserId == userId)
            .ExecuteDeleteAsync(ct);

        return deleted == 0 ? ExpenseQueries.ExpenseNotFound() : TypedResults.NoContent();
    }
}
