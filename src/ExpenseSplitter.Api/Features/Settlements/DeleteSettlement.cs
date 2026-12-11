using System.Security.Claims;
using ExpenseSplitter.Api.Features.Expenses;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Api.Features.Settlements;

/// <summary>
/// DELETE /groups/{groupId}/settlements/{id}: undo a repayment (a mistake, or a fake "I paid you").
/// Either person in the repayment may do it (decision 18A); other members get 403, outsiders 404.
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

        var settlement = await db.Settlements.AsNoTracking()
            .SingleOrDefaultAsync(s => s.Id == id && s.GroupId == groupId, ct);

        if (settlement is null)
        {
            return SettlementProblems.NotFound();
        }

        // The rule lives in one place: the domain.
        if (!settlement.CanBeDeletedBy(userId))
        {
            return SettlementProblems.NotAPartyToDelete();
        }

        // A SQL copy of Settlement.CanBeDeletedBy (EF can't translate the C# method): change both together.
        // It guards against the record changing between the check above and this DELETE.
        var deleted = await db.Settlements
            .Where(s => s.Id == id && s.GroupId == groupId && (s.FromUserId == userId || s.ToUserId == userId))
            .ExecuteDeleteAsync(ct);

        return deleted == 0 ? SettlementProblems.NotFound() : TypedResults.NoContent();
    }
}
