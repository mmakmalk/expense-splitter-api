using ExpenseSplitter.Api.Features.Auth;
using ExpenseSplitter.Api.Features.Groups;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// Every error answer has the same shape: ProblemDetails, RFC 9457 (ADR-0007).
builder.Services.AddProblemDetails();
// Checks [Required], [EmailAddress]... on requests before the endpoint runs (ADR-0008).
builder.Services.AddValidation();
// The app's clock. Tests swap it for a fake one to "move time forward".
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddPersistence(builder.Configuration); // also registers health checks
builder.Services.AddJwtAuthentication(builder.Configuration);

var app = builder.Build();

// Create/update tables before accepting requests (ADR-0006).
await app.MigrateDatabaseAsync();

app.UseExceptionHandler(); // unexpected crash → 500 ProblemDetails, no stack trace outside Development
app.UseStatusCodePages();  // empty 401/404/... → ProblemDetails body too

app.UseAuthentication();
app.UseAuthorization();

// "Is the API alive and can it reach the database?" Answers 200 "Healthy".
app.MapHealthChecks("/health");
app.MapAuthEndpoints();
app.MapGroupsEndpoints();

app.Run();

// Lets integration tests start the app with WebApplicationFactory<Program>.
public partial class Program;
