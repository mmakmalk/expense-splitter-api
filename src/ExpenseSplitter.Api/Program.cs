using System.Text.Json;
using System.Text.Json.Serialization;
using ExpenseSplitter.Api.Features.Auth;
using ExpenseSplitter.Api.Features.Balances;
using ExpenseSplitter.Api.Features.Expenses;
using ExpenseSplitter.Api.Features.Groups;
using ExpenseSplitter.Api.Features.Settlements;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// Every error answer has the same shape: ProblemDetails, RFC 9457 (ADR-0007).
builder.Services.AddProblemDetails();
// Checks [Required], [EmailAddress]... on requests before the endpoint runs (ADR-0008).
builder.Services.AddValidation();
// The app's clock. Tests swap it for a fake one to "move time forward".
builder.Services.AddSingleton(TimeProvider.System);
// Enums as text in JSON: "splitMethod": "equal" instead of 0.
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false)));

builder.Services.AddPersistence(builder.Configuration); // also registers health checks
builder.Services.AddJwtAuthentication(builder.Configuration);

var app = builder.Build();

// Create/update tables before accepting requests (ADR-0006).
await app.MigrateDatabaseAsync();

// Unexpected crash → 500 ProblemDetails (no stack trace outside Development).
// A malformed request (bad JSON, unknown enum, broken UTF-8) is the client's fault → its own 400 in EVERY environment
// (in Development ASP.NET throws BadHttpRequestException instead of answering 400 itself).
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    StatusCodeSelector = e => e is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError,
});
app.UseStatusCodePages();  // empty 401/404/... → ProblemDetails body too

app.UseAuthentication();
app.UseAuthorization();

// "Is the API alive and can it reach the database?" Answers 200 "Healthy".
app.MapHealthChecks("/health");
app.MapAuthEndpoints();
app.MapGroupsEndpoints();
app.MapExpensesEndpoints();
app.MapBalancesEndpoints();
app.MapSettlementsEndpoints();

app.Run();

// Lets integration tests start the app with WebApplicationFactory<Program>.
public partial class Program;
