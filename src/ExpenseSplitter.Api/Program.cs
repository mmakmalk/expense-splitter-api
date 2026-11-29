using ExpenseSplitter.Api.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();
builder.Services.AddPersistence(builder.Configuration);

var app = builder.Build();

// Create/update tables before accepting requests (ADR-0006).
await app.MigrateDatabaseAsync();

// "Is the API alive and can it reach the database?" Answers 200 "Healthy".
app.MapHealthChecks("/health");

app.Run();

// Lets integration tests start the app with WebApplicationFactory<Program>.
public partial class Program;
