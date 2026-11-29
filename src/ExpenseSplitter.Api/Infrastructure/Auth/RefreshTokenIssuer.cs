using System.Security.Cryptography;
using System.Text;
using ExpenseSplitter.Domain.Users;
using Microsoft.Extensions.Options;

namespace ExpenseSplitter.Api.Infrastructure.Auth;

/// <summary>The token the client gets (plain text) and the row we store (only its hash).</summary>
public sealed record IssuedRefreshToken(string Token, RefreshToken Entity);

/// <summary>Creates refresh tokens: 32 random bytes (256 bits), so they cannot be guessed.</summary>
public sealed class RefreshTokenIssuer(IOptions<JwtOptions> options, TimeProvider time)
{
    /// <summary>Our tokens are 43 characters. Longer input is rejected before hashing.</summary>
    public const int TokenMaxLength = 200;

    public IssuedRefreshToken Issue(Guid userId, Guid familyId)
    {
        var token = Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var entity = RefreshToken.Issue(
            userId, familyId, Hash(token), time.GetUtcNow(), TimeSpan.FromDays(options.Value.RefreshTokenDays));
        return new IssuedRefreshToken(token, entity);
    }

    /// <summary>
    /// SHA-256 is enough here (unlike passwords): the token is long and random, so there is nothing to brute-force.
    /// </summary>
    public static string Hash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
