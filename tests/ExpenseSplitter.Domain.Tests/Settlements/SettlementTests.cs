using ExpenseSplitter.Domain.Amounts;
using ExpenseSplitter.Domain.Balances;
using ExpenseSplitter.Domain.Expenses;
using ExpenseSplitter.Domain.Settlements;

namespace ExpenseSplitter.Domain.Tests.Settlements;

public class SettlementTests
{
    private static readonly Guid Ania = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid Bartek = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static readonly Guid Celina = Guid.Parse("00000000-0000-0000-0000-00000000000c");
    private static readonly Guid Outsider = Guid.Parse("00000000-0000-0000-0000-0000000000ff");
    private static readonly HashSet<Guid> Members = [Ania, Bartek, Celina];
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private static Money Pln(long grosze) => Money.FromMinor(grosze, Currency.Pln);

    [Fact]
    public void Celina_records_that_she_paid_Ania()
    {
        var s = Settlement.Record(Guid.NewGuid(), Members, Celina, Celina, Ania, Pln(15000), Now);

        Assert.Equal((Celina, Ania, 15000L, Celina), (s.FromUserId, s.ToUserId, s.AmountMinor, s.RecordedByUserId));
        Assert.True(s.CanBeDeletedBy(Celina));
        Assert.True(s.CanBeDeletedBy(Ania));   // decision 18A: the receiver can undo a fake one
        Assert.False(s.CanBeDeletedBy(Bartek)); // not involved
    }

    [Fact]
    public void Only_the_giver_or_the_receiver_can_record_it()
    {
        Assert.True(Settlement.CanBeRecordedBy(Celina, Celina, Ania));
        Assert.True(Settlement.CanBeRecordedBy(Ania, Celina, Ania));
        Assert.False(Settlement.CanBeRecordedBy(Bartek, Celina, Ania));
        Assert.Throws<SettlementNotAllowedException>(() => Settlement.Record(Guid.NewGuid(), Members, Bartek, Celina, Ania, Pln(100), Now));
    }

    [Fact]
    public void Invalid_repayments_are_rejected()
    {
        Assert.Throws<SettlementRuleException>(() => Settlement.Record(Guid.NewGuid(), Members, Ania, Ania, Ania, Pln(100), Now));
        Assert.Throws<SettlementRuleException>(() => Settlement.Record(Guid.NewGuid(), Members, Ania, Ania, Outsider, Pln(100), Now));
        Assert.Throws<SettlementRuleException>(() => Settlement.Record(Guid.NewGuid(), Members, Ania, Ania, Bartek, Pln(0), Now));
        Assert.Throws<SettlementRuleException>(() => Settlement.Record(Guid.NewGuid(), Members, Ania, Ania, Bartek, Pln(Expense.MaxAmountMinor + 1), Now));
    }

    [Fact]
    public void Repayment_brings_the_board_example_back_to_zero()
    {
        var paid = new Dictionary<Guid, long> { [Ania] = 30000, [Bartek] = 15000 };
        var owed = new Dictionary<Guid, long> { [Ania] = 15000, [Bartek] = 15000, [Celina] = 15000 };

        var plan = BalanceCalculator.Calculate([Ania, Bartek, Celina], paid, owed, Currency.Pln,
            sentMinor: new Dictionary<Guid, long> { [Celina] = 15000 },
            receivedMinor: new Dictionary<Guid, long> { [Ania] = 15000 });

        Assert.All(plan.Balances, b => Assert.True(b.Net.IsZero));
        Assert.Empty(plan.Transfers);
    }

    [Fact]
    public void Partial_repayment_leaves_the_rest_to_pay()
    {
        var paid = new Dictionary<Guid, long> { [Ania] = 30000, [Bartek] = 15000 };
        var owed = new Dictionary<Guid, long> { [Ania] = 15000, [Bartek] = 15000, [Celina] = 15000 };

        var plan = BalanceCalculator.Calculate([Ania, Bartek, Celina], paid, owed, Currency.Pln,
            sentMinor: new Dictionary<Guid, long> { [Celina] = 5000 },
            receivedMinor: new Dictionary<Guid, long> { [Ania] = 5000 });

        Assert.Equal([10000, 0, -10000], plan.Balances.Select(b => b.Net.Minor));
        Assert.Equal(10000, Assert.Single(plan.Transfers).Amount.Minor);
    }
}
