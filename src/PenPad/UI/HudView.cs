using System.Globalization;
using System.Windows;
using System.Windows.Media;
using PenPad.Core;

namespace PenPad.UI;

internal sealed class HudView : FrameworkElement
{
    private string _label = "";
    private string _sub = "";
    private Color _color = Colors.White;
    private double _progress = 1;

    public void SetData(string label, string sub, Color color)
    {
        _label = label;
        _sub = sub;
        _color = color;
        _progress = 1;
        InvalidateVisual();
    }

    public void SetProgress(double progress)
    {
        _progress = Math.Clamp(progress, 0, 1);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 10 || h < 10) return;

        var rect = new Rect(5, 4, w - 10, h - 9);
        double r = 21;

        // 柔和投影
        for (int i = 3; i >= 1; i--)
        {
            dc.DrawRoundedRectangle(
                new SolidColorBrush(Color.FromArgb((byte)(0x10 + i * 4), 0, 0, 0)), null,
                new Rect(rect.X, rect.Y + i * 1.7, rect.Width, rect.Height), r, r);
        }

        // 玻璃底
        var bg = new LinearGradientBrush(
            Color.FromArgb(0xFA, 0x1C, 0x1C, 0x1E),
            Color.FromArgb(0xFA, 0x0E, 0x0E, 0x10),
            new Point(0, 0), new Point(0, 1));
        bg.Freeze();
        dc.DrawRoundedRectangle(bg, new Pen(new SolidColorBrush(Color.FromArgb(0x3A, 0xFF, 0xFF, 0xFF)), 1),
            rect, r, r);

        // 顶部一条很细的暖色高光，像玻璃边缘的反光。
        dc.DrawRoundedRectangle(new LinearGradientBrush(
            Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF),
            new Point(0, 0), new Point(0, 1)), null,
            new Rect(rect.X + 14, rect.Y + 1, rect.Width - 28, 12), 6, 6);

        // 左侧色点：三层光晕，颜色即当前笔色。
        var center = new Point(rect.X + 36, rect.Y + rect.Height / 2 - 1);
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x22, _color.R, _color.G, _color.B)), null,
            center, 22, 22);
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x30, _color.R, _color.G, _color.B)), null,
            center, 17, 17);
        dc.DrawEllipse(new SolidColorBrush(_color), new Pen(new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF)), 1),
            center, 12.5, 12.5);
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)), null,
            new Point(center.X - 3.5, center.Y - 4), 4.2, 4.2);

        // 文本
        double x = rect.X + 66;
        var title = Text(_label, 18, Theme.TextBrush, Theme.UiBold, rect.Width - 92);
        dc.DrawText(title, new Point(x, rect.Y + 13));
        var sub = Text(_sub, 11.5, Theme.TextDimBrush, Theme.Ui, rect.Width - 92);
        dc.DrawText(sub, new Point(x, rect.Y + 43));

        // 底部生命线：颜色渐变到透明，随 HUD 剩余时间收缩。
        double lineW = Math.Max(0, (rect.Width - 42) * _progress);
        if (lineW > 1)
        {
            var line = new LinearGradientBrush(
                Color.FromArgb(0xE6, _color.R, _color.G, _color.B),
                Color.FromArgb(0x18, _color.R, _color.G, _color.B),
                new Point(0, 0), new Point(1, 0));
            line.Freeze();
            dc.DrawRoundedRectangle(line, null,
                new Rect(rect.X + 21, rect.Bottom - 8, lineW, 2.2), 1.1, 1.1);
        }
    }

    private FormattedText Text(string text, double size, Brush brush, Typeface face, double width)
        => new(text ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            face, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxTextWidth = width,
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
        };
}
