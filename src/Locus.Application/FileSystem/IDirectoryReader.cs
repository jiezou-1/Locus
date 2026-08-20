using Locus.Domain;

namespace Locus.Application.FileSystem;

public sealed record RealEntry(string Name, string FullPath, bool IsDirectory);

/// <summary>只读列出真实目录的子项(子目录 + 文件),惰性枚举,用于在 Locus 内浏览真实文件夹内容(目录投影),不交给资源管理器。</summary>
public interface IDirectoryReader
{
    IEnumerable<RealEntry> List(string canonicalPath);
}
