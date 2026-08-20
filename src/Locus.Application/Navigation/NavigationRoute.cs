namespace Locus.Application.Navigation;

/// <summary>
/// 导航上下文:从工作区根到达当前容器所经过的入口链。入口 id 稳定,
/// 名称变更只影响显示,绝不使历史或桌面快捷方式失效(见 ARCHITECTURE.md §5)。
/// </summary>
public sealed record NavigationRoute(IReadOnlyList<Guid> EntryChain)
{
    public static NavigationRoute Root { get; } = new(Array.Empty<Guid>());

    public NavigationRoute NavigateInto(Guid entryId) =>
        new(EntryChain.Append(entryId).ToArray());

    public NavigationRoute GoBack() =>
        EntryChain.Count == 0 ? this : new(EntryChain.Take(EntryChain.Count - 1).ToArray());

    public bool CanGoBack => EntryChain.Count > 0;

    public Guid? LastEntryId => EntryChain.Count == 0 ? null : EntryChain[^1];
}
