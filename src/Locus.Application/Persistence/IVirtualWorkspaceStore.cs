using Locus.Domain;

namespace Locus.Application.Persistence;

public interface IVirtualWorkspaceStore
{
    Task SaveAsync(VirtualWorkspace workspace, CancellationToken cancellationToken = default);

    Task<VirtualWorkspace?> LoadAsync(Guid workspaceId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WorkspaceHeader>> ListAsync(CancellationToken cancellationToken = default);
}
