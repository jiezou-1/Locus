using Locus.Domain;

namespace Locus.Domain.Tests;

public sealed class VirtualWorkspaceTests
{
    [Fact]
    public void Create_creates_an_unmapped_root_container()
    {
        var workspace = VirtualWorkspace.Create("我的仓库");

        var root = workspace.GetNode(workspace.RootNodeId);

        Assert.Equal(NodeKind.Container, root.Kind);
        Assert.Equal("我的仓库", root.Name);
        Assert.Null(root.RealTargetId);
    }

    [Fact]
    public void A_node_can_appear_in_multiple_virtual_containers()
    {
        var workspace = VirtualWorkspace.Create("我的仓库");
        var learning = workspace.CreateContainer("学习");
        var programming = workspace.CreateContainer("编程");
        var java = workspace.CreateContainer("Java");

        workspace.AddEntry(workspace.RootNodeId, learning.Id);
        workspace.AddEntry(workspace.RootNodeId, programming.Id);
        workspace.AddEntry(learning.Id, java.Id);
        workspace.AddEntry(programming.Id, java.Id);

        Assert.Equal(2, workspace.Entries.Count(entry => entry.ChildNodeId == java.Id));
        Assert.Equal(new[] { java.Id }, workspace.GetChildren(learning.Id).Select(entry => entry.ChildNodeId));
        Assert.Equal(new[] { java.Id }, workspace.GetChildren(programming.Id).Select(entry => entry.ChildNodeId));
    }

    [Fact]
    public void Adding_an_ancestor_below_its_descendant_is_rejected()
    {
        var workspace = VirtualWorkspace.Create("我的仓库");
        var learning = workspace.CreateContainer("学习");
        var java = workspace.CreateContainer("Java");

        workspace.AddEntry(workspace.RootNodeId, learning.Id);
        workspace.AddEntry(learning.Id, java.Id);

        var exception = Assert.Throws<InvalidOperationException>(() => workspace.AddEntry(java.Id, learning.Id));

        Assert.Contains("cycle", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Resource_nodes_reference_a_real_target_without_owning_a_path()
    {
        var workspace = VirtualWorkspace.Create("我的仓库");
        var target = workspace.CreateRealTarget(@"D:\Study\Plan.md", RealTargetKind.File);
        var plan = workspace.CreateResource("学习计划", target.Id);

        workspace.AddEntry(workspace.RootNodeId, plan.Id);

        Assert.Equal(NodeKind.Resource, plan.Kind);
        Assert.Equal(target.Id, plan.RealTargetId);
        Assert.Equal(plan.Id, workspace.GetChildren(workspace.RootNodeId).Single().ChildNodeId);
    }

    [Fact]
    public void AddEntry_rejects_a_sibling_with_the_same_name()
    {
        var workspace = VirtualWorkspace.Create("我的仓库");
        var first = workspace.CreateContainer("学习");
        var second = workspace.CreateContainer("学习");

        workspace.AddEntry(workspace.RootNodeId, first.Id);
        var exception = Assert.Throws<InvalidOperationException>(() =>
            workspace.AddEntry(workspace.RootNodeId, second.Id));

        Assert.Contains("same name", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void GetOrCreateRealTarget_dedups_by_canonical_path()
    {
        var workspace = VirtualWorkspace.Create("我的仓库");
        var first = workspace.GetOrCreateRealTarget(@"D:\Study", RealTargetKind.Directory);
        var second = workspace.GetOrCreateRealTarget(@"D:\Study", RealTargetKind.Directory);

        Assert.Equal(first.Id, second.Id);
    }
}
