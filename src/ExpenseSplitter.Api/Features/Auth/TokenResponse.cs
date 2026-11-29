using ExpenseSplitter.Api.Infrastructure.Auth;
using ExpenseSplitter.Domain.Users;

namespace ExpenseSplitter.Api.Features.Auth;

/// <summary>What /auth/login and /auth/refresh return: a short ticket + a long pass.</summary>
public sealed record TokenResponse(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    string TokenType = "Bearer")
{
    public static TokenResponse From(AccessToken access, IssuedRefreshToken refresh) =>
        new(access.Token, access.ExpiresAt, refresh.Token, refresh.Entity.ExpiresAt);
}

internal static class TokenPair
{
    /// <summary>Creates both tokens and adds the refresh token row to the context (caller saves).</summary>
    public static TokenResponse Issue(
        User user, Guid familyId, AccessTokenIssuer access, RefreshTokenIssuer refresh, Infrastructure.Persistence.AppDbContext db)
    {
        var issued = refresh.Issue(user.Id, familyId);
        db.RefreshTokens.Add(issued.Entity);
        return TokenResponse.From(access.Create(user), issued);
    }
}
