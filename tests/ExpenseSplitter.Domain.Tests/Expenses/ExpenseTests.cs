using ExpenseSplitter.Domain.Amounts;
using ExpenseSplitter.Domain.Expenses;

namespace ExpenseSplitter.Domain.Tests.Expenses;

public class ExpenseTests
{
    private static readonly Guid Ania = Guid.NewGuid();
    private static readonly Guid Bartek = Guid.NewGuid();
    private static readonly Guid Celina = Guid.NewGuid();
    private static readonly Guid Outsider = Guid.NewGuid();
    private static readonly HashSet<Guid> Members = [Ania, Bartek, Celina];
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private static Money Pln(long grosze) => Money.FromMinor(grosze, Currency.Pln);

    private static Expense Create(long amount, SplitMethod method, params SplitParticipant[] participants) =>
        Expense.Create(Guid.NewGuid(), Members, Ania, "Pizza", Pln(amount), Ania, method, participants, Now);

    private static long[] Shares(Expense e) => e.Shares.Select(s => s.AmountMinor).ToArray();

    // ---------- the four split methods (decision 13C) ----------

    [Fact]
    public void Equal_split_gives_leftover_grosz_to_the_first_person()
    {
        var expense = Create(10000, SplitMethod.Equal, new(Ania), new(Bartek), new(Celina));

        Assert.Equal([3334, 3333, 3333], Shares(expense));
        Assert.Equal([Ania, Bartek, Celina], expense.Shares.Select(s => s.UserId));
    }

    [Fact]
    public void Participant_order_decides_who_gets_the_leftover()
    {
        var expense = Create(10000, SplitMethod.Equal, new(Celina), new(Ania), new(Bartek));

        Assert.Equal(Celina, expense.Shares[0].UserId);
        Assert.Equal(3334, expense.Shares[0].AmountMinor);
    }

    [Fact]
    public void Exact_split_uses_the_given_amounts()
    {
        var expense = Create(12000, SplitMethod.Exact, new(Ania, ExactMinor: 4000), new(Bartek, ExactMinor: 8000));

        Assert.Equal([4000, 8000], Shares(expense));
    }

    [Fact]
    public void Exact_amounts_must_add_up_to_the_total()
    {
        var error = Assert.Throws<ExpenseRuleException>(() =>
            Create(12000, SplitMethod.Exact, new(Ania, ExactMinor: 4000), new(Bartek, ExactMinor: 7999)));

        Assert.Contains("119.99 PLN", error.Message);
    }

    [Fact]
    public void Percent_split()
    {
        var expense = Create(10001, SplitMethod.Percent, new(Ania, Weight: 50), new(Bartek, Weight: 30), new(Celina, Weight: 20));

        Assert.Equal([5001, 3000, 2000], Shares(expense));
        Assert.Equal([50, 30, 20], expense.Shares.Select(s => s.Weight!.Value));
    }

    [Fact]
    public void Percentages_must_add_up_to_100()
    {
        Assert.Throws<ExpenseRuleException>(() => Create(10000, SplitMethod.Percent, new(Ania, Weight: 50), new(Bartek, Weight: 40)));
        Assert.Throws<ExpenseRuleException>(() => Create(10000, SplitMethod.Percent, new(Ania, Weight: 150), new(Bartek, Weight: -50)));
    }

    [Fact]
    public void Shares_split_someone_ate_twice_as_much()
    {
        var expense = Create(12000, SplitMethod.Shares, new(Ania, Weight: 2), new(Bartek, Weight: 1), new(Celina, Weight: 1));

        Assert.Equal([6000, 3000, 3000], Shares(expense));
    }

    [Fact]
    public void Shares_need_at_least_one_non_zero_weight_and_every_weight()
    {
        Assert.Throws<ExpenseRuleException>(() => Create(100, SplitMethod.Shares, new(Ania, Weight: 0), new(Bartek, Weight: 0)));
        Assert.Throws<ExpenseRuleException>(() => Create(100, SplitMethod.Shares, new(Ania, Weight: 1), new(Bartek)));
    }

    [Fact]
    public void Every_method_always_adds_up_exactly()
    {
        var random = new Random(2026);
        for (var i = 0; i < 1000; i++)
        {
            var amount = random.NextInt64(1, 1_000_000_00);
            var equal = Create(amount, SplitMethod.Equal, new(Ania), new(Bartek), new(Celina));
            var shares = Create(amount, SplitMethod.Shares,
                new(Ania, Weight: random.Next(1, 10)), new(Bartek, Weight: random.Next(0, 10)), new(Celina, Weight: random.Next(0, 10)));

            Assert.Equal(amount, Shares(equal).Sum());
            Assert.Equal(amount, Shares(shares).Sum());
        }
    }

