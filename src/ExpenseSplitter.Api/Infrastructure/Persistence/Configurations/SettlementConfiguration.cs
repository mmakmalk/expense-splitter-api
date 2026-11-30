using ExpenseSplitter.Domain.Amounts;
using ExpenseSplitter.Domain.Groups;
using ExpenseSplitter.Domain.Settlements;
using ExpenseSplitter.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ExpenseSplitter.Api.Infrastructure.Persistence.Configurations;

internal sealed class SettlementConfiguration : IEntityTypeConfiguration<Settlement>
{
    public void Configure(EntityTypeBuilder<Settlement> builder)
    {
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Ignore(s => s.Amount);

        builder.Property(s => s.AmountMinor).IsRequired();
        builder.Property(s => s.CurrencyCode).HasColumnName("currency").HasMaxLength(Currency.CodeLength).IsFixedLength().IsRequired();
        builder.Property(s => s.CreatedAt).IsRequired();

        // The database double-checks the two basic rules.
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_settlements_amount_positive", "amount_minor > 0");
            t.HasCheckConstraint("ck_settlements_not_to_self", "from_user_id <> to_user_id");
        });

        // Deleting a group deletes its repayments too (like its expenses, ADR-0012).
        builder.HasOne<Group>().WithMany().HasForeignKey(s => s.GroupId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.FromUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.ToUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.RecordedByUserId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(s => new { s.GroupId, s.CreatedAt });
    }
}
