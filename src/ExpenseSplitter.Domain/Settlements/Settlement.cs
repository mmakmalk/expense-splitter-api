using ExpenseSplitter.Domain.Amounts;
using ExpenseSplitter.Domain.Expenses;

namespace ExpenseSplitter.Domain.Settlements;

/// <summary>A repayment breaks a business rule (e.g. to yourself). The API turns it into 400.</summary>
public sealed class SettlementRuleException(string message) : Exception(message);

/// <summary>The caller is not allowed to record this repayment (not the giver or the receiver). The API turns it into 403.</summary>
public sealed class SettlementNotAllowedException(string message) : Exception(message);

/// <summary>
/// "Celina gave Ania 150.00 PLN." Moves balances back towards zero: the sender's balance goes up,
/// the receiver's goes down. Recorded by one of the two people involved.
/// </summary>
public sealed class Settlement
{
    public Guid Id { get; private set; }

    public Guid GroupId { get; private set; }

    public Guid FromUserId { get; private set; }

    public Guid ToUserId { get; private set; }

    public long AmountMinor { get; private set; }

    public string CurrencyCode { get; private set; }

    /// <summary>Who wrote the record down (the giver or the receiver).</summary>
    public Guid RecordedByUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Money Amount => Money.FromMinor(AmountMinor, Currency.Of(CurrencyCode));

    private Settlement(Guid id, Guid groupId, Guid fromUserId, Guid toUserId, long amountMinor, string currencyCode, Guid recordedByUserId, DateTimeOffset createdAt)
    {
        Id = id;
        GroupId = groupId;
        FromUserId = fromUserId;
        ToUserId = toUserId;
        AmountMinor = amountMinor;
        CurrencyCode = currencyCode;
        RecordedByUserId = recordedByUserId;
        CreatedAt = createdAt;
    }

    public static Settlement Record(
        Guid groupId, IReadOnlySet<Guid> groupMemberIds, Guid recordedByUserId, Guid fromUserId, Guid toUserId, Money amount, DateTimeOffset now)
    {
        if (fromUserId == toUserId)
        {
            throw new SettlementRuleException("A person can't repay themselves.");
        }

        if (!groupMemberIds.Contains(fromUserId) || !groupMemberIds.Contains(toUserId))
        {
            throw new SettlementRuleException("Both people must be members of the group.");
        }

        if (!amount.IsPositive || amount.Minor > Expense.MaxAmountMinor)
        {
            throw new SettlementRuleException("Amount must be greater than zero and at most 100 000 000.00.");
        }

        if (!IsParty(recordedByUserId, fromUserId, toUserId))
        {
            // Checked LAST: invalid data is a 400 even when sent by someone else.
            throw new SettlementNotAllowedException("Only the person who paid or received can record a repayment.");
        }

        var nowUtc = now.ToStoragePrecision();
        return new Settlement(Guid.CreateVersion7(nowUtc), groupId, fromUserId, toUserId, amount.Minor, amount.Currency.Code, recordedByUserId, nowUtc);
    }

    /// <summary>Decision 17A: only the person who gives or the person who receives records a repayment.</summary>
    public static bool CanBeRecordedBy(Guid userId, Guid fromUserId, Guid toUserId) => IsParty(userId, fromUserId, toUserId);

    /// <summary>
    /// Decision 18A: BOTH people in the repayment may delete it, so a receiver can undo a fake
    /// "I paid you" recorded by the other side. Nobody else can.
    /// </summary>
    public bool CanBeDeletedBy(Guid userId) => IsParty(userId, FromUserId, ToUserId);

    private static bool IsParty(Guid userId, Guid fromUserId, Guid toUserId) => userId == fromUserId || userId == toUserId;
}
