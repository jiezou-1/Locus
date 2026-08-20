using Locus.Application.FileSystem;
using Locus.Application.Navigation;
using Locus.Application.Persistence;
using Locus.Domain;

namespace Locus.Application.Workspaces;

/// <summary>
/// 单工作区的会话状态:持有内存聚合 <see cref="VirtualWorkspace"/> 与持久化 <see cref="IVirtualWorkspaceStore"/>，
/// 向 UI 暴露“当前容器子项 / 面包屑 / 导航 / 添加容器或真实资源 / 打开资源”等用例。所有结构性变更后立即持久化。
/// </summary>
public sealed class WorkspaceSession
{
    private const string DefaultContainerFont = "Segoe Fluent Icons";
    private const string DefaultEmojiFont = "Segoe UI Emoji";
    private const string ContainerGlyph = "";
    private const string ResourceGlyph = "";

    private readonly IVirtualWorkspaceStore _store;
    private readonly VirtualWorkspace _workspace;
    private readonly IPathNormalizer _pathNormalizer;
    private readonly ITargetInspector _targetInspector;
    private readonly IFileLauncher _fileLauncher;
    private readonly IDirectoryReader _directoryReader;
    private readonly Stack<Guid> _forward = new();

    private WorkspaceSession(
        IVirtualWorkspaceStore store,
        VirtualWorkspace workspace,
        IPathNormalizer pathNormalizer,
        ITargetInspector targetInspector,
        IFileLauncher fileLauncher,
        IDirectoryReader directoryReader)
    {
        _store = store;
        _workspace = workspace;
        _pathNormalizer = pathNormalizer;
        _targetInspector = targetInspector;
        _fileLauncher = fileLauncher;
        _directoryReader = directoryReader;
    }

    public Guid WorkspaceId => _workspace.Id;

    public string RootName => _workspace.Name;

    public NavigationRoute Route { get; private set; } = NavigationRoute.Root;

    public bool CanGoBack => Route.CanGoBack;

    public bool CanGoForward => _forward.Count > 0;

    /// <summary>加载已有工作区;若库中无任何工作区,则创建默认工作区“我的仓库”并持久化。</summary>
    public static async Task<WorkspaceSession> CreateAsync(
        IVirtualWorkspaceStore store,
        IPathNormalizer pathNormalizer,
        ITargetInspector targetInspector,
        IFileLauncher fileLauncher,
        IDirectoryReader directoryReader,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(pathNormalizer);
        ArgumentNullException.ThrowIfNull(targetInspector);
        ArgumentNullException.ThrowIfNull(fileLauncher);
        ArgumentNullException.ThrowIfNull(directoryReader);

        var headers = await store.ListAsync(cancellationToken);
        VirtualWorkspace? workspace = null;

        if (headers.Count > 0)
        {
            workspace = await store.LoadAsync(headers[0].Id, cancellationToken);
        }

        if (workspace is null)
        {
            workspace = VirtualWorkspace.Create("我的仓库");
            await store.SaveAsync(workspace, cancellationToken);
        }
        else
        {
            // 自动重构历史 lnk 节点的名称：去除末尾的 ".lnk" 后缀并持久化
            var needsSave = false;
            foreach (var node in workspace.Nodes)
            {
                if (node.Name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    var clean = Path.GetFileNameWithoutExtension(node.Name);
                    if (!string.IsNullOrWhiteSpace(clean))
                    {
                        node.Rename(clean);
                        needsSave = true;
                    }
                }
            }

            if (needsSave)
            {
                await store.SaveAsync(workspace, cancellationToken);
            }
        }

        return new WorkspaceSession(store, workspace, pathNormalizer, targetInspector, fileLauncher, directoryReader);
    }

    /// <summary>当前导航到达的容器节点 id:入口链为空时为工作区根,否则为末尾入口的子节点。</summary>
    public Guid CurrentContainerId =>
        Route.LastEntryId is { } lastEntryId
            ? _workspace.GetEntry(lastEntryId).ChildNodeId
            : _workspace.RootNodeId;

    public Guid RootContainerId => _workspace.RootNodeId;

    /// <summary>面包屑:工作区名 + 入口链上每个子节点的名称。名称实时查表,重命名即时生效。</summary>
    public string GetBreadcrumb()
    {
        var names = new List<string> { _workspace.Name };

        foreach (var entryId in Route.EntryChain)
        {
            var childId = _workspace.GetEntry(entryId).ChildNodeId;
            names.Add(_workspace.GetNode(childId).Name);
        }

        return string.Join(" / ", names);
    }

    /// <summary>指定容器下的全部可见项,按入口 SortKey 排序。供图标层读 root 子项(独立于导航 route)。</summary>
    public IReadOnlyList<NodeItem> GetChildrenOf(Guid parentContainerId)
    {
        var children = _workspace.GetChildren(parentContainerId);
        var items = new List<NodeItem>(children.Count);

        foreach (var entry in children)
        {
            items.Add(Map(entry, _workspace.GetNode(entry.ChildNodeId)));
        }

        return items;
    }

