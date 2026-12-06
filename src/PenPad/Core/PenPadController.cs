using System.Collections.Concurrent;
using System.Windows.Media;
using System.Windows.Threading;
using PenPad.UI;

namespace PenPad.Core;

internal enum PadState { Idle, Menu }

internal readonly record struct InputEvent(string Action, int Vk);

/// <summary>
/// 输入 → 状态机 → 圆盘/命令。键盘钩子回调只做「匹配 + 入队 + 吞键」，
/// 所有 UI/发键动作都在 Dispatcher 线程执行，避免钩子超时被系统移除。
/// </summary>
internal sealed class PenPadController : IDisposable
{
    private readonly AppConfig _cfg;
    private readonly RadialWindow _radial;
    private readonly HudWindow _hud;
    private readonly PluginClient _plugin;
    private readonly KeyboardHook _hook = new();
    private readonly ConcurrentQueue<InputEvent> _queue = new();
    private readonly DispatcherTimer _timer;
    private readonly object _downLock = new();
    private readonly HashSet<int> _downKeys = new();

    private PadState _state = PadState.Idle;
    private DateTime _menuOpenedAt;
    private DateTime _highlightSince;
    private DateTime _keyboardNavUntil = DateTime.MinValue;
    private int _navPenX;
    private int _navPenY;
    private bool _penWasInRange;
    private bool _penWasDown;
    private int _highlight;
    private int _menuCenterX;
    private int _menuCenterY;
    private string _activePresetId = "";
    private string _lastHud = "";

    private IntPtr _targetHwnd;
    private bool _targetActive;
    private DateTime _targetCheckedAt = DateTime.MinValue;

    public event Action? RequestSettings;

    public bool Paused { get; set; }
    public bool DryRun { get; set; }
    public AppConfig Config => _cfg;
    public IReadOnlyList<Preset> EnabledPresets { get; private set; } = Array.Empty<Preset>();

    public PenPadController(AppConfig cfg, RadialWindow radial, HudWindow hud, PluginClient plugin)
    {
        _cfg = cfg;
        _radial = radial;
        _hud = hud;
        _plugin = plugin;
        _hook.OnKey = OnKey;
        _radial.SectorClicked += OnRadialClicked;

        _timer = new DispatcherTimer(DispatcherPriority.Input)
        {
            Interval = TimeSpan.FromMilliseconds(16),
        };
        _timer.Tick += (_, _) => Tick();
    }

    public void Start()
    {
        ReloadPresets();
        if (!_hook.Install()) Log.Write("!! 键盘钩子安装失败");
        else Log.Write("keyboard hook installed");
        _timer.Start();
    }

    public void Dispose()
    {
        _timer.Stop();
        _hook.Dispose();
    }

    public void ReloadPresets()
    {
        EnabledPresets = _cfg.Presets.Where(p => p.Enabled).ToList();
        if (EnabledPresets.Count == 0)
            Log.Write("!! 没有启用的预设");
        _radial.View.SetPresets(EnabledPresets, _cfg.Menu);
        _radial.UpdateSize(_cfg.Menu);
        Log.Write($"presets loaded: {EnabledPresets.Count}");
    }

    // ------------------------------------------------------------ 钩子线程

    private bool OnKey(int vk, bool down)
    {
        if (Paused) return false;
        if (!IsTargetActive()) return false;

        if (_state == PadState.Menu && vk == Keys.VK_ESCAPE)
        {
            if (down) _queue.Enqueue(new InputEvent("escape", vk));
            return true;
        }

        var binding = FindBinding(vk);
        if (binding is null) return false;

        lock (_downLock)
        {
            if (down)
            {
                if (!_downKeys.Add(vk)) return true; // 长按重复，吞掉但不重复执行
            }
            else
            {
                _downKeys.Remove(vk);
            }
        }

        if (down) _queue.Enqueue(new InputEvent(binding.Action, vk));
        return true;
    }

    private TriggerBinding? FindBinding(int vk)
    {
        var (ctrl, alt, shift, win) = Keys.CurrentModifiers();
        foreach (var b in _cfg.Bindings)
        {
            if (b.Chord.Vk == vk && b.Chord.Ctrl == ctrl && b.Chord.Alt == alt &&
                b.Chord.Shift == shift && b.Chord.Win == win)
                return b;
        }
        return null;
    }

