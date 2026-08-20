using System.IO;
using System.Text.Json;

namespace Locus.Shell.Wpf;

/// <summary>应用设置(背景图片与各项自定义快捷键),存 %LOCALAPPDATA%\Locus\settings.json。</summary>
public sealed class AppSettings
{
    public string? BackgroundImage { get; set; }

    /// <summary>唤醒/隐藏主窗口全局热键</summary>
    public string HotKey { get; set; } = "Ctrl+Shift+Space";

    /// <summary>聚焦查找栏快捷键</summary>
    public string SearchHotKey { get; set; } = "Ctrl+F";

    /// <summary>全选卡片快捷键</summary>
    public string SelectAllHotKey { get; set; } = "Ctrl+A";

    /// <summary>批量删除快捷键</summary>
    public string DeleteHotKey { get; set; } = "Delete";

    /// <summary>返回上级/取消多选快捷键</summary>
    public string BackHotKey { get; set; } = "Escape";

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Locus", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new()
                : new();
        }
        catch
        {
            return new();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
        }
    }
}
