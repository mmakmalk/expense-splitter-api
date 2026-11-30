using ExpenseSplitter.Domain.Amounts;

namespace ExpenseSplitter.Domain.Tests.Amounts;

public class MoneyTests
{
    private static Money Pln(long grosze) => Money.FromMinor(grosze, Currency.Pln);

    private static long[] Grosze(IEnumerable<Money> parts) => parts.Select(p => p.Minor).ToArray();

    // ---------- splitting evenly (decision 12A) ----------

    [Fact]
    public void Hundred_zloty_for_three_people_is_33_34_plus_33_33_plus_33_33()
    {
        var parts = Pln(10000).SplitEvenly(3);

        Assert.Equal([3334, 3333, 3333], Grosze(parts));
    }

    [Theory]
    [InlineData(10000, 4, new long[] { 2500, 2500, 2500, 2500 })] // divides exactly
    [InlineData(10001, 4, new long[] { 2501, 2500, 2500, 2500 })]
    [InlineData(10003, 4, new long[] { 2501, 2501, 2501, 2500 })]
    [InlineData(1, 3, new long[] { 1, 0, 0 })]                    // 1 grosz for 3 people
    [InlineData(0, 2, new long[] { 0, 0 })]
    [InlineData(999, 1, new long[] { 999 })]
    public void Split_evenly_gives_leftover_grosze_to_the_first_people(long amount, int parts, long[] expected)
    {
        Assert.Equal(expected, Grosze(Pln(amount).SplitEvenly(parts)));
    }

    [Fact]
    public void Split_evenly_always_adds_up_exactly_and_parts_differ_by_at_most_one_grosz()
    {
        var random = new Random(12345); // fixed seed: the same 2000 cases every run
        for (var i = 0; i < 2000; i++)
        {
            var amount = random.NextInt64(0, 10_000_000_00);
            var people = random.Next(1, 50);

            var parts = Grosze(Pln(amount).SplitEvenly(people));

            Assert.Equal(amount, parts.Sum());
            Assert.True(parts.Max() - parts.Min() <= 1, $"{amount} / {people}");
        }
    }

    [Fact]
    public void Splitting_into_zero_parts_is_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Pln(100).SplitEvenly(0));
    }

    // ---------- splitting by weights (percent / shares) ----------

    [Fact]
    public void Allocate_by_percentages()
    {
        Assert.Equal([5000, 3000, 2000], Grosze(Pln(10000).Allocate([50, 30, 20])));
    }

    [Fact]
    public void Allocate_by_shares_gives_leftover_to_the_first_people()
    {
        // 10.00 PLN in shares 1:1:1 → 3.34 + 3.33 + 3.33
        Assert.Equal([334, 333, 333], Grosze(Pln(1000).Allocate([1, 1, 1])));
        // 10.01 PLN in shares 2:1 → 667.33 + 333.67 → 667 + 333 = 1000, leftover 1 → 668 + 333
        Assert.Equal([668, 333], Grosze(Pln(1001).Allocate([2, 1])));
    }

    [Fact]
    public void A_person_with_weight_zero_never_gets_a_grosz()
    {
        Assert.Equal([0, 1, 0], Grosze(Pln(1).Allocate([0, 1, 0])));
        Assert.Equal([0, 334, 333, 333], Grosze(Pln(1000).Allocate([0, 1, 1, 1])));
    }

    [Fact]
    public void Allocate_always_adds_up_exactly()
    {
        var random = new Random(678);
        for (var i = 0; i < 2000; i++)
        {
            var amount = random.NextInt64(0, 10_000_000_00);
            var weights = Enumerable.Range(0, random.Next(1, 10)).Select(_ => random.Next(0, 100)).ToArray();
            if (weights.Sum() == 0)
            {
                weights[0] = 1;
            }

            Assert.Equal(amount, Grosze(Pln(amount).Allocate(weights)).Sum());
        }
    }

    [Fact]
    public void Huge_amounts_do_not_overflow()
    {
        var huge = Pln(long.MaxValue / 2);

        var parts = huge.Allocate([int.MaxValue, int.MaxValue]);

        Assert.Equal(huge.Minor, Grosze(parts).Sum());
    }

    [Fact]
    public void Invalid_weights_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => Pln(100).Allocate([]));
        Assert.Throws<ArgumentException>(() => Pln(100).Allocate([0, 0]));
        Assert.Throws<ArgumentException>(() => Pln(100).Allocate([50, -10]));

    }

    [Fact]
    public void Negative_amounts_split_with_the_same_leftover_order()
    {
        // A refund of -100.00 PLN for 3 people mirrors +100.00.
        Assert.Equal([-3334, -3333, -3333], Grosze(Pln(-10000).SplitEvenly(3)));
    }

    // ---------- arithmetic and currencies ----------

    [Fact]
    public void Overflow_throws_instead_of_silently_wrapping_around()
    {
        Assert.Throws<OverflowException>(() => Pln(long.MaxValue) + Pln(1));
        Assert.Throws<OverflowException>(() => Pln(long.MinValue) - Pln(1));
        Assert.Throws<OverflowException>(() => -Pln(long.MinValue));
    }

    [Fact]
    public void Money_without_a_currency_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => Money.FromMinor(100, default));
        Assert.Throws<ArgumentException>(() => Money.Zero(default));
        Assert.Equal("", default(Currency).Code); // never null
    }

    [Fact]
    public void Adding_and_subtracting_in_the_same_currency()
    {
        Assert.Equal(Pln(1500), Pln(1000) + Pln(500));
        Assert.Equal(Pln(-250), Pln(250) - Pln(500));
        Assert.Equal(Pln(-7), -Pln(7));
    }

    [Fact]
    public void Mixing_currencies_is_not_allowed()
    {
        var eur = Money.FromMinor(100, Currency.Of("EUR"));

        Assert.Throws<InvalidOperationException>(() => Pln(100) + eur);
    }

    [Theory]
    [InlineData("pln", "PLN")]
    [InlineData(" eur ", "EUR")]
    public void Currency_codes_are_normalized(string input, string expected)
    {
        Assert.Equal(expected, Currency.Of(input).Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("PL")]
    [InlineData("PLNX")]
    [InlineData("P1N")]
    [InlineData("zł")]
    [InlineData("pın")] // Turkish dotless i would upper-case to "PIN"
    [InlineData("ſek")] // long s would upper-case to "SEK"
    [InlineData(null)]
    public void Invalid_currency_codes_are_rejected(string? input)
    {
        Assert.Throws<ArgumentException>(() => Currency.Of(input!));
    }

    [Fact]
    public void ToString_shows_major_units_with_two_decimals()
    {
        Assert.Equal("100.00 PLN", Pln(10000).ToString());
        Assert.Equal("0.05 PLN", Pln(5).ToString());
        Assert.Equal("-12.50 PLN", Pln(-1250).ToString());
    }
}
