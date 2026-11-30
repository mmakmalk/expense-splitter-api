using ExpenseSplitter.Domain.Amounts;

namespace ExpenseSplitter.Domain.Expenses;

/// <summary>
/// Turns "120.00 PLN, split equally between A, B, C" into exact amounts per person.
/// Every method returns shares that add up EXACTLY to the amount (ADR-0011).
/// </summary>
public static class ExpenseSplitCalculator
{
    public static IReadOnlyList<(SplitParticipant Participant, Money Share)> Calculate(
        Money amount, SplitMethod method, IReadOnlyList<SplitParticipant> participants, IReadOnlySet<Guid> groupMemberIds)
    {
        if (participants is null || participants.Count == 0)
        {
            throw new ExpenseRuleException("At least one person must share the expense.");
        }

        if (participants.Count > Expense.MaxParticipants)
        {
            throw new ExpenseRuleException($"At most {Expense.MaxParticipants} people can share one expense.");
        }

        if (participants.Select(p => p.UserId).Distinct().Count() != participants.Count)
        {
            throw new ExpenseRuleException("Each person can appear only once in the split.");
        }

        if (participants.Any(p => !groupMemberIds.Contains(p.UserId)))
        {
            throw new ExpenseRuleException("Everyone in the split must be a member of the group.");
        }

        var shares = method switch
        {
            SplitMethod.Equal => amount.SplitEvenly(participants.Count),
            SplitMethod.Exact => Exact(amount, participants),
            SplitMethod.Percent => amount.Allocate(Weights(participants, max: 100, mustSumTo: 100)),
            SplitMethod.Shares => amount.Allocate(Weights(participants, max: 1000, mustSumTo: null)),
            _ => throw new ExpenseRuleException("Unknown split method."),
        };

        return participants.Zip(shares).ToList();
    }

    private static Money[] Exact(Money amount, IReadOnlyList<SplitParticipant> participants)
    {
        if (participants.Any(p => p.ExactMinor is null or < 0))
        {
            throw new ExpenseRuleException("With exact split, every person needs an amount of 0 or more.");
        }

        var parts = participants.Select(p => Money.FromMinor(p.ExactMinor!.Value, amount.Currency)).ToArray();
        var sum = parts.Aggregate(Money.Zero(amount.Currency), (total, part) => total + part);
        if (sum != amount)
        {
            throw new ExpenseRuleException($"The exact amounts add up to {sum}, but the expense is {amount}.");
        }

        return parts;
    }

    private static int[] Weights(IReadOnlyList<SplitParticipant> participants, int max, int? mustSumTo)
    {
        if (participants.Any(p => p.Weight is null || p.Weight < 0 || p.Weight > max))
        {
            throw new ExpenseRuleException($"Every person needs a whole number from 0 to {max}.");
        }

        var weights = participants.Select(p => p.Weight!.Value).ToArray();
        if (mustSumTo is { } total && weights.Sum() != total)
        {
            throw new ExpenseRuleException($"Percentages must add up to {total} (now {weights.Sum()}).");
        }

        if (weights.Sum() == 0)
        {
            throw new ExpenseRuleException("At least one person must have more than 0 shares.");
        }

        return weights;
    }
}
