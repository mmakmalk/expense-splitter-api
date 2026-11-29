using System.ComponentModel.DataAnnotations;
using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Api.Infrastructure.Persistence;
using ExpenseSplitter.Domain.Users;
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
    public sealed record Request([property: Required, MaxLength(RefreshTokenIssuer.TokenMaxLength)] string RefreshToken);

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
        var hash = RefreshTokenIssuer.Hash(request.RefreshToken);
        var familyId = await db.RefreshTokens.AsNoTracking()
            .Where(t => t.TokenHash == hash)
            .Select(t => (Guid?)t.FamilyId)
            .SingleOrDefaultAsync(ct);

        if (familyId is null)
        {
            return Invalid();
        }

        // Everything below runs while holding a lock on the whole family, so a second refresh
        // or a logout for the same family waits for us. No two of them can interleave.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var family = await LockFamilyAsync(db, familyId.Value, ct);
        var current = family.Single(t => t.TokenHash == hash);
        var now = time.GetUtcNow();

        if (current.IsRevoked)
        {
            // Reuse of an already exchanged (or logged-out) token: assume theft, cut off the whole family.
            // Also what happens when two requests use the same token at once: the second one waits, then lands here.
            await RevokeAllAsync(db, familyId.Value, now, ct);
            await transaction.CommitAsync(ct);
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
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return TypedResults.Ok(tokens);
    }

    /// <summary>Revokes every token of a family (logout, theft). Takes the same family lock as a refresh.</summary>
    internal static async Task RevokeFamilyAsync(AppDbContext db, Guid familyId, DateTimeOffset now, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockFamilyAsync(db, familyId, ct);
        await RevokeAllAsync(db, familyId, now, ct);
        await transaction.CommitAsync(ct);
    }

    /// <summary>
    /// SELECT ... FOR UPDATE: locks the family's rows until the transaction ends.
    /// (xmin is selected too, because EF uses it as the row version.)
    /// </summary>
    private static Task<List<RefreshToken>> LockFamilyAsync(AppDbContext db, Guid familyId, CancellationToken ct) =>
        db.RefreshTokens
            .FromSql($"SELECT *, xmin FROM refresh_tokens WHERE family_id = {familyId} FOR UPDATE")
            .ToListAsync(ct);

    // A separate statement after the lock: in PostgreSQL's default isolation it sees rows committed
    // by a refresh we waited for, so a token issued a moment ago is revoked too.
    private static Task RevokeAllAsync(AppDbContext db, Guid familyId, DateTimeOffset now, CancellationToken ct) =>
        db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now.ToUniversalTime()), ct);

    // One answer for "unknown", "expired", "revoked": the client just logs in again.
    private static ProblemHttpResult Invalid() =>
        TypedResults.Problem("The refresh token is not valid. Log in again.", statusCode: StatusCodes.Status401Unauthorized, title: "Invalid refresh token");
}
