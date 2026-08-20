using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Locus.Shell.Wpf;

/// <summary>
/// 设置窗口 (侧边栏分类导航架构):
/// 1. 常规设置：开机自启动开关、背景壁纸 3:2 交互裁切与预览。
/// 2. 快捷键设置：继承经典版本高质感录制组件 (绿色对勾/蓝色录制中/红叉重置)。
/// 3. 关于与指南：版本信息与操作速查。
/// </summary>
public partial class ConfigWindow : Window
{
    private readonly Action<string?> _onChangeBackground;
    private readonly Func<string, bool> _onChangeHotKey;

    public ConfigWindow(
        string? currentPath,
        Action<string?> onChangeBackground,
        string currentHotKey,
        Func<string, bool> onChangeHotKey)
    {
        InitializeComponent();
        _onChangeBackground = onChangeBackground;
        _onChangeHotKey = onChangeHotKey;

        Loaded += (_, _) =>
        {
            CardAnimations.RevealWindow(RootBorder);
            UpdateBackgroundPreview(currentPath);
            ChkAutoStart.IsChecked = AutoStartHelper.IsAutoStartEnabled();
            LoadHotKeyDisplays();
        };
    }

    private void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void OnConfigClose(object sender, RoutedEventArgs e)
    {
        Close();
    }

    // =========================================================================
    //  侧边栏 Tab 标签页切换
    // =========================================================================

    private void SelectTab(int tabIndex)
    {
        TabItemGeneral.Background = Brushes.Transparent;
        TabTextGeneral.Foreground = new SolidColorBrush(Color.FromRgb(0x8B, 0x94, 0x9E));
        TabTextGeneral.FontWeight = FontWeights.Normal;

        TabItemHotkeys.Background = Brushes.Transparent;
        TabTextHotkeys.Foreground = new SolidColorBrush(Color.FromRgb(0x8B, 0x94, 0x9E));
        TabTextHotkeys.FontWeight = FontWeights.Normal;

        TabItemAbout.Background = Brushes.Transparent;
        TabTextAbout.Foreground = new SolidColorBrush(Color.FromRgb(0x8B, 0x94, 0x9E));
        TabTextAbout.FontWeight = FontWeights.Normal;

        PanelGeneral.Visibility = Visibility.Collapsed;
        PanelHotkeys.Visibility = Visibility.Collapsed;
        PanelAbout.Visibility = Visibility.Collapsed;

        switch (tabIndex)
        {
            case 0:
                TabItemGeneral.Background = new SolidColorBrush(Color.FromArgb(0x25, 0x58, 0xA6, 0xFF));
                TabTextGeneral.Foreground = new SolidColorBrush(Color.FromRgb(0x58, 0xA6, 0xFF));
                TabTextGeneral.FontWeight = FontWeights.SemiBold;
                PanelGeneral.Visibility = Visibility.Visible;
                break;
            case 1:
                TabItemHotkeys.Background = new SolidColorBrush(Color.FromArgb(0x25, 0x58, 0xA6, 0xFF));
                TabTextHotkeys.Foreground = new SolidColorBrush(Color.FromRgb(0x58, 0xA6, 0xFF));
                TabTextHotkeys.FontWeight = FontWeights.SemiBold;
                PanelHotkeys.Visibility = Visibility.Visible;
                break;
            case 2:
                TabItemAbout.Background = new SolidColorBrush(Color.FromArgb(0x25, 0x58, 0xA6, 0xFF));
                TabTextAbout.Foreground = new SolidColorBrush(Color.FromRgb(0x58, 0xA6, 0xFF));
                TabTextAbout.FontWeight = FontWeights.SemiBold;
                PanelAbout.Visibility = Visibility.Visible;
                break;
        }
    }

    private void OnTabGeneralClick(object sender, MouseButtonEventArgs e) => SelectTab(0);
    private void OnTabHotkeysClick(object sender, MouseButtonEventArgs e) => SelectTab(1);
    private void OnTabAboutClick(object sender, MouseButtonEventArgs e) => SelectTab(2);

    // =========================================================================
    //  常规设置：自启动与背景壁纸
    // =========================================================================

    private void OnAutoStartChanged(object sender, RoutedEventArgs e)
    {
        var enabled = ChkAutoStart.IsChecked ?? false;
        AutoStartHelper.SetAutoStart(enabled);
    }

