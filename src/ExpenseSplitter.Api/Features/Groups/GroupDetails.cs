using ExpenseSplitter.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Api.Features.Groups;

/// <summary>What CreateGroup, GetGroup and AddMember return: the group with its members.</summary>
public sealed record GroupDetails(
    Guid Id, string Name, string Currency, Guid CreatedByUserId, DateTimeOffset CreatedAt, IReadOnlyList<GroupMemberInfo> Members);

public sealed record GroupMemberInfo(Guid UserId, string DisplayName, string Email);

internal static class GroupQueries
{
    /// <summary>
    /// Loads a group ONLY if the caller is a member. For everyone else it returns null, which endpoints
    /// turn into 404: outsiders can't even learn that the group exists (ADR-0010).
    /// </summary>
    public static async Task<GroupDetails?> LoadForMemberAsync(AppDbContext db, Guid groupId, Guid userId, CancellationToken ct)
    {
        var group = await db.Groups.AsNoTracking()
            .Where(g => g.Id == groupId && g.Members.Any(m => m.UserId == userId))
            .Select(g => new { g.Id, g.Name, g.CurrencyCode, g.CreatedByUserId, g.CreatedAt })
            .SingleOrDefaultAsync(ct);

        if (group is null)
        {
            return null;
        }

        var members = await (
                from m in db.GroupMembers
                join u in db.Users on m.UserId equals u.Id
                where m.GroupId == groupId
                orderby m.JoinedAt, u.DisplayName
                select new GroupMemberInfo(u.Id, u.DisplayName, u.Email))
            .ToListAsync(ct);

        return new GroupDetails(group.Id, group.Name, group.CurrencyCode, group.CreatedByUserId, group.CreatedAt, members);
    }

    public static ProblemHttpResult NotFound() =>
        TypedResults.Problem("There is no such group, or you are not a member of it.", statusCode: StatusCodes.Status404NotFound, title: "Group not found");

    public static ProblemHttpResult InvalidToken() =>
        TypedResults.Problem("The token is not valid.", statusCode: StatusCodes.Status401Unauthorized, title: "Unauthorized");
}
