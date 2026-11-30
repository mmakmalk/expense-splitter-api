using System.Data;
using System.Security.Claims;
using ExpenseSplitter.Api.Features.Expenses;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using ExpenseSplitter.Domain.Amounts;
using ExpenseSplitter.Domain.Balances;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Api.Features.Balances;

/// <summary>
/// GET /groups/{groupId}/balances: everyone's net position and the fewest transfers that settle the group
/// (decision 16B, ADR-0013). Members only; outsiders get 404.
/// </summary>
public static class GetBalances
{
    public sealed record Response(string Currency, IReadOnlyList<BalanceItem> Balances, IReadOnlyList<TransferItem> Transfers);

    /// <param name="Net">Positive: others owe this person. Negative: this person owes others.</param>
    public sealed record BalanceItem(Guid UserId, string DisplayName, decimal Net);

    public sealed record TransferItem(Guid FromUserId, string FromDisplayName, Guid ToUserId, string ToDisplayName, decimal Amount);

    public static void Map(IEndpointRouteBuilder group) =>
        group.MapGet("/", HandleAsync).RequireAuthorization();

    public static async Task<Results<Ok<Response>, ProblemHttpResult>> HandleAsync(
        Guid groupId, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
    {
        if (principal.GetUserId() is not { } userId)
        {
            return ExpenseQueries.InvalidToken();
        }

        // One consistent snapshot for all the reads below: an expense saved in between
        // could otherwise make the totals disagree.
        await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);

        var currency = await db.Groups.AsNoTracking()
            .Where(g => g.Id == groupId && g.Members.Any(m => m.UserId == userId))
            .Select(g => g.CurrencyCode)
            .SingleOrDefaultAsync(ct);
        if (currency is null)
        {
            return ExpenseQueries.GroupNotFound();
        }

        var members = await (
                from m in db.GroupMembers
                join u in db.Users on m.UserId equals u.Id
                where m.GroupId == groupId
                orderby m.JoinedAt, u.DisplayName
                select new { u.Id, u.DisplayName })
            .ToListAsync(ct);

        // The database adds up the grosze: what each person paid, and what each person used.
        var paid = await db.Expenses.AsNoTracking()
            .Where(e => e.GroupId == groupId)
            .GroupBy(e => e.PaidByUserId)
            .Select(g => new { UserId = g.Key, Total = g.Sum(e => e.AmountMinor) })
            .ToDictionaryAsync(x => x.UserId, x => x.Total, ct);

        var owed = await (
                from s in db.ExpenseShares
                join e in db.Expenses on s.ExpenseId equals e.Id
                where e.GroupId == groupId
                group s by s.UserId into g
                select new { UserId = g.Key, Total = g.Sum(s => s.AmountMinor) })
            .ToDictionaryAsync(x => x.UserId, x => x.Total, ct);

        // Repayments (decision 17A): what each person gave back and what each person received.
        var sent = await db.Settlements.AsNoTracking()
            .Where(s => s.GroupId == groupId)
            .GroupBy(s => s.FromUserId)
            .Select(g => new { UserId = g.Key, Total = g.Sum(s => s.AmountMinor) })
            .ToDictionaryAsync(x => x.UserId, x => x.Total, ct);

        var received = await db.Settlements.AsNoTracking()
            .Where(s => s.GroupId == groupId)
            .GroupBy(s => s.ToUserId)
            .Select(g => new { UserId = g.Key, Total = g.Sum(s => s.AmountMinor) })
            .ToDictionaryAsync(x => x.UserId, x => x.Total, ct);

        await snapshot.CommitAsync(ct);

        var plan = BalanceCalculator.Calculate(
            members.Select(m => m.Id).ToList(), paid, owed, Currency.Of(currency), sent, received);

        var names = members.ToDictionary(m => m.Id, m => m.DisplayName);
        string Name(Guid id) => names.GetValueOrDefault(id, "(former member)");

        return TypedResults.Ok(new Response(
            currency,
            plan.Balances.Select(b => new BalanceItem(b.UserId, Name(b.UserId), ApiAmount.FromMinor(b.Net.Minor))).ToList(),
            plan.Transfers.Select(t => new TransferItem(
                t.FromUserId, Name(t.FromUserId), t.ToUserId, Name(t.ToUserId), ApiAmount.FromMinor(t.Amount.Minor))).ToList()));
    }
}
