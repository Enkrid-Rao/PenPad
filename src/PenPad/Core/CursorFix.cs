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
    private static extern bool SetCursorPos(int x, int y);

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

    public static void RefreshUnderPointer()
    {
        try
        {
            if (!GetCursorPos(out var p)) return;
            var hwnd = WindowFromPoint(p);
            if (hwnd == IntPtr.Zero) return;
            PostSetCursor(hwnd);
        }
        catch
        {
            // 纯尽力而为，失败不影响换笔。
        }
    }

    /// <summary>
    /// 笔悬停时如果光标还停在窗口缩放边框上（「↔」），而笔其实已经在画布中间了，
    /// 就把光标挪回笔尖：Windows 会在新位置重跑命中测试，Xournal++ 随即把笔尖光标设回来。
    /// 只在「光标是缩放箭头 + 笔离光标很远」时动手，正常使用完全无感。
    /// </summary>
    public static bool TryRecoverResizeCursor(int penX, int penY, int maxDistancePx)
    {
        try
        {
            var ci = new CURSORINFO { cbSize = Marshal.SizeOf<CURSORINFO>() };
            if (!GetCursorInfo(ref ci)) return false;
            if (!IsResizeCursor(ci.hCursor)) return false;
            long dx = ci.x - penX, dy = ci.y - penY;
            if (dx * dx + dy * dy <= (long)maxDistancePx * maxDistancePx) return false;
            return SetCursorPos(penX, penY);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>当前是不是窗口缩放边框的箭头（只读，不改光标）。</summary>
    public static bool IsResizeCursorNow()
    {
        try
        {
            var ci = new CURSORINFO { cbSize = Marshal.SizeOf<CURSORINFO>() };
            return GetCursorInfo(ref ci) && IsResizeCursor(ci.hCursor);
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
