namespace Workbench.Core.Services;

public sealed record HotkeyGesture(
    bool Ctrl,
    bool Alt,
    bool Shift,
    bool Win,
    int VirtualKey,
    string KeyName)
{
    public uint Win32Modifiers =>
        (Alt ? GlobalHotkeyCore.ModAlt : 0u)
        | (Ctrl ? GlobalHotkeyCore.ModControl : 0u)
        | (Shift ? GlobalHotkeyCore.ModShift : 0u)
        | (Win ? GlobalHotkeyCore.ModWin : 0u)
        | GlobalHotkeyCore.ModNoRepeat;

    public string DisplayText => GlobalHotkeyCore.FormatDisplay(this);
}

public static class GlobalHotkeyCore
{
    public const string DefaultHotkey = "Ctrl+Alt+Space";

    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;
    public const uint ModNoRepeat = 0x4000;

    private static readonly (string Name, int VirtualKey)[] SpecialKeys =
    {
        ("Space", 0x20),
        ("Tab", 0x09),
        ("Enter", 0x0D),
        ("Backspace", 0x08),
        ("Insert", 0x2D),
        ("Delete", 0x2E),
        ("Home", 0x24),
        ("End", 0x23),
        ("PageUp", 0x21),
        ("PageDown", 0x22),
        ("Up", 0x26),
        ("Down", 0x28),
        ("Left", 0x25),
        ("Right", 0x27),
        ("`", 0xC0),
        ("-", 0xBD),
        ("=", 0xBB),
        ("[", 0xDB),
        ("]", 0xDD),
        ("\\", 0xDC),
        (";", 0xBA),
        ("'", 0xDE),
        (",", 0xBC),
        (".", 0xBE),
        ("/", 0xBF),
    };

    private static readonly Dictionary<string, int> NameToVirtualKey = BuildNameMap();
    private static readonly Dictionary<int, string> VirtualKeyToName = BuildVirtualKeyMap();

    private static readonly HashSet<int> ModifierVirtualKeys = new()
    {
        0x10, 0x11, 0x12, // VK_SHIFT, VK_CONTROL, VK_MENU
        0xA0, 0xA1,       // VK_LSHIFT, VK_RSHIFT
        0xA2, 0xA3,       // VK_LCONTROL, VK_RCONTROL
        0xA4, 0xA5,       // VK_LMENU, VK_RMENU
        0x5B, 0x5C,       // VK_LWIN, VK_RWIN
        0x14,             // VK_CAPITAL
    };

    public static bool IsModifierKey(int virtualKey) => ModifierVirtualKeys.Contains(virtualKey);

    public static string Normalize(string? text)
    {
        return TryParse(text, out var gesture) && gesture is not null
            ? FormatDisplay(gesture)
            : string.Empty;
    }

    public static string FormatDisplay(HotkeyGesture gesture)
    {
        ArgumentNullException.ThrowIfNull(gesture);
        var parts = new List<string>(5);
        if (gesture.Ctrl) parts.Add("Ctrl");
        if (gesture.Alt) parts.Add("Alt");
        if (gesture.Shift) parts.Add("Shift");
        if (gesture.Win) parts.Add("Win");
        parts.Add(gesture.KeyName);
        return string.Join("+", parts);
    }

    public static bool TryParse(string? text, out HotkeyGesture? gesture)
    {
        gesture = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var ctrl = false;
        var alt = false;
        var shift = false;
        var win = false;
        int? virtualKey = null;

        var tokens = text.Split('+', StringSplitOptions.TrimEntries);
        foreach (var rawToken in tokens)
        {
            if (rawToken.Length == 0)
            {
                // Handle literal "+" only if someone passed weird input; reject empty segments.
                return false;
            }

            var lower = rawToken.ToLowerInvariant();
            switch (lower)
            {
                case "ctrl" or "control":
                    ctrl = true;
                    continue;
                case "alt":
                    alt = true;
                    continue;
                case "shift":
                    shift = true;
                    continue;
                case "win" or "windows" or "meta":
                    win = true;
                    continue;
            }

            if (virtualKey.HasValue || !TryResolveKeyName(rawToken, out var parsedVk))
            {
                return false;
            }

            virtualKey = parsedVk;
        }

        if (!virtualKey.HasValue)
        {
            return false;
        }

        return TryCreateFromVirtualKey(ctrl, alt, shift, win, virtualKey.Value, out gesture, out _);
    }

