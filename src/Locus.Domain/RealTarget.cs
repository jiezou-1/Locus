namespace Locus.Domain;

public sealed record RealTarget(Guid Id, string CanonicalPath, RealTargetKind Kind)
{
    public static RealTarget Create(string canonicalPath, RealTargetKind kind)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(canonicalPath);

        return new RealTarget(Guid.NewGuid(), canonicalPath, kind);
    }
}
