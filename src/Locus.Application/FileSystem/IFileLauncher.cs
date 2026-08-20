namespace Locus.Application.FileSystem;

/// <summary>以默认程序打开文件、用资源管理器打开目录。Locus 不解释文件内容,只交给 Windows。</summary>
public interface IFileLauncher
{
    bool TryOpen(string canonicalPath, out string? errorMessage);
}
