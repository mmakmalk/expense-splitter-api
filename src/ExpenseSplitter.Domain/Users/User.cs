namespace ExpenseSplitter.Domain.Users;

/// <summary>
/// A person who can log in. Pure domain class: no EF Core or ASP.NET attributes (ADR-0001).
/// The database mapping lives in ExpenseSplitter.Api (UserConfiguration).
/// </summary>
public sealed class User
{
    public const int EmailMaxLength = 254;
    public const int DisplayNameMaxLength = 100;

    /// <summary>UUID v7: random enough not to be guessed, ordered by time so database indexes stay fast.</summary>
    public Guid Id { get; private set; }

    /// <summary>Always stored trimmed and lower-case, so "Ania@X.pl" and "ania@x.pl" are the same account.</summary>
    public string Email { get; private set; }

    public string DisplayName { get; private set; }

    /// <summary>Never the password itself, only its hash (set by the login feature, step 4b).</summary>
    public string PasswordHash { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    private User(Guid id, string email, string displayName, string passwordHash, DateTimeOffset createdAt)
    {
        Id = id;
        Email = email;
        DisplayName = displayName;
        PasswordHash = passwordHash;
        CreatedAt = createdAt;
    }

    public static User Create(string email, string displayName, string passwordHash, DateTimeOffset now)
    {
        var normalizedEmail = NormalizeEmail(email);
        var trimmedName = displayName?.Trim() ?? "";

        if (normalizedEmail.Length is 0 or > EmailMaxLength || !normalizedEmail.Contains('@'))
        {
            throw new ArgumentException("Email is empty, too long or has no '@'.", nameof(email));
        }

        if (trimmedName.Length is 0 or > DisplayNameMaxLength)
        {
            throw new ArgumentException($"Display name must be 1-{DisplayNameMaxLength} characters.", nameof(displayName));
        }

        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new ArgumentException("Password hash is required.", nameof(passwordHash));
        }

        // Always store UTC: PostgreSQL (timestamptz via Npgsql) refuses other offsets, e.g. Polish time +01:00.
        var nowUtc = now.ToUniversalTime();
        return new User(Guid.CreateVersion7(nowUtc), normalizedEmail, trimmedName, passwordHash, nowUtc);
    }

    /// <summary>Used when the hashing settings got stronger and the old hash should be replaced.</summary>
    public void ReplacePasswordHash(string passwordHash)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new ArgumentException("Password hash is required.", nameof(passwordHash));
        }

        PasswordHash = passwordHash;
    }

    public static string NormalizeEmail(string email) => (email ?? "").Trim().ToLowerInvariant();
}
