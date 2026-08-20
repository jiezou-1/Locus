using Locus.Application.FileSystem;
using Locus.Domain;

namespace Locus.Infrastructure.FileSystem;

public sealed class WindowsTargetInspector : ITargetInspector
{
    public TargetInfo Inspect(string canonicalPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(canonicalPath);

        if (Directory.Exists(canonicalPath))
        {
            return new TargetInfo(true, RealTargetKind.Directory);
        }

        if (File.Exists(canonicalPath))
        {
            return new TargetInfo(true, RealTargetKind.File);
        }

        return new TargetInfo(false, RealTargetKind.File);
    }
}
