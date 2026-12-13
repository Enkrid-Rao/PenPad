using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PenPad.Core;

internal sealed class Preset : INotifyPropertyChanged
{
    private string _id = "";
    private string _label = "";
    private string _tool = "pen";
    private string _size = "medium";
    private string _color = "111111";
    private string _lineStyle = "plain";
    private string _icon = "";
    private bool _inCycle = true;
    private bool _enabled = true;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Id { get => _id; set => Set(ref _id, value); }
    public string Label { get => _label; set => Set(ref _label, value); }
    public string Tool { get => _tool; set => Set(ref _tool, value); }
    public string Size { get => _size; set => Set(ref _size, value); }
    public string LineStyle { get => _lineStyle; set => Set(ref _lineStyle, value); }
    public string Icon { get => _icon; set => Set(ref _icon, value); }
    public bool InCycle { get => _inCycle; set => Set(ref _inCycle, value); }
    public bool Enabled { get => _enabled; set => Set(ref _enabled, value); }

    /// <summary>改颜色要连带通知所有派生属性，列表里的色点才会跟着变。</summary>
    public string Color
    {
        get => _color;
        set
        {
            if (_color == value) return;
            _color = value;
            Raise();
            Raise(nameof(Rgb));
            Raise(nameof(MediaColor));
            Raise(nameof(SwatchBrush));
            Raise(nameof(ColorHex));
        }
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Raise(name);
    }

    private void Raise([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    [JsonIgnore]
    public uint Rgb
    {
        get
        {
            var hex = new string(Color.Where(Uri.IsHexDigit).ToArray());
            return hex.Length == 6 && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)
                ? v : 0x111111;
        }
    }

    [JsonIgnore]
    public System.Windows.Media.Color MediaColor => System.Windows.Media.Color.FromRgb(
        (byte)(Rgb >> 16), (byte)(Rgb >> 8), (byte)Rgb);

    [JsonIgnore]
    public System.Windows.Media.Brush SwatchBrush => new System.Windows.Media.SolidColorBrush(MediaColor);

    public string ColorHex => Rgb.ToString("x6");

    /// <summary>不复制的副本：事件字段也清空，避免草稿和正式配置共享订阅者。</summary>
    public Preset Clone() => new()
    {
        Id = Id,
        Label = Label,
        Tool = Tool,
        Size = Size,
        Color = Color,
        LineStyle = LineStyle,
        Icon = Icon,
        InCycle = InCycle,
        Enabled = Enabled,
    };
}

internal sealed class MenuOptions
{
    public double OuterRadius { get; set; } = 176;
    public double InnerRadius { get; set; } = 62;
    public int DwellMs { get; set; } = 170;
    public int TimeoutMs { get; set; } = 8000;
    public int OpenMs { get; set; } = 180;
    public int CloseMs { get; set; } = 110;
    public double GapDeg { get; set; } = 1.8;
    public bool ShowHints { get; set; } = false;

    /// <summary>click | secondPress | dwell | release</summary>
    public string CommitMode { get; set; } = "click";

    /// <summary>leave | tipUp | both</summary>
    public string ReleaseTrigger { get; set; } = "leave";

    /// <summary>always | hover | never</summary>
    public string TextMode { get; set; } = "hover";

    public int TextDelayMs { get; set; } = 80;
    public string Accent { get; set; } = "0A84FF";

    public MenuOptions Clone() => new()
    {
        OuterRadius = OuterRadius,
        InnerRadius = InnerRadius,
        DwellMs = DwellMs,
        TimeoutMs = TimeoutMs,
        OpenMs = OpenMs,
        CloseMs = CloseMs,
        GapDeg = GapDeg,
        ShowHints = ShowHints,
        CommitMode = CommitMode,
        ReleaseTrigger = ReleaseTrigger,
        TextMode = TextMode,
        TextDelayMs = TextDelayMs,
        Accent = Accent,
    };
}

internal sealed class HudOptions
{
    public bool Enabled { get; set; } = true;
    public int DurationMs { get; set; } = 1200;
    public int OffsetX { get; set; } = 30;
    public int OffsetY { get; set; } = 30;

    public HudOptions Clone() => new()
    {
        Enabled = Enabled,
        DurationMs = DurationMs,
        OffsetX = OffsetX,
        OffsetY = OffsetY,
    };
}

/// <summary>
/// 光标行为。Xournal++ 在 Windows Ink 笔下半悬空时系统光标不跟笔走，
/// 光标停点一旦落在窗口缩放边框里，换笔时 Windows 重新求值就会冒出 ↔。
/// 这两项就是修掉它的开关。
/// </summary>
internal sealed class CursorOptions
{
    /// <summary>笔在板面范围内时，把系统光标同步到笔尖（方案 A / 治本）。</summary>
    public bool FollowPen { get; set; } = true;

    /// <summary>笔在板面范围内时，若光标是窗口缩放箭头就压回工具光标（兜底）。</summary>
    public bool SuppressResizeCursor { get; set; } = true;

