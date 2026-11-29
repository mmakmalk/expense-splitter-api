namespace ExpenseSplitter.Domain.Amounts;

/// <summary>
/// A currency code like "PLN" or "EUR" (ISO 4217: three capital letters). One currency per group (ADR-0011).
/// Every currency is treated as having 100 minor units (grosze, cents). Currencies without them (e.g. JPY)
/// are not supported for now.
/// </summary>
public readonly record struct Currency
{
    public string Code { get; }

    private Currency(string code) => Code = code;

    public static Currency Pln { get; } = new("PLN");

    public static Currency Of(string code)
    {
        var normalized = (code ?? "").Trim().ToUpperInvariant();
        if (normalized.Length != 3 || !normalized.All(c => c is >= 'A' and <= 'Z'))
        {
            throw new ArgumentException("Currency must be a three-letter code, e.g. PLN.", nameof(code));
        }

        return new Currency(normalized);
    }

    public override string ToString() => Code;
}
