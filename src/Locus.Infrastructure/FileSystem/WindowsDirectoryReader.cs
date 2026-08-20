using Locus.Application.FileSystem;

namespace Locus.Infrastructure.FileSystem;

public sealed class WindowsDirectoryReader : IDirectoryReader
{
    public IEnumerable<RealEntry> List(string canonicalPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(canonicalPath);
        if (!Directory.Exists(canonicalPath))
        {
            yield break;
        }

        foreach (var dir in Directory.EnumerateDirectories(canonicalPath))
        {
            yield return new RealEntry(Path.GetFileName(dir), dir, true);
        }
        foreach (var file in Directory.EnumerateFiles(canonicalPath))
        {
            yield return new RealEntry(Path.GetFileName(file), file, false);
        }
    }
}
