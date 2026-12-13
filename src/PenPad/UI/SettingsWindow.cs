using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using PenPad.Core;

namespace PenPad.UI;

/// <summary>
/// 设置窗口 v3：
/// 左侧导航 + 右侧「表单 / 实时预览」两栏；窗口可缩放；
/// 所有改动先落在草稿（<see cref="_draft"/> + <see cref="_presets"/>），
/// 「保存并应用」才写回正式配置，「取消」直接丢弃草稿。
/// </summary>
internal sealed class SettingsWindow : Window
{
    private const string ProjectUrl = "https://github.com/Enkrid-Rao/PenPad";
    private const string DocsUrl = ProjectUrl + "/blob/main/docs/usage-guide.md";

    // 预设编辑里的可选值。配置里出现列表外的自定义值时，会补一个 chip 保留它，不会被悄悄改掉。
    private static readonly string[] KnownTools =
    {
        "pen", "highlighter", "drawLine", "eraser", "hand", "selectRegion", "selectRect",
        "selectObject", "text", "laser", "laserPointerPen", "laserPointerHighlighter", "verticalSpace",
    };
    private static readonly string[] KnownSizes = { "veryThin", "thin", "medium", "thick", "veryThick" };
    private static readonly string[] KnownStyles = { "plain", "dash", "dashDot", "dot", "none" };
    private static readonly string[] SwatchColors =
    {
        "111111", "D32F2F", "F57C00", "FFD60A", "2E7D32",
        "1565C0", "81D4FA", "7E57C2", "FF4081", "8D6E63", "9E9E9E", "FFFFFF",
    };

    private sealed class TriggerRow
    {
        public Grid Root = null!;
        public TextBox Key = null!;
        public TextBox Action = null!;
    }

    /// <summary>单选的胶囊组：工具 / 粗细 / 线型都用它，选中态自己维护。</summary>
    private sealed class ChipGroup
    {
        private readonly WrapPanel _panel = new() { Margin = new Thickness(0, 2, 0, 2) };
        private readonly List<(string Value, Button Button)> _chips = new();
        private readonly Func<string, string> _text;

        public string Value { get; private set; } = "";
        public event Action<string>? Changed;
        public UIElement Root => _panel;

        public ChipGroup(IEnumerable<string> values, string current, Func<string, string> text)
        {
            _text = text;
            foreach (var v in values) AddChip(v);
            Set(current);
        }

        private void AddChip(string v)
        {
            var b = new Button
            {
                Content = _text(v),
                Tag = v,
                Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(0, 0, 6, 6),
                FontSize = 11.5,
                BorderThickness = new Thickness(1),
                Template = FlatButtonTemplate(),
            };
            b.Click += (_, _) =>
            {
                if (string.Equals(Value, v, StringComparison.OrdinalIgnoreCase)) return;
                Set(v);
                Changed?.Invoke(v);
            };
            _chips.Add((v, b));
            _panel.Children.Add(b);
        }

