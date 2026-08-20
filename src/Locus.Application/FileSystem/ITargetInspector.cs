using Locus.Domain;

namespace Locus.Application.FileSystem;

public sealed record TargetInfo(bool Exists, RealTargetKind Kind);

/// <summary>校验规范路径的存在性与类别(文件/目录)。打开与添加前按需校验,不长期监听。</summary>
public interface ITargetInspector
{
    TargetInfo Inspect(string canonicalPath);
}
