namespace Locus.Domain;

public sealed class VirtualNode
{
    private VirtualNode(
        Guid id,
        NodeKind kind,
        string name,
        string? iconKey,
        Guid? realTargetId,
        DateTimeOffset createdAt)
    {
        Id = id;
        Kind = kind;
        Name = name;
        IconKey = iconKey;
        RealTargetId = realTargetId;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid Id { get; }

    public NodeKind Kind { get; }

    public string Name { get; private set; }

    public string? IconKey { get; private set; }

    public Guid? RealTargetId { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static VirtualNode CreateContainer(string name, string? iconKey = null) =>
        new(Guid.NewGuid(), NodeKind.Container, ValidateName(name), iconKey, null, DateTimeOffset.UtcNow);

    public static VirtualNode CreateResource(string name, Guid realTargetId, string? iconKey = null)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(realTargetId, Guid.Empty);

        return new VirtualNode(
            Guid.NewGuid(),
            NodeKind.Resource,
            ValidateName(name),
            iconKey,
            realTargetId,
            DateTimeOffset.UtcNow);
    }

    public void Rename(string name)
    {
        Name = ValidateName(name);
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void ChangeIcon(string? iconKey)
    {
        IconKey = iconKey;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    internal VirtualNodeState ToState() =>
        new(Id, Kind, Name, IconKey, RealTargetId, CreatedAt, UpdatedAt);

    internal static VirtualNode FromState(VirtualNodeState state) =>
        new(state.Id, state.Kind, ValidateName(state.Name), state.IconKey, state.RealTargetId, state.CreatedAt)
        {
            UpdatedAt = state.UpdatedAt
        };

    private static string ValidateName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return name.Trim();
    }
}