    public static bool TryCreateFromVirtualKey(
        bool ctrl,
        bool alt,
        bool shift,
        bool win,
        int virtualKey,
        out HotkeyGesture? gesture,
        out string? error)
    {
        gesture = null;
        error = null;

        if (IsModifierKey(virtualKey))
        {
            error = "请再按下一个主键（如 Space、字母或功能键）。";
            return false;
        }

        if (!VirtualKeyToName.TryGetValue(virtualKey, out var keyName))
        {
            error = "不支持该按键作为全局快捷键，请换用字母、数字、Space 或 F1~F12。";
            return false;
        }

        var hasModifier = ctrl || alt || shift || win;
        var isFunctionKey = virtualKey is >= 0x70 and <= 0x87; // F1-F24
        if (!hasModifier && !isFunctionKey)
        {
            error = "请至少搭配 Ctrl、Alt、Shift 或 Win 中的一个修饰键。";
            return false;
        }

        gesture = new HotkeyGesture(ctrl, alt, shift, win, virtualKey, keyName);
        return true;
    }

    private static bool TryResolveKeyName(string rawToken, out int virtualKey)
    {
        if (NameToVirtualKey.TryGetValue(rawToken, out virtualKey))
        {
            return true;
        }

        var alias = rawToken.ToLowerInvariant() switch
        {
            "spacebar" => "Space",
            "return" => "Enter",
            "back" => "Backspace",
            "del" => "Delete",
            "ins" => "Insert",
            "pgup" => "PageUp",
            "prior" => "PageUp",
            "pgdn" => "PageDown",
            "next" => "PageDown",
            "oemtilde" or "oem3" => "`",
            "oemminus" => "-",
            "oemplus" => "=",
            "oemopenbrackets" or "oem4" => "[",
            "oem6" or "oemclosebrackets" => "]",
            "oem5" or "oempipe" => "\\",
            "oem1" or "oemsemicolon" => ";",
            "oem7" or "oemquotes" => "'",
            "oemcomma" => ",",
            "oemperiod" => ".",
            "oem2" or "oemquestion" => "/",
            _ => null,
        };

        if (alias is not null && NameToVirtualKey.TryGetValue(alias, out virtualKey))
        {
            return true;
        }

        virtualKey = 0;
        return false;
    }

    private static Dictionary<string, int> BuildNameMap()
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var c = 'A'; c <= 'Z'; c++)
        {
            map[c.ToString()] = c;
        }

        for (var d = '0'; d <= '9'; d++)
        {
            map[d.ToString()] = d;
        }

        for (var f = 1; f <= 24; f++)
        {
            map[$"F{f}"] = 0x70 + (f - 1);
        }

        foreach (var (name, vk) in SpecialKeys)
        {
            map[name] = vk;
        }

        return map;
    }

    private static Dictionary<int, string> BuildVirtualKeyMap()
    {
        var map = new Dictionary<int, string>();
        for (var c = 'A'; c <= 'Z'; c++)
        {
            map[c] = c.ToString();
        }

        for (var d = '0'; d <= '9'; d++)
        {
            map[d] = d.ToString();
        }

        for (var f = 1; f <= 24; f++)
        {
            map[0x70 + (f - 1)] = $"F{f}";
        }

        foreach (var (name, vk) in SpecialKeys)
        {
            map[vk] = name;
        }

        return map;
    }
}
