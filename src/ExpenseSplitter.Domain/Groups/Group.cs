using ExpenseSplitter.Domain.Amounts;

namespace ExpenseSplitter.Domain.Groups;

/// <summary>
/// A group of people sharing expenses, e.g. "Trip to the mountains" (ADR-0010).
/// Rules: every member is equal (adds people and, later, expenses); only the creator can delete the group.
/// </summary>
public sealed class Group
{
    public const int NameMaxLength = 100;

    private readonly List<GroupMember> _members = [];

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Stored as the ISO code ("PLN"). One currency for all expenses of the group (ADR-0011).</summary>
    public string CurrencyCode { get; private set; }

    public Currency Currency => Currency.Of(CurrencyCode);

    public IReadOnlyCollection<GroupMember> Members => _members;

    private Group(Guid id, string name, Guid createdByUserId, DateTimeOffset createdAt, string currencyCode)
    {
        Id = id;
        Name = name;
        CreatedByUserId = createdByUserId;
        CreatedAt = createdAt;
        CurrencyCode = currencyCode;
    }

    /// <summary>Creates a group (default currency PLN). The creator automatically becomes its first member.</summary>
    public static Group Create(string name, Guid creatorUserId, DateTimeOffset now, Currency? currency = null)
    {
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length is 0 or > NameMaxLength)
        {
            throw new ArgumentException($"Group name must be 1-{NameMaxLength} characters.", nameof(name));
        }

        var nowUtc = now.ToUniversalTime();
        var code = (currency ?? Currency.Pln).Code;
        var group = new Group(Guid.CreateVersion7(nowUtc), trimmed, creatorUserId, nowUtc, code);
        group._members.Add(new GroupMember(group.Id, creatorUserId, nowUtc));
        return group;
    }

    public bool IsMember(Guid userId) => _members.Any(m => m.UserId == userId);

    public bool CanBeDeletedBy(Guid userId) => userId == CreatedByUserId;

    /// <summary>Adds a person. Returns false if they are already in the group (nothing changes).</summary>
    public bool AddMember(Guid userId, DateTimeOffset now)
    {
        if (IsMember(userId))
        {
            return false;
        }

        _members.Add(new GroupMember(Id, userId, now.ToUniversalTime()));
        return true;
    }
}
