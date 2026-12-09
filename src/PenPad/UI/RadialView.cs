using System.Globalization;
using System.Windows;
using System.Windows.Media;
using PenPad.Core;

namespace PenPad.UI;

/// <summary>
/// 圆盘绘制层。所有几何在预设/尺寸变化时预构建，高亮只触发 InvalidateVisual，
/// 不重建 WPF 控件树，因此打开和高亮都很轻。
/// </summary>
internal sealed class RadialView : FrameworkElement
{
    private sealed class SectorShape
    {
        public StreamGeometry Geometry = null!;
        public double MidDeg;
    }

    private readonly List<SectorShape> _shapes = new();
    private IReadOnlyList<Preset> _presets = Array.Empty<Preset>();
    private MenuOptions _options = new();
    private int _highlight;
    private DateTime _highlightAt = DateTime.MinValue;
    private double _dwell;
    private double _open = 1.0;
    private double _breath;
    private string _centerLabel = "笔盘";
    private string _centerSub = "移动笔选择 · 停住应用";
    private string _activeId = "";

    public int Count => _presets.Count;
    public MenuOptions Options => _options;

    public void SetPresets(IReadOnlyList<Preset> presets, MenuOptions options)
    {
        _presets = presets;
        _options = options;
        Rebuild();
        InvalidateVisual();
    }

    public void SetHighlight(int index, double dwellProgress)
    {
        bool changed = index != _highlight || Math.Abs(dwellProgress - _dwell) > 0.004;
        if (!changed) return;
        if (index != _highlight) _highlightAt = DateTime.UtcNow;
        _highlight = index;
        _dwell = Math.Clamp(dwellProgress, 0, 1);
        InvalidateVisual();
    }

    /// <summary>由 30fps 呼吸计时器调用，只做视觉脉冲，不影响状态。</summary>
    public void TickBreath(double seconds)
    {
        _breath += seconds;
        InvalidateVisual();
    }

    public void SetOpenProgress(double p)
    {
        _open = Math.Clamp(p, 0, 1);
        InvalidateVisual();
    }

    public void SetCenter(string label, string sub)
    {
        _centerLabel = label;
        _centerSub = sub;
        InvalidateVisual();
    }

    public void SetActivePreset(string id)
    {
        if (_activeId == id) return;
        _activeId = id;
        InvalidateVisual();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        Rebuild();
    }

    private double ViewWidth => ActualWidth > 1 ? ActualWidth : (Width > 1 ? Width : 0);
    private double ViewHeight => ActualHeight > 1 ? ActualHeight : (Height > 1 ? Height : 0);

    private void Rebuild()
    {
        _shapes.Clear();
        if (ViewWidth <= 1 || ViewHeight <= 1 || _presets.Count == 0) return;

        double cx = ViewWidth / 2;
        double cy = ViewHeight / 2;
        double r0 = _options.InnerRadius;
        double r1 = _options.OuterRadius;
        double gap = Math.Min(_options.GapDeg, 360.0 / _presets.Count * 0.35);
        double span = 360.0 / _presets.Count;

        for (int i = 0; i < _presets.Count; i++)
        {
            double a0 = i * span + gap / 2;
            double a1 = (i + 1) * span - gap / 2;
            _shapes.Add(new SectorShape
            {
                Geometry = BuildSector(cx, cy, r0, r1, a0, a1),
                MidDeg = (a0 + a1) / 2,
            });
        }
    }

    private static StreamGeometry BuildSector(double cx, double cy, double r0, double r1, double a0, double a1)
    {
        var p0 = PointOn(cx, cy, r1, a0);
        var p1 = PointOn(cx, cy, r1, a1);
        var q1 = PointOn(cx, cy, r0, a1);
        var q0 = PointOn(cx, cy, r0, a0);
        bool large = Math.Abs(a1 - a0) > 180;

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(p0, true, true);
            ctx.ArcTo(p1, new Size(r1, r1), 0, large, SweepDirection.Clockwise, true, false);
            ctx.LineTo(q1, true, false);
            ctx.ArcTo(q0, new Size(r0, r0), 0, large, SweepDirection.Counterclockwise, true, false);
        }
        geo.Freeze();
        return geo;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (_presets.Count == 0) return;
        if (_shapes.Count != _presets.Count) Rebuild();
        if (_shapes.Count != _presets.Count) return;

