using ExpenseSplitter.Domain.Amounts;
using ExpenseSplitter.Domain.Balances;

namespace ExpenseSplitter.Domain.Tests.Balances;

public class BalanceCalculatorTests
{
    private static readonly Guid Ania = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid Bartek = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static readonly Guid Celina = Guid.Parse("00000000-0000-0000-0000-00000000000c");
    private static readonly Guid Dawid = Guid.Parse("00000000-0000-0000-0000-00000000000d");

    private static SettlementPlan Calc(Guid[] people, Dictionary<Guid, long> paid, Dictionary<Guid, long> owed) =>
        BalanceCalculator.Calculate(people, paid, owed, Currency.Pln);

    [Fact]
    public void Board_example_hotel_and_food_needs_one_transfer()
    {
        // Ania paid 300 (hotel), Bartek paid 150 (food), each person used 100 + 50 = 150.
        var plan = Calc(
            [Ania, Bartek, Celina],
            paid: new() { [Ania] = 30000, [Bartek] = 15000 },
            owed: new() { [Ania] = 15000, [Bartek] = 15000, [Celina] = 15000 });

        Assert.Equal([15000, 0, -15000], plan.Balances.Select(b => b.Net.Minor));
        var transfer = Assert.Single(plan.Transfers);
        Assert.Equal((Celina, Ania, 15000L), (transfer.FromUserId, transfer.ToUserId, transfer.Amount.Minor));
    }

    [Fact]
    public void Nothing_spent_means_everyone_at_zero_and_no_transfers()
    {
        var plan = Calc([Ania, Bartek], paid: [], owed: []);

        Assert.All(plan.Balances, b => Assert.True(b.Net.IsZero));
        Assert.Empty(plan.Transfers);
    }

    [Fact]
    public void Largest_debtor_pays_largest_creditor_first()
    {
        // Ania +70, Bartek +30, Celina -60, Dawid -40
        var plan = Calc(
            [Ania, Bartek, Celina, Dawid],
            paid: new() { [Ania] = 7000, [Bartek] = 3000 },
            owed: new() { [Celina] = 6000, [Dawid] = 4000 });

        Assert.Equal(
            [(Celina, Ania, 6000L), (Dawid, Bartek, 3000L), (Dawid, Ania, 1000L)],
            plan.Transfers.Select(t => (t.FromUserId, t.ToUserId, t.Amount.Minor)));
    }

    [Fact]
    public void Person_only_in_the_totals_is_still_shown()
    {
        var plan = Calc([Ania], paid: new() { [Ania] = 100 }, owed: new() { [Bartek] = 100 });

        Assert.Equal([Ania, Bartek], plan.Balances.Select(b => b.UserId));
    }

    [Fact]
    public void Inconsistent_totals_are_rejected()
    {
        Assert.Throws<InvalidOperationException>(() =>
            Calc([Ania, Bartek], paid: new() { [Ania] = 100 }, owed: new() { [Bartek] = 99 }));
    }

    [Fact]
    public void Random_groups_always_settle_to_zero_with_at_most_n_minus_1_transfers()
    {
        var random = new Random(77);
        for (var round = 0; round < 500; round++)
        {
            // Ids from the seeded random too, so a failure (incl. tie order) is reproducible.
            var people = Enumerable.Range(0, random.Next(1, 12)).Select(_ => NextGuid(random)).ToArray();
            var paid = new Dictionary<Guid, long>();
            var owed = people.ToDictionary(p => p, _ => 0L);

            // A few random expenses split evenly: realistic, always consistent.
            var expenseCount = random.Next(0, 8);
            for (var e = 0; e < expenseCount; e++)
            {
                var payer = people[random.Next(people.Length)];
                var amount = Money.FromMinor(random.NextInt64(1, 1_000_000), Currency.Pln);
                paid[payer] = paid.GetValueOrDefault(payer) + amount.Minor;
                var shares = amount.SplitEvenly(people.Length);
                for (var i = 0; i < people.Length; i++)
                {
                    owed[people[i]] += shares[i].Minor;
                }
            }

            var plan = Calc(people, paid, owed);

            var after = plan.Balances.ToDictionary(b => b.UserId, b => b.Net.Minor);
            foreach (var t in plan.Transfers)
            {
                Assert.True(t.Amount.IsPositive);
                Assert.NotEqual(t.FromUserId, t.ToUserId);
                after[t.FromUserId] += t.Amount.Minor; // the payer's debt shrinks
                after[t.ToUserId] -= t.Amount.Minor;   // the creditor gets paid
            }

            Assert.All(after.Values, v => Assert.Equal(0, v));
            Assert.True(plan.Transfers.Count <= Math.Max(0, people.Length - 1));
        }
    }

    private static Guid NextGuid(Random random)
    {
        var bytes = new byte[16];
        random.NextBytes(bytes);
        return new Guid(bytes);
    }
}
