using Locus.Domain;
using Locus.Infrastructure.Persistence;

namespace Locus.Domain.Tests;

public sealed class SqliteVirtualWorkspaceStoreTests : IDisposable
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"locus-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task Save_and_load_preserves_nodes_targets_and_multiple_entries()
    {
        var workspace = VirtualWorkspace.Create("我的仓库");
        var learning = workspace.CreateContainer("学习");
        var programming = workspace.CreateContainer("编程");
        var target = workspace.CreateRealTarget(@"D:\Study\Java", RealTargetKind.Directory);
        var java = workspace.CreateResource("Java", target.Id);

        workspace.AddEntry(workspace.RootNodeId, learning.Id);
        workspace.AddEntry(workspace.RootNodeId, programming.Id);
        workspace.AddEntry(learning.Id, java.Id);
        workspace.AddEntry(programming.Id, java.Id);

        var store = new SqliteVirtualWorkspaceStore(_databasePath);
        await store.SaveAsync(workspace);
        var loaded = await store.LoadAsync(workspace.Id);

        Assert.NotNull(loaded);
        Assert.Equal(workspace.Id, loaded.Id);
        Assert.Equal("我的仓库", loaded.Name);
        Assert.Equal(4, loaded.Nodes.Count);
        Assert.Equal(4, loaded.Entries.Count);
        Assert.Equal(2, loaded.Entries.Count(entry => entry.ChildNodeId == java.Id));
        Assert.Equal(target.Id, loaded.GetNode(java.Id).RealTargetId);
    }

    [Fact]
    public async Task List_returns_saved_workspace_headers()
    {
        var workspace = VirtualWorkspace.Create("我的仓库");
        var store = new SqliteVirtualWorkspaceStore(_databasePath);

        await store.SaveAsync(workspace);

        var headers = await store.ListAsync();
        Assert.Single(headers);
        Assert.Equal(workspace.Id, headers[0].Id);
        Assert.Equal("我的仓库", headers[0].Name);
    }

    public void Dispose()
    {
        if (File.Exists(_databasePath))
        {
            File.Delete(_databasePath);
        }
    }
}
