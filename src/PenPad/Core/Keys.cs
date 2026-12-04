using System.Text;

namespace PenPad.Core;

/// <summary>一个按键组合：零个或多个修饰键 + 一个主键。</summary>
internal sealed class KeyChord
{
    public int Vk { get; init; }
    public bool Ctrl { get; init; }
    public bool Alt { get; init; }
    public bool Shift { get; init; }
    public bool Win { get; init; }

    public string Display
    {
        get
        {
            var sb = new StringBuilder();
            if (Ctrl) sb.Append("Ctrl+");
            if (Alt) sb.Append("Alt+");
            if (Shift) sb.Append("Shift+");
            if (Win) sb.Append("Win+");
            sb.Append(Keys.NameOf(Vk));
            return sb.ToString();
        }
    }

    public bool Matches(int vk, bool ctrl, bool alt, bool shift, bool win)
        => vk == Vk && ctrl == Ctrl && alt == Alt && shift == Shift && win == Win;

    public override string ToString() => Display;
}

internal static class Keys
{
    public const int VK_SHIFT = 0x10;
    public const int VK_CONTROL = 0x11;
    public const int VK_MENU = 0x12;
    public const int VK_LWIN = 0x5B;
    public const int VK_ESCAPE = 0x1B;
    public const int VK_RETURN = 0x0D;
    public const int VK_SPACE = 0x20;
    public const int VK_TAB = 0x09;
    public const int VK_PRIOR = 0x21;
    public const int VK_NEXT = 0x22;
    public const int VK_END = 0x23;
    public const int VK_HOME = 0x24;
    public const int VK_LEFT = 0x25;
    public const int VK_UP = 0x26;
    public const int VK_RIGHT = 0x27;
    public const int VK_DOWN = 0x28;
    public const int VK_INSERT = 0x2D;
    public const int VK_DELETE = 0x2E;
    public const int VK_OEM_PLUS = 0xBB;
    public const int VK_OEM_MINUS = 0xBD;

    private static readonly Dictionary<string, int> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ESC"] = VK_ESCAPE,
        ["ESCAPE"] = VK_ESCAPE,
        ["ENTER"] = VK_RETURN,
        ["RETURN"] = VK_RETURN,
        ["SPACE"] = VK_SPACE,
        ["TAB"] = VK_TAB,
        ["PAGEUP"] = VK_PRIOR,
        ["PGUP"] = VK_PRIOR,
        ["PAGEDOWN"] = VK_NEXT,
        ["PGDN"] = VK_NEXT,
        ["HOME"] = VK_HOME,
        ["END"] = VK_END,
        ["INSERT"] = VK_INSERT,
        ["INS"] = VK_INSERT,
        ["DELETE"] = VK_DELETE,
        ["DEL"] = VK_DELETE,
        ["LEFT"] = VK_LEFT,
        ["RIGHT"] = VK_RIGHT,
        ["UP"] = VK_UP,
        ["DOWN"] = VK_DOWN,
        ["PLUS"] = VK_OEM_PLUS,
        ["MINUS"] = VK_OEM_MINUS,
    };

    public static int NameToVk(string name)
    {
        name = name.Trim();
        if (name.Length == 0) return 0;

        if (name.Length >= 2 && (name[0] == 'F' || name[0] == 'f') &&
            int.TryParse(name[1..], out int fn) && fn >= 1 && fn <= 24)
            return 0x70 + fn - 1;

        if (name.Length == 1)
        {
            char c = char.ToUpperInvariant(name[0]);
            if (c >= 'A' && c <= 'Z') return c;
            if (c >= '0' && c <= '9') return c;
        }

        return Named.TryGetValue(name, out int vk) ? vk : 0;
    }

    public static string NameOf(int vk)
    {
        if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x70 + 1);
        if (vk >= 'A' && vk <= 'Z') return ((char)vk).ToString();
        if (vk >= '0' && vk <= '9') return ((char)vk).ToString();
        foreach (var kv in Named)
            if (kv.Value == vk) return kv.Key;
        return "0x" + vk.ToString("X2");
    }

    public static KeyChord? Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        bool ctrl = false, alt = false, shift = false, win = false;
        string? keyName = null;

        foreach (var raw in text.Split('+'))
        {
            var p = raw.Trim();
            if (p.Length == 0) continue;
            switch (p.ToLowerInvariant())
            {
                case "ctrl":
                case "control":
                    ctrl = true; break;
                case "alt":
                case "menu":
                    alt = true; break;
                case "shift":
                    shift = true; break;
                case "win":
                case "windows":
                    win = true; break;
                default:
                    keyName = p; break;
            }
        }

        if (keyName is null) return null;
        int vk = NameToVk(keyName);
        if (vk == 0) return null;
        return new KeyChord { Vk = vk, Ctrl = ctrl, Alt = alt, Shift = shift, Win = win };
    }

    public static (bool ctrl, bool alt, bool shift, bool win) CurrentModifiers() => (
        (Native.GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0,
        (Native.GetAsyncKeyState(VK_MENU) & 0x8000) != 0,
        (Native.GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0,
        (Native.GetAsyncKeyState(VK_LWIN) & 0x8000) != 0 ||
        (Native.GetAsyncKeyState(0x5C) & 0x8000) != 0);
}
