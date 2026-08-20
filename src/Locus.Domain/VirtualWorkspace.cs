namespace Locus.Domain;

public sealed class VirtualWorkspace
{
    private const long SortStep = 1024;
    private readonly Dictionary<Guid, VirtualNode> _nodes = [];
    private readonly Dictionary<Guid, RealTarget> _targets = [];
    private readonly List<VirtualEntry> _entries = [];

    private VirtualWorkspace(Guid id, string name, VirtualNode rootNode, DateTimeOffset createdAt)
    {
        Id = id;
        Name = name;
        RootNodeId = rootNode.Id;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
        _nodes.Add(rootNode.Id, rootNode);
    }

    public Guid Id { get; }

    public string Name { get; private set; }

    public Guid RootNodeId { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyCollection<VirtualNode> Nodes => _nodes.Values;

    public IReadOnlyCollection<VirtualEntry> Entries => _entries;

    public static VirtualWorkspace Create(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var createdAt = DateTimeOffset.UtcNow;
        var root = VirtualNode.CreateContainer(name.Trim());
        return new VirtualWorkspace(Guid.NewGuid(), name.Trim(), root, createdAt);
    }

    public static VirtualWorkspace FromState(VirtualWorkspaceState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        var rootState = state.Nodes.SingleOrDefault(node => node.Id == state.RootNodeId)
            ?? throw new InvalidOperationException("The workspace root node is missing.");
        var rootNode = VirtualNode.FromState(rootState);

        if (rootNode.Kind is not NodeKind.Container)
        {
            throw new InvalidOperationException("The workspace root node must be a container.");
        }

        var workspace = new VirtualWorkspace(state.Id, state.Name, rootNode, state.CreatedAt)
        {
            UpdatedAt = state.UpdatedAt
        };

        foreach (var target in state.Targets)
        {
            workspace._targets.Add(target.Id, target);
        }

        foreach (var nodeState in state.Nodes.Where(node => node.Id != rootNode.Id))
        {
            var node = VirtualNode.FromState(nodeState);
            workspace._nodes.Add(node.Id, node);
        }

        foreach (var entry in state.Entries)
        {
            workspace._entries.Add(entry);
        }

        return workspace;
    }

    public VirtualWorkspaceState ToState() =>
        new(
            Id,
            Name,
            RootNodeId,
            CreatedAt,
            UpdatedAt,
            _targets.Values.OrderBy(target => target.Id).ToArray(),
            _nodes.Values.Select(node => node.ToState()).OrderBy(node => node.Id).ToArray(),
            _entries.OrderBy(entry => entry.Id).ToArray());

    public VirtualNode CreateContainer(string name, string? iconKey = null)
    {
        var node = VirtualNode.CreateContainer(name, iconKey);
        _nodes.Add(node.Id, node);
        Touch();
        return node;
    }

    public RealTarget CreateRealTarget(string canonicalPath, RealTargetKind kind)
    {
        var target = RealTarget.Create(canonicalPath, kind);
        _targets.Add(target.Id, target);
        Touch();
        return target;
    }

    /// <summary>按规范路径取已有真实目标,没有则创建。多资源节点指向同一真实位置时共享一个 RealTarget。</summary>
    public RealTarget GetOrCreateRealTarget(string canonicalPath, RealTargetKind kind)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(canonicalPath);

        var existing = _targets.Values.FirstOrDefault(target =>
            string.Equals(target.CanonicalPath, canonicalPath, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            return existing;
        }

        var created = RealTarget.Create(canonicalPath, kind);
        _targets.Add(created.Id, created);
        Touch();
        return created;
    }

    public VirtualNode CreateResource(string name, Guid realTargetId, string? iconKey = null)
    {
        if (!_targets.ContainsKey(realTargetId))
        {
            throw new InvalidOperationException("Resource nodes must refer to a target in the same workspace.");
        }

        var node = VirtualNode.CreateResource(name, realTargetId, iconKey);
        _nodes.Add(node.Id, node);
        Touch();
        return node;
    }

    public VirtualEntry AddEntry(Guid parentContainerId, Guid childNodeId)
    {
        var parent = GetNode(parentContainerId);
        _ = GetNode(childNodeId);

        if (parent.Kind is not NodeKind.Container)
        {
            throw new InvalidOperationException("Only container nodes can contain virtual entries.");
        }

        if (parentContainerId == childNodeId || IsReachable(childNodeId, parentContainerId))
        {
            throw new InvalidOperationException("Adding this entry would create a cycle in the virtual workspace.");
        }

        var childName = GetNode(childNodeId).Name;
        if (_entries.Any(entry => entry.ParentContainerId == parentContainerId
                && string.Equals(GetNode(entry.ChildNodeId).Name, childName, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("A child with the same name already exists in this container.");
        }

        var nextSortKey = _entries
            .Where(entry => entry.ParentContainerId == parentContainerId)
            .Select(entry => entry.SortKey)
            .DefaultIfEmpty(0)
            .Max() + SortStep;

        var entry = new VirtualEntry(
            Guid.NewGuid(),
            parentContainerId,
            childNodeId,
            nextSortKey,
            DateTimeOffset.UtcNow);

        _entries.Add(entry);
        Touch();
        return entry;
    }

    /// <summary>移除一个入口(从此容器删掉对子节点的引用)。只删虚拟关系,不删真实文件(见 ARCHITECTURE.md §10)。</summary>
    public bool RemoveEntry(Guid entryId)
    {
        var removed = _entries.RemoveAll(entry => entry.Id == entryId) > 0;
        if (removed)
        {
            Touch();
        }
        return removed;
    }

    public VirtualNode GetNode(Guid nodeId) =>
        _nodes.TryGetValue(nodeId, out var node)
            ? node
            : throw new KeyNotFoundException($"Virtual node '{nodeId}' was not found.");

    public VirtualEntry GetEntry(Guid entryId) =>
        _entries.FirstOrDefault(entry => entry.Id == entryId)
            ?? throw new KeyNotFoundException($"Virtual entry '{entryId}' was not found.");

    public RealTarget GetRealTarget(Guid targetId) =>
        _targets.TryGetValue(targetId, out var target)
            ? target
            : throw new KeyNotFoundException($"Real target '{targetId}' was not found.");

    /// <summary>同级是否已存在同名子项(大小写不敏感),供添加前预检,避免创建孤立节点。</summary>
    public bool HasChildName(Guid parentContainerId, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return _entries.Any(entry => entry.ParentContainerId == parentContainerId
            && string.Equals(GetNode(entry.ChildNodeId).Name, name, StringComparison.OrdinalIgnoreCase));
    }

    public IReadOnlyList<VirtualEntry> GetChildren(Guid parentContainerId) =>
        _entries
            .Where(entry => entry.ParentContainerId == parentContainerId)
            .OrderBy(entry => entry.SortKey)
            .ToArray();

    private bool IsReachable(Guid fromNodeId, Guid soughtNodeId)
    {
        var pending = new Stack<Guid>();
        var visited = new HashSet<Guid>();
        pending.Push(fromNodeId);

        while (pending.TryPop(out var nodeId))
        {
            if (!visited.Add(nodeId))
            {
                continue;
            }

            if (nodeId == soughtNodeId)
            {
                return true;
            }

            foreach (var childId in _entries
                         .Where(entry => entry.ParentContainerId == nodeId)
                         .Select(entry => entry.ChildNodeId))
            {
                pending.Push(childId);
            }
        }

        return false;
    }

    private void Touch() => UpdatedAt = DateTimeOffset.UtcNow;
}