        double cx = ViewWidth / 2;
        double cy = ViewHeight / 2;
        double r0 = _options.InnerRadius;
        double r1 = _options.OuterRadius;
        double ease = EaseOutBack(_open);
        double opacity = Math.Min(1, _open);
        var accent = Theme.ParseColor(_options.Accent, Theme.Accent);

        dc.PushOpacity(0.1 + 0.9 * opacity);
        dc.PushTransform(new ScaleTransform(0.94 + 0.06 * ease, 0.94 + 0.06 * ease, cx, cy));

        // 柔和外阴影：一个径向渐变环，比多个同心圆更平滑。
        var shadow = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.5, 0.5),
            Center = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5,
        };
        shadow.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 0.58));
        shadow.GradientStops.Add(new GradientStop(Color.FromArgb(0x3A, 0, 0, 0), 0.83));
        shadow.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 1.0));
        shadow.Freeze();
        dc.DrawEllipse(shadow, null, new Point(cx, cy + 4), r1 + 36, r1 + 36);

        // 冷色环境光，给纯黑背景一点空气感。
        var ambient = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.5, 0.5),
            Center = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5,
        };
        ambient.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, accent.R, accent.G, accent.B), 0.35));
        ambient.GradientStops.Add(new GradientStop(Color.FromArgb(0x14, accent.R, accent.G, accent.B), 0.72));
        ambient.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, accent.R, accent.G, accent.B), 1.0));
        ambient.Freeze();
        dc.DrawEllipse(ambient, null, new Point(cx, cy), r1 + 52, r1 + 52);

        // 底盘
        var discBrush = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.42, 0.36),
            Center = new Point(0.5, 0.5),
            RadiusX = 0.55,
            RadiusY = 0.55,
        };
        discBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xF6, 0x22, 0x22, 0x25), 0));
        discBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xF2, 0x10, 0x10, 0x12), 0.72));
        discBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xF2, 0x08, 0x08, 0x0A), 1));
        discBrush.Freeze();
        dc.DrawEllipse(discBrush, new Pen(new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)), 1),
            new Point(cx, cy), r1 + 2, r1 + 2);

        // 外圈呼吸环 + 刻度
        double pulse = 0.5 + 0.5 * Math.Sin(_breath * 1.7);
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(0x22 + 0x18 * pulse), accent.R, accent.G, accent.B)), 1),
            new Point(cx, cy), r1 + 6 + pulse * 1.4, r1 + 6 + pulse * 1.4);
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(0x12, accent.R, accent.G, accent.B)), 0.8),
            new Point(cx, cy), r1 + 17, r1 + 17);
        double span = 360.0 / _shapes.Count;
        for (int i = 0; i < _shapes.Count; i++)
        {
            double a = i * span - 90;
            var p0 = PointOn(cx, cy, r1 + 9, a);
            var p1 = PointOn(cx, cy, r1 + 14, a);
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), 1), p0, p1);
        }

        // 扇区：选中用暖纸面，未选中用低对比玻璃；先画选中阴影，避免被后画的扇区盖住。
        bool hasSelection = _highlight > 0 && _highlight <= _shapes.Count;
        if (hasSelection)
        {
            var selected = _shapes[_highlight - 1];
            dc.PushTransform(new TranslateTransform(0, 2.5));
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0)), null, selected.Geometry);
            dc.Pop();
        }

        var now = DateTime.UtcNow;
        double glow = _highlight > 0
            ? Math.Clamp((now - _highlightAt).TotalMilliseconds / 90.0, 0, 1)
            : 0;
        for (int i = 0; i < _shapes.Count; i++)
        {
            bool on = (i + 1) == _highlight;
            var shape = _shapes[i];
            var preset = _presets[i];

            Brush fill = on ? Theme.PaperBrush : Theme.GlassBrush;
            Pen stroke = on
                ? new Pen(new SolidColorBrush(Color.FromArgb(0xD8, accent.R, accent.G, accent.B)), 1.1)
                : new Pen(new SolidColorBrush(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF)), 0.8);
            dc.DrawGeometry(fill, stroke, shape.Geometry);

            // 选中扇区：内侧的冷色光晕 + 外缘一圈很淡的强调色，形成“墨滴被纸吸住”的层次。
            if (on)
            {
                dc.PushClip(shape.Geometry);
                var bloom = new RadialGradientBrush
                {
                    GradientOrigin = new Point(0.5, 0.5),
                    Center = new Point(0.5, 0.5),
                    RadiusX = 0.5,
                    RadiusY = 0.5,
                };
                bloom.GradientStops.Add(new GradientStop(
                    Color.FromArgb((byte)(0x2E * glow), accent.R, accent.G, accent.B), 0));
                bloom.GradientStops.Add(new GradientStop(
                    Color.FromArgb(0x00, accent.R, accent.G, accent.B), 0.78));
                bloom.Freeze();
                dc.DrawRectangle(bloom, null, new Rect(0, 0, ViewWidth, ViewHeight));
                dc.Pop();

                dc.DrawGeometry(null, new Pen(new SolidColorBrush(
                    Color.FromArgb(0x34, 0xFF, 0xFF, 0xFF)), 0.8), shape.Geometry);
            }

            bool showLabel = _options.TextMode switch
            {
                "always" => true,
                "hover" => on,
                _ => false,
            };
            double labelAlpha = 1;
            if (on && _options.TextDelayMs > 0)
            {
                double wait = (now - _highlightAt).TotalMilliseconds - _options.TextDelayMs;
                labelAlpha = Math.Clamp(wait / 90.0, 0, 1);
            }
            DrawSectorContent(dc, preset, cx, cy, shape.MidDeg, on, showLabel, labelAlpha);
        }

        // 内盘
        var innerBrush = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.5, 0.4),
            Center = new Point(0.5, 0.5),
            RadiusX = 0.7,
            RadiusY = 0.7,
        };
        innerBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xFA, 0x1C, 0x1C, 0x1F), 0));
        innerBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xFA, 0x08, 0x08, 0x0A), 1));
        innerBrush.Freeze();
        dc.DrawEllipse(innerBrush, new Pen(new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), 1),
            new Point(cx, cy), r0 - 3, r0 - 3);
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(0x22, accent.R, accent.G, accent.B)), 0.8),
            new Point(cx, cy), r0 - 13, r0 - 13);

        // 中心：初始只留一个很小的呼吸点；高亮后才显示当前笔信息。
        if (string.IsNullOrEmpty(_centerLabel))
        {
            double pulse2 = 0.5 + 0.5 * Math.Sin(_breath * 1.5);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(0x24 + 0x20 * pulse2), accent.R, accent.G, accent.B)),
                null, new Point(cx, cy), 15 + pulse2 * 2, 15 + pulse2 * 2);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0xEE, accent.R, accent.G, accent.B)), null,
                new Point(cx, cy), 4.2, 4.2);
        }
        else
        {
            var title = MakeText(_centerLabel, _highlight > 0 ? 17 : 15.5, Theme.TextBrush,
                _highlight > 0 ? Theme.UiBold : Theme.UiMedium, r0 * 2 - 18);
            DrawCentered(dc, title, cx, cy - (string.IsNullOrEmpty(_centerSub) ? 0 : 6));
        }

        if (!string.IsNullOrEmpty(_centerSub))
        {
            var sub = MakeText(_centerSub, 10, Theme.TextDimBrush, Theme.Ui, r0 * 2 - 14);
            DrawCentered(dc, sub, cx, cy + 14);
        }

        // 停留进度环
        if (_highlight > 0 && _dwell > 0.01)
        {
            double rr = r0 - 9;
            var start = PointOn(cx, cy, rr, -90);
            var end = PointOn(cx, cy, rr, -90 + 359.4 * _dwell);
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(start, false, false);
                ctx.ArcTo(end, new Size(rr, rr), 0, _dwell > 0.5, SweepDirection.Clockwise, true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(0xF2, accent.R, accent.G, accent.B)),
                3.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, geo);
        }
        else if (_highlight == 0)
        {
            dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(0x42, accent.R, accent.G, accent.B)), 1),
                new Point(cx, cy), r0 - 9, r0 - 9);
        }

        dc.Pop();
        dc.Pop();
    }

    private void DrawSectorContent(DrawingContext dc, Preset p, double cx, double cy, double midDeg,
        bool on, bool showLabel, double labelAlpha)
    {
        double r1 = _options.OuterRadius;
        double r0 = _options.InnerRadius;
        double previewR = r1 - 32;
        double labelR = r1 - 58;
        double badgeR = r0 + 17;

        var pt = PointOn(cx, cy, previewR, midDeg);
        var color = p.MediaColor;

        if (p.Tool is "pen" or "highlighter")
        {
            double w = PenWidth(p.Size, p.Tool == "highlighter");
            byte alpha = p.Tool == "highlighter" ? (byte)0x96 : (byte)0xFF;
            var strokeBrush = new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
            if (p.Tool == "pen")
            {
                double lum = (0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B) / 255.0;
                if (lum < 0.18)
                    dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), w + 2.4),
                        new Point(pt.X - 25, pt.Y), new Point(pt.X + 25, pt.Y));
                else if (on && lum > 0.78)
                    dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(0x34, 0x08, 0x0A, 0x0F)), w + 2.2),
                        new Point(pt.X - 25, pt.Y), new Point(pt.X + 25, pt.Y));
            }
            var pen = new Pen(strokeBrush, w)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
            };
            // 选中的白色扇区上，深色笔迹也保持可见；浅色笔迹加一圈细描边。
            dc.DrawLine(pen, new Point(pt.X - 25, pt.Y), new Point(pt.X + 25, pt.Y));
        }
        else if (p.Tool == "eraser")
        {
            dc.PushTransform(new RotateTransform(-18, pt.X, pt.Y));
            var body = new SolidColorBrush(Color.FromArgb(0xFF, 0xF2, 0xF5, 0xFA));
            var edge = new Pen(new SolidColorBrush(Color.FromArgb(0x66, 0x00, 0x00, 0x00)), 1);
            dc.DrawRoundedRectangle(body, edge, new Rect(pt.X - 15, pt.Y - 9, 30, 18), 4, 4);
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0x8A, 0x80)), null,
                new Rect(pt.X - 15, pt.Y + 2, 30, 7));
            dc.Pop();
        }
        else if (p.Tool == "hand")
        {
            DrawHand(dc, pt.X, pt.Y, on);
        }
        else if (p.Tool is "selectRegion" or "selectRect" or "selectObject")
        {
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(0xEE, color.R, color.G, color.B)), 1.7)
            {
                DashStyle = new DashStyle(new double[] { 3.2, 2.2 }, 0),
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
            };
            dc.DrawEllipse(null, pen, new Point(pt.X, pt.Y), 14, 11);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0xFF, color.R, color.G, color.B)), null,
                new Point(pt.X + 10, pt.Y + 8), 2.3, 2.3);
        }
        else if (p.Tool is "laser" or "laserPointerPen" or "laserPointerHighlighter")
        {
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0x40, 0x40)), null,
                new Point(pt.X - 8, pt.Y + 5), 9, 9);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0x4D, 0x4D)), null,
                new Point(pt.X - 8, pt.Y + 5), 3.4, 3.4);
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(0xAA, 0xFF, 0x6B, 0x6B)), 1.4),
                new Point(pt.X - 5, pt.Y + 2), new Point(pt.X + 15, pt.Y - 10));
        }
        else if (p.Tool == "drawLine")
        {
            // 横虚线：一条水平虚线（Xournal++ 的直线绘图类型 + 虚线线型）。
            Brush ink = on
                ? new SolidColorBrush(Color.FromArgb(0xEE, 0x10, 0x13, 0x18))
                : new SolidColorBrush(Color.FromArgb(0xEE, color.R, color.G, color.B));
            var dashPen = new Pen(ink, 2.0)
            {
                DashStyle = new DashStyle(new double[] { 2.6, 2.0 }, 0),
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
            };
            dc.DrawLine(dashPen, new Point(pt.X - 25, pt.Y), new Point(pt.X + 25, pt.Y));
            var capPen = new Pen(ink, 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawLine(capPen, new Point(pt.X - 25, pt.Y - 5), new Point(pt.X - 25, pt.Y + 5));
            dc.DrawLine(capPen, new Point(pt.X + 25, pt.Y - 5), new Point(pt.X + 25, pt.Y + 5));
        }
        else if (p.Tool == "verticalSpace")
        {
            // 插入空间：上下两条“内容”线，中间双向箭头表示把内容撑开。
            // 高亮扇区是白底，浅色预设会看不清，所以高亮时改用深色墨。
            Brush ink = on
                ? new SolidColorBrush(Color.FromArgb(0xEE, 0x10, 0x13, 0x18))
                : new SolidColorBrush(Color.FromArgb(0xEE, color.R, color.G, color.B));
            var barPen = new Pen(ink, 2.0) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawLine(barPen, new Point(pt.X - 11, pt.Y - 10.5), new Point(pt.X + 11, pt.Y - 10.5));
            dc.DrawLine(barPen, new Point(pt.X - 11, pt.Y + 10.5), new Point(pt.X + 11, pt.Y + 10.5));

            var arrowPen = new Pen(ink, 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawLine(arrowPen, new Point(pt.X, pt.Y - 5.5), new Point(pt.X, pt.Y + 5.5));
            dc.DrawLine(arrowPen, new Point(pt.X - 3.4, pt.Y - 2.4), new Point(pt.X, pt.Y - 6));
            dc.DrawLine(arrowPen, new Point(pt.X + 3.4, pt.Y - 2.4), new Point(pt.X, pt.Y - 6));
            dc.DrawLine(arrowPen, new Point(pt.X - 3.4, pt.Y + 2.4), new Point(pt.X, pt.Y + 6));
            dc.DrawLine(arrowPen, new Point(pt.X + 3.4, pt.Y + 2.4), new Point(pt.X, pt.Y + 6));
        }
        else
        {
            var ft = MakeText(ToolShort(p.Tool), 15, new SolidColorBrush(Color.FromArgb(0xEE, color.R, color.G, color.B)),
                Theme.UiBold, 40);
            DrawCentered(dc, ft, pt.X, pt.Y);
        }

        // 标签（默认只在当前高亮处出现，避免初始满屏文字）
        if (showLabel && labelAlpha > 0.01)
        {
            string displayLabel = _presets.Count > 8 ? p.Label.Replace(" ", "") : p.Label;
            byte alpha = (byte)Math.Round(255 * labelAlpha);
            Brush labelBrush = on
                ? new SolidColorBrush(Color.FromArgb(alpha, 0x10, 0x13, 0x18))
                : new SolidColorBrush(Color.FromArgb(alpha, 0xE6, 0xF0, 0xFA));
            var label = MakeText(displayLabel, _presets.Count > 10 ? 11.6 : 12.4, labelBrush,
                on ? Theme.UiBold : Theme.UiMedium, _presets.Count > 10 ? 58 : 76);
            var lp = PointOn(cx, cy, labelR, midDeg);
            DrawCentered(dc, label, lp.X, lp.Y);

            string badge = BadgeText(p);
            if (!string.IsNullOrEmpty(badge))
            {
                var badgeBrush = on
                    ? new SolidColorBrush(Color.FromArgb((byte)(0x8A * labelAlpha), 0x10, 0x13, 0x18))
                    : new SolidColorBrush(Color.FromArgb((byte)(0xA0 * labelAlpha), 0x62, 0x70, 0x82));
                var ft = MakeText(badge, 9.5, badgeBrush, Theme.UiMedium, 52);
                var bp = PointOn(cx, cy, badgeR, midDeg);
                DrawCentered(dc, ft, bp.X, bp.Y);
            }
        }

        // 当前正在使用的预设：外缘一个小亮点
        if (!string.IsNullOrEmpty(_activeId) && string.Equals(_activeId, p.Id, StringComparison.OrdinalIgnoreCase))
        {
            var dot = PointOn(cx, cy, r1 - 5, midDeg);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0xF0, accentR(), accentG(), accentB())), null,
                dot, 3.1, 3.1);
        }
    }

    private byte accentR() => Theme.ParseColor(_options.Accent, Theme.Accent).R;
    private byte accentG() => Theme.ParseColor(_options.Accent, Theme.Accent).G;
    private byte accentB() => Theme.ParseColor(_options.Accent, Theme.Accent).B;

    private static void DrawHand(DrawingContext dc, double x, double y, bool on)
    {
        var fill = new SolidColorBrush(Color.FromArgb(0xEE, 0xE8, 0xEE, 0xF8));
        var edge = new Pen(new SolidColorBrush(Color.FromArgb(0x55, 0x00, 0x00, 0x00)), 0.8);
        // palm
        dc.DrawRoundedRectangle(fill, edge, new Rect(x - 8, y - 2, 17, 15), 5, 5);
        // fingers
        for (int i = 0; i < 4; i++)
        {
            double fx = x - 8.2 + i * 4.4;
            double h = 11 - Math.Abs(i - 1.4) * 1.1;
            dc.DrawRoundedRectangle(fill, edge, new Rect(fx, y - h, 3.5, h + 3), 1.8, 1.8);
        }
        // thumb
        dc.PushTransform(new RotateTransform(-38, x - 8, y + 3));
        dc.DrawRoundedRectangle(fill, edge, new Rect(x - 15, y + 1, 9, 4.2), 2, 2);
        dc.Pop();
    }

    private static string ToolShort(string tool) => tool switch
    {
        "text" => "T",
        "verticalSpace" => "插",
        _ => "?",
    };

    private static string BadgeText(Preset p)
    {
        // 笔的标签本身已经带「细/中/粗」，不再重复；荧光笔补一个粗细角标即可。
        if (p.Tool == "highlighter")
            return p.Size switch
            {
                "veryThin" => "极细",
                "thin" => "细",
                "medium" => "中",
                "thick" => "粗",
                "veryThick" => "极粗",
                _ => "",
            };
        return "";
    }

    private static double PenWidth(string size, bool highlighter)
    {
        double w = size switch
        {
            "veryThin" => 1.7,
            "thin" => 2.4,
            "medium" => 3.4,
            "thick" => 4.6,
            "veryThick" => 5.8,
            _ => 3.4,
        };
        return highlighter ? w * 2.6 : w;
    }

    private static double EaseOutCubic(double t) => 1 - Math.Pow(1 - t, 3);

    private static double EaseOutBack(double t)
    {
        const double c = 1.35;
        double x = t - 1;
        return 1 + (c + 1) * x * x * x + c * x * x;
    }

    private static Point PointOn(double cx, double cy, double r, double deg)
    {
        double rad = (deg - 90) * Math.PI / 180.0;
        return new Point(cx + r * Math.Cos(rad), cy + r * Math.Sin(rad));
    }

    private FormattedText MakeText(string text, double size, Brush brush, Typeface face, double maxWidth)
    {
        var ft = new FormattedText(
            text ?? "",
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            face,
            size,
            brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxTextWidth = maxWidth,
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Center,
        };
        return ft;
    }

    private static void DrawCentered(DrawingContext dc, FormattedText text, double x, double y)
        => dc.DrawText(text, new Point(x - text.MaxTextWidth / 2, y - text.Height / 2));

    /// <summary>局部坐标（DIP）命中哪一格；0 = 无效/内圈死区。</summary>
    public int HitTestLocal(double x, double y)
    {
        if (_shapes.Count == 0) return 0;
        double cx = ViewWidth / 2;
        double cy = ViewHeight / 2;
        double dx = x - cx;
        double dy = y - cy;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist < _options.InnerRadius - 2) return 0;
        if (dist > _options.OuterRadius + 24) return -1;

        double deg = Math.Atan2(dy, dx) * 180.0 / Math.PI + 90.0;
        while (deg < 0) deg += 360;
        while (deg >= 360) deg -= 360;

        double span = 360.0 / _shapes.Count;
        int idx = (int)(deg / span) + 1;
        return Math.Clamp(idx, 1, _shapes.Count);
    }

    public double OuterRadius => _options.OuterRadius;
    public double InnerRadius => _options.InnerRadius;

    // 圆盘窗口需要接收点击；整块方形区域都算可命中，具体由 HitTestLocal 判定。
    protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
        => new PointHitTestResult(this, hitTestParameters.HitPoint);
}
