using ExpenseSplitter.Domain.Amounts;
using ExpenseSplitter.Domain.Groups;
using ExpenseSplitter.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ExpenseSplitter.Api.Infrastructure.Persistence.Configurations;

internal sealed class GroupConfiguration : IEntityTypeConfiguration<Group>
{
    public void Configure(EntityTypeBuilder<Group> builder)
    {
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).ValueGeneratedNever();
        builder.Property(g => g.Name).HasMaxLength(Group.NameMaxLength).IsRequired();
        builder.Property(g => g.CreatedAt).IsRequired();
        builder.Ignore(g => g.Currency);
        // Groups created before currencies existed get PLN.
        builder.Property(g => g.CurrencyCode).HasColumnName("currency").HasMaxLength(Currency.CodeLength)
            .IsFixedLength().IsRequired().HasDefaultValue(Currency.Pln.Code);

        // The creator's account can't be deleted while their group exists (keeps "who can delete" meaningful).
        builder.HasOne<User>().WithMany().HasForeignKey(g => g.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);

        // Members live in their own table; EF fills the private _members list.
        builder.HasMany(g => g.Members).WithOne().HasForeignKey(m => m.GroupId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(g => g.Members).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class GroupMemberConfiguration : IEntityTypeConfiguration<GroupMember>
{
    public void Configure(EntityTypeBuilder<GroupMember> builder)
    {
        // A person is in a group at most once: the database guarantees it.
        builder.HasKey(m => new { m.GroupId, m.UserId });
        builder.Property(m => m.JoinedAt).IsRequired();

        builder.HasOne<User>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Cascade);

        // "My groups" = all rows for one user: index for that lookup.
        builder.HasIndex(m => m.UserId);
    }
}
