using Locus.Application.Navigation;
using Locus.Application.Workspaces;
using Locus.Domain;

namespace Locus.Application.Tests;

public sealed class WorkspaceSessionTests
{
    private static async Task<WorkspaceSession> CreateSessionAsync(
        InMemoryWorkspaceStore store,
        FakeTargetInspector? inspector = null)
    {
        return await WorkspaceSession.CreateAsync(
            store,
            new FakePathNormalizer(),
            inspector ?? new FakeTargetInspector(),
            new FakeFileLauncher(),
            new FakeDirectoryReader());
    }

    [Fact]
    public async Task Create_on_empty_store_creates_and_persists_default_workspace()
    {
        var store = new InMemoryWorkspaceStore();

        var session = await CreateSessionAsync(store);

        Assert.Equal("我的仓库", session.RootName);
        var headers = await store.ListAsync();
        Assert.Single(headers);
        Assert.Equal(session.WorkspaceId, headers[0].Id);
    }

    [Fact]
    public async Task Create_loads_existing_workspace_instead_of_creating_a_new_one()
    {
        var store = new InMemoryWorkspaceStore();
        var first = await CreateSessionAsync(store);

        var second = await CreateSessionAsync(store);

        Assert.Equal(first.WorkspaceId, second.WorkspaceId);
        var headers = await store.ListAsync();
        Assert.Single(headers);
    }

    [Fact]
    public async Task AddContainer_appears_under_current_container_and_persists()
    {
        var store = new InMemoryWorkspaceStore();
        var session = await CreateSessionAsync(store);

        var java = await session.AddContainerAsync("Java", null);

        Assert.Equal("Java", java.Name);
        Assert.Single(session.GetCurrentChildren());
        Assert.Equal("Java", session.GetCurrentChildren()[0].Name);

        var reloaded = await CreateSessionAsync(store);
        Assert.Single(reloaded.GetCurrentChildren());
        Assert.Equal("Java", reloaded.GetCurrentChildren()[0].Name);
    }

    [Fact]
    public async Task AddContainer_rejects_a_duplicate_sibling_name()
    {
        var store = new InMemoryWorkspaceStore();
        var session = await CreateSessionAsync(store);

        await session.AddContainerAsync("学习", null);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.AddContainerAsync("学习", null));

