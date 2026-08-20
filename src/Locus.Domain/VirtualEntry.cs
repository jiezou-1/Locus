namespace Locus.Domain;

public sealed record VirtualEntry(
    Guid Id,
    Guid ParentContainerId,
    Guid ChildNodeId,
    long SortKey,
    DateTimeOffset CreatedAt);
