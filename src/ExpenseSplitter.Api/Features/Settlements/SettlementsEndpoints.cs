namespace ExpenseSplitter.Api.Features.Settlements;

/// <summary>The "drawer" for repayments: /groups/{groupId}/settlements.</summary>
public static class SettlementsEndpoints
{
    public static IEndpointRouteBuilder MapSettlementsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/groups/{groupId:guid}/settlements").WithTags("Settlements");

        CreateSettlement.Map(group);
        ListSettlements.Map(group);
        DeleteSettlement.Map(group);

        return app;
    }
}
