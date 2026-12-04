using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using PenPad.Core;

namespace PenPad.UI;

/// <summary>
/// 深色侧边栏设置窗口：左侧导航，右侧页面；笔盘页带实时圆盘预览。
/// </summary>
internal sealed class SettingsWindow : Window
{
    private const string ProjectUrl = "https://github.com/Enkrid-Rao/PenPad";
    private const string DocsUrl = ProjectUrl + "/blob/main/docs/usage-guide.md";

    private sealed class TriggerRow
    {
        public Grid Root = null!;
        public TextBox Key = null!;
        public TextBox Action = null!;
    }

    private readonly AppConfig _cfg;
    private readonly ListBox _presetList = new();
    private readonly RadialView _preview = new();
    private readonly TextBox _label = new();
    private readonly TextBox _tool = new();
    private readonly TextBox _size = new();
    private readonly TextBox _color = new();
    private readonly TextBox _style = new();
    private readonly CheckBox _inCycle = new();
    private readonly CheckBox _enabled = new();
    private readonly TextBox _target = new();
    private readonly UniformGrid _triggerPanel = new() { Columns = 2 };
    private readonly List<TriggerRow> _triggerRows = new();
    private readonly ContentControl _pageHost = new();
    private readonly TextBlock _status = new();
    private readonly List<Button> _navButtons = new();
    private readonly List<UIElement> _pages = new();
    private readonly Slider _dwell = new();
    private readonly Slider _timeout = new();
    private readonly Slider _hudMs = new();
    private readonly Slider _openMs = new();
    private readonly Slider _textDelay = new();
    private readonly TextBlock _dwellValue = new();
    private readonly TextBlock _timeoutValue = new();
    private readonly TextBlock _hudValue = new();
    private readonly TextBlock _openValue = new();
    private readonly TextBlock _textDelayValue = new();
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
    private readonly TextBox _accent = new();
    private readonly TextBlock _stateText = new();
    private readonly TextBlock _previewLabel = new();
    private readonly TextBlock _previewMeta = new();
    private readonly Ellipse _previewDot = new();
    private int _selected = -1;
    private bool _loading;

    public event Action? Saved;

    public SettingsWindow(AppConfig cfg)
    {
        _cfg = cfg;
        Title = "PenPad 设置";
        Width = 1200;
        Height = 960;
        MinWidth = 1040;
        MinHeight = 660;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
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
        Content = BuildShell();
        LoadAll();

        Loaded += (_, _) =>
        {
            CenterOnPrimary();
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
    }

    private UIElement BuildShell()
    {
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(60) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(72) });

        var shell = new Border
        {
            Background = new LinearGradientBrush(
                Color.FromRgb(0x1C, 0x1C, 0x1E), Color.FromRgb(0x0E, 0x0E, 0x10), 90),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(24),
            Effect = new DropShadowEffect
            {
                BlurRadius = 50,
                ShadowDepth = 14,
                Opacity = 0.55,
                Color = Colors.Black,
            },
        };
        Grid.SetRowSpan(shell, 3);
        root.Children.Add(shell);

