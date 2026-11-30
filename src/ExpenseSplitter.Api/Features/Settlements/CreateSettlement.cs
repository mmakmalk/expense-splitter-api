using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using ExpenseSplitter.Api.Features.Expenses;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using ExpenseSplitter.Domain.Amounts;
using ExpenseSplitter.Domain.Settlements;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ExpenseSplitter.Api.Features.Settlements;

/// <summary>
/// POST /groups/{groupId}/settlements: "Celina gave Ania 150.00" (decision 17A).
/// Only the giver or the receiver may record it (others: 403); outsiders: 404.
/// </summary>
public static class CreateSettlement
{
    public sealed record Request(
        [property: Required] Guid? FromUserId,
        [property: Required] Guid? ToUserId,
        [property: Required] decimal? Amount);

    public static void Map(IEndpointRouteBuilder group) =>
        group.MapPost("/", HandleAsync).RequireAuthorization();

    public static async Task<Results<Created<SettlementDetails>, ProblemHttpResult>> HandleAsync(
        Guid groupId, Request request, ClaimsPrincipal principal, AppDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (principal.GetUserId() is not { } userId)
        {
            return ExpenseQueries.InvalidToken();
        }

        if (await ExpenseQueries.LoadGroupForMemberAsync(db, groupId, userId, ct) is not { } group)
        {
            return ExpenseQueries.GroupNotFound();
        }

        var from = request.FromUserId!.Value;
        var to = request.ToUserId!.Value;
        if (ApiAmount.ToMinor(request.Amount!.Value) is not { } amountMinor)
        {
            return SettlementProblems.Invalid("Amount must have at most 2 decimal places and be at most 100 000 000.00.");
        }

        Settlement settlement;
        try
        {
            settlement = Settlement.Record(
                groupId, group.MemberIds, userId, from, to, Money.FromMinor(amountMinor, Currency.Of(group.Currency)), time.GetUtcNow());
        }
        catch (SettlementRuleException e)
        {
            return SettlementProblems.Invalid(e.Message);
        }
        catch (SettlementNotAllowedException)
        {
            // Domain checks this after the data rules: bad data is 400 even from someone else.
            return SettlementProblems.NotAParty();
        }

        db.Settlements.Add(settlement);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.ForeignKeyViolation, ConstraintName: "fk_settlements_groups_group_id",
        })
        {
            return ExpenseQueries.GroupNotFound(); // the group was deleted a moment earlier
        }

        // There is no "get one repayment" address: point at the list, where it now appears.
        return TypedResults.Created($"/groups/{groupId}/settlements", SettlementDetails.From(settlement));
    }
}
