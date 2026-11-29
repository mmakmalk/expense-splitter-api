using System.ComponentModel.DataAnnotations;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Api.Features.Auth;

/// <summary>
/// POST /auth/refresh: exchange a refresh token for a new access token + a NEW refresh token (rotation).
/// The old refresh token stops working. Using an old one again = it was probably stolen →
/// the whole family (every token from that login) is revoked and the user must log in again.
/// </summary>
public static class Refresh
{
    public sealed record Request([property: Required, MaxLength(200)] string RefreshToken);

    public static void Map(IEndpointRouteBuilder group) =>
        group.MapPost("/refresh", HandleAsync).AllowAnonymous();

    public static async Task<Results<Ok<TokenResponse>, ProblemHttpResult>> HandleAsync(
        Request request,
        AppDbContext db,
        AccessTokenIssuer accessTokens,
        RefreshTokenIssuer refreshTokens,
        TimeProvider time,
        CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var hash = RefreshTokenIssuer.Hash(request.RefreshToken);
        var current = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct);

        if (current is null)
        {
            return Invalid();
        }

        if (current.IsRevoked)
        {
            // Reuse of an already exchanged (or logged-out) token: assume theft, cut off the whole family.
            await RevokeFamilyAsync(db, current.FamilyId, now, ct);
            return Invalid();
        }

        if (!current.IsActive(now))
        {
            return Invalid(); // expired
        }

        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == current.UserId, ct);
        if (user is null)
        {
            return Invalid();
        }

        current.Revoke(now);
        var tokens = TokenPair.Issue(user, current.FamilyId, accessTokens, refreshTokens, db);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request exchanged this same token a moment earlier: that one wins.
            return Invalid();
        }

        return TypedResults.Ok(tokens);
    }

    internal static Task RevokeFamilyAsync(AppDbContext db, Guid familyId, DateTimeOffset now, CancellationToken ct) =>
        db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now.ToUniversalTime()), ct);

    // One answer for "unknown", "expired", "revoked": the client just logs in again.
    private static ProblemHttpResult Invalid() =>
        TypedResults.Problem("The refresh token is not valid. Log in again.", statusCode: StatusCodes.Status401Unauthorized, title: "Invalid refresh token");
}