    /// <summary>当前容器下的全部可见项,按入口 SortKey 排序。</summary>
    public IReadOnlyList<NodeItem> GetCurrentChildren() => GetChildrenOf(CurrentContainerId);

    /// <summary>进入指定入口指向的子容器;清空前进栈。非容器入口抛异常。</summary>
    public void NavigateInto(Guid entryId)
    {
        var entry = _workspace.GetEntry(entryId);
        var child = _workspace.GetNode(entry.ChildNodeId);

        if (child.Kind is not NodeKind.Container)
        {
            throw new InvalidOperationException("Only container nodes can be navigated into.");
        }

        _forward.Clear();
        Route = Route.NavigateInto(entryId);
    }

    public void GoBack()
    {
        if (!CanGoBack)
        {
            return;
        }

        _forward.Push(Route.LastEntryId!.Value);
        Route = Route.GoBack();
    }

    public void GoForward()
    {
        if (_forward.Count == 0)
        {
            return;
        }

        var entryId = _forward.Pop();
        Route = Route.NavigateInto(entryId);
    }

    /// <summary>新建一个空虚拟容器并挂到指定父容器(默认当前)下并持久化。同级重名或环路时抛 InvalidOperationException。</summary>
    public async Task<NodeItem> AddContainerAsync(
        string name,
        string? iconKey,
        Guid? parentContainerId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var trimmedName = name.Trim();
        var parent = parentContainerId ?? CurrentContainerId;

        if (_workspace.HasChildName(parent, trimmedName))
        {
            throw new InvalidOperationException("该层级已存在同名仓库。");
        }

        var container = _workspace.CreateContainer(trimmedName, iconKey);
        var entry = _workspace.AddEntry(parent, container.Id);

        await _store.SaveAsync(_workspace, cancellationToken);
        return Map(entry, container);
    }

    /// <summary>把一个真实路径作为资源节点挂到指定父容器(默认当前)下:规范化→校验存在性→复用或新建 RealTarget→新建 Resource 节点→持久化。</summary>
    public async Task<NodeItem> AddResourceFromPathAsync(
        string realPath,
        string? displayName,
        Guid? parentContainerId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(realPath);

        var canonicalPath = _pathNormalizer.Normalize(realPath);
        var info = _targetInspector.Inspect(canonicalPath);

        if (!info.Exists)
        {
            throw new InvalidOperationException($"找不到该路径,可能已被移动或不可访问:{canonicalPath}");
        }

        var isAutoName = string.IsNullOrWhiteSpace(displayName);
        var rawName = isAutoName
            ? ResolveName(canonicalPath, info.Kind)
            : displayName!.Trim();

        // 统一自动重命名并去除 .lnk 后缀
        var name = rawName.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
            ? Path.GetFileNameWithoutExtension(rawName)
            : rawName;

        if (string.IsNullOrWhiteSpace(name))
        {
            name = Path.GetFileNameWithoutExtension(canonicalPath);
        }

        var parent = parentContainerId ?? CurrentContainerId;
        if (!isAutoName && _workspace.HasChildName(parent, name))
        {
            throw new InvalidOperationException("该层级已存在同名仓库。");
        }

        if (isAutoName && _workspace.HasChildName(parent, name))
        {
            var baseName = name;
            var counter = 2;
            while (_workspace.HasChildName(parent, name))
            {
                var ext = Path.GetExtension(baseName);
                var nameWithoutExt = Path.GetFileNameWithoutExtension(baseName);
                if (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    ext = string.Empty;
                    baseName = nameWithoutExt;
                }
                name = string.IsNullOrEmpty(ext)
                    ? $"{nameWithoutExt} ({counter})"
                    : $"{nameWithoutExt} ({counter}){ext}";
                counter++;
            }
        }

        var target = _workspace.GetOrCreateRealTarget(canonicalPath, info.Kind);
        var node = _workspace.CreateResource(name, target.Id);
        var entry = _workspace.AddEntry(parent, node.Id);

        await _store.SaveAsync(_workspace, cancellationToken);
        return Map(entry, node);
    }

    /// <summary>打开资源节点指向的真实位置(文件用默认程序,目录用资源管理器)。Locus 不写、不删、不重命名真实文件。</summary>
    public bool OpenResource(NodeItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var node = _workspace.GetNode(item.NodeId);
        if (node.RealTargetId is not { } targetId)
        {
            return false;
        }

        var target = _workspace.GetRealTarget(targetId);
        return _fileLauncher.TryOpen(target.CanonicalPath, out _);
    }

    private static string ResolveName(string canonicalPath, RealTargetKind kind)
    {
        if (kind is RealTargetKind.Directory)
        {
            var trimmed = canonicalPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var segment = Path.GetFileName(trimmed);
            return string.IsNullOrEmpty(segment) ? canonicalPath : segment;
        }

        var fileName = Path.GetFileName(canonicalPath);
        if (string.IsNullOrEmpty(fileName)) return canonicalPath;

        if (fileName.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            return Path.GetFileNameWithoutExtension(fileName);
        }

        return fileName;
    }

