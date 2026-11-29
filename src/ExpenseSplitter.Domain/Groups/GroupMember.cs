namespace ExpenseSplitter.Domain.Groups;

/// <summary>One person in one group. Every member must have an account (ADR-0010, decision 9A).</summary>
public sealed class GroupMember
{
    public Guid GroupId { get; private set; }

    public Guid UserId { get; private set; }

    public DateTimeOffset JoinedAt { get; private set; }

    internal GroupMember(Guid groupId, Guid userId, DateTimeOffset joinedAt)
    {
        GroupId = groupId;
        UserId = userId;
        JoinedAt = joinedAt;
    }
}
