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
    private PendingHud? _pendingHud;
    private DateTime _nextEdgeCursorFix = DateTime.MinValue;
    private int _edgeCursorFixes;

    /// <summary>
    /// 已经发出去、但还没等到插件回写真实状态的 HUD。
    /// 插件在 Xournal++ 里执行完命令才会写 state.ini（带同一个 seq），
    /// 所以必须等它回来再显示，否则 HUD 只能拿配置里的预设值硬凑。
    /// </summary>
    private sealed class PendingHud
    {
        public long Seq;
        public DateTime Deadline;
        public Func<Dictionary<string, string>, (string Label, string Sub, Color Color)> Build = null!;
        public Func<(string Label, string Sub, Color Color)> Fallback = null!;
    }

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
        RecoverStrayResizeCursor(DateTime.UtcNow);
        PollPendingHud();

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
                SizeStep(1);
                break;
            case "sizeDown":
                SizeStep(-1);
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
        bool sent = _plugin.SendToggle(arg);

        if (wasOn)
        {
            Log.Write($"toggle {target}: wasOn -> restore pen");
            if (!sent) { ShowHudText(onLabel, onHint, onColor); return; }
            long seq = _plugin.LastSeq;
            LogCursor("toggle");
            ShowHudAfterSync(seq,
                live => HudForRestore(live),
                () =>
                {
                    string penLabel = state.GetValueOrDefault("pen_label", "");
                    if (string.IsNullOrWhiteSpace(penLabel)) penLabel = "回到笔";
                    return (penLabel, "已回到上一支笔", Theme.ParseColor(state.GetValueOrDefault("pen_color", ""), Theme.Text));
                });
        }
        else
        {
            Log.Write($"toggle {target}: wasOff -> on");
            if (!sent) { ShowHudText(onLabel, onHint, onColor); return; }
            long seq = _plugin.LastSeq;
            LogCursor("toggle");
            ShowHudAfterSync(seq,
                live => (ToolLabel(live.GetValueOrDefault("tool", target)), onHint, onColor),
                () => (onLabel, onHint, onColor));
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
            // 先把圆盘收掉再发命令：浮层盖着指针时，Xournal++ 换上的新光标是看不见的。
            CloseMenu("click sector", immediate: true);
            ApplyPresetAt(hit - 1);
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
            int index = _highlight - 1;
            CloseMenu("release", immediate: true);
            ApplyPresetAt(index);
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
            _radial.View.SetCenter(p.Label, ToolLabel(p.Tool) + " · " + SizeLabel(p.Size) + StyleSuffix(p.LineStyle));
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
            int index = _highlight - 1;
            CloseMenu("commit", immediate: true);
            ApplyPresetAt(index);
        }
        else
        {
            // 内圈死区点击 = 快速橡皮，符合数位板用户「点一下中间」的直觉。
            CloseMenu("center", immediate: true);
            if (!_plugin.SendToggle("eraser"))
            {
                ShowHudText("橡皮", "中心轻点 = 橡皮；再按侧键回笔", Color.FromRgb(0xFF, 0x8A, 0x80));
                return;
            }
            long seq = _plugin.LastSeq;
            ShowHudAfterSync(seq,
                live => ("橡皮", LiveSubtitle(live, "eraser", live.GetValueOrDefault("size", ""), ""), Color.FromRgb(0xFF, 0x8A, 0x80)),
                () => ("橡皮", "中心轻点 = 橡皮；再按侧键回笔", Color.FromRgb(0xFF, 0x8A, 0x80)));
        }
    }

    private void ApplyPresetAt(int index)
    {
        if (index < 0 || index >= EnabledPresets.Count) return;
        var p = EnabledPresets[index];
        _activePresetId = p.Id;
        _radial.View.SetActivePreset(p.Id);
        _lastHud = p.Id;

        if (!_plugin.SendPreset(p, index + 1))
        {
            ShowPresetHud(p);
            return;
        }

        long seq = _plugin.LastSeq;
        LogCursor("preset");
        ShowHudAfterSync(seq,
            live => HudForPreset(p, live),
            () => (p.Label, ToolLabel(p.Tool) + " · " + SizeLabel(p.Size) + StyleSuffix(p.LineStyle), p.MediaColor));
        Log.Write($"apply preset [{index + 1}] {p.Label} {p.Tool} {p.Size} #{p.ColorHex} seq={seq}");
    }

    /// <summary>笔刷 +/-：等插件回写后按“真实粗细”显示，而不是永远喊“加粗/变细”。</summary>
    private void SizeStep(int delta)
    {
        bool up = delta > 0;
        var before = _plugin.ReadState();
        string prevSize = before.GetValueOrDefault("size", "");
        if (!_plugin.SendSimple(up ? "size_up" : "size_down"))
        {
            ShowHudText(up ? "笔刷 +" : "笔刷 −", up ? "当前工具加粗" : "当前工具变细", SizeAccent);
            return;
        }

        long seq = _plugin.LastSeq;
        LogCursor("size");
        ShowHudAfterSync(seq,
            live =>
            {
                string tool = live.GetValueOrDefault("tool", "");
                string size = live.GetValueOrDefault("size", "");
                string sub = LiveSubtitle(live, tool, size, "");
                if (!string.IsNullOrEmpty(prevSize) && prevSize == size)
                    sub += "（已到极限）";
                return (up ? "笔刷 +" : "笔刷 −", sub, SizeAccent);
            },
            () => (up ? "笔刷 +" : "笔刷 −", up ? "当前工具加粗" : "当前工具变细", SizeAccent));
    }

    private static readonly Color SizeAccent = Color.FromRgb(0x9A, 0xC8, 0xFF);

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
        => ShowHudText(p.Label, ToolLabel(p.Tool) + " · " + SizeLabel(p.Size) + StyleSuffix(p.LineStyle), p.MediaColor);

    /// <summary>
    /// 发命令 → 等插件把「真实状态」写回 → 再显示 HUD。
    /// 插件通常 10–40ms 就回写；等不到（插件没装/没响应）才退回配置里的静态文字。
    /// </summary>
    private void ShowHudAfterSync(
        long seq,
        Func<Dictionary<string, string>, (string Label, string Sub, Color Color)> build,
        Func<(string Label, string Sub, Color Color)> fallback,
        int timeoutMs = 220)
    {
        if (!_cfg.Hud.Enabled) return;
        if (seq <= 0)
        {
            var (fl, fs, fc) = fallback();
            ShowHudText(fl, fs, fc);
            return;
        }

        if (_plugin.ReadStateAfter(seq) is { } fresh)
        {
            var (label, sub, color) = build(fresh);
            ShowHudText(label, sub, color);
            CursorFix.RefreshUnderPointer();
            return;
        }

        _pendingHud = new PendingHud
        {
            Seq = seq,
            Deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs),
            Build = build,
            Fallback = fallback,
        };
    }

    private void PollPendingHud()
    {
        var pending = _pendingHud;
        if (pending is null) return;

        if (_plugin.ReadStateAfter(pending.Seq) is { } live)
        {
            _pendingHud = null;
            var (label, sub, color) = pending.Build(live);
            ShowHudText(label, sub, color);
            LogCursor("synced");
            // 工具已经在 Xournal++ 里换好了；补一次 WM_SETCURSOR，
            // 让笔尖下的光标立刻变成新工具的形状（不然会停在上一支笔的双箭头上）。
            CursorFix.RefreshUnderPointer();
            return;
        }

        if (DateTime.UtcNow > pending.Deadline)
        {
            _pendingHud = null;
            var (label, sub, color) = pending.Fallback();
            ShowHudText(label, sub, color);
            CursorFix.RefreshUnderPointer();
        }
    }

    private static (string Label, string Sub, Color Color) HudForPreset(Preset p, Dictionary<string, string> live)
    {
        string tool = live.GetValueOrDefault("tool", p.Tool);
        string size = live.GetValueOrDefault("size", p.Size);
        string style = live.GetValueOrDefault("style", p.LineStyle);
        string draw = live.GetValueOrDefault("draw", "");
        string label = RelabelForLiveSize(p.Label, size);
        string sub = LiveSubtitle(live, draw == "drawLine" ? "drawLine" : tool, size, style);
        var color = Theme.ParseColor(live.GetValueOrDefault("color", p.ColorHex), p.MediaColor);
        return (label, sub, color);
    }

    private static (string Label, string Sub, Color Color) HudForRestore(Dictionary<string, string> live)
    {
        string size = live.GetValueOrDefault("size", "");
        string penLabel = live.GetValueOrDefault("pen_label", "");
        if (string.IsNullOrWhiteSpace(penLabel)) penLabel = "回到笔";
        return (RelabelForLiveSize(penLabel, size), "已回到上一支笔",
                Theme.ParseColor(live.GetValueOrDefault("color", ""), Theme.Text));
    }

    /// <summary>按插件回写的真实状态拼副标题：工具 · 粗细 · 线型。</summary>
    private static string LiveSubtitle(Dictionary<string, string> live, string tool, string size, string style)
    {
        string draw = live.GetValueOrDefault("draw", "");
        string sub = draw == "drawLine" ? "直线" : ToolLabel(tool);
        string sizeLabel = SizeLabel(size);
        if (sizeLabel.Length > 0) sub += " · " + sizeLabel;
        if (!string.IsNullOrEmpty(style) && style != "plain") sub += " · " + StyleLabel(style);
        return sub;
    }

    /// <summary>
    /// 预设名里如果带「细/中/粗」这类后缀，用真实粗细替换掉，
    /// 避免 +/− 调过之后名字还写着「粗」。
    /// </summary>
    private static string RelabelForLiveSize(string label, string liveSize)
    {
        if (string.IsNullOrEmpty(label)) return label;
        string live = SizeLabel(liveSize);
        if (string.IsNullOrEmpty(live)) return label;
        foreach (var word in SizeWords)
        {
            if (!label.EndsWith(word, StringComparison.Ordinal)) continue;
            return word == live ? label : label[..^word.Length] + live;
        }
        return label;
    }

    /// <summary>
    /// 左右分屏写字时，两个窗口交界处是 Windows 的窗口缩放边框（约 10px），
    /// 笔扫过去光标就变成「↔」；更常见的是笔已经回到画布中间了，光标还停在交界处。
    /// 笔在板范围内时，如果光标是缩放箭头、而且离笔尖很远，就把光标挪回笔尖，
    /// 让 Windows 重新命中测试、Xournal++ 把笔尖光标设回来。不动光标就完全无感。
    /// </summary>
    private void RecoverStrayResizeCursor(DateTime now)
    {
        if (now < _nextEdgeCursorFix) return;
        _nextEdgeCursorFix = now.AddMilliseconds(60);

        var tracker = PenSource.Tracker;
        if (tracker is null || !tracker.HasPos) return;
        bool penActive = tracker.InRange ||
                         (tracker.LastAt != DateTime.MinValue && (DateTime.UtcNow - tracker.LastAt).TotalMilliseconds < 1200);
        if (!penActive || tracker.PenDown) return;   // 落笔时绝不碰光标，避免产生假笔迹
        if (!IsTargetActive()) return;
        if (!CursorFix.IsResizeCursorNow()) return;

        var (px, py) = PenSource.Get();
        if (!CursorFix.TryRecoverResizeCursor(px, py, 24)) return;
        _edgeCursorFixes++;
        if (_edgeCursorFixes == 1 || _edgeCursorFixes % 40 == 0)
            Log.Write($"cursor: 光标停在窗口缩放边框上，已挪回笔尖（第 {_edgeCursorFixes} 次）pen=({px},{py})");
    }
    /// <summary>切笔时记一行光标现场：形状 / 指针位置 / 指针下窗口 / 距离窗口边缘多少像素。</summary>
    private static void LogCursor(string tag)
    {
        var (px, py) = PenSource.Get();
        Log.Write($"cursor[{tag}] pen=({px},{py}) " + CursorFix.Describe());
    }

    private void ShowHudText(string label, string sub, Color color)
    {
        if (!_cfg.Hud.Enabled) return;
        var (x, y) = PenSource.Get();
        Log.Write($"hud: {label} / {sub}");
        _hud.ShowAt(x, y, label, sub, color, _cfg.Hud.DurationMs, _cfg.Hud.OffsetX, _cfg.Hud.OffsetY);
    }

    private void CloseMenu(string reason, bool immediate = false)
    {
        _state = PadState.Idle;
        _keyboardNavUntil = DateTime.MinValue;
        _radial.HideOverlay(immediate);
        if (immediate) CursorFix.RefreshUnderPointer();
        Log.Write("menu close: " + reason + (immediate ? " (instant)" : ""));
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
        "drawLine" => "直线",
        "drawRect" => "矩形",
        "drawEllipse" => "椭圆",
        "drawArrow" => "箭头",
        "drawDoubleArrow" => "双向箭头",
        "drawSpline" => "曲线",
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

    private static string StyleLabel(string style) => style?.ToLowerInvariant() switch
    {
        "plain" => "实线",
        "dash" => "虚线",
        "dashdot" => "点划",
        "dot" => "点线",
        "none" => "无线",
        null or "" => "",
        _ => style.StartsWith("cust", StringComparison.OrdinalIgnoreCase) ? "自定义" : style,
    };

    private static string StyleSuffix(string style)
        => string.IsNullOrEmpty(style) || style == "plain" ? "" : " · " + StyleLabel(style);

    private static readonly string[] SizeWords = { "极细", "极粗", "细", "中", "粗" };
}
