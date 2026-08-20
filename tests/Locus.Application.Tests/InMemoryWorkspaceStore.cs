using Locus.Application.Persistence;
using Locus.Domain;

namespace Locus.Application.Tests;

/// <summary>
/// 不依赖 SQLite 的内存仓储,用于测试 <see cref="WorkspaceSession"/> 的用例逻辑。
/// 保存即快照整工作区,加载还原多入口关系,语义与 SqliteVirtualWorkspaceStore 一致。
/// </summary>
public sealed class InMemoryWorkspaceStore : IVirtualWorkspaceStore
{
    private readonly Dictionary<Guid, VirtualWorkspaceState> _workspaces = new();

    public Task SaveAsync(VirtualWorkspace workspace, CancellationToken cancellationToken = default)
    {
        _workspaces[workspace.Id] = workspace.ToState();
        return Task.CompletedTask;
    }

    public Task<VirtualWorkspace?> LoadAsync(Guid workspaceId, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(
            _workspaces.TryGetValue(workspaceId, out var state)
                ? VirtualWorkspace.FromState(state)
                : null);
    }

    public Task<IReadOnlyList<WorkspaceHeader>> ListAsync(CancellationToken cancellationToken = default)
    {
        var headers = _workspaces.Values
            .Select(state => new WorkspaceHeader(state.Id, state.Name))
            .OrderBy(header => header.Id)
            .ToArray();

        return Task.FromResult<IReadOnlyList<WorkspaceHeader>>(headers);
    }
}
