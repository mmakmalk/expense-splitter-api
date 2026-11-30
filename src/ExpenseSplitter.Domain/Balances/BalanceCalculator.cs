using ExpenseSplitter.Domain.Amounts;

namespace ExpenseSplitter.Domain.Balances;

/// <summary>A person's net position in a group: positive = others owe them, negative = they owe others.</summary>
public sealed record Balance(Guid UserId, Money Net);

/// <summary>"From pays To this much."</summary>
public sealed record Transfer(Guid FromUserId, Guid ToUserId, Money Amount);

public sealed record SettlementPlan(IReadOnlyList<Balance> Balances, IReadOnlyList<Transfer> Transfers);

/// <summary>
/// Who owes whom (decision 16B, ADR-0013):
/// 1. balance = what the person paid − what they used (their shares) [+ repayments, step 7b];
/// 2. repeatedly the person who owes the most pays the person who is owed the most, until everyone is at zero.
/// Gives at most (people − 1) transfers. Not always the mathematical minimum (that problem is NP-hard),
/// but simple, predictable and easy to check.
/// </summary>
public static class BalanceCalculator
{
    /// <param name="people">Everyone to show, in display order (people with no expenses get 0).</param>
    /// <param name="paidMinor">Per person: total grosze they paid.</param>
    /// <param name="owedMinor">Per person: total grosze of their shares.</param>
    public static SettlementPlan Calculate(
        IReadOnlyList<Guid> people,
        IReadOnlyDictionary<Guid, long> paidMinor,
        IReadOnlyDictionary<Guid, long> owedMinor,
        Currency currency)
    {
        // Anyone who appears in the totals is included, even if missing from `people`.
        var everyone = people
            .Concat(paidMinor.Keys).Concat(owedMinor.Keys)
            .Distinct()
            .ToList();

        var net = everyone.ToDictionary(
            id => id,
            id => checked(paidMinor.GetValueOrDefault(id) - owedMinor.GetValueOrDefault(id)));

        if (net.Values.Sum() != 0)
        {
            // Every expense's shares add up to its amount, so this can only mean broken data.
            throw new InvalidOperationException("Balances do not add up to zero; the expense data is inconsistent.");
        }

        var balances = everyone.Select(id => new Balance(id, Money.FromMinor(net[id], currency))).ToList();
        return new SettlementPlan(balances, Simplify(net, currency));
    }

    private static List<Transfer> Simplify(Dictionary<Guid, long> net, Currency currency)
    {
        // Ties broken by id, so the same data always gives the same transfers.
        var debtors = net.Where(kv => kv.Value < 0)
            .Select(kv => new Position(kv.Key, -kv.Value))
            .ToList();
        var creditors = net.Where(kv => kv.Value > 0)
            .Select(kv => new Position(kv.Key, kv.Value))
            .ToList();

        var transfers = new List<Transfer>();
        while (debtors.Count > 0 && creditors.Count > 0)
        {
            var debtor = Largest(debtors);
            var creditor = Largest(creditors);
            var amount = Math.Min(debtor.Remaining, creditor.Remaining);

            transfers.Add(new Transfer(debtor.UserId, creditor.UserId, Money.FromMinor(amount, currency)));

            debtor.Remaining -= amount;
            creditor.Remaining -= amount;
            if (debtor.Remaining == 0)
            {
                debtors.Remove(debtor);
            }

            if (creditor.Remaining == 0)
            {
                creditors.Remove(creditor);
            }
        }

        return transfers;
    }

    private static Position Largest(List<Position> positions) =>
        positions.OrderByDescending(p => p.Remaining).ThenBy(p => p.UserId).First();

    private sealed class Position(Guid userId, long remaining)
    {
        public Guid UserId { get; } = userId;

        public long Remaining { get; set; } = remaining;
    }
}
