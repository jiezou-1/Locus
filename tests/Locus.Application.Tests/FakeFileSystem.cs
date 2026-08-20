using Locus.Application.FileSystem;
using Locus.Domain;

namespace Locus.Application.Tests;

public sealed class FakePathNormalizer : IPathNormalizer
{
    public string Normalize(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Path.GetFullPath(path.Trim().Trim('"'));
    }
}

public sealed class FakeTargetInspector : ITargetInspector
{
    private readonly Dictionary<string, (bool Exists, RealTargetKind Kind)> _map =
        new(StringComparer.OrdinalIgnoreCase);

    public void Set(string canonicalPath, bool exists, RealTargetKind kind) =>
        _map[canonicalPath] = (exists, kind);

    public TargetInfo Inspect(string canonicalPath) =>
        _map.TryGetValue(canonicalPath, out var entry)
            ? new TargetInfo(entry.Exists, entry.Kind)
            : new TargetInfo(false, RealTargetKind.File);
}

public sealed class FakeFileLauncher : IFileLauncher
{
    public List<string> Opened { get; } = new();

    public string? LastError { get; private set; }

    public bool TryOpen(string canonicalPath, out string? errorMessage)
    {
        Opened.Add(canonicalPath);
        errorMessage = null;
        return true;
    }
}

public sealed class FakeDirectoryReader : IDirectoryReader
{
    private readonly Dictionary<string, IReadOnlyList<RealEntry>> _folders =
        new(StringComparer.OrdinalIgnoreCase);

    public void Set(string canonicalPath, params RealEntry[] entries) =>
        _folders[canonicalPath] = entries;

    public IEnumerable<RealEntry> List(string canonicalPath) =>
        _folders.TryGetValue(canonicalPath, out var entries) ? entries : Array.Empty<RealEntry>();
}
