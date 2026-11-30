using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using ExpenseSplitter.Domain.Amounts;
using ExpenseSplitter.Domain.Expenses;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ExpenseSplitter.Api.Features.Expenses;

/// <summary>
/// POST /groups/{groupId}/expenses: "I paid X for Y, split like this". Any member may add (ADR-0010);
/// only the author may later change it (decision 14A). Non-members get 404.
/// </summary>
public static class CreateExpense
{
    public sealed record Request(
        [property: Required, MaxLength(Expense.DescriptionMaxLength)] string Description,
        [property: Required] decimal? Amount,
        [property: Required] Guid? PaidByUserId,
        [property: Required] SplitMethod? SplitMethod,
        [property: Required, MinLength(1), MaxLength(Expense.MaxParticipants)] List<Participant> Participants);

    /// <summary>Amount is used for Exact split, Weight for Percent and Shares, neither for Equal.</summary>
    public sealed record Participant([property: Required] Guid? UserId, decimal? Amount, int? Weight);

    public static void Map(IEndpointRouteBuilder group) =>
        group.MapPost("/", HandleAsync).RequireAuthorization();

    public static async Task<Results<Created<ExpenseDetails>, ProblemHttpResult>> HandleAsync(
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

        if (ApiAmount.ToMinor(request.Amount!.Value) is not { } amountMinor)
        {
            return ExpenseQueries.InvalidExpense("Amount must have at most 2 decimal places and be at most 100 000 000.00.");
        }

        var participants = new List<SplitParticipant>(request.Participants.Count);
        foreach (var p in request.Participants)
        {
            // Validation attributes don't look inside null list items: `"participants": [null]` lands here.
            if (p?.UserId is not { } participantId)
            {
                return ExpenseQueries.InvalidExpense("Every participant needs a userId.");
            }

            long? exactMinor = null;
            if (p.Amount is { } exact && (exactMinor = ApiAmount.ToMinor(exact)) is null)
            {
                return ExpenseQueries.InvalidExpense("Each amount must have at most 2 decimal places and be at most 100 000 000.00.");
            }

            participants.Add(new SplitParticipant(participantId, exactMinor, p.Weight));
        }

        Expense expense;
        try
        {
            expense = Expense.Create(
                groupId, group.MemberIds, userId, request.Description,
                Money.FromMinor(amountMinor, Currency.Of(group.Currency)),
                request.PaidByUserId!.Value, request.SplitMethod!.Value, participants, time.GetUtcNow());
        }
        catch (ExpenseRuleException e)
        {
            return ExpenseQueries.InvalidExpense(e.Message);
        }

        db.Expenses.Add(expense);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.ForeignKeyViolation, ConstraintName: "fk_expenses_groups_group_id",
        })
        {
            return ExpenseQueries.GroupNotFound(); // the group was deleted a moment earlier
        }

        return TypedResults.Created($"/groups/{groupId}/expenses/{expense.Id}", ExpenseDetails.From(expense));
    }
}