    // ---------- who and what is allowed ----------

    [Fact]
    public void Payer_and_participants_must_be_group_members()
    {
        Assert.Throws<ExpenseRuleException>(() =>
            Expense.Create(Guid.NewGuid(), Members, Ania, "Pizza", Pln(100), Outsider, SplitMethod.Equal, [new(Ania)], Now));
        Assert.Throws<ExpenseRuleException>(() => Create(100, SplitMethod.Equal, new(Ania), new(Outsider)));
        Assert.Throws<ExpenseRuleException>(() =>
            Expense.Create(Guid.NewGuid(), Members, Outsider, "Pizza", Pln(100), Ania, SplitMethod.Equal, [new(Ania)], Now));
    }

    [Fact]
    public void A_person_can_appear_only_once()
    {
        Assert.Throws<ExpenseRuleException>(() => Create(100, SplitMethod.Equal, new(Ania), new(Ania)));
    }

    [Fact]
    public void Nobody_in_the_split_is_rejected()
    {
        Assert.Throws<ExpenseRuleException>(() => Create(100, SplitMethod.Equal, []));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    [InlineData(Expense.MaxAmountMinor + 1)]
    public void Amount_must_be_positive_and_sane(long amount)
    {
        Assert.Throws<ExpenseRuleException>(() => Create(amount, SplitMethod.Equal, new SplitParticipant(Ania)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Description_is_required(string description)
    {
        Assert.Throws<ExpenseRuleException>(() =>
            Expense.Create(Guid.NewGuid(), Members, Ania, description, Pln(100), Ania, SplitMethod.Equal, [new(Ania)], Now));
    }

    // ---------- changing an expense (step 6c) ----------

    [Fact]
    public void Update_replaces_amount_split_and_people_and_records_the_time()
    {
        var expense = Create(10000, SplitMethod.Equal, new(Ania), new(Bartek), new(Celina));
        var later = Now.AddHours(1);

        expense.Update(Ania, Members, "Pizza + napoje", Pln(9000), Bartek, SplitMethod.Shares,
            [new(Celina, Weight: 2), new(Ania, Weight: 1)], later);

        Assert.Equal("Pizza + napoje", expense.Description);
        Assert.Equal(9000, expense.AmountMinor);
        Assert.Equal(Bartek, expense.PaidByUserId);
        Assert.Equal([Celina, Ania], expense.Shares.Select(s => s.UserId)); // Bartek dropped, order changed
        Assert.Equal([6000, 3000], Shares(expense));
        Assert.Equal(later, expense.UpdatedAt);
        Assert.Equal(Now, expense.CreatedAt);
    }

    [Fact]
    public void Update_by_someone_else_is_refused()
    {
        var expense = Create(100, SplitMethod.Equal, new SplitParticipant(Ania));

        Assert.Throws<InvalidOperationException>(() =>
            expense.Update(Bartek, Members, "X", Pln(100), Ania, SplitMethod.Equal, [new(Ania)], Now));
    }

    [Fact]
    public void Update_cannot_change_the_currency()
    {
        var expense = Create(100, SplitMethod.Equal, new SplitParticipant(Ania));

        Assert.Throws<ExpenseRuleException>(() =>
            expense.Update(Ania, Members, "X", Money.FromMinor(100, Currency.Of("EUR")), Ania, SplitMethod.Equal, [new(Ania)], Now));
    }

    [Fact]
    public void Invalid_update_leaves_the_expense_unchanged()
    {
        var expense = Create(10000, SplitMethod.Equal, new(Ania), new(Bartek));

        Assert.Throws<ExpenseRuleException>(() =>
            expense.Update(Ania, Members, "X", Pln(10000), Ania, SplitMethod.Percent, [new(Ania, Weight: 10)], Now));

        Assert.Equal("Pizza", expense.Description);
        Assert.Equal([5000, 5000], Shares(expense));
        Assert.Null(expense.UpdatedAt);
    }

    [Fact]
    public void Only_the_author_can_change_it()
    {
        var expense = Create(100, SplitMethod.Equal, new(Ania), new(Bartek));

        Assert.True(expense.CanBeChangedBy(Ania));
        Assert.False(expense.CanBeChangedBy(Bartek));
    }
}
