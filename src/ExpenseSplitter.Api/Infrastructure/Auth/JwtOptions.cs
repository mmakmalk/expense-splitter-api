using System.ComponentModel.DataAnnotations;

namespace ExpenseSplitter.Api.Infrastructure.Auth;

/// <summary>Settings for access tokens (section "Jwt"). Checked at startup: a missing or short key stops the app.</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    [Required]
    public string Issuer { get; init; } = "";

    [Required]
    public string Audience { get; init; } = "";

    /// <summary>Secret for signing tokens (HMAC-SHA256). At least 32 characters = 256 bits.</summary>
    [Required]
    [MinLength(32)]
    public string SigningKey { get; init; } = "";

    [Range(1, 60)]
    public int AccessTokenMinutes { get; init; } = 15;

    /// <summary>How long a refresh token ("pass") works. Each use gives a new one with a fresh 7 days.</summary>
    [Range(1, 90)]
    public int RefreshTokenDays { get; init; } = 7;
}
