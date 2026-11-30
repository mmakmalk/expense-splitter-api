namespace ExpenseSplitter.Domain.Expenses;

/// <summary>How an expense is divided between people (decision 13C).</summary>
public enum SplitMethod
{
    /// <summary>Everyone pays the same; leftover grosze go to the first people (decision 12A).</summary>
    Equal,

    /// <summary>Each person's exact amount is given; they must add up to the total.</summary>
    Exact,

    /// <summary>Whole percentages that add up to 100.</summary>
    Percent,

    /// <summary>Shares, e.g. 2:1:1 (someone ate twice as much).</summary>
    Shares,
}

/// <summary>
/// One person in a split. Which field matters depends on the method:
/// Equal → neither, Exact → <see cref="ExactMinor"/>, Percent/Shares → <see cref="Weight"/>.
/// </summary>
public sealed record SplitParticipant(Guid UserId, long? ExactMinor = null, int? Weight = null);
