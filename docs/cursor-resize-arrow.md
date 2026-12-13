# 换笔后出现「↔」双箭头：根因、修复与验证

> 记录时间：2026-12-13；**v2.7.0 已修复，并经实笔验证**。
> 结论：↔ 是 Windows 的窗口左右缩放光标（`SIZEWE`）。根因是「系统光标不在笔尖」+「光标停点正好落在窗口的缩放边框里」，
> 换笔时 HUD/圆盘显隐会让 Windows 在停点重新求值光标。修复方式：**笔在板面范围内时让系统光标跟随笔尖**（方案 A），
> 再叠加「浮层显隐后补 `WM_SETCURSOR`」与「出现缩放箭头立即压回工具光标」两层兜底。
> 下面是当时的调查底稿（保留证据与排除项），最终修复见 §9–§12。

---

## 1. 现象

| 场景 | 现象 |
|---|---|
| 用数位板按键（PenPad）切笔，笔**悬空** | 笔尖附近/屏幕上出现「↔」，要写一两笔才恢复 |
| 用数位板按键切笔，笔**按在纸面上** | 不出现 |
| 点 Xournal++ 顶部工具栏切笔 | 不出现 |
| 左右分屏、笔在两边来回移动 | 「↔」出现得最频繁 |
| 在页面中央写字时 | 仍然会出现 |

---

## 2. 已确认的事实（有实测数据）

### 2.1 ↔ 是 Windows 的「窗口左右缩放」光标（SIZEWE）

- 采样脚本在 2 分钟里记录「光标形状 + 指针位置 + 指针下窗口 + 距该窗口边缘像素」。
  所有 `SIZEWE` 都满足：**指针距离某个窗口左/右边缘 0–17px**。
  典型记录：
  ```
  45.005s SIZEWE at=(1278,777) xournalpp rect=(1271,40)-(2569,1609) edge=7px
  45.873s SIZEWE at=(1287,674) DeepSeek Harness rect=(-9,40)-(1289,1609) edge=2px
  52.144s SIZEWE at=(1288,740) xournalpp rect=(1271,40)-(2569,1609) edge=17px
  ```
- **把 PenPad 整个停掉再测，同一位置照样是 `SIZEWE`**：
  ```
  PenPad running : right-2/6/10px -> SIZEWE ; 14px+ -> APPSTARTING（当时 Xournal++ 忙）
  PenPad stopped : right-2/6/10px -> SIZEWE ; 14px+ -> ARROW
  ```
  → 缩放边框是窗口自己的，和 PenPad 是否运行无关。实测边框命中区约 **10px**。

### 2.2 PenPad 自己的窗口不会产生缩放光标

用 `GetWindowLong` 实测（PenPad 进程内窗口）：

| 窗口 | 尺寸 | style | exStyle | WS_THICKFRAME |
|---|---|---|---|---|
| 圆盘 `RadialWindow` | 534×534 | `0x06080000` | `0x08080088`（NOACTIVATE\|LAYERED\|TOOLWINDOW\|TOPMOST） | **否** |
| HUD `HudWindow` | 510×126 | — | `0x080800A8`（+`WS_EX_TRANSPARENT`） | **否** |

没有 `WS_THICKFRAME` 就不会有缩放边框；圆盘还显式设了 `Cursors.Arrow`。

### 2.3 Xournal++ 自己不会产生 `ew-resize`

查过 1.3.8 源码（`XournalppCursor.cpp`）：
- 只有 `ns-resize`（`CRSR_SB_V_DOUBLE_ARROW`，插入空间工具用）；
- 选择框拉伸用的是自绘的双箭头（`getResizeCursor`）；
- `CRSR_SB_H_DOUBLE_ARROW`（ew-resize）**定义了但从未使用**。

→ Xournal++ 画布不会主动把光标设成 `SIZEWE`。

### 2.4 决定性证据：换笔瞬间，光标停在窗口边框上，笔在别处

2.6.1 起，每次切笔会往 `%LOCALAPPDATA%\PenPad\penpad.log` 写一行现场：

