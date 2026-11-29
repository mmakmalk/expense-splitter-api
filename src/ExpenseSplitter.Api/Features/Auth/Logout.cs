using System.ComponentModel.DataAnnotations;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Api.Features.Auth;

/// <summary>
/// POST /auth/logout: revokes the refresh token and every token from the same login (family).
/// The access token still works until it expires (max 15 min): that is the price of stateless JWTs.
/// Always 204, so it tells nothing about whether the token existed.
/// </summary>
public static class Logout
{
    public sealed record Request([property: Required, MaxLength(RefreshTokenIssuer.TokenMaxLength)] string RefreshToken);

    public static void Map(IEndpointRouteBuilder group) =>
        group.MapPost("/logout", HandleAsync).AllowAnonymous();

    public static async Task<NoContent> HandleAsync(
        Request request, AppDbContext db, TimeProvider time, CancellationToken ct)
    {
        var hash = RefreshTokenIssuer.Hash(request.RefreshToken);
        var token = await db.RefreshTokens.AsNoTracking().SingleOrDefaultAsync(t => t.TokenHash == hash, ct);

        if (token is not null)
        {
            await Refresh.RevokeFamilyAsync(db, token.FamilyId, time.GetUtcNow(), ct);
        }

        return TypedResults.NoContent();
    }
}