    private void OnSelectBackground(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "图片文件|*.png;*.jpg;*.jpeg;*.bmp;*.webp",
            Title = "选择要作为 Locus 背景的图片"
        };
        if (dialog.ShowDialog() == true)
        {
            var cropWin = new ImageCropWindow(dialog.FileName);
            if (cropWin.ShowDialog() == true && !string.IsNullOrEmpty(cropWin.CroppedImagePath))
            {
                var targetPath = cropWin.CroppedImagePath;
                _onChangeBackground(targetPath);
                UpdateBackgroundPreview(targetPath);
            }
        }
    }

    private void OnClearBackground(object sender, RoutedEventArgs e)
    {
        _onChangeBackground(null);
        UpdateBackgroundPreview(null);
    }

    private void UpdateBackgroundPreview(string? path)
    {
        if (!string.IsNullOrEmpty(path) && File.Exists(path))
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                ImgPreview.Source = bmp;
                PreviewBorder.Visibility = Visibility.Visible;
                return;
            }
            catch
            {
            }
        }

        ImgPreview.Source = null;
        PreviewBorder.Visibility = Visibility.Collapsed;
    }

    // =========================================================================
    //  快捷键自定义与录制交互 (经典指示图标与状态流转)
    // =========================================================================

    private void LoadHotKeyDisplays()
    {
        SetDisplay(Container_Wake, IconValid_Wake, IconRecording_Wake, IconInvalid_Wake, Text_Wake, Tip_Wake, App.Settings.HotKey, true, string.Empty);
        SetDisplay(Container_Search, IconValid_Search, IconRecording_Search, null, Text_Search, Tip_Search, App.Settings.SearchHotKey, true, string.Empty);
        SetDisplay(Container_SelectAll, IconValid_SelectAll, IconRecording_SelectAll, null, Text_SelectAll, Tip_SelectAll, App.Settings.SelectAllHotKey, true, string.Empty);
        SetDisplay(Container_Delete, IconValid_Delete, IconRecording_Delete, null, Text_Delete, Tip_Delete, App.Settings.DeleteHotKey, true, string.Empty);
        SetDisplay(Container_Back, IconValid_Back, IconRecording_Back, null, Text_Back, Tip_Back, App.Settings.BackHotKey, true, string.Empty);
    }

    private static void SetDisplay(
        Border box,
        UIElement iconValid,
        UIElement iconRecording,
        UIElement? iconInvalid,
        TextBlock textBlock,
        TextBlock tipBlock,
        string text,
        bool isValid,
        string tip)
    {
        textBlock.Text = text;
        textBlock.Foreground = isValid ? Brushes.White : new SolidColorBrush(Color.FromRgb(0xF8, 0x51, 0x49));
        iconValid.Visibility = isValid ? Visibility.Visible : Visibility.Collapsed;
        iconRecording.Visibility = Visibility.Collapsed;
        if (iconInvalid != null) iconInvalid.Visibility = isValid ? Visibility.Collapsed : Visibility.Visible;
        tipBlock.Text = tip;
        box.BorderBrush = isValid
            ? new SolidColorBrush(Color.FromRgb(0x38, 0x3E, 0x4A))
            : new SolidColorBrush(Color.FromRgb(0xF8, 0x51, 0x49));
    }

    private static void StartRecord(
        Border box,
        UIElement iconValid,
        UIElement iconRecording,
        UIElement? iconInvalid,
        TextBlock textBlock,
        TextBlock tipBlock)
    {
        box.BorderBrush = new SolidColorBrush(Color.FromRgb(0x58, 0xA6, 0xFF));
        iconValid.Visibility = Visibility.Collapsed;
        iconRecording.Visibility = Visibility.Visible;
        if (iconInvalid != null) iconInvalid.Visibility = Visibility.Collapsed;
        textBlock.Text = "请按下组合键...";
        textBlock.Foreground = new SolidColorBrush(Color.FromRgb(0x79, 0xC0, 0xFF));
        tipBlock.Text = "按 Esc 取消";
    }

    private static string FormatKeyCombo(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
        {
            return string.Empty;
        }

        var parts = new List<string>();
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");

        var keyName = key switch
        {
            Key.Space => "Space",
            Key.Escape => "Escape",
            Key.Delete => "Delete",
            Key.Back => "Backspace",
            Key.Return => "Enter",
            _ => key.ToString()
        };

        parts.Add(keyName);
        return string.Join("+", parts);
    }

    // --- 1. 唤醒快捷键 ---
    private void OnWakeMouseDown(object sender, MouseButtonEventArgs e) => Container_Wake.Focus();
    private void OnWakeGotFocus(object sender, RoutedEventArgs e) => StartRecord(Container_Wake, IconValid_Wake, IconRecording_Wake, IconInvalid_Wake, Text_Wake, Tip_Wake);
    private void OnWakeLostFocus(object sender, RoutedEventArgs e) => SetDisplay(Container_Wake, IconValid_Wake, IconRecording_Wake, IconInvalid_Wake, Text_Wake, Tip_Wake, App.Settings.HotKey, true, string.Empty);
    private void OnWakePreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (e.Key == Key.Escape) { Keyboard.ClearFocus(); return; }
        var combo = FormatKeyCombo(e);
        if (!string.IsNullOrEmpty(combo))
        {
            if (_onChangeHotKey(combo))
            {
                App.Settings.HotKey = combo;
                App.Settings.Save();
                SetDisplay(Container_Wake, IconValid_Wake, IconRecording_Wake, IconInvalid_Wake, Text_Wake, Tip_Wake, combo, true, string.Empty);
                Keyboard.ClearFocus();
            }
            else
            {
                SetDisplay(Container_Wake, IconValid_Wake, IconRecording_Wake, IconInvalid_Wake, Text_Wake, Tip_Wake, "快捷键被占用!", false, "请更换其他组合");
            }
        }
    }
    private void OnResetWake(object sender, RoutedEventArgs e)
    {
        const string def = "Ctrl+Shift+Space";
        if (_onChangeHotKey(def))
        {
            App.Settings.HotKey = def;
            App.Settings.Save();
            SetDisplay(Container_Wake, IconValid_Wake, IconRecording_Wake, IconInvalid_Wake, Text_Wake, Tip_Wake, def, true, string.Empty);
        }
    }

    // --- 2. 查找快捷键 ---
    private void OnSearchMouseDown(object sender, MouseButtonEventArgs e) => Container_Search.Focus();
    private void OnSearchGotFocus(object sender, RoutedEventArgs e) => StartRecord(Container_Search, IconValid_Search, IconRecording_Search, null, Text_Search, Tip_Search);
    private void OnSearchLostFocus(object sender, RoutedEventArgs e) => SetDisplay(Container_Search, IconValid_Search, IconRecording_Search, null, Text_Search, Tip_Search, App.Settings.SearchHotKey, true, string.Empty);
    private void OnSearchPreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (e.Key == Key.Escape) { Keyboard.ClearFocus(); return; }
        var combo = FormatKeyCombo(e);
        if (!string.IsNullOrEmpty(combo))
        {
            App.Settings.SearchHotKey = combo;
            App.Settings.Save();
            SetDisplay(Container_Search, IconValid_Search, IconRecording_Search, null, Text_Search, Tip_Search, combo, true, string.Empty);
            Keyboard.ClearFocus();
        }
    }
    private void OnResetSearch(object sender, RoutedEventArgs e)
    {
        App.Settings.SearchHotKey = "Ctrl+F";
        App.Settings.Save();
        SetDisplay(Container_Search, IconValid_Search, IconRecording_Search, null, Text_Search, Tip_Search, "Ctrl+F", true, string.Empty);
    }

    // --- 3. 全选快捷键 ---
    private void OnSelectAllMouseDown(object sender, MouseButtonEventArgs e) => Container_SelectAll.Focus();
    private void OnSelectAllGotFocus(object sender, RoutedEventArgs e) => StartRecord(Container_SelectAll, IconValid_SelectAll, IconRecording_SelectAll, null, Text_SelectAll, Tip_SelectAll);
    private void OnSelectAllLostFocus(object sender, RoutedEventArgs e) => SetDisplay(Container_SelectAll, IconValid_SelectAll, IconRecording_SelectAll, null, Text_SelectAll, Tip_SelectAll, App.Settings.SelectAllHotKey, true, string.Empty);
    private void OnSelectAllPreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (e.Key == Key.Escape) { Keyboard.ClearFocus(); return; }
        var combo = FormatKeyCombo(e);
        if (!string.IsNullOrEmpty(combo))
        {
            App.Settings.SelectAllHotKey = combo;
            App.Settings.Save();
            SetDisplay(Container_SelectAll, IconValid_SelectAll, IconRecording_SelectAll, null, Text_SelectAll, Tip_SelectAll, combo, true, string.Empty);
            Keyboard.ClearFocus();
        }
    }
    private void OnResetSelectAll(object sender, RoutedEventArgs e)
    {
        App.Settings.SelectAllHotKey = "Ctrl+A";
        App.Settings.Save();
        SetDisplay(Container_SelectAll, IconValid_SelectAll, IconRecording_SelectAll, null, Text_SelectAll, Tip_SelectAll, "Ctrl+A", true, string.Empty);
    }

    // --- 4. 批量删除快捷键 ---
    private void OnDeleteMouseDown(object sender, MouseButtonEventArgs e) => Container_Delete.Focus();
    private void OnDeleteGotFocus(object sender, RoutedEventArgs e) => StartRecord(Container_Delete, IconValid_Delete, IconRecording_Delete, null, Text_Delete, Tip_Delete);
    private void OnDeleteLostFocus(object sender, RoutedEventArgs e) => SetDisplay(Container_Delete, IconValid_Delete, IconRecording_Delete, null, Text_Delete, Tip_Delete, App.Settings.DeleteHotKey, true, string.Empty);
    private void OnDeletePreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (e.Key == Key.Escape) { Keyboard.ClearFocus(); return; }
        var combo = FormatKeyCombo(e);
        if (!string.IsNullOrEmpty(combo))
        {
            App.Settings.DeleteHotKey = combo;
            App.Settings.Save();
            SetDisplay(Container_Delete, IconValid_Delete, IconRecording_Delete, null, Text_Delete, Tip_Delete, combo, true, string.Empty);
            Keyboard.ClearFocus();
        }
    }
    private void OnResetDelete(object sender, RoutedEventArgs e)
    {
        App.Settings.DeleteHotKey = "Delete";
        App.Settings.Save();
        SetDisplay(Container_Delete, IconValid_Delete, IconRecording_Delete, null, Text_Delete, Tip_Delete, "Delete", true, string.Empty);
    }

    // --- 5. 返回/取消快捷键 ---
    private void OnBackMouseDown(object sender, MouseButtonEventArgs e) => Container_Back.Focus();
    private void OnBackGotFocus(object sender, RoutedEventArgs e) => StartRecord(Container_Back, IconValid_Back, IconRecording_Back, null, Text_Back, Tip_Back);
    private void OnBackLostFocus(object sender, RoutedEventArgs e) => SetDisplay(Container_Back, IconValid_Back, IconRecording_Back, null, Text_Back, Tip_Back, App.Settings.BackHotKey, true, string.Empty);
    private void OnBackPreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (e.Key == Key.Escape) { Keyboard.ClearFocus(); return; }
        var combo = FormatKeyCombo(e);
        if (!string.IsNullOrEmpty(combo))
        {
            App.Settings.BackHotKey = combo;
            App.Settings.Save();
            SetDisplay(Container_Back, IconValid_Back, IconRecording_Back, null, Text_Back, Tip_Back, combo, true, string.Empty);
            Keyboard.ClearFocus();
        }
    }
    private void OnResetBack(object sender, RoutedEventArgs e)
    {
        App.Settings.BackHotKey = "Escape";
        App.Settings.Save();
        SetDisplay(Container_Back, IconValid_Back, IconRecording_Back, null, Text_Back, Tip_Back, "Escape", true, string.Empty);
    }

    // =========================================================================
    //  关于与帮助：快捷操作与外部链接
    // =========================================================================

    private void OnOpenDataDir(object sender, RoutedEventArgs e)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Locus");
            Directory.CreateDirectory(dir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = dir,
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }

    private void OnOpenGitHub(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "https://github.com/jiezou-1/Locus",
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }

    private void OnOpenFeedback(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "https://github.com/jiezou-1/Locus/issues",
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }

    private void OnOpenEmail(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "mailto:felix.run.on@gmail.com",
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }
}