```
格式：cursor[tag] pen=(笔的原始坐标) 光标形状 at=(指针坐标) under=进程/类 rect=窗口矩形 edge=距边缘px '标题'
```

2026-12-13 10:25 的真实记录（当时 Xournal++ 窗口 = 左半屏 `(-9,40)-(1289,1609)`）：

```
10:25:09.344 cursor[synced] pen=(85,1120)   SIZEWE            at=(1279,140) ... edge=10px
10:25:09.960 cursor[preset] pen=(75,1106)   CUSTOM(0xEA0C69)  at=(1279,140) ... edge=10px
10:25:10.649 cursor[toggle] pen=(70,1122)   CUSTOM(0xEA0C69)  at=(1279,140) ... edge=10px
10:25:10.674 cursor[synced] pen=(73,1117)   SIZEWE            at=(1279,140) ... edge=10px
10:25:20.630 cursor[synced] pen=(124,1122)  SIZEWE            at=(1279,140) ... edge=10px
10:25:23.226 cursor[synced] pen=(102,1112)  SIZEWE            at=(1279,140) ... edge=10px
```

读出来的三件事：

1. **指针固定在 `(1279,140)` 不动**，而**笔在 `(85,1120)` 附近小幅移动** → 笔的悬停**没有**驱动系统光标，指针是“停”在那里的。
2. 该停点距 Xournal++ 窗口右边缘 **10px** → 正好在缩放边框命中区里。
3. **切笔前是 `CUSTOM`（Xournal++ 的笔尖圆点），状态回写后变 `SIZEWE`**：
   `preset`（发命令后、插件执行前）→ `CUSTOM`；`synced`（插件把工具换好之后）→ `SIZEWE`。
   即：**换工具触发了一次光标重设，Windows 在停点重新求值，给出缩放箭头。**

### 2.5 为什么“按下去就没有、悬空就有”

Windows 在笔**接触纸面时会隐藏系统光标**，悬空时才显示。所以 ↔ 不是“按下去消失了”，而是“按下去看不见”。
同一份记录里 `cursor[...]` 的 `flags` 也印证：落笔阶段光标是隐藏的。

### 2.6 快捷键与此无关

- Gaomon 驱动里 PenPad 用的 13 个硬键 + 2 个笔侧键都是**纯 F12–F24 / F3·F4**（`CombKeyMask=0`、`EKFunc=1`），没有任何 Win/Ctrl/Alt 组合，不可能是 Windows 的窗口管理快捷键。
- PenPad 只往 Xournal++ 注入一个 `Ctrl+Alt+F13`（插件加速键），同样是发键，不涉及窗口。

### 2.7 “保存机制”排查结果（早前疑问）

- `config.json` **只在设置窗口点「保存并应用」时写**；切笔、+/− 都不碰它。
- 切笔路径上真正的写是：PenPad 写 `command.txt`、插件写 `state.ini`。
- 旧插件用 `os.remove + os.rename` 替换 `state.ini`，PenPad 正在读时会 remove 成功、rename 失败 → **状态文件直接消失**（日志抓到过 `FileNotFoundException`），HUD 就会用旧值。
  → 已改为直接覆盖写、`seq` 放最后一行；PenPad 读文件改为共享读写。

---

## 3. 已排除 / 已降级的假设

| 假设 | 结论 |
|---|---|
| PenPad 的快捷键被 Windows 当成窗口管理快捷键 | ❌ 纯 F 键，无修饰符 |
| 圆盘/HUD 窗口有缩放边框 | ❌ 实测无 `WS_THICKFRAME`；HUD 还是 `WS_EX_TRANSPARENT` |
| 圆盘盖住指针导致光标停滞 | ⚠️ 是加重因素之一，v2.6.1 已改为「先收圆盘再发命令」+ 状态回写后补 `WM_SETCURSOR` |
| Xournal++ 自己设 ew-resize | ❌ 源码里从未使用 |
| 配置文件保存机制 | ❌ 与切笔无关；`state.ini` 抢锁问题已修 |
| 笔在边框附近才会出现 | ✅ 事实，但**不够**：真正的问题是“指针停在边框”，不是“笔在边框” |
| 我加的「把光标拉回笔尖」补丁 | ❌ 副作用：指针一到边界就被拽回。已回滚（`c85e5fb`） |

