using Locus.Application.FileSystem;

namespace Locus.Infrastructure.FileSystem;

public sealed class WindowsPathNormalizer : IPathNormalizer
{
    public string Normalize(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Path.GetFullPath(path.Trim('"').Trim());
    }
}
