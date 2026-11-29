namespace ExpenseSplitter.Api.Features.Auth;

/// <summary>
/// The "drawer" for login (ADR-0001, ADR-0004): one file per endpoint, this file only lists them.
/// Pattern for every feature: Features/X/XEndpoints.cs maps a group, each endpoint file has a static Map().
/// </summary>
public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/auth").WithTags("Auth");

        Register.Map(group);
        Login.Map(group);
        Refresh.Map(group);
        Logout.Map(group);
        GetMe.Map(group);

        return app;
    }
}
