using ExpenseSplitter.Domain.Amounts;
using ExpenseSplitter.Domain.Expenses;
using ExpenseSplitter.Domain.Groups;
using ExpenseSplitter.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ExpenseSplitter.Api.Infrastructure.Persistence.Configurations;

internal sealed class ExpenseConfiguration : IEntityTypeConfiguration<Expense>
{
    public void Configure(EntityTypeBuilder<Expense> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Ignore(e => e.Amount);

        builder.Property(e => e.Description).HasMaxLength(Expense.DescriptionMaxLength).IsRequired();
        builder.Property(e => e.AmountMinor).IsRequired();
        builder.Property(e => e.CurrencyCode).HasColumnName("currency").HasMaxLength(Currency.CodeLength).IsFixedLength().IsRequired();
        builder.Property(e => e.SplitMethod).HasConversion<string>().HasMaxLength(Expense.SplitMethodMaxLength).IsRequired();
        builder.Property(e => e.CreatedAt).IsRequired();

        // The database double-checks the rule "an amount is always positive".
        builder.ToTable(t => t.HasCheckConstraint("ck_expenses_amount_positive", "amount_minor > 0"));

        // Deleting a group deletes its expenses (ADR-0012). Users can't be deleted while they appear in expenses.
        builder.HasOne<Group>().WithMany().HasForeignKey(e => e.GroupId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.PaidByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);

        // "All expenses of a group, newest first".
        builder.HasIndex(e => new { e.GroupId, e.CreatedAt });

        builder.Ignore(e => e.Shares);
        builder.HasMany<ExpenseShare>("_shares").WithOne().HasForeignKey(s => s.ExpenseId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation("_shares").UsePropertyAccessMode(PropertyAccessMode.Field);

        // Optimistic concurrency on PostgreSQL xmin. Exposed as Expense.Version so clients can send it back (decision 15A).
        builder.Property(e => e.Version).IsRowVersion();
    }
}

internal sealed class ExpenseShareConfiguration : IEntityTypeConfiguration<ExpenseShare>
{
    public void Configure(EntityTypeBuilder<ExpenseShare> builder)
    {
        builder.HasKey(s => new { s.ExpenseId, s.UserId });
        builder.Property(s => s.AmountMinor).IsRequired();
        builder.ToTable(t => t.HasCheckConstraint("ck_expense_shares_amount_not_negative", "amount_minor >= 0"));
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Restrict);

        // Balances (step 7) sum shares per user.
        builder.HasIndex(s => s.UserId);
    }
}