    private bool IsTargetActive()
    {
        if (string.Equals(_cfg.TargetProcess, "*", StringComparison.OrdinalIgnoreCase)) return true;

        var hwnd = Native.GetForegroundWindow();
        var now = DateTime.UtcNow;
        if (hwnd == _targetHwnd && (now - _targetCheckedAt).TotalMilliseconds < 150)
            return _targetActive;

        _targetHwnd = hwnd;
        _targetCheckedAt = now;
        string proc = Native.ForegroundProcessName();
        _targetActive = string.Equals(proc, _cfg.TargetProcess, StringComparison.OrdinalIgnoreCase)
                     || string.Equals(proc, "penpad.exe", StringComparison.OrdinalIgnoreCase);
        return _targetActive;
    }

    // ------------------------------------------------------------ UI 线程

    private void Tick()
    {
        while (_queue.TryDequeue(out var ev))
            HandleEvent(ev);

        if (_state != PadState.Menu) return;

        if (!IsTargetActive())
        {
            CloseMenu("target lost");
            return;
        }

        var (x, y) = PenSource.Get();
        var now = DateTime.UtcNow;

        // 松开选取：笔离开板 / 抬笔时提交当前高亮。
        if (_cfg.Menu.CommitMode == "release" && TryReleaseCommit(now))
            return;

        // 左右键选择后短暂冻结笔的命中，给用户按中心键确认的时间；
        // 如果笔明显移动，则让笔重新接管。
        if (now < _keyboardNavUntil)
        {
            int dx = x - _navPenX, dy = y - _navPenY;
            if (dx * dx + dy * dy <= 30 * 30)
            {
                _radial.View.SetHighlight(_highlight, 0);
                if ((now - _menuOpenedAt).TotalMilliseconds > _cfg.Menu.TimeoutMs)
                    CloseMenu("timeout");
                return;
            }
            _keyboardNavUntil = DateTime.MinValue;
        }

        int hit = _radial.HitTestScreen(x, y);
        if (hit < 0) hit = 0;

        if (hit != _highlight)
        {
            _highlight = hit;
            _highlightSince = now;
            Log.Write($"highlight -> {hit} pen=({x},{y})");
            UpdateCenter();
        }

        if (_cfg.Menu.CommitMode == "dwell" && _highlight > 0)
        {
            double progress = (now - _highlightSince).TotalMilliseconds / _cfg.Menu.DwellMs;
            _radial.View.SetHighlight(_highlight, progress);
            if (progress >= 1.0)
            {
                ApplyPresetAt(_highlight - 1);
                CloseMenu("dwell");
                return;
            }
        }
        else
        {
            _radial.View.SetHighlight(_highlight, 0);
        }

        if ((now - _menuOpenedAt).TotalMilliseconds > _cfg.Menu.TimeoutMs)
            CloseMenu("timeout");
    }

    private void HandleEvent(InputEvent ev)
    {
        if (ev.Action == "escape")
        {
            if (_state == PadState.Menu) CloseMenu("escape");
            return;
        }

        // 圆盘开着时：左右键移动高亮，打开键/中心键确认。
        if (_state == PadState.Menu)
        {
            switch (ev.Action)
            {
                case "radial":
                case "toggleEraser":
                case "toggleHand":   // 笔侧键 1 也可作为“点击确认”
                    CommitMenu();
                    break;
                case "cyclePrev":
                    MoveHighlight(-1);
                    break;
                case "cycleNext":
                    MoveHighlight(1);
                    break;
            }
            return;
        }

        ExecuteAction(ev.Action);
    }