    private NodeItem Map(VirtualEntry entry, VirtualNode node)
    {
        var useEmoji = !string.IsNullOrEmpty(node.IconKey);
        var glyph = useEmoji ? node.IconKey! : (node.Kind is NodeKind.Container ? ContainerGlyph : ResourceGlyph);
        var font = useEmoji ? DefaultEmojiFont : DefaultContainerFont;

        string? realPath = null;
        RealTargetKind? realKind = null;
        string description;

        if (node.Kind is NodeKind.Container)
        {
            description = "虚拟仓库";
        }
        else if (node.RealTargetId is { } targetId)
        {
            var target = _workspace.GetRealTarget(targetId);
            realPath = target.CanonicalPath;
            realKind = target.Kind;
            description = ResolveResourceDescription(target);
        }
        else
        {
            description = "真实资源";
        }

        return new NodeItem(
            entry.Id,
            node.Id,
            node.Kind,
            node.Name,
            node.IconKey,
            description,
            glyph,
            font,
            realPath,
            realKind);
    }

    private static string ResolveResourceDescription(RealTarget target) => target.Kind switch
    {
        RealTargetKind.Directory => "文件夹",
        RealTargetKind.File => "文件",
        RealTargetKind.Application => "程序",
        RealTargetKind.Shortcut => "快捷方式",
        _ => "真实资源"
    };

    /// <summary>列出真实目录的子项(目录投影,惰性枚举):文件夹资源在 Locus 内浏览其内容,不交给资源管理器。</summary>
    public IEnumerable<RealEntry> ListRealFolder(string canonicalPath) => _directoryReader.List(canonicalPath);

    /// <summary>用默认程序直接打开真实文件(不跳资源管理器)。</summary>
    public bool OpenRealFile(string canonicalPath) => _fileLauncher.TryOpen(canonicalPath, out _);

    /// <summary>移除一个入口(从此容器删除对子节点的引用,不删真实文件)并持久化。</summary>
    public async Task<bool> RemoveEntryAsync(Guid entryId, CancellationToken cancellationToken = default)
    {
        var removed = _workspace.RemoveEntry(entryId);
        if (removed)
        {
            await _store.SaveAsync(_workspace, cancellationToken);
        }
        return removed;
    }

    /// <summary>重命名一个节点(仅虚拟名称,不动真实文件)并持久化。</summary>
    public async Task RenameNodeAsync(Guid nodeId, string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _workspace.GetNode(nodeId).Rename(name);
        await _store.SaveAsync(_workspace, cancellationToken);
    }

    /// <summary>全局递归深度模糊搜索（跨所有子仓库与深层真实资源）。</summary>
    public IReadOnlyList<GlobalSearchResult> SearchGlobal(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return Array.Empty<GlobalSearchResult>();
        var trimmed = query.Trim();

        var results = new List<GlobalSearchResult>();
        foreach (var entry in _workspace.Entries)
        {
            var node = _workspace.GetNode(entry.ChildNodeId);
            var isContainer = node.Kind == NodeKind.Container;
            var realTarget = node.RealTargetId.HasValue ? _workspace.GetRealTarget(node.RealTargetId.Value) : null;
            var realPath = realTarget?.CanonicalPath;

            var matchName = node.Name.Contains(trimmed, StringComparison.OrdinalIgnoreCase);
            var matchPath = realPath != null && realPath.Contains(trimmed, StringComparison.OrdinalIgnoreCase);

            if (matchName || matchPath)
            {
                var path = BuildPathForContainer(entry.ParentContainerId);
                results.Add(new GlobalSearchResult(
                    entry.Id,
                    node.Id,
                    node.Name,
                    path,
                    isContainer,
                    realPath,
                    realTarget?.Kind
                ));
            }
        }

        return results
            .OrderByDescending(r => r.IsContainer)
            .ThenBy(r => r.Name.Length)
            .Take(40)
            .ToList();
    }

    private string BuildPathForContainer(Guid containerId)
    {
        var names = new List<string>();
        var curr = containerId;
        var visited = new HashSet<Guid>();

        while (visited.Add(curr))
        {
            if (curr == _workspace.RootNodeId)
            {
                names.Add(_workspace.Name);
                break;
            }

            var node = _workspace.GetNode(curr);
            names.Add(node.Name);

            var parentEntry = _workspace.Entries.FirstOrDefault(e => e.ChildNodeId == curr);
            if (parentEntry is null)
            {
                names.Add(_workspace.Name);
                break;
            }
            curr = parentEntry.ParentContainerId;
        }

        names.Reverse();
        return string.Join(" / ", names);
    }
}

public sealed record GlobalSearchResult(
    Guid EntryId,
    Guid NodeId,
    string Name,
    string BreadcrumbPath,
    bool IsContainer,
    string? RealPath,
    RealTargetKind? RealKind);