---

## 4. 代码改动时间线

| 版本/提交 | 内容 | 效果 |
|---|---|---|
| v2.6.0 | 基线 | 有本 bug |
| `1b9637a`（v2.6.1） | 圆盘先收再发命令；回写后补 `WM_SETCURSOR`；HUD 加 `WS_EX_TRANSPARENT`；圆盘显式箭头；HUD 改按插件真实状态显示；插件 `state.ini` 写入改稳；新增 `drawLine`/「横虚线」 | 修掉“光标停在上一支笔形状”的一部分；↔ 仍在 |
| `829e648` | v2.6.1 发布（zip + SHA256 + GitHub Release） | — |
| `06bbde2` | **错误补丁**：光标是缩放箭头且离笔尖 >24px 时用 `SetCursorPos` 拉回 | 指针一到边界就被拽回，已撤销 |
| `c85e5fb` | 回滚上述补丁，承诺“永不移动指针” | 当前安装版本 `2.6.1+c85e5fb` |

当前进程：PenPad `15340`（2.6.1+c85e5fb），Xournal++ `33948`。

---

## 5. 根因模型（当前最可信）

```
笔悬停（Gaomon/WinInk）──不驱动系统光标──▶ 指针停在“上一次鼠标/落笔”的位置
                                                   │
                         该位置恰好在某个窗口的缩放边框命中区（约 10px）
                                                   │
PenPad 换笔 ──▶ 插件 changeActionState("select-tool") ──▶ Xournal++ updateCursor()
                                                   │
                          Windows 在“指针停点”重新求值 ──▶ SIZEWE（↔）
                                                   │
        悬空：光标可见 → 看到 ↔ ；落笔：Windows 隐藏光标 → 看不到
```

**结论：** 要彻底解决，就必须处理“指针不在笔尖”这件事。只修圆盘/HUD/发命令顺序，都只能治标。

---

## 6. 待确认（做彻底方案前最好定下来）

1. **笔到底该不该驱动系统光标？** 现在这套环境里它不驱动（证据见 2.4）。是驱动设置（Gaomon 的“Windows Ink/鼠标模式”）、还是 Xournal++ 走 WM_POINTER 导致的？
2. **用户平时用不用鼠标？** 如果也用，光标跟随后需要避让（否则用鼠标时会被笔拽走）。
3. **能接受的改动边界**：允许 PenPad 移动光标（跟随笔尖）吗？允许改 Xournal++ 窗口样式（去掉缩放边框）吗？
4. Xournal++ 的指针/笔设置（`settings.xml` 里 stylus 相关项）是否可以让笔hover像鼠标一样移动光标。

---

## 7. 彻底解决的候选方案

### 方案 A：让光标跟随笔尖（推荐，治本）

- PenPad 已经在读 RawInput 的笔坐标（圆盘/HUD 定位就用它）。在**笔在板范围内**时，把系统光标设到笔尖坐标。
- 效果：指针不再停在边框 → 不会出现 ↔；笔尖处显示 Xournal++ 的圆点；“写两笔才恢复”一并消失。
- 风险/约束：
  - 会移动指针（这是本方案的目的），必须做成**可开关**；
  - 只在“笔刚报过坐标且位置有变化”时动，纯鼠标使用时不干预；
  - 落笔时不强行改位置（避免任何假笔迹风险）；
  - 频率跟随 HID 报告（≈100–200Hz），需要节流。
- 这是唯一能同时解释并消除“分屏交界/页面中央都出现”的方案。

### 方案 B：只在“光标是缩放箭头”时把它换成箭头/自定义笔尖光标（不改位置）

- 用 `SetCursor` 直接改形状，不动坐标。
- 缺点：Windows 每次鼠标/笔事件都会把 `SIZEWE` 设回来，会形成“抢光标”，可能闪烁；且光标仍停在边框，视觉上依旧不对。

### 方案 C：去掉 Xournal++ 窗口的缩放边框（治本但侵入）