        // header：左侧品牌，右侧系统窗控；不加粗分隔线，让内容自己形成层级。
        var header = new Grid { Margin = new Thickness(26, 0, 16, 0) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) DragMove();
        };

        var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var dot = new Ellipse
        {
            Width = 8,
            Height = 8,
            Fill = Theme.AccentBrush,
            Margin = new Thickness(0, 0, 11, 0),
        };
        brand.Children.Add(dot);
        brand.Children.Add(new TextBlock
        {
            Text = "PenPad",
            FontSize = 16,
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

        // body: sidebar + page host
        var body = new Grid { Margin = new Thickness(18, 0, 18, 0) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(208) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var sidebar = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x0B, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 18, 0),
        };
        var sidebarStack = new StackPanel();
        sidebarStack.Children.Add(new TextBlock
        {
            Text = "设置",
            FontSize = 11,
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
            sidebarStack.Children.Add(b);
        }
        sidebarStack.Children.Add(new TextBlock
        {
            Text = "v2.4.1 · Xournal++ 1.3.8",
            FontSize = 10.5,
            Foreground = Theme.TextFaintBrush,
            Margin = new Thickness(12, 24, 0, 0),
        });
        sidebar.Child = sidebarStack;
        body.Children.Add(sidebar);

        _pageHost.Margin = new Thickness(0, 0, 0, 0);
        _pageHost.RenderTransform = new TranslateTransform();
        var pageScroll = new ScrollViewer
        {
            Content = _pageHost,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Background = Brushes.Transparent,
            Padding = new Thickness(0, 0, 2, 0),
        };
        Grid.SetColumn(pageScroll, 1);
        body.Children.Add(pageScroll);
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        // footer
        var footer = new Grid { Margin = new Thickness(26, 0, 22, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _status.Text = "修改后点击「保存并应用」；配置会写入 %LOCALAPPDATA%\\PenPad\\config.json";
        _status.FontSize = 11;
        _status.Foreground = Theme.TextFaintBrush;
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

        _pages.Add(PageWrap("笔盘", "把常用笔、橡皮和选择工具放进径向菜单。", BuildPresetPage()));
        _pages.Add(PageWrap("按键", "把数位板按键映射到圆盘和常用动作。", BuildTriggerPage()));
        _pages.Add(PageWrap("行为", "调整选取方式、动画和屏幕反馈。", BuildBehaviorPage()));
        _pages.Add(PageWrap("驱动", "检查数位板驱动与笔侧键状态。", BuildDriverPage()));
        _pages.Add(PageWrap("诊断", "查看运行时状态，排查命令是否送达。", BuildDiagnosticsPage()));
        _pages.Add(PageWrap("关于", "版本、兼容性与项目入口。", BuildAboutPage()));
        ShowPage(0);

        return root;
    }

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
        var b = new Button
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
        return b;
    }

    private void ShowPage(int index)
    {
        if (index < 0 || index >= _pages.Count) return;
        _pageHost.Content = _pages[index];
        _pageHost.BeginAnimation(OpacityProperty, null);
        _pageHost.Opacity = 0;
        _pageHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
        if (_pageHost.RenderTransform is TranslateTransform tt)
        {
            tt.BeginAnimation(TranslateTransform.YProperty, null);
            tt.Y = 8;
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            });
        }
        for (int i = 0; i < _navButtons.Count; i++)
        {
            bool on = i == index;
            _navButtons[i].Background = on
                ? Theme.Brush(Theme.Accent, 0x26)
                : Brushes.Transparent;
            _navButtons[i].BorderThickness = new Thickness(0);
            _navButtons[i].Foreground = on ? Theme.TextBrush : Theme.TextDimBrush;
            _navButtons[i].FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    // ------------------------------------------------------------ 笔盘页

    private UIElement BuildPresetPage()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // list
        var listCard = Card();
        listCard.Margin = new Thickness(0, 0, 14, 0);
        var listStack = new StackPanel();
        listStack.Children.Add(SectionTitle("预设"));
        _presetList.Background = Brushes.Transparent;
        _presetList.BorderThickness = new Thickness(0);
        _presetList.Height = 460;
        _presetList.ItemTemplate = PresetItemTemplate();
        _presetList.SelectionChanged += (_, _) => LoadSelectedPreset();
        listStack.Children.Add(_presetList);

        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(SmallButton("+ 新增", AddPreset));
        buttons.Children.Add(SmallButton("− 删除", RemovePreset));
        buttons.Children.Add(SmallButton("↑", () => MovePreset(-1)));
        buttons.Children.Add(SmallButton("↓", () => MovePreset(1)));
        listStack.Children.Add(buttons);
        listCard.Child = listStack;
        Grid.SetColumn(listCard, 0);
        grid.Children.Add(listCard);

        // editor
        var editCard = Card();
        editCard.Margin = new Thickness(0, 0, 14, 0);
        var edit = new StackPanel();
        edit.Children.Add(SectionTitle("当前预设"));
        edit.Children.Add(Field("名称", _label));
        edit.Children.Add(Field("工具", _tool));
        edit.Children.Add(Field("粗细", _size));
        edit.Children.Add(Field("颜色", _color));
        edit.Children.Add(Field("线型", _style));
        var checks = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        _inCycle.Content = "左右循环";
        _enabled.Content = "启用";
        _inCycle.Foreground = _enabled.Foreground = Theme.TextBrush;
        _inCycle.Margin = new Thickness(0, 0, 16, 0);
        checks.Children.Add(_inCycle);
        checks.Children.Add(_enabled);
        edit.Children.Add(checks);
        edit.Children.Add(TintedButton("应用修改", () =>
        {
            ApplySelectedPreset();
            RefreshPreview();
        }));
        edit.Children.Add(new TextBlock
        {
            Text = "工具：pen / highlighter / eraser / hand / selectRegion / selectRect / text / laser\n" +
                   "粗细：veryThin / thin / medium / thick / veryThick\n颜色：6 位十六进制，不带 #",
            FontSize = 11.5,
            Foreground = Theme.TextFaintBrush,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 12, 0, 0),
            LineHeight = 18,
        });
        editCard.Child = edit;
        Grid.SetColumn(editCard, 1);
        grid.Children.Add(editCard);

        // live preview
        var previewCard = Card();
        var previewStack = new StackPanel();
        previewStack.Children.Add(SectionTitle("实时预览"));
        var previewFrame = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x08, 0x08, 0x0A)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 0),
        };
        _preview.Width = 326;
        _preview.Height = 326;
        _preview.HorizontalAlignment = HorizontalAlignment.Center;
        _preview.MouseLeftButtonDown += (_, e) =>
        {
            var p = e.GetPosition(_preview);
            int hit = _preview.HitTestLocal(p.X, p.Y);
            if (hit > 0 && hit <= _cfg.Presets.Count) _presetList.SelectedIndex = hit - 1;
        };
        previewFrame.Child = _preview;
        previewStack.Children.Add(previewFrame);

        var summary = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x08, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(2, 12, 2, 0),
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

        previewStack.Children.Add(new TextBlock
        {
            Text = "点击扇区可选中对应预设；预览会随预设变化更新。",
            FontSize = 11,
            Foreground = Theme.TextFaintBrush,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 17,
            Margin = new Thickness(2, 12, 0, 0),
        });

        var tips = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x06, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 11, 14, 11),
            Margin = new Thickness(2, 10, 2, 0),
        };
        var tipStack = new StackPanel();
        tipStack.Children.Add(new TextBlock
        {
            Text = "圆盘交互",
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = Theme.TextDimBrush,
            Margin = new Thickness(0, 0, 0, 8),
        });
        void AddTip(string key, string desc)
        {
            var line = new TextBlock { FontSize = 11.5, Margin = new Thickness(0, 2, 0, 2) };
            line.Inlines.Add(new Run(key) { Foreground = Theme.AccentBrush, FontWeight = FontWeights.SemiBold });
            line.Inlines.Add(new Run("   " + desc) { Foreground = Theme.TextFaintBrush });
            tipStack.Children.Add(line);
        }
        AddTip("点击", "选中当前扇区");
        AddTip("中心键", "橡皮 / 确认");
        AddTip("Esc", "取消并关闭");
        tips.Child = tipStack;
        previewStack.Children.Add(tips);

        previewCard.Child = previewStack;
        Grid.SetColumn(previewCard, 2);
        grid.Children.Add(previewCard);

        return grid;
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
        stack.Children.Add(SectionTitle("按键映射"));
        stack.Children.Add(new TextBlock
        {
            Text = "每个触发键一行。键支持 F12、Ctrl+Alt+PageUp、F3 等；右侧是动作名。",
            FontSize = 11.5,
            Foreground = Theme.TextFaintBrush,
            Margin = new Thickness(0, 0, 0, 10),
        });
        _triggerPanel.Margin = new Thickness(0, 2, 0, 0);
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
        card.VerticalAlignment = VerticalAlignment.Top;
        return card;
    }

    private void AddTriggerRow(string key, string action)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 12, 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(132) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });

        var keyBox = new TextBox { Text = key, Margin = new Thickness(0, 0, 8, 0) };
        var actBox = new TextBox { Text = action, Margin = new Thickness(0, 0, 6, 0) };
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
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)),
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
        };
        _triggerRows.Add(tr);
        _triggerPanel.Children.Add(row);
    }

    // ------------------------------------------------------------ 行为页

    private UIElement BuildBehaviorPage()
    {
        var card = Card();
        var stack = new StackPanel();
        stack.Children.Add(SectionTitle("行为与视觉"));
        stack.Children.Add(Field("目标进程", _target));

        var columns = new Grid { Margin = new Thickness(0, 2, 0, 0) };
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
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
            commitWrap.Children.Add(rb);
        }
        left.Children.Add(commitWrap);
        left.Children.Add(Hint("点击扇区/中心/打开键/笔侧键 1 确认；松开在笔离开板或抬笔时确认。"));

        left.Children.Add(ChoiceTitle("松开的判定"));
        var releaseWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) };
        foreach (var rb in new[] { _releaseLeave, _releaseTip, _releaseBoth })
        {
            StyleRadio(rb);
            releaseWrap.Children.Add(rb);
        }
        left.Children.Add(releaseWrap);
        left.Children.Add(Hint("离开板：HID in-range 从 1 变 0；抬笔：笔尖位从 1 变 0。"));

        left.Children.Add(ChoiceTitle("扇区文字"));
        var textWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) };
        foreach (var rb in new[] { _textHover, _textAlways, _textNever })
        {
            StyleRadio(rb);
            textWrap.Children.Add(rb);
        }
        left.Children.Add(textWrap);

        right.Children.Add(SliderRow("文字出现延迟", 0, 400, _textDelay, _textDelayValue, "ms"));
        _showHints.Foreground = Theme.TextBrush;
        _showHints.Margin = new Thickness(0, 0, 0, 4);
        right.Children.Add(_showHints);
        right.Children.Add(SliderRow("停留确认", 80, 500, _dwell, _dwellValue, "ms"));
        right.Children.Add(SliderRow("圆盘超时", 2000, 15000, _timeout, _timeoutValue, "ms"));
        right.Children.Add(SliderRow("HUD 时长", 400, 3000, _hudMs, _hudValue, "ms"));
        right.Children.Add(SliderRow("开启动画", 60, 400, _openMs, _openValue, "ms"));
        right.Children.Add(Field("强调色", _accent));
        var swatches = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var hex in new[] { "0A84FF", "64D2FF", "30D158", "FFD60A", "FF453A", "BF5AF2" })
        {
            string h = hex;
            var b = new Button
            {
                Width = 26,
                Height = 26,
                Margin = new Thickness(0, 0, 8, 0),
                Background = new SolidColorBrush(Theme.ParseColor(h, Theme.Accent)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Template = FlatButtonTemplate(),
            };
            b.Click += (_, _) => _accent.Text = h;
            swatches.Children.Add(b);
        }
        right.Children.Add(swatches);
        right.Children.Add(new TextBlock
        {
            Text = "强调色影响外圈、进度环和预设小点。",
            FontSize = 11,
            Foreground = Theme.TextFaintBrush,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0),
        });

        stack.Children.Add(columns);
        card.Child = stack;
        card.VerticalAlignment = VerticalAlignment.Top;
        return card;
    }

    // ------------------------------------------------------------ 驱动 / 诊断 / 关于

    private UIElement BuildDriverPage()
    {
        var card = Card();
        var stack = new StackPanel();
        stack.Children.Add(SectionTitle("Gaomon 驱动"));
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
        card.VerticalAlignment = VerticalAlignment.Top;
        card.Child = stack;
        return card;
    }

    private UIElement BuildDiagnosticsPage()
    {
        var card = Card();
        var stack = new StackPanel();
        stack.Children.Add(SectionTitle("诊断"));
        stack.Children.Add(new TextBlock
        {
            Text = "遇到“按了没反应 / 圆盘不在笔尖 / 笔不能选”时，先跑这两个诊断，把日志末尾发我。",
            FontSize = 11.5,
            Foreground = Theme.TextFaintBrush,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12),
        });
        var buttons = new WrapPanel();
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
        _stateText.Text = "点击「刷新状态」读取 Xournal++ 插件写回的 state.ini。";
        stack.Children.Add(_stateText);
        card.VerticalAlignment = VerticalAlignment.Top;
        card.Child = stack;
        return card;
    }

    private UIElement BuildAboutPage()
    {
        var card = Card();
        var stack = new StackPanel();
        stack.Children.Add(SectionTitle("PenPad v" + (typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3) ?? "2.4.0")));
        stack.Children.Add(new TextBlock
        {
            Text = "基于 XpPenPad 重写的数位板径向笔盘，面向 Xournal++ 1.3.8。\n" +
                   "单命令插件协议：PenPad 写 command.txt + Ctrl+Alt+F13，插件执行后写 state.ini。\n" +
                   "MIT License；项目主页：" + ProjectUrl,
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
        card.VerticalAlignment = VerticalAlignment.Top;
        card.Child = stack;
        return card;
    }

    // ------------------------------------------------------------ 数据

    private void LoadAll()
    {
        _loading = true;
        _target.Text = _cfg.TargetProcess;
        _dwell.Minimum = 80; _dwell.Maximum = 500; _dwell.Value = _cfg.Menu.DwellMs;
        _timeout.Minimum = 2000; _timeout.Maximum = 15000; _timeout.Value = _cfg.Menu.TimeoutMs;
        _hudMs.Minimum = 400; _hudMs.Maximum = 3000; _hudMs.Value = _cfg.Hud.DurationMs;
        _openMs.Minimum = 60; _openMs.Maximum = 400; _openMs.Value = _cfg.Menu.OpenMs;
        _textDelay.Minimum = 0; _textDelay.Maximum = 400; _textDelay.Value = _cfg.Menu.TextDelayMs;
        _dwell.ValueChanged += (_, _) => _dwellValue.Text = ((int)_dwell.Value) + " ms";
        _timeout.ValueChanged += (_, _) => _timeoutValue.Text = ((int)_timeout.Value) + " ms";
        _hudMs.ValueChanged += (_, _) => _hudValue.Text = ((int)_hudMs.Value) + " ms";
        _openMs.ValueChanged += (_, _) => _openValue.Text = ((int)_openMs.Value) + " ms";
        _textDelay.ValueChanged += (_, _) => _textDelayValue.Text = ((int)_textDelay.Value) + " ms";
        _dwellValue.Text = ((int)_dwell.Value) + " ms";
        _timeoutValue.Text = ((int)_timeout.Value) + " ms";
        _hudValue.Text = ((int)_hudMs.Value) + " ms";
        _openValue.Text = ((int)_openMs.Value) + " ms";
        _textDelayValue.Text = ((int)_textDelay.Value) + " ms";
        _accent.Text = _cfg.Menu.Accent;

        _commitClick.IsChecked = _cfg.Menu.CommitMode == "click";
        _commitRelease.IsChecked = _cfg.Menu.CommitMode == "release";
        _commitSecond.IsChecked = _cfg.Menu.CommitMode == "secondpress";
        _commitDwell.IsChecked = _cfg.Menu.CommitMode == "dwell";
        _releaseLeave.IsChecked = _cfg.Menu.ReleaseTrigger == "leave";
        _releaseTip.IsChecked = _cfg.Menu.ReleaseTrigger == "tipup";
        _releaseBoth.IsChecked = _cfg.Menu.ReleaseTrigger == "both";
        _textHover.IsChecked = _cfg.Menu.TextMode == "hover";
        _textAlways.IsChecked = _cfg.Menu.TextMode == "always";
        _textNever.IsChecked = _cfg.Menu.TextMode == "never";
        _showHints.IsChecked = _cfg.Menu.ShowHints;

        _presetList.ItemsSource = null;
        _presetList.ItemsSource = _cfg.Presets;
        if (_cfg.Presets.Count > 0) _presetList.SelectedIndex = 0;

        _triggerPanel.Children.Clear();
        _triggerRows.Clear();
        foreach (var b in _cfg.Bindings)
            AddTriggerRow(b.Chord.Display, b.Action);

        RefreshPreview();
        _loading = false;
        LoadSelectedPreset();
    }

    private void LoadSelectedPreset()
    {
        if (_loading) return;
        _selected = CurrentPresetIndex();
        if (_selected < 0 || _selected >= _cfg.Presets.Count) return;
        var p = _cfg.Presets[_selected];
        _label.Text = p.Label;
        _tool.Text = p.Tool;
        _size.Text = p.Size;
        _color.Text = p.ColorHex;
        _style.Text = p.LineStyle;
        _inCycle.IsChecked = p.InCycle;
        _enabled.IsChecked = p.Enabled;
        RefreshPreview();
    }

    private int CurrentPresetIndex()
    {
        if (_presetList.SelectedItem is Preset selected)
        {
            int index = _cfg.Presets.IndexOf(selected);
            if (index >= 0)
            {
                _selected = index;
                return index;
            }
        }
        return _selected >= 0 && _selected < _cfg.Presets.Count ? _selected : -1;
    }

    private void ApplySelectedPreset()
    {
        int index = CurrentPresetIndex();
        if (index < 0) return;
        _selected = index;
        var p = _cfg.Presets[index];
        if (!string.IsNullOrWhiteSpace(_label.Text)) p.Label = _label.Text.Trim();
        if (!string.IsNullOrWhiteSpace(_tool.Text)) p.Tool = _tool.Text.Trim();
        if (!string.IsNullOrWhiteSpace(_size.Text)) p.Size = _size.Text.Trim();
        p.Color = new string(_color.Text.Where(Uri.IsHexDigit).ToArray()).ToLowerInvariant();
        if (p.Color.Length != 6) p.Color = "111111";
        p.LineStyle = string.IsNullOrWhiteSpace(_style.Text) ? "plain" : _style.Text.Trim();
        p.InCycle = _inCycle.IsChecked == true;
        p.Enabled = _enabled.IsChecked == true;
        _presetList.Items.Refresh();
    }

    private void AddPreset()
    {
        _cfg.Presets.Add(new Preset
        {
            Id = "preset-" + Guid.NewGuid().ToString("N")[..6],
            Label = "新预设",
            Tool = "pen",
            Size = "medium",
            Color = "111111",
            LineStyle = "plain",
            InCycle = true,
            Enabled = true,
        });
        _presetList.Items.Refresh();
        _presetList.SelectedIndex = _cfg.Presets.Count - 1;
        RefreshPreview();
    }

    private void RemovePreset()
    {
        int index = CurrentPresetIndex();
        if (index < 0 || _cfg.Presets.Count <= 1) return;
        _cfg.Presets.RemoveAt(index);
        _presetList.SelectedIndex = Math.Min(index, _cfg.Presets.Count - 1);
        _selected = _presetList.SelectedIndex;
        LoadSelectedPreset();
        RefreshPreview();
    }

    private void MovePreset(int delta)
    {
        int source = CurrentPresetIndex();
        if (source < 0) return;

        // 先把编辑器里的改动写回当前预设，否则上下移动会把未保存的文字丢掉。
        ApplySelectedPreset();
        source = CurrentPresetIndex();
        int target = source + delta;
        if (source < 0 || target < 0 || target >= _cfg.Presets.Count) return;

        var moved = _cfg.Presets[source];
        _cfg.Presets.RemoveAt(source);
        _cfg.Presets.Insert(target, moved);

        // 刷新后 SelectedIndex 可能按“对象”保持不变，不能依赖 SelectionChanged 来更新 _selected。
        _presetList.SelectedIndex = target;
        _selected = target;
        LoadSelectedPreset();
        RefreshPreview();
    }

    private void RefreshPreview()
    {
        var presets = _cfg.Presets.Where(p => p.Enabled).ToList();
        var options = new MenuOptions
        {
            OuterRadius = 150,
            InnerRadius = 54,
            GapDeg = _cfg.Menu.GapDeg,
            Accent = _cfg.Menu.Accent,
            TextMode = "hover",
            TextDelayMs = 0,
            ShowHints = false,
        };
        _preview.SetPresets(presets, options);
        _preview.SetOpenProgress(1);
        var selected = _presetList.SelectedItem as Preset;
        int index = selected is null ? -1 : presets.FindIndex(p => ReferenceEquals(p, selected) || p.Id == selected.Id);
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

    // ------------------------------------------------------------ 保存

    private void SaveAll()
    {
        try
        {
            ApplySelectedPreset();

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

            _cfg.Triggers = triggers;
            _cfg.TargetProcess = string.IsNullOrWhiteSpace(_target.Text) ? "xournalpp.exe" : _target.Text.Trim();
            _cfg.Menu.DwellMs = (int)_dwell.Value;
            _cfg.Menu.TimeoutMs = (int)_timeout.Value;
            _cfg.Menu.OpenMs = (int)_openMs.Value;
            _cfg.Hud.DurationMs = (int)_hudMs.Value;
            _cfg.Menu.CommitMode = _commitRelease.IsChecked == true ? "release"
                                 : _commitSecond.IsChecked == true ? "secondpress"
                                 : _commitDwell.IsChecked == true ? "dwell" : "click";
            _cfg.Menu.ReleaseTrigger = _releaseTip.IsChecked == true ? "tipup"
                                     : _releaseBoth.IsChecked == true ? "both" : "leave";
            _cfg.Menu.TextMode = _textAlways.IsChecked == true ? "always"
                               : _textNever.IsChecked == true ? "never" : "hover";
            _cfg.Menu.TextDelayMs = (int)_textDelay.Value;
            _cfg.Menu.ShowHints = _showHints.IsChecked == true;
            _cfg.Menu.Accent = new string(_accent.Text.Where(Uri.IsHexDigit).ToArray()).ToLowerInvariant();
            if (_cfg.Menu.Accent.Length != 6) _cfg.Menu.Accent = "0A84FF";

            _cfg.Normalize();
            ConfigStore.Save(_cfg);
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

        var titleBlock = new TextBlock
        {
            Text = title,
            FontSize = 26,
            FontWeight = FontWeights.SemiBold,
            Foreground = Theme.TextBrush,
            Margin = new Thickness(2, 0, 0, 4),
        };
        page.Children.Add(titleBlock);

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

    private Border Card() => new()
    {
        Background = new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)),
        CornerRadius = new CornerRadius(18),
        Padding = new Thickness(18),
        Margin = new Thickness(0, 0, 0, 0),
        BorderBrush = new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)),
        BorderThickness = new Thickness(1),
    };

    private static TextBlock SectionTitle(string text) => new()
    {
        Text = text,
        FontSize = 14,
        FontWeight = FontWeights.SemiBold,
        Foreground = Theme.TextBrush,
        Margin = new Thickness(0, 0, 0, 14),
    };

    private static TextBlock ChoiceTitle(string text) => new()
    {
        Text = text,
        FontSize = 11.5,
        Foreground = Theme.TextDimBrush,
        Margin = new Thickness(0, 12, 0, 6),
    };

    private static TextBlock Hint(string text) => new()
    {
        Text = text,
        FontSize = 11,
        Foreground = Theme.TextFaintBrush,
        TextWrapping = TextWrapping.Wrap,
        LineHeight = 17,
        Margin = new Thickness(0, 0, 0, 4),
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

    private FrameworkElement Field(string label, TextBox box)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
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

    private FrameworkElement SliderRow(string label, double min, double max, Slider slider, TextBlock value, string unit)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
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
        slider.Height = 22;
        slider.Foreground = Theme.AccentBrush;
        slider.Background = new SolidColorBrush(Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF));
        slider.Margin = new Thickness(0, 3, 0, 0);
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
                ? Theme.AccentBrush
                : new SolidColorBrush(Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF)),
            Foreground = primary ? Brushes.White : Theme.TextBrush,
            BorderBrush = primary
                ? Brushes.Transparent
                : new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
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
        return b;
    }

    private Button TintedButton(string text, Action click)
    {
        var b = MakeButton(text, false, click);
        b.Background = Theme.Brush(Theme.Accent, 0x2A);
        b.Foreground = Theme.AccentBrush;
        b.BorderBrush = Brushes.Transparent;
        b.FontWeight = FontWeights.SemiBold;
        b.HorizontalAlignment = HorizontalAlignment.Stretch;
        b.HorizontalContentAlignment = HorizontalAlignment.Center;
        b.Margin = new Thickness(0, 2, 0, 0);
        return b;
    }

    private static ControlTemplate FlatButtonTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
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
        hover.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        hover.SetValue(UIElement.OpacityProperty, 0.0);
        hover.SetValue(UIElement.IsHitTestVisibleProperty, false);

        var grid = new FrameworkElementFactory(typeof(Grid));
        grid.AppendChild(border);
        grid.AppendChild(hover);

        var template = new ControlTemplate(typeof(Button)) { VisualTree = grid };
        var over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        var overSetter = new Setter(UIElement.OpacityProperty, 0.06) { TargetName = "Hover" };
        over.Setters.Add(overSetter);
        template.Triggers.Add(over);

        var press = new Trigger { Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, Value = true };
        var pressSetter = new Setter(UIElement.OpacityProperty, 0.12) { TargetName = "Hover" };
        press.Setters.Add(pressSetter);
        template.Triggers.Add(press);
        return template;
    }

    private static Style DarkTextBoxStyle()
    {
        var style = new Style(typeof(TextBox));
        style.Setters.Add(new Setter(TextBox.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF))));
        style.Setters.Add(new Setter(TextBox.ForegroundProperty, Theme.TextBrush));
        style.Setters.Add(new Setter(TextBox.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF))));
        style.Setters.Add(new Setter(TextBox.BorderThicknessProperty, new Thickness(1)));
        style.Setters.Add(new Setter(TextBox.PaddingProperty, new Thickness(10, 7, 10, 7)));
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
        style.Triggers.Add(focus);
        var hover = new Trigger { Property = TextBox.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(TextBox.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF))));
        style.Triggers.Add(hover);
        return style;
    }

    private static Style DarkListItemStyle()
    {
        var style = new Style(typeof(ListBoxItem));
        style.Setters.Add(new Setter(ListBoxItem.BackgroundProperty, Brushes.Transparent));
        style.Setters.Add(new Setter(ListBoxItem.ForegroundProperty, Theme.TextBrush));
        style.Setters.Add(new Setter(ListBoxItem.PaddingProperty, new Thickness(10, 8, 10, 8)));
        style.Setters.Add(new Setter(ListBoxItem.MarginProperty, new Thickness(0, 1, 0, 1)));
        var template = new ControlTemplate(typeof(ListBoxItem));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(ListBoxItem.BackgroundProperty));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(ListBoxItem.PaddingProperty));
        border.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        border.AppendChild(cp);
        template.VisualTree = border;
        style.Setters.Add(new Setter(ListBoxItem.TemplateProperty, template));
        var selected = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
        selected.Setters.Add(new Setter(ListBoxItem.BackgroundProperty, Theme.Brush(Theme.Accent, 0x2E)));
        selected.Setters.Add(new Setter(ListBoxItem.ForegroundProperty, Theme.TextBrush));
        style.Triggers.Add(selected);
        var hover = new Trigger { Property = ListBoxItem.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(ListBoxItem.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF))));
        style.Triggers.Add(hover);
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
        track.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)));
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

    // ------------------------------------------------------------ 窗口

    private void FitToWorkArea()
    {
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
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
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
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
        "eraser" => "橡皮",
        "hand" => "手型",
        "selectRegion" => "套索",
        "selectRect" => "框选",
        "text" => "文字",
        "laser" => "激光笔",
        _ => tool,
    };

    private static string SizeLabel(string size) => size switch
    {
        "veryThin" => "极细",
        "thin" => "细",
        "medium" => "中",
        "thick" => "粗",
        "veryThick" => "极粗",
        _ => "",
    };
}
