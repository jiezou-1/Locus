using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace Locus.Shell.Wpf;

/// <summary>
/// 全局热键(RegisterHotKey):向窗口 HWND 注册,通过 HwndSource 钩子接收 WM_HOTKEY。
/// 支持解析组合快捷键(如 Ctrl+Shift+Space, Ctrl+Alt+A),默认 Ctrl+Shift+Space。
/// </summary>
internal sealed class GlobalHotKey : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_WIN = 0x0008;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint VK_SPACE = 0x20;
    private const int Id = 0x9001;

    private readonly IntPtr _hwnd;
    private readonly Action _onTriggered;
    private readonly HwndSourceHook _hook;
    private HwndSource? _source;
    private bool _registered;

    public string CurrentHotKey { get; private set; } = "Ctrl+Shift+Space";

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public GlobalHotKey(IntPtr hwnd, Action onTriggered)
    {
        _hwnd = hwnd;
        _onTriggered = onTriggered;
        _hook = WndProc;
    }

    public bool Register(string? hotKeyStr = null)
    {
        var targetHotKey = string.IsNullOrWhiteSpace(hotKeyStr) ? CurrentHotKey : hotKeyStr;

        if (!ParseHotKey(targetHotKey, out var modifiers, out var vk))
        {
            // 回退到默认 Ctrl+Shift+Space
            targetHotKey = "Ctrl+Shift+Space";
            modifiers = MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT;
            vk = VK_SPACE;
        }

        if (_registered)
        {
            UnregisterHotKey(_hwnd, Id);
            _registered = false;
        }

        _registered = RegisterHotKey(_hwnd, Id, modifiers, vk);
        if (_registered)
        {
            CurrentHotKey = targetHotKey;
            if (_source is null)
            {
                _source = HwndSource.FromHwnd(_hwnd);
                _source?.AddHook(_hook);
            }
        }
        return _registered;
    }

    public static bool ParseHotKey(string hotKeyStr, out uint fsModifiers, out uint vk)
    {
        fsModifiers = MOD_NOREPEAT;
        vk = 0;
        if (string.IsNullOrWhiteSpace(hotKeyStr))
        {
            return false;
        }

        var parts = hotKeyStr.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || part.Equals("Control", StringComparison.OrdinalIgnoreCase))
            {
                fsModifiers |= MOD_CONTROL;
            }
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase))
            {
                fsModifiers |= MOD_SHIFT;
            }
            else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase))
            {
                fsModifiers |= MOD_ALT;
            }
            else if (part.Equals("Win", StringComparison.OrdinalIgnoreCase) || part.Equals("Windows", StringComparison.OrdinalIgnoreCase))
            {
                fsModifiers |= MOD_WIN;
            }
            else
            {
                if (part.Equals("Space", StringComparison.OrdinalIgnoreCase))
                {
                    vk = VK_SPACE;
                }
                else if (Enum.TryParse<Key>(part, true, out var key))
                {
                    vk = (uint)KeyInterop.VirtualKeyFromKey(key);
                }
                else
                {
                    return false;
                }
            }
        }

        return vk != 0;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == Id)
        {
            _onTriggered();
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_source is not null)
        {
            _source.RemoveHook(_hook);
            _source = null;
        }
        if (_registered)
        {
            UnregisterHotKey(_hwnd, Id);
            _registered = false;
        }
    }
}
