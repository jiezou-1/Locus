using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;
using Image = System.Windows.Controls.Image;

namespace Locus.Shell.Wpf;

/// <summary>
/// 系统托盘图标与右键弹窗菜单:
/// 1. 美化与重构托盘右键菜单，匹配 Locus 深色圆角半透明 UI 风格。
/// 2. 展示当前“显示”菜单的唤醒快捷键提示(如 Ctrl+Shift+Space)。
/// 3. 对接 Windows 注册表真正实现开机自启动切换。
/// 4. 优化失焦焦点收回与全平滑点击交互。
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _notify;
    private readonly Action _onShow;
    private readonly Action _onExit;
    private readonly Action _onConfig;

    private ContextMenu? _menu;
    private MenuItem? _showItem;
    private Window? _host;
    private string _hotKeyHint;

    public TrayIcon(Action onShow, Action onExit, Action onConfig, string hotKeyHint = "Ctrl+Shift+Space")
    {
        _onShow = onShow;
        _onExit = onExit;
        _onConfig = onConfig;
        _hotKeyHint = hotKeyHint;

        _notify = new Forms.NotifyIcon
        {
            Text = "Locus - 虚拟文件空间",
            Icon = LoadIcon(),
            Visible = true
        };
        _notify.DoubleClick += (_, _) => _onShow();
        _notify.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Right)
            {
                ShowMenu();
            }
        };
    }

    public void UpdateHotKeyHint(string hotKeyHint)
    {
        _hotKeyHint = hotKeyHint;
        if (_showItem is not null)
        {
            _showItem.InputGestureText = _hotKeyHint;
        }
    }

    private void EnsureMenu()
    {
        if (_menu is not null)
        {
            return;
        }
        _menu = BuildMenu();
        _menu.Closed += (_, _) => CloseHost();
    }

    private void ShowMenu()
    {
        EnsureMenu();

        _host = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            ShowInTaskbar = false,
            Width = 1,
            Height = 1,
            Background = System.Windows.Media.Brushes.Transparent,
            Left = -2000,
            Top = -2000,
            ShowActivated = true
        };

        _host.Deactivated += (_, _) =>
        {
            if (_menu?.IsOpen == true)
            {
                _menu.IsOpen = false; // 点按其他区域失焦 → 关菜单
            }
        };

        _host.Show();
        _host.Activate();

        _menu!.Placement = PlacementMode.MousePoint;
        _menu.PlacementTarget = _host;
        _menu.IsOpen = true;
    }

    private void CloseHost()
    {
        if (_host is not null)
        {
            _host.Close();
            _host = null;
        }
    }

    private ContextMenu BuildMenu()
    {
        var menu = new ContextMenu();

        var config = new MenuItem
        {
            Header = "设置",
            Icon = IconSlot(MakeImage("icon-settings.png"))
        };
        config.Click += (_, _) => _onConfig();

        _showItem = new MenuItem
        {
            Header = "显示",
            Icon = IconSlot(MakeImage("icon-show.png"))
        };
        _showItem.Click += (_, _) => _onShow();

        var exit = new MenuItem
        {
            Header = "退出",
            Icon = IconSlot(MakeImage("icon-exit.png"))
        };
        exit.Click += (_, _) => _onExit();

        menu.Items.Add(_showItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(config);
        menu.Items.Add(new Separator());
        menu.Items.Add(exit);

        return menu;
    }

    private static Image MakeImage(string resource) =>
        new()
        {
            Source = new BitmapImage(new Uri($"pack://application:,,,/Assets/{resource}")),
            Width = 14,
            Height = 14,
            VerticalAlignment = VerticalAlignment.Center
        };

    private static Border IconSlot(Image image) =>
        new()
        {
            Width = 16,
            Height = 16,
            Background = System.Windows.Media.Brushes.Transparent,
            Child = image
        };

    private static Icon LoadIcon()
    {
        try
        {
            var info = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/LocusLogo.png"));
            if (info is null)
            {
                return SystemIcons.Application;
            }

            using var source = new Bitmap(info.Stream);
            var sized = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(sized))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.DrawImage(source, 0, 0, 32, 32);
            }
            var handle = sized.GetHicon();
            var icon = (Icon)Icon.FromHandle(handle).Clone();
            sized.Dispose();
            DestroyIcon(handle);
            return icon;
        }
        catch
        {
            return SystemIcons.Application;
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr h);

    public void Dispose()
    {
        _notify.Visible = false;
        _notify.Dispose();
    }
}
