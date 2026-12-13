namespace PenPad.Core;

/// <summary>
/// 光标跟随笔尖（方案 A / 治本）。
///
/// 背景：Xournal++ 在 Windows Ink 下拿到的是独立的笔指针设备，笔悬空移动时
/// 系统鼠标光标不跟笔走，而是停在上一次鼠标/落笔的位置。换笔时 PenPad 的
/// HUD/圆盘会显示/隐藏窗口，Windows 会在「光标停点」重新做命中测试；停点一旦
/// 落在 Xournal++ 窗口左右缩放边框（约 10px）里，光标就被求值成 ↔（SIZEWE）。
///
/// 处理：笔在板面范围内时把系统光标同步到笔尖。
///   - Windows 侧只会因为鼠标硬件移动产生 RawInput，PenPad 自己的 SetCursorPos
///     不会回灌，所以不会自激；
///   - 只在笔报告新鲜、位置有变化时动，笔停住/离板就不动；
///   - 鼠标刚动过时让鼠标赢，避免笔搁在板上把光标拽走；
///   - 笔在板面上时顺手做兜底：光标若是缩放箭头就压回工具光标。
/// </summary>
internal sealed class CursorFollow
{
    /// <summary>笔报告超过这么久没来，就认为笔停住了（不再主动移动光标）。</summary>
    private const int PenFreshMs = 250;

    /// <summary>鼠标刚动过这段时间内，不跟笔抢光标。</summary>
    private const int MouseCooldownMs = 1200;

    /// <summary>至少移动这么多像素才动光标，过滤笔的微抖。</summary>
    private const int MinMovePx = 2;

    /// <summary>缩放箭头兜底检查的最小间隔。</summary>
    private const int WatchdogMinIntervalMs = 30;

    /// <summary>笔离开后仍保持兜底的时间：人抬笔后往往马上按按键换笔。</summary>
    private const int PenGuardGraceMs = 3000;

    private int _lastX = int.MinValue;
    private int _lastY = int.MinValue;
    private DateTime _lastWatchdogAt = DateTime.MinValue;
    private DateTime _guardUntil = DateTime.MinValue;
    private bool _following;

    public bool Following => _following;

    /// <summary>
    /// 开启一段“光标守卫期”：这段时间内只要出现窗口缩放箭头就压回工具光标。
    /// HUD/圆盘每次显隐后调用，覆盖“笔已经放下、只按了板键”的换笔场景。
    /// </summary>
    public void Guard(int milliseconds)
    {
        var until = DateTime.UtcNow.AddMilliseconds(milliseconds);
        if (until > _guardUntil) _guardUntil = until;
    }

    public void Tick(AppConfig cfg, bool targetActive)
    {
        var tracker = PenSource.Tracker;
        var now = DateTime.UtcNow;

        bool penInRange = tracker is { HasPos: true } && (tracker.InRange || tracker.PenDown);
        bool penRecentlyActive = tracker is { HasPos: true } &&
                                 (now - tracker.LastAt).TotalMilliseconds < PenGuardGraceMs;
        bool guarding = now < _guardUntil;

        // 兜底：笔在板面上（或刚离开这几秒内），任何窗口事件让 Windows 重新求值出缩放箭头，
        // 都压回工具光标。抬笔后马上按板键换笔的情况也覆盖到。
        if (cfg.Cursor.SuppressResizeCursor && (penInRange || penRecentlyActive || guarding) &&
            (now - _lastWatchdogAt).TotalMilliseconds >= WatchdogMinIntervalMs)
        {
            _lastWatchdogAt = now;
            if (CursorFix.RefreshIfResizeUnderPointer(cfg.TargetProcess))
                Log.Write($"cursor: 缩放箭头已压回工具光标 pen=({tracker!.X},{tracker.Y})");
        }

        if (!cfg.Cursor.FollowPen) { Stop("已在设置里关闭"); return; }
        if (tracker is not { HasPos: true }) { Stop("没有笔坐标"); return; }
        if (!targetActive) { Stop("目标进程不在前台"); return; }
        if ((now - tracker.LastAt).TotalMilliseconds > PenFreshMs) { Stop("笔停住/离板"); return; }
        if (!penInRange) { Stop("笔不在板面范围内"); return; }

        // 鼠标优先：物理鼠标刚动过就不抢光标。
        if ((now - tracker.LastMouseAt).TotalMilliseconds < MouseCooldownMs)
        {
            Stop("鼠标正在使用");
            return;
        }

        int dx = tracker.X - _lastX;
        int dy = tracker.Y - _lastY;
        if (_lastX != int.MinValue && dx * dx + dy * dy < MinMovePx * MinMovePx)
            return;

        Native.SetCursorPos(tracker.X, tracker.Y);
        if (!_following)
        {
            _following = true;
            Log.Write($"cursor: 开始跟随笔尖 pen=({tracker.X},{tracker.Y})");
            // 第一次落点补一次 WM_SETCURSOR，让 Xournal++ 的工具光标立刻出现在笔尖。
            CursorFix.RefreshUnderPointer(cfg.TargetProcess);
        }
        _lastX = tracker.X;
        _lastY = tracker.Y;
    }

    private void Stop(string reason)
    {
        if (!_following) return;
        _following = false;
        _lastX = int.MinValue;
        _lastY = int.MinValue;
        Log.Write("cursor: 停止跟随（" + reason + "）");
    }
}
