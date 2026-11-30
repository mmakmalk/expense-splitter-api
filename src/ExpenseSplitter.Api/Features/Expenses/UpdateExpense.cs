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
/// PUT /groups/{groupId}/expenses/{id}: replaces an expense (same body as adding one, plus the "version" you last saw).
/// Only its author (decision 14A): other members get 403, outsiders 404.
/// </summary>
public static class UpdateExpense
{
    public static void Map(IEndpointRouteBuilder group) =>
        group.MapPut("/{id:guid}", HandleAsync).RequireAuthorization();

    public static async Task<Results<Ok<ExpenseDetails>, ProblemHttpResult>> HandleAsync(
        Guid groupId, Guid id, ExpenseRequest request, ClaimsPrincipal principal, AppDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (principal.GetUserId() is not { } userId)
        {
            return ExpenseQueries.InvalidToken();
        }

        if (await ExpenseQueries.LoadGroupForMemberAsync(db, groupId, userId, ct) is not { } group)
        {
            return ExpenseQueries.GroupNotFound();
        }

        var expense = await db.Expenses.WithShares().SingleOrDefaultAsync(e => e.Id == id && e.GroupId == groupId, ct);
        if (expense is null)
        {
            return ExpenseQueries.ExpenseNotFound();
        }

        if (!expense.CanBeChangedBy(userId))
        {
            return ExpenseQueries.NotTheAuthor();
        }

        // Decision 15A: the client sends the version it last saw. Someone saved since → 409, nothing is overwritten.
        if (request.Version is not { } seenVersion)
        {
            return ExpenseQueries.InvalidExpense("Send the \"version\" of the expense you are changing (it is in every expense response).");
        }

        if (seenVersion != expense.Version)
        {
            return ChangedInTheMeantime();
        }

        // Also make the database check it, for a save that sneaks in between this line and SaveChanges.
        db.Entry(expense).Property(e => e.Version).OriginalValue = seenVersion;

        if (request.TryConvert(out var amountMinor, out var participants) is { } invalid)
        {
            return invalid;
        }

        try
        {
            expense.Update(
                userId, group.MemberIds, request.Description,
                Money.FromMinor(amountMinor, Currency.Of(group.Currency)),
                request.PaidByUserId!.Value, request.SplitMethod!.Value, participants, time.GetUtcNow());
        }
        catch (ExpenseRuleException e)
        {
            return ExpenseQueries.InvalidExpense(e.Message);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Changed or deleted between our read and our save (within this request).
            return ChangedInTheMeantime();
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            // Deleted meanwhile and the edit added a person: the new share row has no expense to point at.
            return ChangedInTheMeantime();
        }

        return TypedResults.Ok(ExpenseDetails.From(expense));
    }

    private static ProblemHttpResult ChangedInTheMeantime() =>
        TypedResults.Problem("The expense was changed or deleted in the meantime. Load it again and retry.", statusCode: StatusCodes.Status409Conflict, title: "Expense changed");
}
