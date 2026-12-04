# 键位与插件协议

> 适用于本机 **Gaomon M7（GM001_T220，13 硬键 + 16 软键 + 2 笔侧键）**。
> 驱动里只改 **Xournal++ 应用档案** 和 **笔侧键**；OneNote 档案保留原样。
> 键位只影响 Xournal++ 前台时；离开 Xournal++ 后硬键仍走全局配置（截图/撤销等）。

## 1. 物理布局（M7）

```
┌──────────────────────────────────────────────────────┐
│  S1 S2 S3 ... S16   ← 软键带（默认关闭）              │
│  ┌──┐                                               │
│  │K0│                                               │
│  ├──┤        ┌───┐                                  │
│  │K1│        │K4 │                                  │
│  ├──┤  K5 ──┼K6 ┼── K7   ← 五向环                   │
│  │K2│        │K8 │                                  │
│  ├──┤        └───┘                                  │
│  │K3│                                               │
│  └──┘                                               │
│  ┌──┐                                               │
│  │K9│                                               │
│  ├──┤                                               │
│  │K10                                              │
│  ├──┤                                               │
│  │K11                                              │
│  ├──┤                                               │
│  │K12                                              │
│  └──┘                                               │
└──────────────────────────────────────────────────────┘
笔侧键：靠近笔尖 = 第一键；上方 = 第二键
```

## 2. 新键位表（驱动 → PenPad）

| 物理键 | key | 驱动发送 | PenPad 动作 | 说明 |
|---|---|---|---|---|
| 左上 1 | key0 | **F12** | `radial` | 打开圆盘 |
| 左上 2 | key1 | **F13** | `toggleEraser` | 橡皮 ↔ 回笔 |
| 左上 3 | key2 | **F14** | `toggleHand` | 手型/平移 ↔ 回笔 |
| 左上 4 | key3 | **F15** | `toggleLasso` | 套索 ↔ 回笔 |
| 环 上 | key4 | **F16** | `sizeUp` | 当前工具加粗 |
| 环 左 | key5 | **F17** | `cyclePrev` | 上一支笔（cycle 列表） |
| 环 中 | key6 | **F18** | `toggleEraser` | 橡皮 ↔ 回笔；圆盘打开时=确认 |
| 环 右 | key7 | **F19** | `cycleNext` | 下一支笔 |
| 环 下 | key8 | **F20** | `sizeDown` | 当前工具变细 |
| 左下 1 | key9 | **F21** | `undo` | 撤销 |
| 左下 2 | key10 | **F22** | `redo` | 重做 |
| 左下 3 | key11 | **F23** | `pagePrev` | 上一页 |
| 左下 4 | key12 | **F24** | `pageNext` | 下一页 |
| 笔侧键 1 | PenKeys.key1 | **F3** | `toggleHand` | 手型/平移 |
| 笔侧键 2 | PenKeys.key2 | **F4** | `radial` | 笔盘 |
| 软键 1–16 | SKeys | — | — | 默认关闭（`EnableSKey=false`） |

### 为什么用 F12–F24

- F12–F24 在普通键盘上几乎没人用；Xournal++ 自身只占 F5/F9/F10/F11/F12 等，PenPad 的键盘钩子会在
  按键到达 Xournal++ 前吞掉它们，所以不会触发内置动作。
- 裸 F 键避开 Ctrl+Alt+←/→ 的 Intel 屏幕旋转冲突，也避开 `Alt+字母` 的菜单助记键。
- 笔侧键用 F3/F4：修饰键对笔侧键无效，只能裸键；F3/F4 不与硬键 F12–F24 冲突。
- 所有键位在 `%LOCALAPPDATA%\PenPad\config.json` 的 `triggers` 里，可随时重映射。

## 3. 圆盘交互

1. **打开**：按 F12（左上 key0）/ F4（笔侧键 2）或托盘「测试笔盘」。中心键 F18 不再打开圆盘。
2. **选择**：
   - **用笔移动**：RawInput 读取笔 HID 坐标，圆盘以笔尖为中心，高亮跟随笔；
   - **五向环左/右**（F17/F19）：圆盘打开时切上一格/下一格，2.5s 内冻结笔命中，笔明显移动后交还；
   - 圆盘贴边时自动夹进工作区。
3. **确认**（由 `menu.commitMode` 决定，设置里可选）：
   - **点击**（默认）：点击扇区 / F12 / F4 / F18 / F3（笔侧键 1）；
   - **松开**：笔离开板或抬笔时提交（`releaseTrigger` = leave / tipUp / both）；
   - **再按一次**：只按打开键/中心确认；
   - **停留**：停在扇区 `dwellMs` 后自动提交（旧行为）。
4. **中心死区**：不移动直接按 F12/F4/F18 = 快速橡皮（toggle）。
5. **取消**：Esc、8 秒超时、或托盘暂停。
6. **HUD**：应用后笔尖旁显示 1.2s 的笔名/工具/粗细/颜色点；如果是从橡皮/手型回到笔，
   显示上一支笔的名字，不会继续显示“橡皮”。
