using System.Diagnostics;
using Microsoft.Win32;

namespace Locus.Shell.Wpf;

/// <summary>
/// 开机自启动工具类:通过 Windows 注册表 HKCU\Software\Microsoft\Windows\CurrentVersion\Run 管理 Locus 开机自启。
/// </summary>
public static class AutoStartHelper
{
    private const string RunRegistryPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "Locus";

    public static bool IsAutoStartEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: false);
            var value = key?.GetValue(AppName) as string;
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            var currentExe = GetCurrentExePath();
            return string.Equals(value.Trim('"'), currentExe, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static bool SetAutoStart(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true);
            if (key is null)
            {
                return false;
            }

            if (enable)
            {
                var currentExe = GetCurrentExePath();
                key.SetValue(AppName, $"\"{currentExe}\"");
            }
            else
            {
                key.DeleteValue(AppName, false);
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string GetCurrentExePath() =>
        Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
}
