namespace ExpenseSplitter.Api.Features.Balances;

/// <summary>The "drawer" for balances: /groups/{groupId}/balances.</summary>
public static class BalancesEndpoints
{
    public static IEndpointRouteBuilder MapBalancesEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/groups/{groupId:guid}/balances").WithTags("Balances");
        GetBalances.Map(group);
        return app;
    }
}