- PenPad 以高完整性运行（当前是 `High`），可以 `SetWindowLongPtr` 去掉 Xournal++ 窗口的 `WS_THICKFRAME`，退出时恢复。
- 效果：窗口左右边缘不再是缩放区，↔ 从根上消失。
- 缺点：用户将**不能再用拖边框的方式缩放 Xournal++ 窗口**（还有最大化/贴靠）；改别的进程窗口样式风险较高，需要明确同意 + 兜底恢复。

### 方案 D：不改代码，改使用方式

- 分屏时别把窗口边缘放在写字区（调分屏比例、把页面滚开）；或写字时最大化 Xournal++。
- 缺点：治标，且和“彻底解决”的目标不符。

---

## 8. 现成的证据源与工具

| 东西 | 位置/用法 |
|---|---|
| PenPad 日志（含 `cursor[...]`、`menu open`、`hud:`） | `%LOCALAPPDATA%\PenPad\penpad.log` |
| 插件日志 / 状态 | `%LOCALAPPDATA%\xournalpp\plugin-settings\penpad\penpad.log`、`...\plugin-state\penpad\state.ini` |
| 一键自检 | `PenPad.exe --diagnose` |
| 笔原始报告 | `PenPad.exe --watch-pen 10` |
| 硬键诊断 | `PenPad.exe --watch-keys 10` |
| 光标/窗口采样脚本（本次调查用） | `artifacts\watch-cursor2.ps1`、`artifacts\cursor-helpers.ps1` |
| 相关代码 | `src/PenPad/Core/CursorFix.cs`、`PenPadController.cs`（`Tick`/`PollPendingHud`/`CloseMenu`）、`UI/RadialWindow.cs`、`UI/HudWindow.cs`、`plugin/penpad/main.lua` |

---

## 9. 根因的最终证据（v2.7.0 定案）

这一节补齐「为什么只补 WM_SETCURSOR 治不好」的底层原因：

1. **GDK 3.24.52 / Win32 只在 `WM_SETCURSOR` 里 `SetCursor`。**
   `gdk_window_set_cursor()` 只是把光标存进窗口的 `impl->cursor`（`gdkwindow-win32.c`
   的 `gdk_win32_window_set_device_cursor()`）；Win32/WinPointer 设备的
   `set_window_cursor()` 是空实现。所以 Xournal++ 换工具时调 `updateCursor()` **不会**
   立刻改物理光标，真正生效要等下一次 `WM_SETCURSOR`。
2. **非客户区命中时 GDK 不接管。** `gdkevents-win32.c` 的 `WM_SETCURSOR` 分支：
   `if (grab_window == NULL && LOWORD(msg->lParam) != HTCLIENT) break;`
   → 窗口缩放边框（`HTLEFT`/`HTRIGHT` 等）交给 `DefWindowProc`，系统必然画 `SIZEWE`。
3. **GDK 走 Windows Ink（WM_POINTER）笔设备，但悬停不移动系统光标。**
   GDK 动态加载 `GetPointerPenInfo` 等 API 建出 `GDK_SOURCE_PEN` 设备（本机的
   “DJP Inc. Virtual Multitouch Device Pen stylus”），`WM_POINTERUPDATE` 只更新内部
   `pen_touch_cursor_position`，整条路径没有 `SetCursor`/`SetCursorPos`。
   → 系统光标停在上一次鼠标/落笔的位置，而 Xournal++ 以为它在笔尖。
4. **窗口显隐会在「光标停点」重新求值光标。** 实测（合成笔指针
   `InjectSyntheticPointerInput`）：笔悬停时系统光标不动；HUD/任意顶层窗口显示或隐藏后，
   Windows 会重新对停点做命中测试——停点在边框里就是 `SIZEWE`。
5. **换工具本身不改物理光标**，所以「换完笔补一次 `WM_SETCURSOR`」只能管那一下；
   之后任何窗口显隐/焦点变化又会把 ↔ 带回来。

一句话：**问题不在 Xournal++ 换光标，而在「系统光标停在一个窗口边框里」。**

## 10. v2.7.0 的修复