    public CursorOptions Clone() => new()
    {
        FollowPen = FollowPen,
        SuppressResizeCursor = SuppressResizeCursor,
    };
}

internal sealed class AppConfig
{
    public int Version { get; set; } = 1;
    public string TargetProcess { get; set; } = "xournalpp.exe";
    public Dictionary<string, string> Triggers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public MenuOptions Menu { get; set; } = new();
    public HudOptions Hud { get; set; } = new();
    public CursorOptions Cursor { get; set; } = new();
    public List<string> Cycle { get; set; } = new();
    public List<Preset> Presets { get; set; } = new();

    [JsonIgnore]
    public List<TriggerBinding> Bindings { get; private set; } = new();

    /// <summary>深拷贝一份可安全改动的草稿；Bindings 由 Normalize 重建，这里不带。</summary>
    public AppConfig Clone() => new()
    {
        Version = Version,
        TargetProcess = TargetProcess,
        Triggers = new Dictionary<string, string>(Triggers, StringComparer.OrdinalIgnoreCase),
        Menu = Menu.Clone(),
        Hud = Hud.Clone(),
        Cursor = Cursor.Clone(),
        Cycle = new List<string>(Cycle),
        Presets = Presets.Select(p => p.Clone()).ToList(),
    };

    public static AppConfig CreateDefault()
    {
        var cfg = new AppConfig
        {
            Triggers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["F3"] = "toggleHand",   // 笔侧键 1
                ["F4"] = "radial",       // 笔侧键 2
                ["F12"] = "radial",      // 左上 1
                ["F13"] = "toggleEraser",// 左上 2
                ["F14"] = "toggleHand",  // 左上 3
                ["F15"] = "toggleLasso", // 左上 4
                ["F16"] = "sizeUp",      // 环 上
                ["F17"] = "cyclePrev",   // 环 左（圆盘打开时=上一格）
                ["F18"] = "toggleEraser",// 环 中（圆盘打开时=确认）
                ["F19"] = "cycleNext",   // 环 右（圆盘打开时=下一格）
                ["F20"] = "sizeDown",    // 环 下
                ["F21"] = "undo",        // 左下 1
                ["F22"] = "redo",        // 左下 2
                ["F23"] = "pagePrev",    // 左下 3
                ["F24"] = "pageNext",    // 左下 4
            },
        };

        cfg.Presets = new List<Preset>
        {
            P("black-thin", "黑 细", "pen", "thin", "111111"),
            P("black-medium", "黑 中", "pen", "medium", "111111"),
            P("red-medium", "红 中", "pen", "medium", "D32F2F"),
            P("blue-medium", "蓝 中", "pen", "medium", "1565C0"),
            P("green-medium", "绿 中", "pen", "medium", "2E7D32"),
            P("orange-medium", "橙 中", "pen", "medium", "F57C00"),
            P("hl-yellow", "荧光黄", "highlighter", "thick", "FFE082"),
            P("hl-blue", "荧光蓝", "highlighter", "thick", "81D4FA"),
            new Preset
            {
                Id = "dash-line", Label = "横虚线", Tool = "drawLine", Size = "thin",
                Color = "111111", LineStyle = "dash", Icon = "drawLine", InCycle = false, Enabled = true,
            },
            P("eraser", "橡皮", "eraser", "medium", "FFFFFF"),
            P("hand", "手型", "hand", "medium", "8FA8D8"),
            P("lasso", "圈选", "selectRegion", "medium", "B8C4D8"),
            P("laser", "激光", "laser", "medium", "FF5252"),
        };

        cfg.Cycle = new List<string>
        {
            "black-thin", "black-medium", "red-medium", "blue-medium",
            "green-medium", "orange-medium", "hl-yellow", "hl-blue",
        };
        return cfg;
    }

    private static Preset P(string id, string label, string tool, string size, string color)
        => new() { Id = id, Label = label, Tool = tool, Size = size, Color = color, Icon = tool };