7. **文字**：`textMode` = `hover`（默认，只显示当前高亮格）/ `always`（全部）/ `never`；
   `textDelayMs` 控制当前格文字延迟出现。

## 4. 预设（默认 12 格）

| # | id | 名称 | 工具 | 粗细 | 颜色 |
|---|---|---|---|---|---|
| 1 | black-thin | 黑 细 | pen | thin | 111111 |
| 2 | black-medium | 黑 中 | pen | medium | 111111 |
| 3 | red-medium | 红 中 | pen | medium | d32f2f |
| 4 | blue-medium | 蓝 中 | pen | medium | 1565c0 |
| 5 | green-medium | 绿 中 | pen | medium | 2e7d32 |
| 6 | orange-medium | 橙 中 | pen | medium | f57c00 |
| 7 | hl-yellow | 荧光黄 | highlighter | thick | ffe082 |
| 8 | hl-blue | 荧光蓝 | highlighter | thick | 81d4fa |
| 9 | eraser | 橡皮 | eraser | medium | ffffff |
| 10 | hand | 手型 | hand | medium | 8fa8d8 |
| 11 | lasso | 圈选 | selectRegion | medium | b8c4d8 |
| 12 | laser | 激光 | laser | medium | ff5252 |

`cycle` 默认是 1–8（笔 + 荧光笔）；五向环左右只在这 8 个里循环。橡皮/手型/圈选/激光通过圆盘或硬键直达。

## 5. 单命令插件协议

### 5.1 路径

| 用途 | 路径 |
|---|---|
| 插件目录 | `%LOCALAPPDATA%\xournalpp\plugins\penpad` |
| 插件配置/日志 | `%LOCALAPPDATA%\xournalpp\plugin-settings\penpad`（`app.getFolder("config")`） |
| 命令/状态 | `%LOCALAPPDATA%\xournalpp\plugin-state\penpad`（`app.getFolder("state")`） |
| 命令文件 | `...\plugin-state\penpad\command.txt` |
| 状态文件 | `...\plugin-state\penpad\state.ini` |

### 5.2 命令格式

`command.txt` 是 `key=value` 行文本（UTF-8，无 BOM）：

```
seq=639319040457012405
cmd=apply
preset=4
tool=pen
size=medium
color=1565c0
style=plain
label=蓝 中
```

`cmd` 支持：

| cmd | arg/字段 | 行为 |
|---|---|---|
| `apply` | tool/size/color/style/label/preset | 切工具 + 上色 + 设粗细 + 设线型 |
| `toggle` | `eraser` / `hand` / `lasso` | 切到该工具；再执行一次回上一支笔 |
| `tool` | `pen` / `eraser` / `highlighter` / `hand` / `selectRegion` / `selectRect` / `text` / `laser` | 直接切工具 |
| `size_up` / `size_down` | — | 当前工具粗细 ±1（0..4） |
| `undo` / `redo` | — | `activateAction("undo"/"redo")` |
| `page` | `next` / `prev` / `first` / `last` / N | 翻页 |
| `zoom` | `in` / `out` / `fit` / `100` / 数值 | 缩放 |
| `save` | — | 保存 |
| `layer` | `next` / `prev` / `new` / `delete` | 图层 |
| `fullscreen` | — | 全屏 |
| `new_page` / `delete_page` | — | 插页/删页 |
| `sync` | — | 只把当前 Xournal++ 状态写回 `state.ini` |
| `noop` | — | 无操作 |

### 5.3 幂等

- 小工具每次写命令都会带一个递增的时间戳 `seq`；插件记住上次处理的 `seq`，重复触发不会重复执行。
- 小工具用「临时文件 + 原子替换」写 `command.txt`，避免插件读到半截。
- 插件每次执行完都写 `state.ini`，字段包括 `tool/color/size/style/preset/label` 和 `pen_*`（上一支笔）。

## 6. 备用：如果板子是 12 键 1060PRO

若确认是两列 × 6 行（`GM001_T250/T251`），键序为行优先左右交替：
key0/1 第 1 行、key2/3 第 2 行、…、key10/11 第 6 行。可把本表前 12 个动作按顺序映射到 key0–key11；
笔侧键仍 F3/F4；软键仍建议关闭。此时 `EKeySetting` 的设备条目应改为 `GM001_T250/T251`，
不要用 M7 的 `GM001_T220`。

## 7. 改键位

1. 改 `%LOCALAPPDATA%\PenPad\config.json` 的 `triggers`（键名用 `F12`、`Ctrl+Alt+PageUp` 等）。
2. 改驱动：用驱动 UI 或 `build\apply_driver_config.py` 修改 `EKeySetting.dt` 的 `Apps[2].HKeys`。
3. 两者必须一致；改驱动后必须重启 `GaomonTablet.exe`。
4. 托盘「重载配置」可热重载 PenPad；Xournal++ 插件不需要重启（每次按键重读命令）。