### 10.1 光标跟随笔尖（方案 A，默认开启）

新增 `src/PenPad/Core/CursorFollow.cs`：笔在板面范围内时，把系统光标同步到笔尖。

| 条件 | 行为 |
|---|---|
| 笔报告新鲜（<250ms）、`InRange`、目标进程前台 | 跟到笔尖 |
| 笔尖位移 <2px | 不动（过滤微抖） |
| 笔停住 / 离开板面 / 目标进程不在前台 | 停止跟随（日志 `cursor: 停止跟随`） |
| 物理鼠标 1.2s 内动过（相对位移累计≥9px 才算） | 鼠标优先，暂停跟随 |

为什么安全：

- `SetCursorPos` 不产生 RawInput，不会自激；
- 鼠标仲裁只认真实鼠标/触控板（排除 `tablethid` / `VID_256C` / `Virtual Digitizer`）；
- GDK 在最近一次 digitizer 消息 200ms 内会忽略合成的 `WM_MOUSEMOVE`，
  实测光标仍是 Xournal++ 的笔尖圆点（CUSTOM），不会退化成鼠标箭头；
- 只在 Xournal++（或 PenPad 自身）前台时生效，不影响其他应用。

### 10.2 浮层显隐兜底

`PenPadController.TrackOverlayVisibility()`：HUD/圆盘每次显示、隐藏都补一次
`WM_SETCURSOR`（只发消息、不动指针，且只对 `targetProcess` 的窗口生效）；
HUD 显示期间每 30ms 补一次，覆盖入场/淡出动画期间的重复求值。

### 10.3 缩放箭头看门狗

`CursorFollow` 在以下时间段内，每 30ms 检查一次光标：若当前是缩放箭头
（`SIZEWE/SIZENS/SIZENWSE/SIZENESW/SIZEALL`）且指针在目标进程窗口上，立刻补
`WM_SETCURSOR` 压回工具光标：

- 笔在板面范围内；
- 或笔刚离开 3s 内（抬笔后马上按板键换笔）；
- 或 HUD/圆盘刚显隐过的 2.6s 守卫期（`CursorFollow.Guard()`）。

### 10.4 开关

设置 → 行为：

- **光标跟随笔尖（推荐）**（`cursor.followPen`，默认 `true`）；
- **笔扫过窗口边框时保持工具光标**（`cursor.suppressResizeCursor`，默认 `true`）。

## 11. 验证

| 验证项 | 方法 | 结果 |
|---|---|---|
| 笔悬停不移动系统光标 | 合成笔指针（`InjectSyntheticPointerInput`） | ✅ 复现 |
| HUD 显隐把停点求值成 ↔ | 光标停在窗口边框 + 显示顶层窗口 | ✅ 复现 |
| 跟随笔尖后光标形状 | 合成笔指针 + 每帧 `SetCursorPos` | ✅ 光标跟笔、显示笔尖圆点，HUD 显隐不再变 ↔ |
| 合成板键换笔 | 注入 `F19`（PenPad `cycleNext`）+ HUD 显隐 | ✅ 守卫期内光标保持工具光标 |
| **实笔验证** | 作者用 Gaomon M7 悬空移动 + 按板键换笔（2026-12-13） | ✅ 光标跟笔走，切笔不再出现 ↔ |

## 12. 仍要注意

- 跟随只在 Xournal++ / PenPad 前台时生效；其他应用保持系统默认（光标停在鼠标处）。
- 鼠标刚动过 1.2s 内不跟随；如果刚动过鼠标又马上用笔，先动一下笔让光标接管。
- 若某个固件不更新 HID 的 in-range 位，跟随会依赖「笔报告新鲜度」自动停止；
  看门狗另有 3s 守卫期兜底。排查日志关键字：`cursor: 开始跟随笔尖` / `cursor: 停止跟随`。
- Xournal++ fork 不需要改：非客户区 `WM_SETCURSOR` 是系统语义，app 侧无法只靠
  `updateCursor()` 解决；`gdk_device_warp()` 虽然能移动指针，但等价于 PenPad 现在做的跟随，
  而且需要重编整个 fork。