    private void ExecuteAction(string action)
    {
        switch (action)
        {
            case "radial":
                if (_state == PadState.Menu) CommitMenu();
                else OpenMenu();
                break;
            case "toggleEraser":
                ToggleTool("eraser", "橡皮", "再按一次回到上一支笔", Color.FromRgb(0xFF, 0x8A, 0x80));
                break;
            case "toggleHand":
                ToggleTool("hand", "手型 / 平移", "再按一次回到上一支笔", Color.FromRgb(0x8F, 0xA8, 0xD8));
                break;
            case "toggleLasso":
                ToggleTool("selectRegion", "圈选", "再按一次回到上一支笔", Color.FromRgb(0xB8, 0xC4, 0xD8));
                break;
            case "sizeUp":
                _plugin.SendSimple("size_up");
                ShowHudText("笔刷 +", "当前工具加粗", Color.FromRgb(0x9A, 0xC8, 0xFF));
                break;
            case "sizeDown":
                _plugin.SendSimple("size_down");
                ShowHudText("笔刷 −", "当前工具变细", Color.FromRgb(0x9A, 0xC8, 0xFF));
                break;
            case "cyclePrev":
                CyclePreset(-1);
                break;
            case "cycleNext":
                CyclePreset(1);
                break;
            case "undo":
                _plugin.SendSimple("undo");
                break;
            case "redo":
                _plugin.SendSimple("redo");
                break;
            case "pageNext":
                _plugin.SendSimple("page", "next");
                ShowHudText("下一页", "", Color.FromRgb(0xC8, 0xD4, 0xEA));
                break;
            case "pagePrev":
                _plugin.SendSimple("page", "prev");
                ShowHudText("上一页", "", Color.FromRgb(0xC8, 0xD4, 0xEA));
                break;
            case "pageFirst":
                _plugin.SendSimple("page", "first");
                break;
            case "pageLast":
                _plugin.SendSimple("page", "last");
                break;
            case "zoomIn":
                _plugin.SendSimple("zoom", "in");
                break;
            case "zoomOut":
                _plugin.SendSimple("zoom", "out");
                break;
            case "zoomFit":
                _plugin.SendSimple("zoom", "fit");
                ShowHudText("适配页面", "", Color.FromRgb(0xC8, 0xD4, 0xEA));
                break;
            case "zoom100":
                _plugin.SendSimple("zoom", "100");
                ShowHudText("100%", "", Color.FromRgb(0xC8, 0xD4, 0xEA));
                break;
            case "save":
                _plugin.SendSimple("save");
                ShowHudText("保存", "已发送保存命令", Color.FromRgb(0xA8, 0xE6, 0xB0));
                break;
            case "laser":
                _plugin.SendSimple("tool", "laser");
                ShowHudText("激光笔", "", Color.FromRgb(0xFF, 0x6B, 0x6B));
                break;
            case "highlighter":
                _plugin.SendSimple("tool", "highlighter");
                ShowHudText("荧光笔", "", Color.FromRgb(0xFF, 0xE0, 0x82));
                break;
            case "text":
                _plugin.SendSimple("tool", "text");
                ShowHudText("文字", "", Color.FromRgb(0xC8, 0xD4, 0xEA));
                break;
            case "insertPage":
                _plugin.SendSimple("new_page");
                ShowHudText("插入页", "", Color.FromRgb(0xC8, 0xD4, 0xEA));
                break;
            case "deletePage":
                _plugin.SendSimple("delete_page");
                ShowHudText("删除页", "", Color.FromRgb(0xFF, 0x8A, 0x80));
                break;
            case "layerNext":
                _plugin.SendSimple("layer", "next");
                break;
            case "layerPrev":
                _plugin.SendSimple("layer", "prev");
                break;
            case "fullscreen":
                _plugin.SendSimple("fullscreen");
                break;
            case "screenshot":
                Native.SendChord(new KeyChord { Vk = 'S', Win = true, Shift = true });
                ShowHudText("截图", "Win+Shift+S", Color.FromRgb(0xC8, 0xD4, 0xEA));
                break;
            case "settings":
                RequestSettings?.Invoke();
                break;
            case "reload":
                RequestSettings?.Invoke();
                break;
            case "pause":
                Paused = !Paused;
                ShowHudText(Paused ? "已暂停" : "已恢复", "", Color.FromRgb(0xC8, 0xD4, 0xEA));
                break;
            default:
                Log.Write("未知动作: " + action);
                break;
        }
    }