        /// <summary>配置里的自定义值不在候选里时补一个 chip，原值不会被悄悄改掉。</summary>
        public void Set(string value)
        {
            if (!string.IsNullOrEmpty(value) &&
                !_chips.Any(c => string.Equals(c.Value, value, StringComparison.OrdinalIgnoreCase)))
                AddChip(value);

            Value = value;
            foreach (var (v, b) in _chips)
            {
                bool on = string.Equals(v, value, StringComparison.OrdinalIgnoreCase);
                b.Background = on
                    ? Theme.Brush(Theme.Accent, 0x40)
                    : new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF));
                b.BorderBrush = on
                    ? Theme.Brush(Theme.Accent, 0xAA)
                    : new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF));
                b.Foreground = on ? Theme.TextBrush : Theme.TextDimBrush;
                b.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }
    }

    private readonly AppConfig _cfg;
    private readonly AppConfig _draft;
    private readonly ObservableCollection<Preset> _presets;

    private readonly ListBox _presetList = new();
    private readonly RadialView _preview = new();
    private readonly TextBox _label = new();
    private readonly TextBox _color = new();
    private readonly TextBlock _colorHint = new();
    private readonly CheckBox _inCycle = new();
    private readonly CheckBox _enabled = new();
    private ChipGroup _toolChips = null!;
    private ChipGroup _sizeChips = null!;
    private ChipGroup _styleChips = null!;

    private readonly TextBox _target = new();
    private readonly UniformGrid _triggerPanel = new() { Columns = 2 };
    private readonly List<TriggerRow> _triggerRows = new();
    private readonly ContentControl _pageHost = new();
    private readonly TextBlock _status = new();
    private readonly List<Button> _navButtons = new();
    private readonly List<UIElement> _pages = new();
    private readonly Border _navIndicator = new();
    private Grid _sideGrid = null!;

    private readonly Slider _dwell = new();
    private readonly Slider _timeout = new();
    private readonly Slider _hudMs = new();
    private readonly Slider _openMs = new();
    private readonly Slider _textDelay = new();
    private readonly Slider _outerRadius = new();
    private readonly Slider _innerRadius = new();
    private readonly TextBlock _dwellValue = new();
    private readonly TextBlock _timeoutValue = new();
    private readonly TextBlock _hudValue = new();
    private readonly TextBlock _openValue = new();
    private readonly TextBlock _textDelayValue = new();
    private readonly TextBlock _outerRadiusValue = new();
    private readonly TextBlock _innerRadiusValue = new();
    private readonly RadioButton _commitClick = new() { Content = "点击选取", GroupName = "commit" };
    private readonly RadioButton _commitRelease = new() { Content = "松开选取", GroupName = "commit" };
    private readonly RadioButton _commitSecond = new() { Content = "再按一次", GroupName = "commit" };
    private readonly RadioButton _commitDwell = new() { Content = "停留选取", GroupName = "commit" };
    private readonly RadioButton _releaseLeave = new() { Content = "离开板", GroupName = "release" };
    private readonly RadioButton _releaseTip = new() { Content = "抬笔", GroupName = "release" };
    private readonly RadioButton _releaseBoth = new() { Content = "两者", GroupName = "release" };
    private readonly RadioButton _textHover = new() { Content = "仅当前", GroupName = "text" };
    private readonly RadioButton _textAlways = new() { Content = "全部", GroupName = "text" };
    private readonly RadioButton _textNever = new() { Content = "不显示", GroupName = "text" };
    private readonly CheckBox _showHints = new() { Content = "显示中心提示" };
    private readonly CheckBox _followPen = new() { Content = "光标跟随笔尖（推荐）" };
    private readonly CheckBox _suppressResize = new() { Content = "笔扫过窗口边框时保持工具光标" };
    private readonly TextBox _accent = new();

    private readonly TextBlock _stateText = new();
    private readonly TextBlock _previewLabel = new();
    private readonly TextBlock _previewMeta = new();
    private readonly Ellipse _previewDot = new();

    private Preset? _selectedPreset;
    private List<Preset> _previewPresets = new();
    private bool _syncingRadius;
    private bool _loading;
    private bool _dirty;
    private int _navIndex = -1;

    public event Action? Saved;

    public SettingsWindow(AppConfig cfg)
    {
        _cfg = cfg;
        _draft = cfg.Clone();
        _presets = new ObservableCollection<Preset>(_draft.Presets);

        Title = "PenPad 设置";
        Width = 1240;
        Height = 960;
        MinWidth = 1080;
        MinHeight = 700;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FontFamily = Theme.UiFamily;
        FontSize = 13;
        Foreground = Theme.TextBrush;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

        Resources.Add(typeof(TextBox), DarkTextBoxStyle());
        Resources.Add(typeof(ListBoxItem), DarkListItemStyle());
        Resources.Add(typeof(CheckBox), DarkCheckBoxStyle());
        Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), DarkScrollBarStyle());
        Resources.Add(typeof(Slider), DarkSliderStyle());
        Resources["AccentBrush"] = Theme.AccentBrush;
        Resources["TextDimBrush"] = Theme.TextDimBrush;

        Content = BuildShell();
        LoadAll();
        UpdateFooter();

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
            else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                SaveAll();
            }
        };

        Loaded += (_, _) =>
        {
            CenterOnPrimary();
            UpdateLayout();
            PlaceIndicator(_navIndex, animate: false);
            AnimateIn();
            // 从托盘/独立进程打开时，Windows 前台锁可能让窗口停在 Xournal++ 后面；
            // 短暂置顶并激活，350ms 后恢复普通窗口。
            Topmost = true;
            Activate();
            var timer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(350),
            };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                Topmost = false;
            };
            timer.Start();
        };
    }

    // ------------------------------------------------------------ 外壳

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        FitToWorkArea();
        UpdateLayout();
        CenterOnPrimary();

        // WindowStyle.None 没了系统边框，缩放要自己回 NCHITTEST。
        if (PresentationSource.FromVisual(this) is HwndSource source)
            source.AddHook(ResizeHook);
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (_dirty)
        {
            var result = MessageBox.Show(this, "有未保存的修改，确定放弃吗？", "PenPad 设置",
                MessageBoxButton.OKCancel, MessageBoxImage.Question);
            if (result != MessageBoxResult.OK)
            {
                e.Cancel = true;
                return;
            }
        }
        base.OnClosing(e);
    }

    private IntPtr ResizeHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_NCHITTEST = 0x0084;
        if (msg != WM_NCHITTEST || WindowState != WindowState.Normal) return IntPtr.Zero;
        if (!Native.GetCursorPos(out var p) || !Native.GetWindowRect(hwnd, out var r)) return IntPtr.Zero;

        int border = (int)Math.Round(8 * Native.DpiScale(hwnd));
        if (border <= 0) border = 8;
        bool left = p.X - r.Left <= border;
        bool right = r.Right - p.X <= border;
        bool top = p.Y - r.Top <= border;
        bool bottom = r.Bottom - p.Y <= border;

        int code = 0;
        if (left && top) code = 13;
        else if (right && top) code = 14;
        else if (left && bottom) code = 16;
        else if (right && bottom) code = 17;
        else if (left) code = 10;
        else if (right) code = 11;
        else if (top) code = 12;
        else if (bottom) code = 15;

        if (code == 0) return IntPtr.Zero;
        handled = true;
        return (IntPtr)code;
    }

    private UIElement BuildShell()
    {
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(54) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(66) });

        var shell = new Border
        {
            Background = new LinearGradientBrush(
                Color.FromRgb(0x1B, 0x1B, 0x1E), Color.FromRgb(0x0F, 0x0F, 0x11), 90),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(22),
            Effect = new DropShadowEffect
            {
                BlurRadius = 48,
                ShadowDepth = 12,
                Opacity = 0.55,
                Color = Colors.Black,
            },
        };
        Grid.SetRowSpan(shell, 3);
        root.Children.Add(shell);

        // header：品牌 + 窗控；整条可拖动。
        var header = new Grid { Margin = new Thickness(24, 0, 14, 0) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };

        var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        brand.Children.Add(new Ellipse
        {
            Width = 8,
            Height = 8,
            Fill = Theme.AccentBrush,
            Margin = new Thickness(0, 0, 11, 0),
        });
        brand.Children.Add(new TextBlock
        {
            Text = "PenPad",
            FontSize = 15.5,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        });
        brand.Children.Add(new TextBlock
        {
            Text = "  数位板径向笔盘",
            FontSize = 11.5,
            Foreground = Theme.TextFaintBrush,
            VerticalAlignment = VerticalAlignment.Center,
        });
        header.Children.Add(brand);

        var winButtons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        winButtons.Children.Add(WindowButton("—", () => WindowState = WindowState.Minimized));
        winButtons.Children.Add(WindowButton("×", Close));
        Grid.SetColumn(winButtons, 1);
        header.Children.Add(winButtons);
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        // body：导航 + 内容
        var body = new Grid { Margin = new Thickness(16, 0, 18, 0) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(196) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var sidebar = new Border
        {
            Background = new LinearGradientBrush(
                Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x08, 0xFF, 0xFF, 0xFF), 90),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(10),
            Margin = new Thickness(0, 0, 16, 0),
        };
        var sideGrid = new Grid();
        _sideGrid = sideGrid;
        _navIndicator.Height = 38;
        _navIndicator.CornerRadius = new CornerRadius(10);
        _navIndicator.Background = Theme.Brush(Theme.Accent, 0x30);
        _navIndicator.BorderBrush = Theme.Brush(Theme.Accent, 0x55);
        _navIndicator.BorderThickness = new Thickness(1);
        _navIndicator.VerticalAlignment = VerticalAlignment.Top;
        _navIndicator.HorizontalAlignment = HorizontalAlignment.Stretch;
        _navIndicator.Margin = new Thickness(0, 2, 0, 0);
        _navIndicator.Opacity = 0;
        _navIndicator.IsHitTestVisible = false;
        sideGrid.Children.Add(_navIndicator);

        var sideStack = new StackPanel();
        sideStack.Children.Add(new TextBlock
        {
            Text = "设置",
            FontSize = 10.5,
            Foreground = Theme.TextFaintBrush,
            Margin = new Thickness(12, 8, 0, 10),
        });
        string[] names = { "笔盘", "按键", "行为", "驱动", "诊断", "关于" };
        for (int i = 0; i < names.Length; i++)
        {
            int idx = i;
            var b = NavButton(names[i]);
            b.Click += (_, _) => ShowPage(idx);
            _navButtons.Add(b);
            sideStack.Children.Add(b);
        }
        sideStack.Children.Add(new TextBlock
        {
            Text = "v" + Version + " · Xournal++ 1.3.8",
            FontSize = 10.5,
            Foreground = Theme.TextFaintBrush,
            Margin = new Thickness(12, 22, 0, 0),
        });
        sideGrid.Children.Add(sideStack);
        sidebar.Child = sideGrid;
        body.Children.Add(sidebar);

        _pageHost.RenderTransform = new TranslateTransform();
        Grid.SetColumn(_pageHost, 1);
        body.Children.Add(_pageHost);
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        // footer：状态 + 按钮
        var footer = new Grid { Margin = new Thickness(24, 0, 20, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _status.FontSize = 11;
        _status.VerticalAlignment = VerticalAlignment.Center;
        footer.Children.Add(_status);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.Add(MakeButton("取消", false, Close));
        var save = MakeButton("保存并应用", true, SaveAll);
        save.MinWidth = 118;
        buttons.Children.Add(save);
        Grid.SetColumn(buttons, 1);
        footer.Children.Add(buttons);
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);

        _pages.Add(PageWrap("笔盘", "把常用笔、橡皮和选择工具放进径向菜单；右侧是实时预览。", BuildPresetPage()));
        _pages.Add(PageWrap("按键", "把数位板按键映射到圆盘和常用动作。", ScrollPage(BuildTriggerPage())));
        _pages.Add(PageWrap("行为", "调整选取方式、动画和屏幕反馈。", ScrollPage(BuildBehaviorPage())));
        _pages.Add(PageWrap("驱动", "检查数位板驱动与笔侧键状态。", ScrollPage(BuildDriverPage())));
        _pages.Add(PageWrap("诊断", "查看运行时状态，排查命令是否送达。", ScrollPage(BuildDiagnosticsPage())));
        _pages.Add(PageWrap("关于", "版本、兼容性与项目入口。", ScrollPage(BuildAboutPage())));
        ShowPage(0);

        return root;
    }

    private static string Version => typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3) ?? "2.4.1";

    private Button WindowButton(string text, Action click)
    {
        var b = new Button
        {
            Content = text,
            Width = 30,
            Height = 30,
            Margin = new Thickness(2, 0, 0, 0),
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            Foreground = Theme.TextDimBrush,
            FontSize = 13,
            Template = FlatButtonTemplate(),
        };
        b.Click += (_, _) => click();
        return b;
    }

    private Button NavButton(string text)
    {
        return new Button
        {
            Content = text,
            Height = 38,
            Margin = new Thickness(0, 2, 0, 2),
            Padding = new Thickness(12, 0, 12, 0),
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            Foreground = Theme.TextDimBrush,
            FontSize = 13,
            Template = FlatButtonTemplate(),
        };
    }

    private void ShowPage(int index)
    {
        if (index < 0 || index >= _pages.Count) return;
        _pageHost.Content = _pages[index];
        _pageHost.BeginAnimation(OpacityProperty, null);
        _pageHost.Opacity = 0;
        _pageHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
        if (_pageHost.RenderTransform is TranslateTransform tt)
        {
            tt.BeginAnimation(TranslateTransform.YProperty, null);
            tt.Y = 8;
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(210))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            });
        }

        for (int i = 0; i < _navButtons.Count; i++)
        {
            bool on = i == index;
            _navButtons[i].Foreground = on ? Theme.TextBrush : Theme.TextDimBrush;
            _navButtons[i].FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
        }

        // 选中指示条在导航项之间滑动，而不是每项各自高亮。
        PlaceIndicator(index, animate: true);
        _navIndex = index;
    }

    /// <summary>指示条按按钮的实际位置对齐；布局完成前用估算值，Loaded 时再校正一次。</summary>
    private void PlaceIndicator(int index, bool animate)
    {
        if (index < 0 || index >= _navButtons.Count) return;
        double target = NavTop(index);
        _navIndicator.BeginAnimation(OpacityProperty, null);
        _navIndicator.Opacity = 1;

        if (!animate)
        {
            _navIndicator.BeginAnimation(MarginProperty, null);
            _navIndicator.Margin = new Thickness(0, target, 0, 0);
            return;
        }
        _navIndicator.BeginAnimation(MarginProperty, new ThicknessAnimation(
            _navIndicator.Margin,
            new Thickness(0, target, 0, 0),
            TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
    }

    private double NavTop(int index)
    {
        try
        {
            if (_navButtons[index].IsVisible && _sideGrid.IsVisible)
            {
                var p = _navButtons[index].TranslatePoint(new Point(0, 0), _sideGrid);
                return Math.Max(0, p.Y);
            }
        }
        catch { }
        return 2 + index * 42;
    }

    private static UIElement ScrollPage(UIElement content)
    {
        var scroll = new ScrollViewer
        {
            Content = content,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Background = Brushes.Transparent,
            Padding = new Thickness(0, 0, 6, 0),
        };
        return scroll;
    }

    // ------------------------------------------------------------ 笔盘页（表单 + 预览两栏）

    private UIElement BuildPresetPage()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(372) });

        // 左：表单（预设列表 + 编辑器），内容变长时自己滚动。
        var form = new StackPanel();
        form.Children.Add(BuildPresetListCard());
        form.Children.Add(BuildPresetEditorCard());
        var formScroll = new ScrollViewer
        {
            Content = form,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Background = Brushes.Transparent,
            Padding = new Thickness(0, 0, 6, 0),
        };
        Grid.SetColumn(formScroll, 0);
        grid.Children.Add(formScroll);

        // 右：实时预览
        var previewCard = Card();
        previewCard.Margin = new Thickness(0);
        var previewStack = new StackPanel();
        previewStack.Children.Add(SectionTitle("实时预览", "改动即时反映在这里"));
        var previewFrame = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x07, 0x07, 0x09)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
        };
        _preview.Width = 340;
        _preview.Height = 340;
        _preview.HorizontalAlignment = HorizontalAlignment.Center;
        _preview.MouseLeftButtonDown += (_, e) =>
        {
            var p = e.GetPosition(_preview);
            int hit = _preview.HitTestLocal(p.X, p.Y);
            if (hit > 0 && hit <= _previewPresets.Count)
            {
                var preset = _previewPresets[hit - 1];
                _presetList.SelectedItem = preset;
                _presetList.ScrollIntoView(preset);
                LoadPreset(preset);
            }
        };
        previewFrame.Child = _preview;
        previewStack.Children.Add(previewFrame);

        var summary = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 12, 0, 0),
        };
        var summaryRow = new StackPanel { Orientation = Orientation.Horizontal };
        _previewDot.Width = _previewDot.Height = 10;
        _previewDot.Margin = new Thickness(0, 0, 10, 0);
        _previewDot.VerticalAlignment = VerticalAlignment.Center;
        _previewLabel.FontSize = 13;
        _previewLabel.FontWeight = FontWeights.SemiBold;
        _previewLabel.Foreground = Theme.TextBrush;
        _previewMeta.FontSize = 11;
        _previewMeta.Foreground = Theme.TextDimBrush;
        _previewMeta.Margin = new Thickness(0, 2, 0, 0);
        var summaryText = new StackPanel();
        summaryText.Children.Add(_previewLabel);
        summaryText.Children.Add(_previewMeta);
        summaryRow.Children.Add(_previewDot);
        summaryRow.Children.Add(summaryText);
        summary.Child = summaryRow;
        previewStack.Children.Add(summary);

        previewStack.Children.Add(BuildRadiusControls());
        previewStack.Children.Add(new TextBlock
        {
            Text = "点击预览里的扇区可直接选中对应预设。",
            FontSize = 11,
            Foreground = Theme.TextFaintBrush,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 17,
            Margin = new Thickness(0, 12, 0, 0),
        });

        previewCard.Child = previewStack;
        Grid.SetColumn(previewCard, 2);
        grid.Children.Add(previewCard);

        return grid;
    }

    private UIElement BuildPresetListCard()
    {
        var card = Card();
        card.Margin = new Thickness(0, 0, 0, 12);
        var stack = new StackPanel();
        stack.Children.Add(SectionTitle("预设", "顺序即圆盘上的顺时针排列"));

        _presetList.Background = Brushes.Transparent;
        _presetList.BorderThickness = new Thickness(0);
        _presetList.Height = 130;
        _presetList.ItemTemplate = PresetItemTemplate();
        _presetList.SelectionChanged += (_, _) =>
        {
            if (_presetList.SelectedItem is Preset p) LoadPreset(p);
        };
        stack.Children.Add(_presetList);

        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(SmallButton("+ 新增", AddPreset));
        buttons.Children.Add(SmallButton("− 删除", RemovePreset));
        buttons.Children.Add(SmallButton("↑ 上移", () => MovePreset(-1)));
        buttons.Children.Add(SmallButton("↓ 下移", () => MovePreset(1)));
        stack.Children.Add(buttons);

        card.Child = stack;
        return card;
    }

    private UIElement BuildPresetEditorCard()
    {
        var card = Card();
        var edit = new StackPanel();
        edit.Children.Add(SectionTitle("当前预设", "改动即时写入草稿，保存后才生效"));

        edit.Children.Add(Field("名称", _label));
        _label.TextChanged += (_, _) => PushEditorToPreset();

        edit.Children.Add(ChoiceTitle("工具"));
        _toolChips = new ChipGroup(KnownTools, "", ToolLabel);
        _toolChips.Changed += _ => PushEditorToPreset();
        edit.Children.Add(_toolChips.Root);

        edit.Children.Add(ChoiceTitle("粗细"));
        _sizeChips = new ChipGroup(KnownSizes, "", SizeLabel);
        _sizeChips.Changed += _ => PushEditorToPreset();
        edit.Children.Add(_sizeChips.Root);

        edit.Children.Add(ChoiceTitle("颜色"));
        var colorRow = new StackPanel { Orientation = Orientation.Horizontal };
        _color.Width = 132;
        _color.Margin = new Thickness(0, 0, 10, 0);
        _color.TextChanged += (_, _) => PushEditorToPreset();
        colorRow.Children.Add(_color);
        _colorHint.FontSize = 11;
        _colorHint.VerticalAlignment = VerticalAlignment.Center;
        colorRow.Children.Add(_colorHint);
        edit.Children.Add(colorRow);

        var swatches = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (var hex in SwatchColors)
        {
            string h = hex;
            var b = new Button
            {
                Width = 22,
                Height = 22,
                Margin = new Thickness(0, 0, 6, 6),
                Background = new SolidColorBrush(Theme.ParseColor(h, Theme.Text)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Template = FlatButtonTemplate(),
            };
            b.Click += (_, _) => _color.Text = h;
            swatches.Children.Add(b);
        }
        edit.Children.Add(swatches);

        edit.Children.Add(ChoiceTitle("线型"));
        _styleChips = new ChipGroup(KnownStyles, "", StyleLabel);
        _styleChips.Changed += _ => PushEditorToPreset();
        edit.Children.Add(_styleChips.Root);

        var checks = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        _inCycle.Content = "左右循环";
        _enabled.Content = "在圆盘里启用";
        _inCycle.Margin = new Thickness(0, 0, 22, 0);
        _inCycle.Checked += (_, _) => PushEditorToPreset();
        _inCycle.Unchecked += (_, _) => PushEditorToPreset();
        _enabled.Checked += (_, _) => PushEditorToPreset();
        _enabled.Unchecked += (_, _) => PushEditorToPreset();
        checks.Children.Add(_inCycle);
        checks.Children.Add(_enabled);
        edit.Children.Add(checks);

        edit.Children.Add(Hint("工具 / 粗细 / 线型都是可选值，配置里的自定义值会原样保留。"));

        card.Child = edit;
        return card;
    }

    private UIElement BuildRadiusControls()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        panel.Children.Add(new TextBlock
        {
            Text = "圆盘半径",
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = Theme.TextDimBrush,
            Margin = new Thickness(0, 0, 0, 4),
        });
        panel.Children.Add(SliderRow("外半径", 96, 260, 1, _outerRadius, _outerRadiusValue, "px"));
        panel.Children.Add(SliderRow("内半径", 28, 224, 1, _innerRadius, _innerRadiusValue, "px"));

        _outerRadius.ValueChanged += (_, _) => OnRadiusChanged(true);
        _innerRadius.ValueChanged += (_, _) => OnRadiusChanged(false);
        return panel;
    }

    private void OnRadiusChanged(bool outerChanged)
    {
        if (_syncingRadius) return;
        _syncingRadius = true;
        try
        {
            if (outerChanged)
            {
                _draft.Menu.OuterRadius = Math.Round(Math.Clamp(_outerRadius.Value, 96, 260));
                _innerRadius.Maximum = Math.Max(28, _draft.Menu.OuterRadius - 36);
                if (_innerRadius.Value > _innerRadius.Maximum) _innerRadius.Value = _innerRadius.Maximum;
            }
            _draft.Menu.InnerRadius = Math.Round(Math.Clamp(_innerRadius.Value, 28,
                Math.Max(28, _draft.Menu.OuterRadius - 36)));
            _outerRadiusValue.Text = ((int)_draft.Menu.OuterRadius) + " px";
            _innerRadiusValue.Text = ((int)_draft.Menu.InnerRadius) + " px";
        }
        finally
        {
            _syncingRadius = false;
        }
        MarkDirty();
        UpdatePreviewScale();
        RefreshPreview();
    }

    private void UpdatePreviewScale()
    {
        double diameter = Math.Max(1, 2 * (_draft.Menu.OuterRadius + 12));
        double scale = Math.Min(1.0, 320.0 / diameter);
        _preview.RenderTransformOrigin = new Point(0.5, 0.5);
        _preview.RenderTransform = new ScaleTransform(scale, scale);
    }

    private DataTemplate PresetItemTemplate()
    {
        var sp = new FrameworkElementFactory(typeof(StackPanel));
        sp.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);

        var dot = new FrameworkElementFactory(typeof(Ellipse));
        dot.SetValue(Ellipse.WidthProperty, 10.0);
        dot.SetValue(Ellipse.HeightProperty, 10.0);
        dot.SetValue(Ellipse.MarginProperty, new Thickness(0, 0, 9, 0));
        dot.SetValue(Ellipse.VerticalAlignmentProperty, VerticalAlignment.Center);
        dot.SetValue(Shape.FillProperty, new System.Windows.Data.Binding("SwatchBrush"));
        sp.AppendChild(dot);

        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetValue(TextBlock.TextProperty, new System.Windows.Data.Binding("Label"));
        text.SetValue(TextBlock.FontSizeProperty, 12.5);
        text.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
        sp.AppendChild(text);

        var tool = new FrameworkElementFactory(typeof(TextBlock));
        tool.SetValue(TextBlock.TextProperty, new System.Windows.Data.Binding("Tool"));
        tool.SetValue(TextBlock.FontSizeProperty, 10.5);
        tool.SetValue(TextBlock.ForegroundProperty, Theme.TextFaintBrush);
        tool.SetValue(TextBlock.MarginProperty, new Thickness(8, 1, 0, 0));
        tool.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
        sp.AppendChild(tool);

        return new DataTemplate { VisualTree = sp };
    }

    // ------------------------------------------------------------ 按键页

    private UIElement BuildTriggerPage()
    {
        var card = Card();
        var stack = new StackPanel();
        stack.Children.Add(SectionTitle("按键映射", "每个触发键一行；左侧是键，右侧是动作名"));
        _triggerPanel.Margin = new Thickness(0, 6, 0, 0);
        stack.Children.Add(_triggerPanel);
        stack.Children.Add(SmallButton("+ 新增映射", () => AddTriggerRow("F12", "radial")));
        stack.Children.Add(new TextBlock
        {
            Text = "动作参考：radial, toggleEraser, toggleHand, toggleLasso, cyclePrev, cycleNext, sizeUp, sizeDown, " +
                   "undo, redo, pagePrev, pageNext, zoomIn, zoomOut, zoomFit, zoom100, save, laser, highlighter, text, " +
                   "insertPage, deletePage, layerNext, layerPrev, fullscreen, screenshot, settings, pause",
            FontSize = 11,
            Foreground = Theme.TextFaintBrush,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 12, 0, 0),
            LineHeight = 17,
        });
        card.Child = stack;
        return card;
    }

    private void AddTriggerRow(string key, string action)
    {
        var row = new Grid { Margin = new Thickness(0, 3, 12, 3) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(126) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });

        var keyBox = new TextBox { Text = key, Margin = new Thickness(0, 0, 8, 0) };
        var actBox = new TextBox { Text = action, Margin = new Thickness(0, 0, 6, 0) };
        keyBox.TextChanged += (_, _) => MarkDirty();
        actBox.TextChanged += (_, _) => MarkDirty();
        Grid.SetColumn(keyBox, 0);
        Grid.SetColumn(actBox, 1);
        row.Children.Add(keyBox);
        row.Children.Add(actBox);

        var del = new Button
        {
            Content = "×",
            Width = 32,
            Height = 32,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            Foreground = new SolidColorBrush(Theme.Danger),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            FontSize = 15,
            Template = FlatButtonTemplate(),
        };
        Grid.SetColumn(del, 2);
        row.Children.Add(del);

        var tr = new TriggerRow { Root = row, Key = keyBox, Action = actBox };
        del.Click += (_, _) =>
        {
            _triggerPanel.Children.Remove(row);
            _triggerRows.Remove(tr);
            MarkDirty();
        };
        _triggerRows.Add(tr);
        _triggerPanel.Children.Add(row);
    }

    // ------------------------------------------------------------ 行为页

    private UIElement BuildBehaviorPage()
    {
        var card = Card();
        var stack = new StackPanel();
        stack.Children.Add(SectionTitle("行为与视觉", "圆盘怎么选、什么时候关、屏幕上显示什么"));
        stack.Children.Add(Field("目标进程", _target));
        _target.TextChanged += (_, _) =>
        {
            if (_loading) return;
            _draft.TargetProcess = _target.Text.Trim();
            MarkDirty();
        };

        var columns = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var left = new StackPanel();
        var right = new StackPanel();
        Grid.SetColumn(left, 0);
        Grid.SetColumn(right, 2);
        columns.Children.Add(left);
        columns.Children.Add(right);

        left.Children.Add(ChoiceTitle("选取方式"));
        var commitWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) };
        foreach (var rb in new[] { _commitClick, _commitRelease, _commitSecond, _commitDwell })
        {
            StyleRadio(rb);
            rb.Checked += (_, _) => OnBehaviorChanged();
            rb.Unchecked += (_, _) => OnBehaviorChanged();
            commitWrap.Children.Add(rb);
        }
        left.Children.Add(commitWrap);
        left.Children.Add(Hint("点击扇区 / 中心 / 打开键 / 笔侧键 1 确认；松开在笔离开板或抬笔时确认。"));

        left.Children.Add(ChoiceTitle("松开的判定"));
        var releaseWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) };
        foreach (var rb in new[] { _releaseLeave, _releaseTip, _releaseBoth })
        {
            StyleRadio(rb);
            rb.Checked += (_, _) => OnBehaviorChanged();
            rb.Unchecked += (_, _) => OnBehaviorChanged();
            releaseWrap.Children.Add(rb);
        }
        left.Children.Add(releaseWrap);
        left.Children.Add(Hint("离开板：HID in-range 从 1 变 0；抬笔：笔尖位从 1 变 0。"));

        left.Children.Add(ChoiceTitle("扇区文字"));
        var textWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) };
        foreach (var rb in new[] { _textHover, _textAlways, _textNever })
        {
            StyleRadio(rb);
            rb.Checked += (_, _) => OnBehaviorChanged();
            rb.Unchecked += (_, _) => OnBehaviorChanged();
            textWrap.Children.Add(rb);
        }
        left.Children.Add(textWrap);
        left.Children.Add(Hint("「仅当前」只在高亮的那一格显示名字。"));

        right.Children.Add(SliderRow("文字出现延迟", 0, 400, 10, _textDelay, _textDelayValue, "ms"));
        right.Children.Add(SliderRow("停留确认", 80, 500, 10, _dwell, _dwellValue, "ms"));
        right.Children.Add(SliderRow("圆盘超时", 2000, 15000, 500, _timeout, _timeoutValue, "ms"));
        right.Children.Add(SliderRow("HUD 时长", 400, 3000, 100, _hudMs, _hudValue, "ms"));
        right.Children.Add(SliderRow("开启动画", 60, 400, 10, _openMs, _openValue, "ms"));
        foreach (var s in new[] { _textDelay, _dwell, _timeout, _hudMs, _openMs })
            s.ValueChanged += (_, _) => OnBehaviorChanged();
        _showHints.Margin = new Thickness(0, 4, 0, 8);
        _showHints.Checked += (_, _) => OnBehaviorChanged();
        _showHints.Unchecked += (_, _) => OnBehaviorChanged();
        right.Children.Add(_showHints);

        _followPen.Margin = new Thickness(0, 0, 0, 4);
        _followPen.Checked += (_, _) => OnBehaviorChanged();
        _followPen.Unchecked += (_, _) => OnBehaviorChanged();
        right.Children.Add(_followPen);
        right.Children.Add(Hint("笔悬空移动时，系统光标跟着笔尖走。这是「换笔时冒出 ↔ 双箭头」的根治办法：" +
                                "光标不再停在上一次鼠标位置，也就不会停在窗口缩放边框里。"));

        _suppressResize.Margin = new Thickness(0, 0, 0, 4);
        _suppressResize.Checked += (_, _) => OnBehaviorChanged();
        _suppressResize.Unchecked += (_, _) => OnBehaviorChanged();
        right.Children.Add(_suppressResize);
        right.Children.Add(Hint("兜底开关：笔在板面范围内时，如果光标被 Windows 求值成窗口缩放箭头（↔ / ↕），" +
                                "立刻压回 Xournal++ 的工具光标。"));

        right.Children.Add(Field("强调色", _accent));
        _accent.Width = 140;
        _accent.HorizontalAlignment = HorizontalAlignment.Left;
        _accent.TextChanged += (_, _) => OnBehaviorChanged();
        var swatches = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (var hex in new[] { "0A84FF", "64D2FF", "30D158", "FFD60A", "FF453A", "BF5AF2" })
        {
            string h = hex;
            var b = new Button
            {
                Width = 24,
                Height = 24,
                Margin = new Thickness(0, 0, 8, 0),
                Background = new SolidColorBrush(Theme.ParseColor(h, Theme.Accent)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Template = FlatButtonTemplate(),
            };
            b.Click += (_, _) => _accent.Text = h;
            swatches.Children.Add(b);
        }
        right.Children.Add(swatches);
        right.Children.Add(Hint("强调色影响圆盘外圈、进度环和预设小点；改完到「笔盘」页能直接看到效果。"));

        stack.Children.Add(columns);
        card.Child = stack;
        return card;
    }

    private void OnBehaviorChanged()
    {
        if (_loading) return;

        _draft.Menu.CommitMode = _commitRelease.IsChecked == true ? "release"
                                : _commitSecond.IsChecked == true ? "secondpress"
                                : _commitDwell.IsChecked == true ? "dwell" : "click";
        _draft.Menu.ReleaseTrigger = _releaseTip.IsChecked == true ? "tipup"
                                    : _releaseBoth.IsChecked == true ? "both" : "leave";
        _draft.Menu.TextMode = _textAlways.IsChecked == true ? "always"
                              : _textNever.IsChecked == true ? "never" : "hover";
        _draft.Menu.ShowHints = _showHints.IsChecked == true;
        _draft.Menu.DwellMs = (int)_dwell.Value;
        _draft.Menu.TimeoutMs = (int)_timeout.Value;
        _draft.Menu.OpenMs = (int)_openMs.Value;
        _draft.Menu.TextDelayMs = (int)_textDelay.Value;
        _draft.Hud.DurationMs = (int)_hudMs.Value;
        _draft.Cursor.FollowPen = _followPen.IsChecked == true;
        _draft.Cursor.SuppressResizeCursor = _suppressResize.IsChecked == true;

        string accent = new string(_accent.Text.Where(Uri.IsHexDigit).ToArray()).ToLowerInvariant();
        if (accent.Length == 6) _draft.Menu.Accent = accent;

        MarkDirty();
        RefreshPreview();
    }

    // ------------------------------------------------------------ 驱动 / 诊断 / 关于

    private UIElement BuildDriverPage()
    {
        var card = Card();
        var stack = new StackPanel();
        stack.Children.Add(SectionTitle("Gaomon 驱动", "键位由驱动写入，PenPad 只读按键"));
        stack.Children.Add(Info("设备", "Gaomon M7 · GM001_T220 · 13 硬键 + 16 软键"));
        stack.Children.Add(Info("Xournal++ 档案", "F12–F24；笔侧键 F3/F4；软键带默认关闭"));
        stack.Children.Add(Info("配置文件", Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) + "\\GAOMON\\data\\EKeySetting.dt"));
        bool driver = Process.GetProcessesByName("GaomonTablet").Length > 0;
        stack.Children.Add(Info("驱动状态", driver ? "GaomonTablet 正在运行" : "GaomonTablet 未运行"));
        var buttons = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(SmallButton("打开驱动配置目录", () => OpenFolder(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) + "\\GAOMON\\data")));
        buttons.Children.Add(SmallButton("复制应用命令", () => Copy("python build\\apply_driver_config.py")));
        buttons.Children.Add(SmallButton("复制回滚说明", () => Copy("见 docs\\driver-config.md")));
        stack.Children.Add(buttons);
        stack.Children.Add(new TextBlock
        {
            Text = "注意：改驱动前必须先退出 GaomonTablet（它会带走 TabletDriver/TabletServer），改完再启动；" +
                   "不要用驱动运行时的 UI 覆盖外部修改。",
            FontSize = 11.5,
            Foreground = Theme.TextFaintBrush,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 10, 0, 0),
            LineHeight = 18,
        });
        card.Child = stack;
        return card;
    }

    private UIElement BuildDiagnosticsPage()
    {
        var card = Card();
        var stack = new StackPanel();
        stack.Children.Add(SectionTitle("诊断", "遇到「按了没反应 / 圆盘不在笔尖 / 笔不能选」时用"));
        var buttons = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        var appExe = Path.Combine(AppContext.BaseDirectory, "PenPad.exe");
        buttons.Children.Add(SmallButton("复制 --watch-keys 命令", () => Copy($"\"{appExe}\" --watch-keys 10")));
        buttons.Children.Add(SmallButton("复制 --watch-pen 命令", () => Copy($"\"{appExe}\" --watch-pen 10")));
        buttons.Children.Add(SmallButton("打开 PenPad 日志", () => OpenFile(Log.Path)));
        buttons.Children.Add(SmallButton("打开插件日志", () => OpenFile(ConfigStore.PluginConfigDir + "\\penpad.log")));
        buttons.Children.Add(SmallButton("打开 state.ini", () => OpenFile(ConfigStore.PluginStatePath)));
        buttons.Children.Add(SmallButton("刷新状态", RefreshState));
        stack.Children.Add(buttons);
        _stateText.FontFamily = Theme.MonoFamily;
        _stateText.FontSize = 11.5;
        _stateText.Foreground = Theme.TextDimBrush;
        _stateText.Margin = new Thickness(0, 16, 0, 0);
        _stateText.TextWrapping = TextWrapping.Wrap;
        _stateText.Text = "点击「刷新状态」读取 Xournal++ 插件写回的 state.ini。";
        stack.Children.Add(_stateText);
        card.Child = stack;
        return card;
    }

    private UIElement BuildAboutPage()
    {
        var card = Card();
        var stack = new StackPanel();
        stack.Children.Add(SectionTitle("PenPad v" + Version, "MIT License"));
        stack.Children.Add(new TextBlock
        {
            Text = "基于 XpPenPad 重写的数位板径向笔盘，面向 Xournal++ 1.3.8。\n" +
                   "单命令插件协议：PenPad 写 command.txt + Ctrl+Alt+F13，插件执行后写 state.ini。\n" +
                   "项目主页：" + ProjectUrl,
            FontSize = 12,
            Foreground = Theme.TextBrush,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 21,
        });
        var buttons = new WrapPanel { Margin = new Thickness(0, 18, 0, 0) };
        buttons.Children.Add(SmallButton("打开应用目录", () => OpenFolder(AppContext.BaseDirectory)));
        buttons.Children.Add(SmallButton("打开项目主页", () => OpenUrl(ProjectUrl)));
        buttons.Children.Add(SmallButton("打开使用指南", () => OpenUrl(DocsUrl)));
        buttons.Children.Add(SmallButton("反馈问题", () => OpenUrl(ProjectUrl + "/issues")));
        stack.Children.Add(buttons);
        stack.Children.Add(Hint("快捷键：Ctrl+S 保存并应用，Esc 取消。"));
        card.Child = stack;
        return card;
    }

    // ------------------------------------------------------------ 数据：载入

    private void LoadAll()
    {
        _loading = true;

        _target.Text = _draft.TargetProcess;
        _accent.Text = _draft.Menu.Accent;

        _draft.Menu.OuterRadius = Math.Clamp(_draft.Menu.OuterRadius, 96, 260);
        _draft.Menu.InnerRadius = Math.Clamp(_draft.Menu.InnerRadius, 28,
            Math.Max(28, _draft.Menu.OuterRadius - 36));

        _textDelay.Value = _draft.Menu.TextDelayMs;
        _dwell.Value = _draft.Menu.DwellMs;
        _timeout.Value = _draft.Menu.TimeoutMs;
        _hudMs.Value = _draft.Hud.DurationMs;
        _openMs.Value = _draft.Menu.OpenMs;
        _textDelayValue.Text = _draft.Menu.TextDelayMs + " ms";
        _dwellValue.Text = _draft.Menu.DwellMs + " ms";
        _timeoutValue.Text = _draft.Menu.TimeoutMs + " ms";
        _hudValue.Text = _draft.Hud.DurationMs + " ms";
        _openValue.Text = _draft.Menu.OpenMs + " ms";

        _syncingRadius = true;
        _outerRadius.Value = _draft.Menu.OuterRadius;
        _innerRadius.Maximum = Math.Max(28, _draft.Menu.OuterRadius - 36);
        _innerRadius.Value = _draft.Menu.InnerRadius;
        _outerRadiusValue.Text = ((int)_draft.Menu.OuterRadius) + " px";
        _innerRadiusValue.Text = ((int)_draft.Menu.InnerRadius) + " px";
        _syncingRadius = false;
        UpdatePreviewScale();

        _commitClick.IsChecked = _draft.Menu.CommitMode == "click";
        _commitRelease.IsChecked = _draft.Menu.CommitMode == "release";
        _commitSecond.IsChecked = _draft.Menu.CommitMode == "secondpress";
        _commitDwell.IsChecked = _draft.Menu.CommitMode == "dwell";
        _releaseLeave.IsChecked = _draft.Menu.ReleaseTrigger == "leave";
        _releaseTip.IsChecked = _draft.Menu.ReleaseTrigger == "tipup";
        _releaseBoth.IsChecked = _draft.Menu.ReleaseTrigger == "both";
        _textHover.IsChecked = _draft.Menu.TextMode == "hover";
        _textAlways.IsChecked = _draft.Menu.TextMode == "always";
        _textNever.IsChecked = _draft.Menu.TextMode == "never";
        _showHints.IsChecked = _draft.Menu.ShowHints;
        _followPen.IsChecked = _draft.Cursor.FollowPen;
        _suppressResize.IsChecked = _draft.Cursor.SuppressResizeCursor;

        _presetList.ItemsSource = _presets;
        _selectedPreset = null;
        if (_presets.Count > 0) _presetList.SelectedIndex = 0;

        _triggerPanel.Children.Clear();
        _triggerRows.Clear();
        foreach (var b in _cfg.Bindings)
            AddTriggerRow(b.Chord.Display, b.Action);

        _loading = false;
        if (_presetList.SelectedItem is Preset first) LoadPreset(first);
        RefreshPreview();
    }

    // ------------------------------------------------------------ 数据：预设草稿

    private void LoadPreset(Preset p)
    {
        bool wasLoading = _loading;
        _loading = true;
        try
        {
            _selectedPreset = p;
            _label.Text = p.Label;
            _toolChips.Set(p.Tool);
            _sizeChips.Set(p.Size);
            _styleChips.Set(p.LineStyle);
            _color.Text = p.Color;
            _inCycle.IsChecked = p.InCycle;
            _enabled.IsChecked = p.Enabled;
            UpdateColorHint();
        }
        finally
        {
            _loading = wasLoading;
        }
        RefreshPreview();
    }

    /// <summary>把编辑器里的值写回当前草稿预设；写的是草稿，保存前不会碰到正式配置。</summary>
    private void PushEditorToPreset()
    {
        if (_loading) return;
        var p = _selectedPreset;
        if (p is null) return;

        if (!string.IsNullOrWhiteSpace(_label.Text)) p.Label = _label.Text.Trim();
        p.Tool = _toolChips.Value;
        p.Size = _sizeChips.Value;
        p.LineStyle = _styleChips.Value;

        string hex = new string(_color.Text.Where(Uri.IsHexDigit).ToArray()).ToLowerInvariant();
        if (hex.Length == 6) p.Color = hex;

        p.InCycle = _inCycle.IsChecked == true;
        p.Enabled = _enabled.IsChecked == true;
        SyncCycle(p);

        UpdateColorHint();
        MarkDirty();
        RefreshPreview();
    }

    /// <summary>「左右循环」开关直接同步 cycle 列表，勾了才真的进循环。</summary>
    private void SyncCycle(Preset p)
    {
        bool inList = _draft.Cycle.Any(id => string.Equals(id, p.Id, StringComparison.OrdinalIgnoreCase));
        if (p.InCycle && !inList) _draft.Cycle.Add(p.Id);
        else if (!p.InCycle && inList)
            _draft.Cycle.RemoveAll(id => string.Equals(id, p.Id, StringComparison.OrdinalIgnoreCase));
    }

    private void UpdateColorHint()
    {
        string hex = new string(_color.Text.Where(Uri.IsHexDigit).ToArray());
        bool ok = hex.Length == 6;
        _colorHint.Text = ok ? "#" + hex.ToUpperInvariant() : "需要 6 位十六进制";
        _colorHint.Foreground = ok ? Theme.TextFaintBrush : new SolidColorBrush(Theme.Danger);
    }

    private void AddPreset()
    {
        var p = new Preset
        {
            Id = "preset-" + Guid.NewGuid().ToString("N")[..6],
            Label = "新预设",
            Tool = "pen",
            Size = "medium",
            Color = "111111",
            LineStyle = "plain",
            InCycle = true,
            Enabled = true,
        };
        _presets.Add(p);
        SyncCycle(p);
        _presetList.SelectedItem = p;
        _presetList.ScrollIntoView(p);
        LoadPreset(p);
        MarkDirty();
    }

    private void RemovePreset()
    {
        var p = _presetList.SelectedItem as Preset ?? _selectedPreset;
        if (p is null || _presets.Count <= 1) return;
        int index = _presets.IndexOf(p);
        if (index < 0) return;

        _presets.RemoveAt(index);
        _draft.Cycle.RemoveAll(id => string.Equals(id, p.Id, StringComparison.OrdinalIgnoreCase));

        var next = _presets[Math.Min(index, _presets.Count - 1)];
        _presetList.SelectedItem = next;
        LoadPreset(next);
        MarkDirty();
    }

    private void MovePreset(int delta)
    {
        var moved = _presetList.SelectedItem as Preset ?? _selectedPreset;
        if (moved is null) return;
        int source = _presets.IndexOf(moved);
        int target = source + delta;
        if (source < 0 || target < 0 || target >= _presets.Count) return;

        // 选中项跟着对象走，不依赖索引，列表刷新也不会丢高亮。
        _presets.Move(source, target);
        _presetList.SelectedItem = moved;
        _presetList.ScrollIntoView(moved);
        RefreshPreview();
        MarkDirty();
    }

    private void RefreshPreview()
    {
        var presets = _presets.Where(p => p.Enabled).ToList();
        _previewPresets = presets;

        var options = _draft.Menu.Clone();
        options.TextMode = "hover";
        options.TextDelayMs = 0;
        options.ShowHints = false;

        _preview.SetPresets(presets, options);
        _preview.SetOpenProgress(1);

        var selected = _presetList.SelectedItem as Preset ?? _selectedPreset;
        int index = selected is null ? -1 : presets.FindIndex(p => ReferenceEquals(p, selected));
        _preview.SetHighlight(index >= 0 ? index + 1 : 0, 0);

        if (index >= 0 && index < presets.Count)
        {
            var p = presets[index];
            _preview.SetCenter(p.Label, ToolLabel(p.Tool) + " · " + SizeLabel(p.Size));
            _previewLabel.Text = p.Label;
            _previewMeta.Text = $"{ToolLabel(p.Tool)} · {SizeLabel(p.Size)} · #{p.Color.ToUpperInvariant()}";
            _previewDot.Fill = new SolidColorBrush(Theme.ParseColor(p.Color, Theme.Text));
        }
        else
        {
            _preview.SetCenter("笔盘", "实时预览");
            _previewLabel.Text = "未选择预设";
            _previewMeta.Text = "在左侧选择一个预设";
            _previewDot.Fill = Theme.TextFaintBrush;
        }
    }

    private void RefreshState()
    {
        try
        {
            if (!File.Exists(ConfigStore.PluginStatePath))
            {
                _stateText.Text = "state.ini 不存在：先确认 Xournal++ 已加载 PenPad 插件，并在 Xournal++ 里按一次键。";
                return;
            }
            _stateText.Text = File.ReadAllText(ConfigStore.PluginStatePath);
        }
        catch (Exception ex)
        {
            _stateText.Text = "读取失败：" + ex.Message;
        }
    }

    // ------------------------------------------------------------ 保存 / 放弃

    private void MarkDirty()
    {
        if (_loading || _dirty) return;
        _dirty = true;
        UpdateFooter();
    }

    private void UpdateFooter()
    {
        _status.Text = _dirty
            ? "有未保存的修改 · 点「保存并应用」后生效"
            : "配置写入 %LOCALAPPDATA%\\PenPad\\config.json";
        _status.Foreground = _dirty ? Theme.AccentBrush : Theme.TextFaintBrush;
    }

    private void SaveAll()
    {
        try
        {
            var triggers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in _triggerRows)
            {
                string key = row.Key.Text.Trim();
                string action = row.Action.Text.Trim();
                if (key.Length == 0 && action.Length == 0) continue;
                if (Keys.Parse(key) is null) throw new FormatException("无法识别按键：" + key);
                if (action.Length == 0) throw new FormatException("按键 " + key + " 缺少动作");
                triggers[key] = action;
            }
            if (triggers.Count == 0) throw new FormatException("至少需要一个触发键");

            // 草稿 → 正式配置。正式配置拿自己的副本，之后再改设置也不会串。
            _cfg.TargetProcess = string.IsNullOrWhiteSpace(_draft.TargetProcess) ? "xournalpp.exe" : _draft.TargetProcess.Trim();
            _cfg.Triggers = triggers;
            _cfg.Menu = _draft.Menu.Clone();
            _cfg.Hud = _draft.Hud.Clone();
            _cfg.Cycle = new List<string>(_draft.Cycle);
            _cfg.Presets = _presets.Select(p => p.Clone()).ToList();
            _cfg.Normalize();

            Log.Write($"settings: save config ({_cfg.Presets.Count} presets, outer={_cfg.Menu.OuterRadius}, inner={_cfg.Menu.InnerRadius})");
            ConfigStore.Save(_cfg);
            _dirty = false;
            UpdateFooter();
            Saved?.Invoke();
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "保存失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ------------------------------------------------------------ 小部件

    private static UIElement PageWrap(string title, string subtitle, UIElement content)
    {
        var page = new Grid { Margin = new Thickness(0, 2, 0, 0) };
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        page.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 24,
            FontWeight = FontWeights.SemiBold,
            Foreground = Theme.TextBrush,
            Margin = new Thickness(2, 0, 0, 4),
        });

        var subtitleBlock = new TextBlock
        {
            Text = subtitle,
            FontSize = 12,
            Foreground = Theme.TextDimBrush,
            Margin = new Thickness(2, 0, 0, 14),
        };
        Grid.SetRow(subtitleBlock, 1);
        page.Children.Add(subtitleBlock);

        Grid.SetRow(content, 2);
        page.Children.Add(content);
        return page;
    }

    private static Border Card() => new()
    {
        Background = new LinearGradientBrush(
            Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF), 90),
        CornerRadius = new CornerRadius(16),
        Padding = new Thickness(18),
        BorderBrush = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
        BorderThickness = new Thickness(1),
    };

    private static UIElement SectionTitle(string text, string? hint = null)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = Theme.TextBrush,
        });
        if (!string.IsNullOrEmpty(hint))
            panel.Children.Add(new TextBlock
            {
                Text = hint,
                FontSize = 11,
                Foreground = Theme.TextFaintBrush,
                Margin = new Thickness(0, 3, 0, 0),
            });
        return panel;
    }

    private static TextBlock ChoiceTitle(string text) => new()
    {
        Text = text,
        FontSize = 11.5,
        Foreground = Theme.TextDimBrush,
        Margin = new Thickness(0, 10, 0, 5),
    };

    private static TextBlock Hint(string text) => new()
    {
        Text = text,
        FontSize = 11,
        Foreground = Theme.TextFaintBrush,
        TextWrapping = TextWrapping.Wrap,
        LineHeight = 17,
        Margin = new Thickness(0, 8, 0, 0),
    };

    private static void StyleRadio(RadioButton rb)
    {
        rb.Foreground = Theme.TextBrush;
        rb.FontSize = 12;
        rb.Margin = new Thickness(0, 0, 20, 8);
    }

    private static TextBlock Info(string title, string value)
    {
        var tb = new TextBlock
        {
            FontSize = 12,
            Foreground = Theme.TextBrush,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 5, 0, 5),
        };
        tb.Inlines.Add(new Run(title + "：") { Foreground = Theme.TextFaintBrush });
        tb.Inlines.Add(new Run(value));
        return tb;
    }

    private static FrameworkElement Field(string label, TextBox box)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        panel.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 11.5,
            Foreground = Theme.TextDimBrush,
            Margin = new Thickness(0, 0, 0, 5),
        });
        panel.Children.Add(box);
        return panel;
    }

    private FrameworkElement SliderRow(string label, double min, double max, double tick,
        Slider slider, TextBlock value, string unit)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 11.5,
            Foreground = Theme.TextDimBrush,
        });
        value.FontSize = 11;
        value.Foreground = Theme.AccentBrush;
        value.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(value, 1);
        head.Children.Add(value);
        panel.Children.Add(head);

        slider.Minimum = min;
        slider.Maximum = max;
        slider.TickFrequency = tick;
        slider.IsSnapToTickEnabled = true;
        slider.Height = 22;
        slider.Margin = new Thickness(0, 2, 0, 0);
        slider.ValueChanged += (_, _) => value.Text = ((int)slider.Value) + " " + unit;
        panel.Children.Add(slider);
        return panel;
    }

    private Button MakeButton(string text, bool primary, Action click)
    {
        var b = new Button
        {
            Content = text,
            Padding = new Thickness(16, 7, 16, 7),
            Margin = new Thickness(8, 0, 0, 0),
            Background = primary
                ? new LinearGradientBrush(Color.FromRgb(0x2E, 0x97, 0xFF), Color.FromRgb(0x0A, 0x7C, 0xF0), 90)
                : new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)),
            Foreground = primary ? Brushes.White : Theme.TextBrush,
            BorderBrush = primary
                ? new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF))
                : new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            FontSize = 12.5,
            FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal,
            Template = FlatButtonTemplate(),
        };
        b.Click += (_, _) => click();
        return b;
    }

    private Button SmallButton(string text, Action click)
    {
        var b = MakeButton(text, false, click);
        b.Padding = new Thickness(11, 5, 11, 5);
        b.FontSize = 11.5;
        b.Margin = new Thickness(0, 0, 8, 8);
        b.HorizontalAlignment = HorizontalAlignment.Left;
        return b;
    }

    private static ControlTemplate FlatButtonTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
        border.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty,
            new TemplateBindingExtension(Button.HorizontalContentAlignmentProperty));
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);

        var hover = new FrameworkElementFactory(typeof(Border));
        hover.Name = "Hover";
        hover.SetValue(Border.BackgroundProperty, Brushes.White);
        hover.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
        hover.SetValue(UIElement.OpacityProperty, 0.0);
        hover.SetValue(UIElement.IsHitTestVisibleProperty, false);

        var grid = new FrameworkElementFactory(typeof(Grid));
        grid.AppendChild(border);
        grid.AppendChild(hover);

        var template = new ControlTemplate(typeof(Button)) { VisualTree = grid };
        var over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        over.Setters.Add(new Setter(UIElement.OpacityProperty, 0.07) { TargetName = "Hover" });
        template.Triggers.Add(over);

        var press = new Trigger { Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, Value = true };
        press.Setters.Add(new Setter(UIElement.OpacityProperty, 0.14) { TargetName = "Hover" });
        template.Triggers.Add(press);

        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.4));
        template.Triggers.Add(disabled);
        return template;
    }

    private static Style DarkTextBoxStyle()
    {
        var style = new Style(typeof(TextBox));
        style.Setters.Add(new Setter(TextBox.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF))));
        style.Setters.Add(new Setter(TextBox.ForegroundProperty, Theme.TextBrush));
        style.Setters.Add(new Setter(TextBox.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF))));
        style.Setters.Add(new Setter(TextBox.BorderThicknessProperty, new Thickness(1)));
        style.Setters.Add(new Setter(TextBox.PaddingProperty, new Thickness(10, 6, 10, 6)));
        style.Setters.Add(new Setter(TextBox.FontSizeProperty, 13.0));
        style.Setters.Add(new Setter(TextBox.MinHeightProperty, 34.0));
        style.Setters.Add(new Setter(TextBox.VerticalContentAlignmentProperty, VerticalAlignment.Center));
        style.Setters.Add(new Setter(TextBox.CaretBrushProperty, Theme.AccentBrush));
        style.Setters.Add(new Setter(TextBox.SelectionBrushProperty, Theme.Brush(Theme.Accent, 0x66)));

        var template = new ControlTemplate(typeof(TextBox));
        var border = new FrameworkElementFactory(typeof(Border));
        border.Name = "Border";
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(TextBox.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(TextBox.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(TextBox.BorderThicknessProperty));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(TextBox.PaddingProperty));
        border.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
        var host = new FrameworkElementFactory(typeof(ScrollViewer));
        host.Name = "PART_ContentHost";
        host.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        host.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        border.AppendChild(host);
        template.VisualTree = border;
        style.Setters.Add(new Setter(TextBox.TemplateProperty, template));

        var focus = new Trigger { Property = TextBox.IsKeyboardFocusedProperty, Value = true };
        focus.Setters.Add(new Setter(TextBox.BorderBrushProperty, Theme.AccentBrush));
        focus.Setters.Add(new Setter(TextBox.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF))));
        style.Triggers.Add(focus);
        var hover = new Trigger { Property = TextBox.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(TextBox.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF))));
        style.Triggers.Add(hover);
        return style;
    }

    private static Style DarkListItemStyle()
    {
        var style = new Style(typeof(ListBoxItem));
        style.Setters.Add(new Setter(ListBoxItem.BackgroundProperty, Brushes.Transparent));
        style.Setters.Add(new Setter(ListBoxItem.ForegroundProperty, Theme.TextBrush));
        style.Setters.Add(new Setter(ListBoxItem.PaddingProperty, new Thickness(12, 8, 12, 8)));
        style.Setters.Add(new Setter(ListBoxItem.MarginProperty, new Thickness(0, 1, 0, 1)));

        var template = new ControlTemplate(typeof(ListBoxItem));
        var grid = new FrameworkElementFactory(typeof(Grid));
        var bar = new FrameworkElementFactory(typeof(Border));
        bar.Name = "Bar";
        bar.SetValue(Border.WidthProperty, 3.0);
        bar.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
        bar.SetValue(Border.BackgroundProperty, Theme.AccentBrush);
        bar.SetValue(Border.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        bar.SetValue(Border.VerticalAlignmentProperty, VerticalAlignment.Center);
        bar.SetValue(Border.HeightProperty, 18.0);
        bar.SetValue(Border.MarginProperty, new Thickness(-6, 0, 0, 0));
        bar.SetValue(UIElement.OpacityProperty, 0.0);
        grid.AppendChild(bar);

        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(ListBoxItem.BackgroundProperty));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(ListBoxItem.PaddingProperty));
        border.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        border.AppendChild(cp);
        grid.AppendChild(border);
        template.VisualTree = grid;
        style.Setters.Add(new Setter(ListBoxItem.TemplateProperty, template));

        var selected = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
        selected.Setters.Add(new Setter(ListBoxItem.BackgroundProperty, Theme.Brush(Theme.Accent, 0x30)));
        selected.Setters.Add(new Setter(ListBoxItem.ForegroundProperty, Theme.TextBrush));
        selected.Setters.Add(new Setter(UIElement.OpacityProperty, 1.0) { TargetName = "Bar" });
        template.Triggers.Add(selected);
        var hover = new Trigger { Property = ListBoxItem.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(ListBoxItem.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF))));
        template.Triggers.Add(hover);
        return style;
    }

    private static Style DarkCheckBoxStyle()
    {
        var style = new Style(typeof(CheckBox));
        style.Setters.Add(new Setter(CheckBox.ForegroundProperty, Theme.TextBrush));
        style.Setters.Add(new Setter(CheckBox.FontSizeProperty, 12.5));
        style.Setters.Add(new Setter(CheckBox.MarginProperty, new Thickness(0, 4, 18, 4)));
        style.Setters.Add(new Setter(CheckBox.VerticalContentAlignmentProperty, VerticalAlignment.Center));

        var template = new ControlTemplate(typeof(CheckBox));
        var track = new FrameworkElementFactory(typeof(Border));
        track.Name = "Track";
        track.SetValue(FrameworkElement.WidthProperty, 38.0);
        track.SetValue(FrameworkElement.HeightProperty, 22.0);
        track.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
        track.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF)));
        var switchGrid = new FrameworkElementFactory(typeof(Grid));
        switchGrid.SetValue(FrameworkElement.WidthProperty, 38.0);
        switchGrid.SetValue(FrameworkElement.HeightProperty, 22.0);
        switchGrid.AppendChild(track);

        var thumb = new FrameworkElementFactory(typeof(Ellipse));
        thumb.Name = "Thumb";
        thumb.SetValue(FrameworkElement.WidthProperty, 18.0);
        thumb.SetValue(FrameworkElement.HeightProperty, 18.0);
        thumb.SetValue(Shape.FillProperty, Brushes.White);
        thumb.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        thumb.SetValue(FrameworkElement.MarginProperty, new Thickness(2));
        switchGrid.AppendChild(thumb);

        var label = new FrameworkElementFactory(typeof(ContentPresenter));
        label.SetValue(ContentPresenter.MarginProperty, new Thickness(10, 0, 0, 0));
        label.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        label.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);

        var panel = new FrameworkElementFactory(typeof(StackPanel));
        panel.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        panel.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        panel.AppendChild(switchGrid);
        panel.AppendChild(label);
        template.VisualTree = panel;
        style.Setters.Add(new Setter(CheckBox.TemplateProperty, template));

        var selected = new Trigger { Property = CheckBox.IsCheckedProperty, Value = true };
        selected.Setters.Add(new Setter(Border.BackgroundProperty, Theme.AccentBrush) { TargetName = "Track" });
        selected.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(18, 2, 2, 2)) { TargetName = "Thumb" });
        template.Triggers.Add(selected);
        return style;
    }

    // 滚动条 / 滑块用 XAML 模板：需要 Track 这种「属性装控件」的部件，代码里拼不出来。
    private const string ScrollBarXaml = """
<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                 TargetType="{x:Type ScrollBar}">
  <Grid Background="Transparent">
    <Track x:Name="PART_Track" IsDirectionReversed="True">
      <Track.DecreaseRepeatButton>
        <RepeatButton Command="ScrollBar.PageUpCommand" Opacity="0" Focusable="False" IsTabStop="False"/>
      </Track.DecreaseRepeatButton>
      <Track.Thumb>
        <Thumb>
          <Thumb.Template>
            <ControlTemplate TargetType="{x:Type Thumb}">
              <Border Background="#45FFFFFF" CornerRadius="3" Margin="2,2"/>
            </ControlTemplate>
          </Thumb.Template>
        </Thumb>
      </Track.Thumb>
      <Track.IncreaseRepeatButton>
        <RepeatButton Command="ScrollBar.PageDownCommand" Opacity="0" Focusable="False" IsTabStop="False"/>
      </Track.IncreaseRepeatButton>
    </Track>
  </Grid>
</ControlTemplate>
""";

    private const string SliderXaml = """
<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                 TargetType="{x:Type Slider}">
  <Grid Height="22" Background="Transparent">
    <Border Height="4" CornerRadius="2" Background="#28FFFFFF" VerticalAlignment="Center"/>
    <Track x:Name="PART_Track">
      <Track.DecreaseRepeatButton>
        <RepeatButton Command="Slider.DecreaseLarge" Focusable="False" IsTabStop="False">
          <RepeatButton.Template>
            <ControlTemplate TargetType="{x:Type RepeatButton}">
              <Border Height="4" CornerRadius="2" Background="{DynamicResource AccentBrush}" VerticalAlignment="Center"/>
            </ControlTemplate>
          </RepeatButton.Template>
        </RepeatButton>
      </Track.DecreaseRepeatButton>
      <Track.Thumb>
        <Thumb Width="16" Height="16" Focusable="False">
          <Thumb.Template>
            <ControlTemplate TargetType="{x:Type Thumb}">
              <Ellipse Fill="White" Stroke="#33000000" StrokeThickness="1"/>
            </ControlTemplate>
          </Thumb.Template>
        </Thumb>
      </Track.Thumb>
      <Track.IncreaseRepeatButton>
        <RepeatButton Command="Slider.IncreaseLarge" Focusable="False" IsTabStop="False">
          <RepeatButton.Template>
            <ControlTemplate TargetType="{x:Type RepeatButton}">
              <Border Background="Transparent"/>
            </ControlTemplate>
          </RepeatButton.Template>
        </RepeatButton>
      </Track.IncreaseRepeatButton>
    </Track>
  </Grid>
</ControlTemplate>
""";

    private static Style DarkScrollBarStyle()
    {
        var style = new Style(typeof(System.Windows.Controls.Primitives.ScrollBar));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.TemplateProperty,
            (ControlTemplate)XamlReader.Parse(ScrollBarXaml)));
        style.Setters.Add(new Setter(FrameworkElement.WidthProperty, 10.0));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.BackgroundProperty, Brushes.Transparent));
        return style;
    }

    private static Style DarkSliderStyle()
    {
        var style = new Style(typeof(Slider));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.TemplateProperty,
            (ControlTemplate)XamlReader.Parse(SliderXaml)));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.BackgroundProperty, Brushes.Transparent));
        style.Setters.Add(new Setter(FrameworkElement.HeightProperty, 22.0));
        return style;
    }

    // ------------------------------------------------------------ 窗口

    private void FitToWorkArea()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            var wa = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
            var visualDpi = VisualTreeHelper.GetDpi(this);
            double dpi = visualDpi.DpiScaleX > 0 ? visualDpi.DpiScaleX : Native.DpiScale(hwnd);
            if (dpi <= 0) dpi = 1;
            double maxW = wa.Width / dpi - 24;
            double maxH = wa.Height / dpi - 24;
            if (maxW >= MinWidth) Width = Math.Min(Width, maxW);
            if (maxH >= MinHeight) Height = Math.Min(Height, maxH);
        }
        catch { }
    }

    private void CenterOnPrimary()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero || !Native.GetWindowRect(hwnd, out var rect)) return;
            var wa = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
            int left = wa.Left + Math.Max(0, (wa.Width - rect.Width) / 2);
            int top = wa.Top + Math.Max(0, (wa.Height - rect.Height) / 2);
            Native.SetWindowPos(hwnd, IntPtr.Zero, left, top, 0, 0,
                Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        }
        catch { }
    }

    private void AnimateIn()
    {
        if (Content is Grid g)
        {
            g.RenderTransformOrigin = new Point(0.5, 0.5);
            var scale = new ScaleTransform(0.965, 0.965);
            g.RenderTransform = scale;
            var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.18 };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(0.965, 1, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,
                new DoubleAnimation(0.965, 1, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
        }
        BeginAnimation(OpacityProperty, null);
        Opacity = 0;
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
        Activate();
    }

    private static void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", path) { UseShellExecute = true });
        }
        catch { }
    }

    private static void OpenFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch { }
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { }
    }

    private static void Copy(string text)
    {
        try { Clipboard.SetText(text); } catch { }
    }

    private static string ToolLabel(string tool) => tool switch
    {
        "pen" => "钢笔",
        "highlighter" => "荧光笔",
        "drawLine" => "直线",
        "eraser" => "橡皮",
        "hand" => "手型",
        "selectRegion" => "套索",
        "selectRect" => "框选",
        "selectObject" => "对象",
        "text" => "文字",
        "laser" => "激光笔",
        "laserPointerPen" => "激光笔",
        "laserPointerHighlighter" => "激光荧光",
        "verticalSpace" => "插入空间",
        _ => tool,
    };

    private static string SizeLabel(string size) => size switch
    {
        "veryThin" => "极细",
        "thin" => "细",
        "medium" => "中",
        "thick" => "粗",
        "veryThick" => "极粗",
        _ => size,
    };

    private static string StyleLabel(string style) => style switch
    {
        "plain" => "实线",
        "dash" => "虚线",
        "dashDot" => "点划",
        "dot" => "点线",
        "none" => "无线",
        _ => style,
    };
}
