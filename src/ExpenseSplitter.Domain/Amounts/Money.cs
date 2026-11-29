using System.Globalization;

namespace ExpenseSplitter.Domain.Amounts;

/// <summary>
/// An amount of money in whole minor units (grosze): 100.00 PLN is stored as 10000 (ADR-0011, decision 11A).
/// Integers only, so a fraction of a grosz can never appear or get lost.
/// </summary>
public readonly record struct Money
{
    public const int MinorUnitsPerMajor = 100;

    /// <summary>The amount in grosze/cents. Can be negative (e.g. a balance: "owes 12.50").</summary>
    public long Minor { get; }

    public Currency Currency { get; }

    private Money(long minor, Currency currency)
    {
        Minor = minor;
        Currency = currency;
    }

    public static Money FromMinor(long minor, Currency currency) => new(minor, RequireDefined(currency));

    public static Money Zero(Currency currency) => new(0, RequireDefined(currency));

    public bool IsZero => Minor == 0;

    public bool IsPositive => Minor > 0;

    public bool IsNegative => Minor < 0;

    public static Money operator +(Money a, Money b)
    {
        EnsureSameCurrency(a, b);
        return new Money(checked(a.Minor + b.Minor), a.Currency);
    }

    public static Money operator -(Money a, Money b)
    {
        EnsureSameCurrency(a, b);
        return new Money(checked(a.Minor - b.Minor), a.Currency);
    }

    public static Money operator -(Money a) => new(checked(-a.Minor), a.Currency);

    /// <summary>
    /// Splits into <paramref name="parts"/> amounts that differ by at most 1 grosz and add up EXACTLY to this amount.
    /// Leftover grosze go to the first parts, in order (decision 12A): 100.00 / 3 = 33.34 + 33.33 + 33.33.
    /// </summary>
    public IReadOnlyList<Money> SplitEvenly(int parts)
    {
        if (parts <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(parts), "Must split into at least one part.");
        }

        return Allocate(Enumerable.Repeat(1, parts).ToArray());
    }

    /// <summary>
    /// Splits by weights, e.g. percentages [50, 30, 20] or shares [2, 1, 1]. The results always add up exactly
    /// to this amount: each part is rounded down, then the leftover grosze go one by one to the first parts
    /// in order (decision 12A).
    /// </summary>
    public IReadOnlyList<Money> Allocate(IReadOnlyList<int> weights)
    {
        ArgumentNullException.ThrowIfNull(weights);
        if (weights.Count == 0)
        {
            throw new ArgumentException("At least one weight is required.", nameof(weights));
        }

        if (weights.Any(w => w < 0))
        {
            throw new ArgumentException("Weights cannot be negative.", nameof(weights));
        }

        long totalWeight = weights.Sum(w => (long)w);
        if (totalWeight == 0)
        {
            throw new ArgumentException("At least one weight must be greater than zero.", nameof(weights));
        }

        if (Minor < 0)
        {
            // A refund/correction: split the positive amount, then flip the signs. Same leftover order.
            return (-this).Allocate(weights).Select(part => -part).ToArray();
        }

        var amount = Minor;
        var currency = Currency;

        // Int128: amount * weight could overflow a long for very large amounts.
        var parts = weights.Select(w => (long)((Int128)amount * w / totalWeight)).ToArray();
        var leftover = amount - parts.Sum();

        // Leftover < number of non-zero weights, so one pass is enough. Parts with weight 0 never get a grosz.
        for (var i = 0; leftover > 0; i++)
        {
            if (weights[i] > 0)
            {
                parts[i]++;
                leftover--;
            }
        }

        return parts.Select(p => new Money(p, currency)).ToArray();
    }

    /// <summary>"100.00 PLN". Invariant culture, so it looks the same on every machine.</summary>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Minor / (decimal)MinorUnitsPerMajor:0.00} {Currency.Code}");

    private static Currency RequireDefined(Currency currency) =>
        currency.IsDefined
            ? currency
            : throw new ArgumentException("Currency is required (use Currency.Of(\"PLN\")).", nameof(currency));

    private static void EnsureSameCurrency(Money a, Money b)
    {
        if (a.Currency != b.Currency)
        {
            throw new InvalidOperationException($"Cannot combine {a.Currency} and {b.Currency}.");
        }
    }
}