    /// <summary>
    /// 橡皮/手型/圈选的统一 toggle：先读插件 state.ini 判断当前是否已处于该工具，
    /// 再决定 HUD 显示“进入”还是“回到笔”，避免已经回到笔却还显示“橡皮”。
    /// </summary>
    private void ToggleTool(string target, string onLabel, string onHint, Color onColor)
    {
        var state = _plugin.ReadState();
        string current = state.GetValueOrDefault("tool", "");
        bool wasOn = string.Equals(current, target, StringComparison.OrdinalIgnoreCase);
        string arg = target == "selectRegion" ? "lasso" : target;
        _plugin.SendToggle(arg);

        if (wasOn)
        {
            string penLabel = state.GetValueOrDefault("pen_label", "");
            if (string.IsNullOrWhiteSpace(penLabel)) penLabel = "回到笔";
            var color = Theme.ParseColor(state.GetValueOrDefault("pen_color", ""), Theme.Text);
            ShowHudText(penLabel, "已回到上一支笔", color);
            Log.Write($"toggle {target}: wasOn -> restore pen '{penLabel}'");
        }
        else
        {
            ShowHudText(onLabel, onHint, onColor);
            Log.Write($"toggle {target}: wasOff -> on");
        }
    }

    /// <summary>托盘「测试笔盘」：不依赖数位板，在当前鼠标位置打开。</summary>
    public void TestOpenAt(int x, int y)
    {
        if (EnabledPresets.Count == 0) return;
        _radial.View.SetPresets(EnabledPresets, _cfg.Menu);
        _radial.View.SetActivePreset(_activePresetId);
        _radial.UpdateSize(_cfg.Menu);
        (_menuCenterX, _menuCenterY) = _radial.ShowAt(x, y, _cfg.Menu);
        _state = PadState.Menu;
        _menuOpenedAt = DateTime.UtcNow;
        _highlightSince = _menuOpenedAt;
        _keyboardNavUntil = DateTime.MinValue;
        _penWasInRange = PenSource.Tracker?.InRange == true;
        _penWasDown = PenSource.Tracker?.PenDown == true;
        _highlight = 0;
        _radial.View.SetHighlight(0, 0);
        UpdateCenter();
    }

    private void OpenMenu()
    {
        if (EnabledPresets.Count == 0) return;
        var (x, y) = PenSource.Get();
        _radial.View.SetPresets(EnabledPresets, _cfg.Menu);
        _radial.View.SetActivePreset(_activePresetId);
        _radial.UpdateSize(_cfg.Menu);
        (_menuCenterX, _menuCenterY) = _radial.ShowAt(x, y, _cfg.Menu);
        _state = PadState.Menu;
        _menuOpenedAt = DateTime.UtcNow;
        _highlightSince = _menuOpenedAt;
        _keyboardNavUntil = DateTime.MinValue;
        _penWasInRange = PenSource.Tracker?.InRange == true;
        _penWasDown = PenSource.Tracker?.PenDown == true;
        _highlight = 0;
        _radial.View.SetHighlight(0, 0);
        UpdateCenter();
        Log.Write($"menu open @ pen=({x},{y}) center=({_menuCenterX},{_menuCenterY}) " +
                  $"commit={_cfg.Menu.CommitMode} text={_cfg.Menu.TextMode}");
    }

    private void OnRadialClicked(int hit)
    {
        if (_state != PadState.Menu || hit < 0) return;
        if (hit > 0 && hit <= EnabledPresets.Count)
        {
            _highlight = hit;
            ApplyPresetAt(hit - 1);
            CloseMenu("click sector");
        }
        else if (hit == 0)
        {
            CommitMenu();
        }
    }

    private bool TryReleaseCommit(DateTime now)
    {
        var tracker = PenSource.Tracker;
        if (tracker is null) return false;

        if (tracker.InRange) _penWasInRange = true;
        if (tracker.PenDown) _penWasDown = true;

        bool leave = _penWasInRange && !tracker.InRange;
        bool tipUp = _penWasDown && !tracker.PenDown;
        string trigger = _cfg.Menu.ReleaseTrigger;
        bool commit = ((trigger == "leave" || trigger == "both") && leave) ||
                      ((trigger == "tipup" || trigger == "both") && tipUp);
        if (!commit) return false;

        if (_highlight > 0)
        {
            ApplyPresetAt(_highlight - 1);
            CloseMenu("release");
        }
        else
        {
            CommitMenu();
        }
        return true;
    }

