using System.Security.Claims;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;

namespace ExpenseSplitter.Api.Features.Auth;

/// <summary>GET /auth/me: who am I? Needs a valid access token.</summary>
public static class GetMe
{
    public sealed record Response(Guid Id, string Email, string DisplayName);

    public static void Map(IEndpointRouteBuilder group) =>
        group.MapGet("/me", HandleAsync).RequireAuthorization();

    public static async Task<Results<Ok<Response>, ProblemHttpResult>> HandleAsync(
        ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
    {
        if (!Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var userId))
        {
            return Unauthorized();
        }

        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, ct);

        // Valid token, but the account no longer exists.
        return user is null
            ? Unauthorized()
            : TypedResults.Ok(new Response(user.Id, user.Email, user.DisplayName));
    }

    private static ProblemHttpResult Unauthorized() =>
        TypedResults.Problem("The token is not valid or the account no longer exists.", statusCode: StatusCodes.Status401Unauthorized, title: "Unauthorized");
}
