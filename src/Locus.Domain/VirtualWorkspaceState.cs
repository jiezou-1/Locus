namespace Locus.Domain;

public sealed record VirtualNodeState(
    Guid Id,
    NodeKind Kind,
    string Name,
    string? IconKey,
    Guid? RealTargetId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record VirtualWorkspaceState(
    Guid Id,
    string Name,
    Guid RootNodeId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<RealTarget> Targets,
    IReadOnlyList<VirtualNodeState> Nodes,
    IReadOnlyList<VirtualEntry> Entries);
