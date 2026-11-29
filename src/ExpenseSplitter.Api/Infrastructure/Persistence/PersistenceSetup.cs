using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Api.Infrastructure.Persistence;

public static class PersistenceSetup
{
    public const string ConnectionStringName = "Default";

    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<AppDbContext>(options => options
            .UseNpgsql(GetConnectionString(configuration))
            .UseSnakeCaseNamingConvention());

        // /health now also checks that the database answers.
        services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database");

        return services;
    }

    /// <summary>
    /// Brings the database schema up to date when the app starts (ADR-0006).
    /// EF Core takes a lock first, so two copies of the API starting at once don't migrate twice.
    /// </summary>
    public static async Task MigrateDatabaseAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
    }

    private static string GetConnectionString(IConfiguration configuration) =>
        configuration.GetConnectionString(ConnectionStringName) is { Length: > 0 } cs
            ? cs
            : throw new InvalidOperationException(
                $"Missing connection string 'ConnectionStrings:{ConnectionStringName}'. " +
                "In Docker it comes from compose.yaml + .env. For `dotnet run` set it with: " +
                $"dotnet user-secrets set \"ConnectionStrings:{ConnectionStringName}\" \"Host=localhost;Port=5432;Database=expense_splitter;Username=expense;Password=...\" --project src/ExpenseSplitter.Api");
}
