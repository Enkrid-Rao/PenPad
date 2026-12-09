using System.Runtime.InteropServices;

namespace PenPad.Core;

/// <summary>
/// 光标修复：浮层盖住指针的那一小段时间里，Xournal++ 设置的新工具光标看不见；
/// 浮层关掉后 Windows 也不会主动补发 WM_SETCURSOR，于是光标会停在上一支笔的形状上
/// （典型表现：切完笔先出现「↔」双箭头，要落笔一次才恢复）。
/// 这里给指针下的窗口补一次 WM_SETCURSOR，让 Xournal++ 立刻按当前工具重设光标。
/// 只发消息、不移动指针，不会产生假笔迹。
/// </summary>
internal static class CursorFix
{
    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT p);

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(POINT p);

    [DllImport("user32.dll")]
    private static extern bool PostMessageW(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    private const int WM_SETCURSOR = 0x0020;
    private const int WM_MOUSEMOVE = 0x0200;
    private const int HTCLIENT = 1;

    public static void RefreshUnderPointer()
    {
        try
        {
            if (!GetCursorPos(out var p)) return;
            var hwnd = WindowFromPoint(p);
            if (hwnd == IntPtr.Zero) return;
            var lParam = (IntPtr)((WM_MOUSEMOVE << 16) | HTCLIENT);
            PostMessageW(hwnd, WM_SETCURSOR, hwnd, lParam);
        }
        catch
        {
            // 纯尽力而为，失败不影响换笔。
        }
    }
}
