using ExpenseSplitter.Api.Infrastructure.Persistence;
using ExpenseSplitter.Api.IntegrationTests.Infrastructure;
using ExpenseSplitter.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ExpenseSplitter.Api.IntegrationTests.Persistence;

[Collection(ApiCollection.Name)]
public class DatabaseTests(ApiFactory api) : IntegrationTest(api)
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Migrations_run_on_startup_so_schema_is_up_to_date()
    {
        await using var scope = Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Contains(await db.Database.GetAppliedMigrationsAsync(), m => m.EndsWith("_InitialUsers"));
    }

    [Fact]
    public async Task User_is_saved_with_lower_case_email()
    {
        var user = User.Create("  Ania@Example.PL ", "Ania", "hash", Now);
        await SaveAsync(user);

        await using var scope = Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var saved = await db.Users.SingleAsync();

        Assert.Equal(user.Id, saved.Id);
        Assert.Equal("ania@example.pl", saved.Email);
        Assert.Equal("Ania", saved.DisplayName);
    }

    [Fact]
    public async Task Two_users_cannot_share_an_email_even_with_different_case()
    {
        await SaveAsync(User.Create("ania@example.pl", "Ania", "hash", Now));

        var duplicate = User.Create("ANIA@example.pl", "Inna Ania", "hash", Now);

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(duplicate));
        Assert.Contains("ix_users_email", error.InnerException?.Message);
    }

    [Fact]
    public async Task User_created_with_polish_local_time_is_saved_as_utc()
    {
        var polishTime = new DateTimeOffset(2026, 11, 29, 13, 0, 0, TimeSpan.FromHours(1));
        await SaveAsync(User.Create("ania@example.pl", "Ania", "hash", polishTime));

        await using var scope = Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var saved = await db.Users.SingleAsync();

        Assert.Equal(TimeSpan.Zero, saved.CreatedAt.Offset);
        Assert.Equal(polishTime, saved.CreatedAt); // same moment in time
    }

    [Fact]
    public async Task Database_rejects_upper_case_email_even_from_raw_sql()
    {
        await using var scope = Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var error = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(
            "INSERT INTO users (id, email, display_name, password_hash, created_at) " +
            "VALUES (gen_random_uuid(), 'ANIA@example.pl', 'Ania', 'hash', now())"));
        Assert.Equal("ck_users_email_lowercase", error.ConstraintName);
    }

    private async Task SaveAsync(User user)
    {
        await using var scope = Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Users.Add(user);
        await db.SaveChangesAsync();
    }
}
