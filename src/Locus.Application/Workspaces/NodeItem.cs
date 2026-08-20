using Locus.Domain;

namespace Locus.Application.Workspaces;

/// <summary>
/// 当前容器中一个可见项的视图投影。携带入口 id 与节点 id,
/// 以便单击进入(用入口链)或打开(用节点)。资源项附带真实路径与类别,
/// 供 UI 决定:文件夹→内嵌浏览(目录投影),文件→直接打开。
/// </summary>
public sealed record NodeItem(
    Guid EntryId,
    Guid NodeId,
    NodeKind Kind,
    string Name,
    string? IconKey,
    string Description,
    string Glyph,
    string GlyphFont,
    string? RealPath = null,
    RealTargetKind? RealKind = null);
