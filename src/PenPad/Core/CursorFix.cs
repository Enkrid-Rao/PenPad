using System.Runtime.InteropServices;
using System.Text;

namespace PenPad.Core;

/// <summary>
/// 光标修复。
///
/// 两件事：
/// 1. 浮层盖住指针时，Xournal++ 设置的新工具光标看不见；浮层关掉后 Windows 也不会补发
///    WM_SETCURSOR，光标会停在上一支笔的形状上。这里给指针下的窗口补一次 WM_SETCURSOR。
/// 2. 左右分屏时，两个窗口交界处是 Windows 的「窗口缩放边框」（约 10px），笔扫过就会变成
///    「↔」。用笔写字根本不需要这个边框光标，所以笔在板范围内、且当前光标是缩放箭头时，
///    持续把光标压回工具光标（同样靠补 WM_SETCURSOR，让 Xournal++ 重新设自己的笔尖光标）。
///
/// 只发消息 / 读光标状态，不移动指针，不会产生假笔迹。
/// </summary>
internal static class CursorFix
{
    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CURSORINFO
    {
        public int cbSize;
        public int flags;
        public IntPtr hCursor;
        public int x;
        public int y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT p);

    [DllImport("user32.dll")]
    private static extern bool GetCursorInfo(ref CURSORINFO ci);

    [DllImport("user32.dll")]
    private static extern IntPtr LoadCursorW(IntPtr hInstance, IntPtr name);

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(POINT p);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT r);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hWnd, StringBuilder s, int n);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder s, int n);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    [DllImport("user32.dll")]
    private static extern bool PostMessageW(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    private const int WM_SETCURSOR = 0x0020;
    private const int WM_MOUSEMOVE = 0x0200;
    private const int HTCLIENT = 1;

    private static readonly int[] SystemCursorIds =
        { 32512, 32513, 32514, 32515, 32516, 32642, 32643, 32644, 32645, 32646, 32648, 32649, 32650, 32651, 32671 };

    private static readonly string[] SystemCursorNames =
        { "ARROW", "IBEAM", "WAIT", "CROSS", "UPARROW", "SIZENWSE", "SIZENESW", "SIZEWE", "SIZENS", "SIZEALL", "NO", "HAND", "APPSTARTING", "HELP", "PINLOCATION" };

    /// <summary>窗口左右/上下缩放边框的系统光标（分屏交界处最常见）。</summary>
    private static bool IsResizeCursor(IntPtr handle)
        => handle == LoadCursorW(IntPtr.Zero, new IntPtr(32642))   // SIZENWSE
        || handle == LoadCursorW(IntPtr.Zero, new IntPtr(32643))   // SIZENESW
        || handle == LoadCursorW(IntPtr.Zero, new IntPtr(32644))   // SIZEWE
        || handle == LoadCursorW(IntPtr.Zero, new IntPtr(32645))   // SIZENS
        || handle == LoadCursorW(IntPtr.Zero, new IntPtr(32646));  // SIZEALL

    /// <summary>给指针下的窗口补一次 WM_SETCURSOR；可只对指定进程生效，避免干扰别的应用。</summary>
    public static void RefreshUnderPointer(string? processFilter = null)
    {
        try
        {
            if (!GetCursorPos(out var p)) return;
            var hwnd = WindowFromPoint(p);
            if (hwnd == IntPtr.Zero) return;
            if (!string.IsNullOrWhiteSpace(processFilter) && !ProcessMatches(hwnd, processFilter))
                return;
            PostSetCursor(hwnd);
        }
        catch
        {
            // 纯尽力而为，失败不影响换笔。
        }
    }

    /// <summary>当前系统光标是不是窗口缩放箭头（↔ / ↕ / 斜向 / 移动）。</summary>
    public static bool IsResizeCursorNow()
    {
        var ci = new CURSORINFO { cbSize = Marshal.SizeOf<CURSORINFO>() };
        if (!GetCursorInfo(ref ci)) return false;
        if (ci.flags == 0) return false; // 光标不可见时不用管
        return IsResizeCursor(ci.hCursor);
    }

    /// <summary>
    /// 如果指针下的窗口属于指定进程、且光标是缩放箭头，就补一次 WM_SETCURSOR 把工具光标压回去。
    /// 笔在板面上时用这个兜底：任何窗口显隐/焦点变化让 Windows 重新求值成 ↔，下一帧就会被纠正。
    /// </summary>
    public static bool RefreshIfResizeUnderPointer(string? processFilter)
    {
        try
        {
            if (!GetCursorPos(out var p)) return false;
            var hwnd = WindowFromPoint(p);
            if (hwnd == IntPtr.Zero) return false;
            if (!string.IsNullOrWhiteSpace(processFilter) && !ProcessMatches(hwnd, processFilter))
                return false;

            var ci = new CURSORINFO { cbSize = Marshal.SizeOf<CURSORINFO>() };
            if (!GetCursorInfo(ref ci) || ci.flags == 0) return false;
            if (!IsResizeCursor(ci.hCursor)) return false;

            PostSetCursor(hwnd);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool ProcessMatches(IntPtr hwnd, string processName)
    {
        if (GetWindowThreadProcessId(hwnd, out uint pid) == 0) return false;
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById((int)pid);
            string want = processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                ? processName : processName + ".exe";
            return string.Equals(p.ProcessName + ".exe", want, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static void PostSetCursor(IntPtr hwnd)
    {
        var lParam = (IntPtr)((WM_MOUSEMOVE << 16) | HTCLIENT);
        PostMessageW(hwnd, WM_SETCURSOR, hwnd, lParam);
    }

    /// <summary>一行日志：光标形状、指针位置、指针下的窗口、距离该窗口左右/上下边缘多少像素。</summary>
    public static string Describe()
    {
        try
        {
            var ci = new CURSORINFO { cbSize = Marshal.SizeOf<CURSORINFO>() };
            if (!GetCursorInfo(ref ci)) return "(no cursor info)";
            string name = CursorName(ci.hCursor) + (ci.flags == 0 ? "(hidden)" : "");
            var hwnd = WindowFromPoint(new POINT { X = ci.x, Y = ci.y });
            if (hwnd == IntPtr.Zero) return $"{name} at=({ci.x},{ci.y}) under=none";
            GetWindowThreadProcessId(hwnd, out uint pid);
            string proc;
            try { proc = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName; } catch { proc = "?"; }
            var cls = new StringBuilder(128);
            GetClassNameW(hwnd, cls, 128);
            var title = new StringBuilder(128);
            GetWindowTextW(hwnd, title, 128);
            string rectText = "";
            if (GetWindowRect(hwnd, out var r))
            {
                int edge = Math.Min(Math.Min(ci.x - r.Left, r.Right - ci.x),
                                    Math.Min(ci.y - r.Top, r.Bottom - ci.y));
                rectText = $" rect=({r.Left},{r.Top})-({r.Right},{r.Bottom}) edge={edge}px";
            }
            return $"{name} at=({ci.x},{ci.y}) under={proc}/{cls}{rectText} '{title}'";
        }
        catch (Exception ex)
        {
            return "(describe failed: " + ex.Message + ")";
        }
    }

    private static string CursorName(IntPtr handle)
    {
        for (int i = 0; i < SystemCursorIds.Length; i++)
            if (LoadCursorW(IntPtr.Zero, new IntPtr(SystemCursorIds[i])) == handle)
                return SystemCursorNames[i];
        return "CUSTOM(0x" + handle.ToInt64().ToString("X") + ")";
    }
}