    /// <summary>圆盘打开时用五向环左/右移动高亮；不依赖笔坐标。</summary>
    private void MoveHighlight(int delta)
    {
        int n = EnabledPresets.Count;
        if (n == 0) return;
        if (_highlight <= 0)
            _highlight = delta > 0 ? 1 : n;
        else
            _highlight = (_highlight - 1 + delta + n) % n + 1;

        var now = DateTime.UtcNow;
        _highlightSince = now;
        _keyboardNavUntil = now.AddMilliseconds(2500);
        var (x, y) = PenSource.Get();
        _navPenX = x;
        _navPenY = y;
        _radial.View.SetHighlight(_highlight, 0);
        UpdateCenter();
        Log.Write($"keyboard nav -> {_highlight}/{n}");
    }

    private void UpdateCenter()
    {
        if (_highlight > 0 && _highlight <= EnabledPresets.Count)
        {
            var p = EnabledPresets[_highlight - 1];
            _radial.View.SetCenter(p.Label, ToolLabel(p.Tool) + " · " + SizeLabel(p.Size));
        }
        else
        {
            _radial.View.SetCenter("", _cfg.Menu.ShowHints ? "移动笔选择 · 点击确认" : "");
        }
    }

    private void CommitMenu()
    {
        if (_highlight > 0)
        {
            ApplyPresetAt(_highlight - 1);
            CloseMenu("commit");
        }
        else
        {
            // 内圈死区点击 = 快速橡皮，符合数位板用户「点一下中间」的直觉。
            _plugin.SendToggle("eraser");
            ShowHudText("橡皮", "中心轻点 = 橡皮；再按侧键回笔", Color.FromRgb(0xFF, 0x8A, 0x80));
            CloseMenu("center");
        }
    }

    private void ApplyPresetAt(int index)
    {
        if (index < 0 || index >= EnabledPresets.Count) return;
        var p = EnabledPresets[index];
        _plugin.SendPreset(p, index + 1);
        _activePresetId = p.Id;
        _radial.View.SetActivePreset(p.Id);
        _lastHud = p.Id;
        ShowPresetHud(p);
        Log.Write($"apply preset [{index + 1}] {p.Label} {p.Tool} {p.Size} #{p.ColorHex}");
    }

    private void CyclePreset(int direction)
    {
        var ids = _cfg.Cycle.Where(id => EnabledPresets.Any(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))).ToList();
        if (ids.Count == 0) ids = EnabledPresets.Select(p => p.Id).ToList();
        if (ids.Count == 0) return;

        int cur = ids.FindIndex(id => string.Equals(id, _activePresetId, StringComparison.OrdinalIgnoreCase));
        int next = cur < 0
            ? (direction > 0 ? 0 : ids.Count - 1)
            : (cur + direction + ids.Count) % ids.Count;
        var id = ids[next];
        int idx = 0;
        for (int i = 0; i < EnabledPresets.Count; i++)
        {
            if (string.Equals(EnabledPresets[i].Id, id, StringComparison.OrdinalIgnoreCase))
            {
                idx = i;
                break;
            }
        }
        ApplyPresetAt(idx);
    }

    private void ShowPresetHud(Preset p)
        => ShowHudText(p.Label, $"{ToolLabel(p.Tool)} · {SizeLabel(p.Size)}", p.MediaColor);

    private void ShowHudText(string label, string sub, Color color)
    {
        if (!_cfg.Hud.Enabled) return;
        var (x, y) = PenSource.Get();
        Log.Write($"hud: {label} / {sub}");
        _hud.ShowAt(x, y, label, sub, color, _cfg.Hud.DurationMs, _cfg.Hud.OffsetX, _cfg.Hud.OffsetY);
    }

    private void CloseMenu(string reason)
    {
        _state = PadState.Idle;
        _keyboardNavUntil = DateTime.MinValue;
        _radial.HideOverlay();
        Log.Write("menu close: " + reason);
    }

    private static string ToolLabel(string tool) => tool switch
    {
        "pen" => "钢笔",
        "highlighter" => "荧光笔",
        "eraser" => "橡皮",
        "hand" => "手型",
        "selectRegion" => "套索",
        "selectRect" => "框选",
        "selectObject" => "对象",
        "text" => "文字",
        "laser" or "laserPointerPen" => "激光笔",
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
        _ => "",
    };
}
