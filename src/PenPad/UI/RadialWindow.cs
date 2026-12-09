using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PenPad.Core;

namespace PenPad.UI;

/// <summary>透明、置顶、永不抢焦点的圆盘窗口。只负责显示/定位，状态在控制器。</summary>
internal sealed class RadialWindow : Window
{
    private readonly RadialView _view = new();
    private readonly DispatcherTimer _anim;
    private readonly DispatcherTimer _breath;
    private readonly DispatcherTimer _reposition;
    private DateTime _animStart;
    private int _openMs = 180;
    private int _anchorX;
    private int _anchorY;
    private bool _prewarmed;

    public RadialView View => _view;

    /// <summary>点击扇区（1-based）或中心（0）；-1 表示点在圆盘外。</summary>
    public event Action<int>? SectorClicked;

    public RadialWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        ShowActivated = false;
        Focusable = false;
        IsHitTestVisible = true;
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        // 显式指定光标：浮层盖在指针上时，WPF 窗口不会沿用下面窗口的光标，
        // 留着上一次的「↔」双箭头会让人以为切错了工具。
        Cursor = System.Windows.Input.Cursors.Arrow;
        Content = _view;
        _view.Cursor = System.Windows.Input.Cursors.Arrow;
        _view.IsHitTestVisible = true;
        _view.MouseLeftButtonDown += (_, e) =>
        {
            var p = e.GetPosition(_view);
            int hit = _view.HitTestLocal(p.X, p.Y);
            if (hit >= 0) SectorClicked?.Invoke(hit);
        };

        _anim = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16),
        };
        _anim.Tick += (_, _) => AnimTick();

        _breath = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(33),
        };
        _breath.Tick += (_, _) => _view.TickBreath(0.033);

        _reposition = new DispatcherTimer(DispatcherPriority.Loaded)
        {
            Interval = TimeSpan.FromMilliseconds(60),
        };
        _reposition.Tick += (_, _) =>
        {
            _reposition.Stop();
            if (IsVisible) PositionTo(_anchorX, _anchorY);
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        int ex = Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE);
        Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE,
            ex | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
        Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
    }

    public void UpdateSize(MenuOptions options)
    {
        double size = 2 * (options.OuterRadius + 56);
        if (Math.Abs(Width - size) > 0.5 || Math.Abs(Height - size) > 0.5)
        {
            Width = size;
            Height = size;
            _view.Width = size;
            _view.Height = size;
        }
    }

    public void Prewarm()
    {
        if (_prewarmed) return;
        _prewarmed = true;
        try
        {
            Left = -20000;
            Top = -20000;
            Opacity = 0;
            Show();
            Hide();
            Opacity = 1;
            Log.Write("radial: prewarmed");
        }
        catch (Exception ex)
        {
            Log.Error("radial: prewarm 失败", ex);
        }
    }

    /// <summary>在屏幕像素坐标处打开；返回实际中心（贴边时会被夹住）。</summary>
    public (int cx, int cy) ShowAt(int x, int y, MenuOptions options)
    {
        _anchorX = x;
        _anchorY = y;
        UpdateSize(options);
        if (!IsVisible) Show();
        else Native.SetWindowPos(new WindowInteropHelper(this).Handle, Native.HWND_TOPMOST,
            0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
        UpdateLayout();

        var result = PositionTo(x, y);
        _reposition.Stop();
        _reposition.Start();
        _openMs = Math.Clamp(options.OpenMs, 60, 400);
        BeginAnimation(OpacityProperty, null);
        Opacity = 0;
        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Math.Min(150, _openMs)))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        BeginAnimation(OpacityProperty, fadeIn);
        _animStart = DateTime.UtcNow;
        _view.SetOpenProgress(0);
        _anim.Start();
        _breath.Start();
        return result;
    }

    public (int cx, int cy) PositionTo(int x, int y)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return (x, y);
        if (!Native.GetWindowRect(hwnd, out var rect)) return (x, y);
        int w = rect.Width, h = rect.Height;
        if (w <= 0 || h <= 0) return (x, y);

        int left = x - w / 2;
        int top = y - h / 2;
        try
        {
            var wa = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(x, y)).WorkingArea;
            if (left < wa.Left) left = wa.Left;
            if (top < wa.Top) top = wa.Top;
            if (left + w > wa.Right) left = wa.Right - w;
            if (top + h > wa.Bottom) top = wa.Bottom - h;
        }
        catch { }

        Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, left, top, 0, 0,
            Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);

        // 以 SetWindowPos 之后实际生效的矩形为准；第一次 Show 时 WPF 可能还没完成布局。
        if (Native.GetWindowRect(hwnd, out var actual))
        {
            Log.Write($"radial pos target=({x},{y}) rect={w}x{h}@({rect.Left},{rect.Top}) " +
                      $"-> {actual.Width}x{actual.Height}@({actual.Left},{actual.Top}) dpi={Native.DpiScale(hwnd):0.##}");
            return (actual.Left + actual.Width / 2, actual.Top + actual.Height / 2);
        }
        return (left + w / 2, top + h / 2);
    }

    public void HideOverlay(bool immediate = false)
    {
        _anim.Stop();
        _breath.Stop();
        _reposition.Stop();
        if (!IsVisible) return;

        if (immediate)
        {
            // 选完笔要马上把窗口让开：浮层还盖着指针时，
            // Xournal++ 换上的新工具光标是看不见的，关掉后也不会自己刷新。
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
            Hide();
            return;
        }

        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(110))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn },
        };
        fade.Completed += (_, _) =>
        {
            Hide();
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
        };
        BeginAnimation(OpacityProperty, fade);
    }

    private void AnimTick()
    {
        double ms = (DateTime.UtcNow - _animStart).TotalMilliseconds;
        double p = Math.Clamp(ms / _openMs, 0, 1);
        _view.SetOpenProgress(1 - Math.Pow(1 - p, 3));
        if (p >= 1) _anim.Stop();
    }

    public int HitTestScreen(int x, int y)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !Native.GetWindowRect(hwnd, out var rect)) return 0;
        double dpi = Native.DpiScale(hwnd);
        if (dpi <= 0) dpi = 1;
        double lx = (x - rect.Left) / dpi;
        double ly = (y - rect.Top) / dpi;
        return _view.HitTestLocal(lx, ly);
    }
}
