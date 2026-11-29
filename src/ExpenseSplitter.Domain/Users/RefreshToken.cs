namespace ExpenseSplitter.Domain.Users;

/// <summary>
/// A long-lived "pass" that can be exchanged for a new access token (ADR-0009).
/// Only a hash of the token is stored: a database leak does not give working tokens.
/// Every exchange revokes this token and issues a new one in the same family.
/// </summary>
public sealed class RefreshToken
{
    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    /// <summary>All tokens created from one login share a family. Reuse of an old token revokes the whole family.</summary>
    public Guid FamilyId { get; private set; }

    /// <summary>SHA-256 of the token, hex. The token itself is only ever sent to the client.</summary>
    public string TokenHash { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    private RefreshToken(Guid id, Guid userId, Guid familyId, string tokenHash, DateTimeOffset createdAt, DateTimeOffset expiresAt)
    {
        Id = id;
        UserId = userId;
        FamilyId = familyId;
        TokenHash = tokenHash;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public static RefreshToken Issue(Guid userId, Guid familyId, string tokenHash, DateTimeOffset now, TimeSpan lifetime)
    {
        if (string.IsNullOrWhiteSpace(tokenHash))
        {
            throw new ArgumentException("Token hash is required.", nameof(tokenHash));
        }

        if (lifetime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(lifetime), "Lifetime must be positive.");
        }

        var nowUtc = now.ToUniversalTime();
        return new RefreshToken(Guid.CreateVersion7(nowUtc), userId, familyId, tokenHash, nowUtc, nowUtc + lifetime);
    }

    public bool IsRevoked => RevokedAt is not null;

    public bool IsActive(DateTimeOffset now) => !IsRevoked && now < ExpiresAt;

    /// <summary>Idempotent: revoking twice keeps the first time.</summary>
    public void Revoke(DateTimeOffset now) => RevokedAt ??= now.ToUniversalTime();
}