        Assert.Single(session.GetCurrentChildren());
    }

    [Fact]
    public async Task Navigate_back_forward_updates_route_and_breadcrumb()
    {
        var store = new InMemoryWorkspaceStore();
        var session = await CreateSessionAsync(store);

        var learning = await session.AddContainerAsync("学习", null);
        session.NavigateInto(learning.EntryId);
        var java = await session.AddContainerAsync("Java", null);
        session.NavigateInto(java.EntryId);

        Assert.Equal("我的仓库 / 学习 / Java", session.GetBreadcrumb());
        Assert.True(session.CanGoBack);
        Assert.False(session.CanGoForward);

        session.GoBack();
        Assert.Equal("我的仓库 / 学习", session.GetBreadcrumb());
        Assert.True(session.CanGoForward);
        Assert.Single(session.GetCurrentChildren());
        Assert.Equal("Java", session.GetCurrentChildren()[0].Name);

        session.GoForward();
        Assert.Equal("我的仓库 / 学习 / Java", session.GetBreadcrumb());
        Assert.False(session.CanGoForward);
    }

    [Fact]
    public async Task Navigating_into_a_container_clears_the_forward_stack()
    {
        var store = new InMemoryWorkspaceStore();
        var session = await CreateSessionAsync(store);

        var learning = await session.AddContainerAsync("学习", null);
        var programming = await session.AddContainerAsync("编程", null);

        session.NavigateInto(learning.EntryId);
        session.GoBack();
        Assert.True(session.CanGoForward);

        session.NavigateInto(programming.EntryId);
        Assert.False(session.CanGoForward);
    }

    [Fact]
    public async Task AddResourceFromPath_creates_a_resource_node_with_kind_description_and_persists()
    {
        var store = new InMemoryWorkspaceStore();
        var inspector = new FakeTargetInspector();
        inspector.Set(@"D:\Study\Java", exists: true, RealTargetKind.Directory);
        var session = await CreateSessionAsync(store, inspector);

        var java = await session.AddResourceFromPathAsync(@"D:\Study\Java", null);

        Assert.Equal(NodeKind.Resource, java.Kind);
        Assert.Equal("Java", java.Name);
        Assert.Equal("文件夹", java.Description);

        var reloaded = await CreateSessionAsync(store, inspector);
        Assert.Single(reloaded.GetCurrentChildren());
        Assert.Equal(NodeKind.Resource, reloaded.GetCurrentChildren()[0].Kind);
    }

    [Fact]
    public async Task AddResourceFromPath_rejects_duplicate_sibling_name()
    {
        var store = new InMemoryWorkspaceStore();
        var inspector = new FakeTargetInspector();
        inspector.Set(@"D:\Study\Java", exists: true, RealTargetKind.Directory);
        var session = await CreateSessionAsync(store, inspector);

        await session.AddResourceFromPathAsync(@"D:\Study\Java", "Java");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            session.AddResourceFromPathAsync(@"D:\Study\Java", "Java"));

        Assert.Single(session.GetCurrentChildren());
    }

    [Fact]
    public async Task AddResourceFromPath_throws_when_path_is_missing()
    {
        var store = new InMemoryWorkspaceStore();
        var session = await CreateSessionAsync(store); // inspector 默认返回不存在

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            session.AddResourceFromPathAsync(@"D:\Nowhere", "虚无"));
    }

    [Fact]
    public async Task AddResourceFromPath_strips_lnk_extension_for_shortcut_files()
    {
        var store = new InMemoryWorkspaceStore();
        var inspector = new FakeTargetInspector();
        inspector.Set(@"C:\Desktop\WeChat.lnk", exists: true, RealTargetKind.File);
        var session = await CreateSessionAsync(store, inspector);

        var item = await session.AddResourceFromPathAsync(@"C:\Desktop\WeChat.lnk", null);

        Assert.Equal("WeChat", item.Name);
    }

    [Fact]
    public async Task OpenResource_invokes_launcher_with_canonical_path()
    {
        var store = new InMemoryWorkspaceStore();
        var inspector = new FakeTargetInspector();
        inspector.Set(@"D:\Study\Java", exists: true, RealTargetKind.Directory);
        var launcher = new FakeFileLauncher();
        var session = await WorkspaceSession.CreateAsync(store, new FakePathNormalizer(), inspector, launcher, new FakeDirectoryReader());

        var java = await session.AddResourceFromPathAsync(@"D:\Study\Java", null);

        session.OpenResource(java);

        Assert.Single(launcher.Opened);
        Assert.Equal(@"D:\Study\Java", launcher.Opened[0]);
    }

    [Fact]
    public async Task RemoveEntry_removes_from_current_container_and_persists()
    {
        var store = new InMemoryWorkspaceStore();
        var session = await CreateSessionAsync(store);
        var java = await session.AddContainerAsync("Java", null);

        var removed = await session.RemoveEntryAsync(java.EntryId);

        Assert.True(removed);
        Assert.Empty(session.GetCurrentChildren());
        var reloaded = await CreateSessionAsync(store);
        Assert.Empty(reloaded.GetCurrentChildren());
    }

    [Fact]
    public async Task RenameNode_renames_and_persists()
    {
        var store = new InMemoryWorkspaceStore();
        var session = await CreateSessionAsync(store);
        var java = await session.AddContainerAsync("Java", null);

        await session.RenameNodeAsync(java.NodeId, "JavaSE");

        Assert.Equal("JavaSE", session.GetCurrentChildren()[0].Name);
        var reloaded = await CreateSessionAsync(store);
        Assert.Equal("JavaSE", reloaded.GetCurrentChildren()[0].Name);
    }
}
