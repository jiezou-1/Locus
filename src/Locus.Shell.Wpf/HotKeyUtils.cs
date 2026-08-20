using System.Windows.Input;

namespace Locus.Shell.Wpf;

public static class HotKeyUtils
{
    public static bool Matches(KeyEventArgs e, string? hotKeyStr)
    {
        if (string.IsNullOrWhiteSpace(hotKeyStr)) return false;
        var parts = hotKeyStr.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;

        var requireCtrl = false;
        var requireShift = false;
        var requireAlt = false;
        var requireWin = false;
        string? targetKeyName = null;

        foreach (var part in parts)
        {
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || part.Equals("Control", StringComparison.OrdinalIgnoreCase))
                requireCtrl = true;
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase))
                requireShift = true;
            else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase))
                requireAlt = true;
            else if (part.Equals("Win", StringComparison.OrdinalIgnoreCase) || part.Equals("Windows", StringComparison.OrdinalIgnoreCase))
                requireWin = true;
            else
                targetKeyName = part;
        }

        var hasCtrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        var hasShift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        var hasAlt = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
        var hasWin = Keyboard.Modifiers.HasFlag(ModifierKeys.Windows);

        if (hasCtrl != requireCtrl || hasShift != requireShift || hasAlt != requireAlt || hasWin != requireWin)
            return false;

        if (string.IsNullOrEmpty(targetKeyName)) return false;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (Enum.TryParse<Key>(targetKeyName, true, out var expectedKey))
        {
            return key == expectedKey;
        }

        if (targetKeyName.Equals("Space", StringComparison.OrdinalIgnoreCase) && key == Key.Space)
            return true;
        if (targetKeyName.Equals("Esc", StringComparison.OrdinalIgnoreCase) && key == Key.Escape)
            return true;
        if (targetKeyName.Equals("Del", StringComparison.OrdinalIgnoreCase) && key == Key.Delete)
            return true;

        return false;
    }
}
