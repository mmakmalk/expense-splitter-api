using Microsoft.AspNetCore.Identity;

namespace ExpenseSplitter.Api.Infrastructure.Auth;

public enum PasswordCheck
{
    Wrong,
    Correct,
    /// <summary>Correct, but hashed with older settings: hash it again and save.</summary>
    CorrectButRehashNeeded,
}

/// <summary>
/// Turns a password into a one-way "fingerprint" (PBKDF2 with salt, from ASP.NET Core Identity)
/// and checks a password against it. The password itself is never stored.
/// </summary>
public sealed class PasswordHashing
{
    private readonly PasswordHasher<object> _hasher = new();
    private readonly Lazy<string> _dummyHash;

    public PasswordHashing()
    {
        _dummyHash = new Lazy<string>(() => Hash(Guid.NewGuid().ToString()));
    }

    public string Hash(string password) => _hasher.HashPassword(this, password);

    public PasswordCheck Verify(string hash, string password) =>
        _hasher.VerifyHashedPassword(this, hash, password) switch
        {
            PasswordVerificationResult.Success => PasswordCheck.Correct,
            PasswordVerificationResult.SuccessRehashNeeded => PasswordCheck.CorrectButRehashNeeded,
            _ => PasswordCheck.Wrong,
        };

    /// <summary>
    /// For unknown emails: spend the same time as a real check, so the response time
    /// doesn't reveal whether an account with that email exists.
    /// </summary>
    public void VerifyAgainstDummy(string password) => Verify(_dummyHash.Value, password);
}
