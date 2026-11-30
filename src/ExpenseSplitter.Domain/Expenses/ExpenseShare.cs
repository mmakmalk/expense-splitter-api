namespace ExpenseSplitter.Domain.Expenses;

/// <summary>How much of one expense one person owes (in grosze).</summary>
public sealed class ExpenseShare
{
    public Guid ExpenseId { get; private set; }

    public Guid UserId { get; private set; }

    /// <summary>0, 1, 2... the order participants were given in.</summary>
    public int Position { get; private set; }

    public long AmountMinor { get; private set; }

    /// <summary>The percent or number of shares the person was given (Percent/Shares methods only).</summary>
    public int? Weight { get; private set; }

    internal ExpenseShare(Guid expenseId, Guid userId, int position, long amountMinor, int? weight)
    {
        ExpenseId = expenseId;
        UserId = userId;
        Position = position;
        AmountMinor = amountMinor;
        Weight = weight;
    }

    internal void Change(int position, long amountMinor, int? weight)
    {
        Position = position;
        AmountMinor = amountMinor;
        Weight = weight;
    }
}
