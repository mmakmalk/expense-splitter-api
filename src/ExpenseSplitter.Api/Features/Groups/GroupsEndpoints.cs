namespace ExpenseSplitter.Api.Features.Groups;

/// <summary>The "drawer" for groups: one file per endpoint, this file only lists them.</summary>
public static class GroupsEndpoints
{
    public static IEndpointRouteBuilder MapGroupsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/groups").WithTags("Groups");

        CreateGroup.Map(group);
        ListMyGroups.Map(group);
        GetGroup.Map(group);
        AddMember.Map(group);
        DeleteGroup.Map(group);

        return app;
    }
}
