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
    public static void Map(IEndpointRouteBuilder group) =>
        group.MapPost("/", HandleAsync).RequireAuthorization();

    public static async Task<Results<Created<ExpenseDetails>, ProblemHttpResult>> HandleAsync(
        Guid groupId, ExpenseRequest request, ClaimsPrincipal principal, AppDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (principal.GetUserId() is not { } userId)
        {
            return ExpenseQueries.InvalidToken();
        }

        if (await ExpenseQueries.LoadGroupForMemberAsync(db, groupId, userId, ct) is not { } group)
        {
            return ExpenseQueries.GroupNotFound();
        }

        if (request.TryConvert(out var amountMinor, out var participants) is { } invalid)
        {
            return invalid;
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
