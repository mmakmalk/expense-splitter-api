using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

namespace ExpenseSplitter.Api.Infrastructure.Auth;

public static class CurrentUser
{
    /// <summary>
    /// The logged-in user's id from the access token ("sub" claim).
    /// Endpoints with RequireAuthorization() always have it; null only for a malformed token.
    /// </summary>
    public static Guid? GetUserId(this ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id) ? id : null;
}
