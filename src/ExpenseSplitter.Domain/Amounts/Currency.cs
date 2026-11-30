namespace ExpenseSplitter.Domain.Amounts;

/// <summary>
/// A currency code like "PLN" or "EUR" (ISO 4217: three capital letters). One currency per group (ADR-0011).
/// Every currency is treated as having 100 minor units (grosze, cents). Currencies without them (e.g. JPY)
/// are not supported for now.
/// </summary>
public readonly record struct Currency
{
    public const int CodeLength = 3;

    private readonly string? _code;

    /// <summary>Never null: an uninitialised Currency (default) has an empty code and is rejected by Money.</summary>
    public string Code => _code ?? "";

    public bool IsDefined => _code is not null;

    private Currency(string code) => _code = code;

    public static Currency Pln { get; } = new("PLN");

    public static Currency Of(string code)
    {
        var trimmed = (code ?? "").Trim();

        // Check ASCII letters BEFORE upper-casing: ToUpperInvariant turns e.g. Turkish 'ı' into 'I'.
        if (trimmed.Length != CodeLength || !trimmed.All(char.IsAsciiLetter))
        {
            throw new ArgumentException("Currency must be a three-letter code, e.g. PLN.", nameof(code));
        }

        return new Currency(trimmed.ToUpperInvariant());
    }

    public override string ToString() => Code;
}
