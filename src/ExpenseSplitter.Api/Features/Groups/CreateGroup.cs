using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using ExpenseSplitter.Domain.Groups;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ExpenseSplitter.Api.Features.Groups;

/// <summary>POST /groups: creates a group. The caller becomes its creator and first member.</summary>
public static class CreateGroup
{
    public sealed record Request([property: Required, MaxLength(Group.NameMaxLength)] string Name);

    public static void Map(IEndpointRouteBuilder group) =>
        group.MapPost("/", HandleAsync).RequireAuthorization();

    public static async Task<Results<Created<GroupDetails>, ProblemHttpResult>> HandleAsync(
        Request request, ClaimsPrincipal principal, AppDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (principal.GetUserId() is not { } userId)
        {
            return GroupQueries.InvalidToken();
        }

        Group created;
        try
        {
            created = Group.Create(request.Name, userId, time.GetUtcNow());
        }
        catch (ArgumentException)
        {
            // Passed [Required] but is only spaces.
            return TypedResults.Problem("The group name is empty.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid data");
        }

        db.Groups.Add(created);
        await db.SaveChangesAsync(ct);

        var details = await GroupQueries.LoadForMemberAsync(db, created.Id, userId, ct);
        return TypedResults.Created($"/groups/{created.Id}", details!);
    }
}