    public void Normalize()
    {
        Version = 1;
        TargetProcess = string.IsNullOrWhiteSpace(TargetProcess) ? "xournalpp.exe" : TargetProcess.Trim();
        Menu ??= new MenuOptions();
        Hud ??= new HudOptions();
        Cursor ??= new CursorOptions();
        Presets ??= new List<Preset>();
        Cycle ??= new List<string>();
        Triggers ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        Menu.OuterRadius = Math.Clamp(Menu.OuterRadius, 96, 260);
        Menu.InnerRadius = Math.Clamp(Menu.InnerRadius, 28, Menu.OuterRadius - 36);
        Menu.DwellMs = Math.Clamp(Menu.DwellMs, 80, 600);
        Menu.TimeoutMs = Math.Clamp(Menu.TimeoutMs, 1200, 15000);
        Menu.OpenMs = Math.Clamp(Menu.OpenMs, 60, 400);
        Menu.CloseMs = Math.Clamp(Menu.CloseMs, 40, 240);
        Menu.GapDeg = Math.Clamp(Menu.GapDeg, 0, 10);
        Menu.TextDelayMs = Math.Clamp(Menu.TextDelayMs, 0, 400);
        Menu.CommitMode = Menu.CommitMode?.ToLowerInvariant() switch
        {
            "click" or "secondpress" or "dwell" or "release" => Menu.CommitMode.ToLowerInvariant(),
            _ => "click",
        };
        Menu.ReleaseTrigger = Menu.ReleaseTrigger?.ToLowerInvariant() switch
        {
            "leave" or "tipup" or "both" => Menu.ReleaseTrigger.ToLowerInvariant(),
            _ => "leave",
        };
        Menu.TextMode = Menu.TextMode?.ToLowerInvariant() switch
        {
            "always" or "hover" or "never" => Menu.TextMode.ToLowerInvariant(),
            _ => "hover",
        };

        if (Presets.Count == 0) Presets = CreateDefault().Presets;
        for (int i = 0; i < Presets.Count; i++)
        {
            var p = Presets[i];
            p.Id = string.IsNullOrWhiteSpace(p.Id) ? "preset-" + (i + 1) : p.Id.Trim();
            p.Label = string.IsNullOrWhiteSpace(p.Label) ? "第" + (i + 1) + "格" : p.Label.Trim();
            p.Tool = string.IsNullOrWhiteSpace(p.Tool) ? "pen" : p.Tool.Trim();
            p.Size = string.IsNullOrWhiteSpace(p.Size) ? "medium" : p.Size.Trim();
            p.Color = new string((p.Color ?? "").Where(Uri.IsHexDigit).ToArray()).ToLowerInvariant();
            if (p.Color.Length != 6) p.Color = "111111";
            p.LineStyle = string.IsNullOrWhiteSpace(p.LineStyle) ? "plain" : p.LineStyle.Trim();
            p.Icon = string.IsNullOrWhiteSpace(p.Icon) ? p.Tool : p.Icon.Trim();
        }

        // 只保留仍然存在的预设 id；如果 cycle 为空，则把所有 inCycle 的预设放进去。
        var valid = new HashSet<string>(Presets.Select(p => p.Id), StringComparer.OrdinalIgnoreCase);
        Cycle = Cycle.Where(id => valid.Contains(id)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (Cycle.Count == 0)
            Cycle = Presets.Where(p => p.InCycle && p.Enabled).Select(p => p.Id).Take(12).ToList();

        Bindings = new List<TriggerBinding>();
        foreach (var kv in Triggers)
        {
            var chord = Keys.Parse(kv.Key);
            if (chord is null)
            {
                Log.Write($"config: 无法解析触发键 '{kv.Key}'，已忽略");
                continue;
            }
            Bindings.Add(new TriggerBinding(chord, kv.Value.Trim()));
        }
    }

    public Preset? FindPreset(string id)
        => Presets.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
}

internal sealed record TriggerBinding(KeyChord Chord, string Action);

internal static class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string BaseDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PenPad");

    public static string ConfigPath { get; } = Path.Combine(BaseDir, "config.json");

    public static string StatePath { get; } = Path.Combine(BaseDir, "state.ini");

    public static string PluginDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "xournalpp", "plugins", "penpad");

    /// <summary>Xournal++ 的 app.getFolder("state") 在 Windows 上的实际位置。</summary>
    public static string PluginStateDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "xournalpp", "plugin-state", "penpad");

    public static string PluginConfigDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "xournalpp", "plugin-settings", "penpad");

    public static string CommandPath { get; } = Path.Combine(PluginStateDir, "command.txt");

    public static string PluginStatePath { get; } = Path.Combine(PluginStateDir, "state.ini");

    public static AppConfig LoadOrCreate(out string? error)
    {
        error = null;
        try
        {
            Directory.CreateDirectory(BaseDir);
            if (!File.Exists(ConfigPath))
            {
                var def = AppConfig.CreateDefault();
                Save(def);
                Log.Write("config: 已创建默认配置 " + ConfigPath);
                def.Normalize();
                return def;
            }

            string text = File.ReadAllText(ConfigPath);
            var cfg = JsonSerializer.Deserialize<AppConfig>(text, JsonOptions);
            if (cfg is null) throw new InvalidDataException("配置文件为空");
            cfg.Normalize();
            // v2.4 的视觉基线从紫蓝改为系统蓝；只迁移旧默认值，用户自定义色不动。
            if (string.Equals(cfg.Menu.Accent, "7AA2FF", StringComparison.OrdinalIgnoreCase))
                cfg.Menu.Accent = "0A84FF";
            return cfg;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            Log.Error("读取配置失败，使用内存默认值", ex);
            var cfg = AppConfig.CreateDefault();
            cfg.Normalize();
            return cfg;
        }
    }

    public static void Save(AppConfig cfg)
    {
        try
        {
            Directory.CreateDirectory(BaseDir);
            string json = JsonSerializer.Serialize(cfg, JsonOptions);
            string tmp = ConfigPath + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, ConfigPath, true);
            Log.Write("config saved -> " + ConfigPath);
        }
        catch (Exception ex)
        {
            Log.Error("保存配置失败", ex);
        }
    }
}
