using ExpenseSplitter.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ExpenseSplitter.Api.Infrastructure.Persistence.Configurations;

/// <summary>How a User is stored: table "users" (snake_case names come from UseSnakeCaseNamingConvention).</summary>
internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        // Second lock for "one account per email": even raw SQL or a future method
        // that skips User.NormalizeEmail cannot store an upper-case email.
        builder.ToTable(t => t.HasCheckConstraint("ck_users_email_lowercase", "email = lower(email)"));

        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever(); // the domain creates the UUID v7

        builder.Property(u => u.Email).HasMaxLength(User.EmailMaxLength).IsRequired();
        // One account per email. Emails are already lower-case (User.NormalizeEmail).
        builder.HasIndex(u => u.Email).IsUnique();

        builder.Property(u => u.DisplayName).HasMaxLength(User.DisplayNameMaxLength).IsRequired();
        builder.Property(u => u.PasswordHash).IsRequired();
        builder.Property(u => u.CreatedAt).IsRequired();
    }
}
