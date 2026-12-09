using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PenPad.Core;

namespace PenPad.UI;

/// <summary>换笔后在笔尖附近短暂显示的 HUD。</summary>
internal sealed class HudWindow : Window
{
    private readonly HudView _view = new();
    private readonly DispatcherTimer _timer;
    private DateTime _shownAt;
    private int _durationMs = 1100;

    public HudWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        ShowActivated = false;
        Focusable = false;
        IsHitTestVisible = false;
        Width = 340;
        Height = 84;
        Cursor = System.Windows.Input.Cursors.Arrow;
        Content = _view;
        _view.RenderTransformOrigin = new Point(0.5, 0.5);
        var tg = new TransformGroup();
        tg.Children.Add(new ScaleTransform(1, 1));
        tg.Children.Add(new TranslateTransform(0, 0));
        _view.RenderTransform = tg;

        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16),
        };
        _timer.Tick += (_, _) => Tick();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        int ex = Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE);
        // 提示条只负责看，不参与命中测试：鼠标/笔从它底下穿过时，
        // 光标仍然属于 Xournal++ 画布，不会因为它出现而停在旧光标上。
        Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE,
            ex | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TRANSPARENT);
    }

    public void ShowAt(int anchorX, int anchorY, string label, string sub, Color color, int durationMs, int offsetX, int offsetY)
    {
        _durationMs = Math.Clamp(durationMs, 400, 4000);
        _view.SetData(label, sub, color);
        _view.SetProgress(1);
        Opacity = 0;
        if (!IsVisible) Show();

        if (_view.RenderTransform is TransformGroup tg && tg.Children.Count == 2)
        {
            var scale = (ScaleTransform)tg.Children[0];
            var translate = (TranslateTransform)tg.Children[1];
            scale.ScaleX = scale.ScaleY = 0.94;
            translate.Y = 8;
            var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.28 };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,
                new System.Windows.Media.Animation.DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,
                new System.Windows.Media.Animation.DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
            translate.BeginAnimation(TranslateTransform.YProperty,
                new System.Windows.Media.Animation.DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(170)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero && Native.GetWindowRect(hwnd, out var rect))
        {
            int left = anchorX + offsetX;
            int top = anchorY + offsetY;
            try
            {
                var wa = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(anchorX, anchorY)).WorkingArea;
                if (left + rect.Width > wa.Right) left = anchorX - rect.Width - offsetX;
                if (top + rect.Height > wa.Bottom) top = anchorY - rect.Height - offsetY;
                if (left < wa.Left) left = wa.Left;
                if (top < wa.Top) top = wa.Top;
            }
            catch { }
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, left, top, 0, 0,
                Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
        }

        _shownAt = DateTime.UtcNow;
        _timer.Start();
    }

    public void HideNow()
    {
        _timer.Stop();
        if (IsVisible) Hide();
    }

    private void Tick()
    {
        double ms = (DateTime.UtcNow - _shownAt).TotalMilliseconds;
        double fadeIn = 120.0, fadeOut = 240.0;
        double target = 1;
        if (ms < fadeIn) target = ms / fadeIn;
        else if (ms > _durationMs) target = Math.Max(0, 1 - (ms - _durationMs) / fadeOut);

        Opacity = Math.Clamp(target, 0, 1);
        _view.SetProgress(Math.Clamp(1 - ms / _durationMs, 0, 1));
        if (ms > _durationMs + fadeOut)
        {
            _timer.Stop();
            Hide();
        }
    }
}
