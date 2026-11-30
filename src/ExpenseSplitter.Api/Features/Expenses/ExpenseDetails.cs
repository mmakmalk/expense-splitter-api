using ExpenseSplitter.Api.Infrastructure.Persistence;
using ExpenseSplitter.Domain.Amounts;
using ExpenseSplitter.Domain.Expenses;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Api.Features.Expenses;

/// <summary>An expense as the API returns it. Amounts are decimals like 33.34 (grosze inside, ADR-0011).</summary>
public sealed record ExpenseDetails(
    Guid Id,
    Guid GroupId,
    string Description,
    decimal Amount,
    string Currency,
    SplitMethod SplitMethod,
    Guid PaidByUserId,
    Guid CreatedByUserId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    IReadOnlyList<ExpenseShareInfo> Shares,
    uint Version)
{
    public static ExpenseDetails From(Expense e) => new(
        e.Id, e.GroupId, e.Description, ApiAmount.FromMinor(e.AmountMinor), e.CurrencyCode, e.SplitMethod,
        e.PaidByUserId, e.CreatedByUserId, e.CreatedAt, e.UpdatedAt,
        e.Shares.Select(s => new ExpenseShareInfo(s.UserId, ApiAmount.FromMinor(s.AmountMinor), s.Weight)).ToList(),
        e.Version);
}

public sealed record ExpenseShareInfo(Guid UserId, decimal Amount, int? Weight);

/// <summary>Converts between API decimals (120.50) and grosze (12050). Never loses a fraction: rejects 0.001.</summary>
public static class ApiAmount
{
    public static decimal FromMinor(long minor) => minor / (decimal)Money.MinorUnitsPerMajor;

    /// <returns>Grosze, or null when the value has more than 2 decimal places or is out of range.</returns>
    public static long? ToMinor(decimal amount)
    {
        if (Math.Abs(amount) > Expense.MaxAmountMinor / (decimal)Money.MinorUnitsPerMajor)
        {
            return null;
        }

        var minor = amount * Money.MinorUnitsPerMajor;
        return minor == decimal.Truncate(minor) ? (long)minor : null;
    }
}

internal static class ExpenseQueries
{
    /// <summary>The group's currency and member ids, ONLY if the caller is a member (else null → 404, ADR-0010).</summary>
    public static async Task<(string Currency, HashSet<Guid> MemberIds)?> LoadGroupForMemberAsync(
        AppDbContext db, Guid groupId, Guid userId, CancellationToken ct)
    {
        var group = await db.Groups.AsNoTracking()
            .Where(g => g.Id == groupId && g.Members.Any(m => m.UserId == userId))
            .Select(g => new { g.CurrencyCode, MemberIds = g.Members.Select(m => m.UserId).ToList() })
            .SingleOrDefaultAsync(ct);

        return group is null ? null : (group.CurrencyCode, group.MemberIds.ToHashSet());
    }

    public static Task<bool> IsMemberAsync(AppDbContext db, Guid groupId, Guid userId, CancellationToken ct) =>
        db.GroupMembers.AnyAsync(m => m.GroupId == groupId && m.UserId == userId, ct);

    /// <summary>Expenses with their shares loaded (the shares live in a private field, hence the string name).</summary>
    public static IQueryable<Expense> WithShares(this IQueryable<Expense> query) => query.Include("_shares");

    public static ProblemHttpResult GroupNotFound() =>
        TypedResults.Problem("There is no such group, or you are not a member of it.", statusCode: StatusCodes.Status404NotFound, title: "Group not found");

    public static ProblemHttpResult ExpenseNotFound() =>
        TypedResults.Problem("There is no such expense in this group.", statusCode: StatusCodes.Status404NotFound, title: "Expense not found");

    public static ProblemHttpResult NotTheAuthor() =>
        TypedResults.Problem("Only the person who added the expense can change or delete it.", statusCode: StatusCodes.Status403Forbidden, title: "Not allowed");

    public static ProblemHttpResult InvalidToken() =>
        TypedResults.Problem("The token is not valid.", statusCode: StatusCodes.Status401Unauthorized, title: "Unauthorized");

    public static ProblemHttpResult InvalidExpense(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status400BadRequest, title: "Invalid expense");
}
