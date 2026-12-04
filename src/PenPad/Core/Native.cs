using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PenPad.Core;

internal static class Native
{
    // ------------------------------------------------------------ 基础 Win32

    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out POINT p);

    [DllImport("user32.dll")]
    public static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr hWnd, int cmd);

    [DllImport("user32.dll")]
    public static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern uint GetDpiForSystem();

    [DllImport("user32.dll")]
    public static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int index);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong32(IntPtr hWnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int index, IntPtr value);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong32(IntPtr hWnd, int index, int value);

    public static int GetWindowLong(IntPtr hwnd, int index)
        => IntPtr.Size == 8 ? (int)GetWindowLongPtr64(hwnd, index).ToInt64() : GetWindowLong32(hwnd, index);

    public static void SetWindowLong(IntPtr hwnd, int index, int value)
    {
        if (IntPtr.Size == 8) SetWindowLongPtr64(hwnd, index, new IntPtr(value));
        else SetWindowLong32(hwnd, index, value);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_NOACTIVATE = 0x08000000;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_TRANSPARENT = 0x00000020;

    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_SHOWWINDOW = 0x0040;

    public static string ForegroundProcessName()
    {
        try
        {
            IntPtr h = GetForegroundWindow();
            if (h == IntPtr.Zero) return "";
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == 0) return "";
            using var p = Process.GetProcessById((int)pid);
            return (p.ProcessName + ".exe").ToLowerInvariant();
        }
        catch
        {
            return "";
        }
    }

    public static IntPtr FindMainWindow(string processName)
    {
        string want = processName.ToLowerInvariant();
        if (!want.EndsWith(".exe")) want += ".exe";
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (!string.Equals((p.ProcessName + ".exe").ToLowerInvariant(), want, StringComparison.Ordinal))
                    continue;
                if (p.MainWindowHandle != IntPtr.Zero) return p.MainWindowHandle;
            }
            catch { }
            finally { p.Dispose(); }
        }
        return IntPtr.Zero;
    }

    public static double DpiScale(IntPtr hwnd)
    {
        try
        {
            uint dpi = GetDpiForWindow(hwnd);
            if (dpi >= 72 && dpi <= 480) return dpi / 96.0;
        }
        catch { }
        return 1.0;
    }

    // ------------------------------------------------------------ SendInput

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct INPUT
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public MOUSEINPUT mi;
        [FieldOffset(8)] public KEYBDINPUT ki;
    }

    private const uint INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    /// <summary>给自己注入的事件打标记，钩子看到这个值就跳过，避免自激。</summary>
    public static readonly IntPtr InjectedTag = new(0x50454E50); // "PENP"

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    private static uint KeyEvent(ushort vk, bool up, IntPtr tag)
    {
        var inp = new INPUT[1];
        inp[0].type = INPUT_KEYBOARD;
        inp[0].ki.wVk = vk;
        inp[0].ki.dwFlags = up ? KEYEVENTF_KEYUP : 0;
        inp[0].ki.dwExtraInfo = tag;
        return SendInput(1, inp, Marshal.SizeOf<INPUT>());
    }

    public static uint LastInserted;

    public static uint SendKey(int vk, bool up)
        => KeyEvent((ushort)vk, up, InjectedTag);

    public static uint SendChord(KeyChord chord)
    {
        uint n = 0;
        if (chord.Ctrl) n += KeyEvent(Keys.VK_CONTROL, false, InjectedTag);
        if (chord.Alt) n += KeyEvent(Keys.VK_MENU, false, InjectedTag);
        if (chord.Shift) n += KeyEvent(Keys.VK_SHIFT, false, InjectedTag);
        if (chord.Win) n += KeyEvent(Keys.VK_LWIN, false, InjectedTag);

        n += KeyEvent((ushort)chord.Vk, false, InjectedTag);
        n += KeyEvent((ushort)chord.Vk, true, InjectedTag);

        if (chord.Win) n += KeyEvent(Keys.VK_LWIN, true, InjectedTag);
        if (chord.Shift) n += KeyEvent(Keys.VK_SHIFT, true, InjectedTag);
        if (chord.Alt) n += KeyEvent(Keys.VK_MENU, true, InjectedTag);
        if (chord.Ctrl) n += KeyEvent(Keys.VK_CONTROL, true, InjectedTag);

        LastInserted = n;
        return n;
    }

    public static uint SendPlain(int vk)
    {
        uint n = KeyEvent((ushort)vk, false, InjectedTag);
        n += KeyEvent((ushort)vk, true, InjectedTag);
        LastInserted = n;
        return n;
    }
}

/// <summary>低级键盘钩子。返回 true 表示吞掉该按键。</summary>
internal sealed class KeyboardHook : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint threadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? name);

    private IntPtr _hook;
    private HookProc? _proc;

    /// <summary>(vk, isDown) -> swallow</summary>
    public Func<int, bool, bool>? OnKey;

    public bool Install()
    {
        _proc = Callback;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
        return _hook != IntPtr.Zero;
    }

    private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var info = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            if (info.dwExtraInfo != Native.InjectedTag)
            {
                int msg = (int)wParam;
                bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
                bool up = msg == WM_KEYUP || msg == WM_SYSKEYUP;
                if ((down || up) && OnKey is not null)
                {
                    try
                    {
                        if (OnKey((int)info.vkCode, down)) return (IntPtr)1;
                    }
                    catch (Exception ex)
                    {
                        Log.Error("键盘钩子回调异常", ex);
                    }
                }
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }
}
