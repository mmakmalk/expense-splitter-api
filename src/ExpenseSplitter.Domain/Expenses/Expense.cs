using ExpenseSplitter.Domain.Amounts;

namespace ExpenseSplitter.Domain.Expenses;

/// <summary>
/// "Ania paid 120.00 PLN for pizza, split between Ania, Bartek and Celina."
/// Amounts are whole grosze (ADR-0011). The shares always add up exactly to the amount.
/// </summary>
public sealed class Expense
{
    public const int DescriptionMaxLength = 200;
    public const int MaxParticipants = 100;

    /// <summary>Longest split method name stored as text ("percent").</summary>
    public const int SplitMethodMaxLength = 16;

    /// <summary>100 000 000.00 in minor units: a sanity limit, far above any shared bill.</summary>
    public const long MaxAmountMinor = 100_000_000_00;

    private readonly List<ExpenseShare> _shares = [];

    public Guid Id { get; private set; }

    public Guid GroupId { get; private set; }

    public string Description { get; private set; }

    public long AmountMinor { get; private set; }

    public string CurrencyCode { get; private set; }

    public SplitMethod SplitMethod { get; private set; }

    public Guid PaidByUserId { get; private set; }

    /// <summary>Who added it. Only this person may change or delete it (decision 14A).</summary>
    public Guid CreatedByUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? UpdatedAt { get; private set; }

    /// <summary>
    /// Changes every time the expense is saved (set by the database). A client sends back the version it saw;
    /// if the expense changed since, the edit is refused (decision 15A).
    /// </summary>
    public uint Version { get; private set; }

    public Money Amount => Money.FromMinor(AmountMinor, Currency.Of(CurrencyCode));

    /// <summary>In the order the participants were given (that order decides who gets leftover grosze).</summary>
    public IReadOnlyList<ExpenseShare> Shares => _shares.OrderBy(s => s.Position).ToList();

    private Expense(Guid id, Guid groupId, Guid createdByUserId, DateTimeOffset createdAt)
    {
        Id = id;
        GroupId = groupId;
        CreatedByUserId = createdByUserId;
        CreatedAt = createdAt;
        Description = "";
        CurrencyCode = "";
    }

    /// <param name="groupMemberIds">Current members of the group: payer and every participant must be one of them.</param>
    public static Expense Create(
        Guid groupId,
        IReadOnlySet<Guid> groupMemberIds,
        Guid createdByUserId,
        string description,
        Money amount,
        Guid paidByUserId,
        SplitMethod method,
        IReadOnlyList<SplitParticipant> participants,
        DateTimeOffset now)
    {
        if (!groupMemberIds.Contains(createdByUserId))
        {
            throw new ExpenseRuleException("Only group members can add expenses.");
        }

        var nowUtc = now.ToStoragePrecision();
        var expense = new Expense(Guid.CreateVersion7(nowUtc), groupId, createdByUserId, nowUtc);
        expense.Apply(groupMemberIds, description, amount, paidByUserId, method, participants);
        return expense;
    }

    public bool CanBeChangedBy(Guid userId) => userId == CreatedByUserId;

    private void Apply(
        IReadOnlySet<Guid> groupMemberIds,
        string description,
        Money amount,
        Guid paidByUserId,
        SplitMethod method,
        IReadOnlyList<SplitParticipant> participants)
    {
        var trimmed = description?.Trim() ?? "";
        if (trimmed.Length is 0 or > DescriptionMaxLength)
        {
            throw new ExpenseRuleException($"Description must be 1-{DescriptionMaxLength} characters.");
        }

        if (!amount.IsPositive || amount.Minor > MaxAmountMinor)
        {
            throw new ExpenseRuleException("Amount must be greater than zero and at most 100 000 000.00.");
        }

        if (!groupMemberIds.Contains(paidByUserId))
        {
            throw new ExpenseRuleException("The person who paid must be a member of the group.");
        }

        var shares = ExpenseSplitCalculator.Calculate(amount, method, participants, groupMemberIds);

        Description = trimmed;
        AmountMinor = amount.Minor;
        CurrencyCode = amount.Currency.Code;
        SplitMethod = method;
        PaidByUserId = paidByUserId;

        // A weight only means something for Percent/Shares: don't store a value that played no part.
        var keepsWeight = method is SplitMethod.Percent or SplitMethod.Shares;

        // Update shares IN PLACE: keep rows for people who stay, remove the rest, add newcomers.
        // (Removing and re-adding a row with the same key in one save confuses EF Core.)
        var newUserIds = shares.Select(s => s.Participant.UserId).ToHashSet();
        _shares.RemoveAll(s => !newUserIds.Contains(s.UserId));
        for (var i = 0; i < shares.Count; i++)
        {
            var (participant, share) = shares[i];
            var weight = keepsWeight ? participant.Weight : null;
            var existing = _shares.Find(s => s.UserId == participant.UserId);
            if (existing is null)
            {
                _shares.Add(new ExpenseShare(Id, participant.UserId, i, share.Minor, weight));
            }
            else
            {
                existing.Change(i, share.Minor, weight);
            }
        }
    }

    /// <summary>
    /// Replaces everything about the expense (decision 14A: only its author may do this).
    /// The currency can't change: it is always the group's currency.
    /// </summary>
    public void Update(
        Guid changedByUserId,
        IReadOnlySet<Guid> groupMemberIds,
        string description,
        Money amount,
        Guid paidByUserId,
        SplitMethod method,
        IReadOnlyList<SplitParticipant> participants,
        DateTimeOffset now)
    {
        if (!CanBeChangedBy(changedByUserId))
        {
            throw new InvalidOperationException("Only the author can change an expense. Check CanBeChangedBy first.");
        }

        if (amount.Currency.Code != CurrencyCode)
        {
            throw new ExpenseRuleException($"The expense is in {CurrencyCode}; the currency can't be changed.");
        }

        Apply(groupMemberIds, description, amount, paidByUserId, method, participants);
        UpdatedAt = now.ToStoragePrecision();
    }
}
