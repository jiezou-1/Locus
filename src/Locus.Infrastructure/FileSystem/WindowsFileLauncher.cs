using System.Diagnostics;
using Locus.Application.FileSystem;

namespace Locus.Infrastructure.FileSystem;

public sealed class WindowsFileLauncher : IFileLauncher
{
    public bool TryOpen(string canonicalPath, out string? errorMessage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(canonicalPath);

        try
        {
            Process.Start(new ProcessStartInfo(canonicalPath)
            {
                UseShellExecute = true,
                Verb = "open"
            });

            errorMessage = null;
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            return false;
        }
    }
}
