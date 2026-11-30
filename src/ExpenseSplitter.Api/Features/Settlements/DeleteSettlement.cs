using System.Security.Claims;
using ExpenseSplitter.Api.Features.Expenses;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Api.Features.Settlements;

/// <summary>
/// DELETE /groups/{groupId}/settlements/{id}: undo a repayment recorded by mistake.
/// Only the person who recorded it (others: 403); outsiders: 404.
/// </summary>
public static class DeleteSettlement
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

        var recorderId = await db.Settlements.AsNoTracking()
            .Where(s => s.Id == id && s.GroupId == groupId)
            .Select(s => (Guid?)s.RecordedByUserId)
            .SingleOrDefaultAsync(ct);

        if (recorderId is null)
        {
            return SettlementProblems.NotFound();
        }

        if (recorderId != userId)
        {
            return SettlementProblems.NotTheRecorder();
        }

        // The recorder condition is repeated in the DELETE itself.
        var deleted = await db.Settlements
            .Where(s => s.Id == id && s.GroupId == groupId && s.RecordedByUserId == userId)
            .ExecuteDeleteAsync(ct);

        return deleted == 0 ? SettlementProblems.NotFound() : TypedResults.NoContent();
    }
}
