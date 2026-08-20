namespace Locus.Application.FileSystem;

/// <summary>把用户输入/拖入的路径规范化为绝对、稳定的 Windows 路径,作为 RealTarget 的 CanonicalPath。</summary>
public interface IPathNormalizer
{
    string Normalize(string path);
}
