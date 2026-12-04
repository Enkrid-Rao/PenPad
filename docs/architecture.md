# 架构

## 数据流

```
┌──────────────┐   F12–F24 / F3 / F4    ┌──────────────────────────────┐
│ Gaomon 驱动  │ ─────────────────────▶ │ PenPad.exe                   │
└──────────────┘                        │                              │
                                        │ KeyboardHook 匹配 triggers    │
                                        │ RawInput 读笔尖 HID 坐标      │
                                        │ RadialController 状态机       │
                                        │ HUD / Tray / Settings        │
                                        └──────────────┬───────────────┘
                                                       │ 写 command.txt
                                                       │ SendInput Ctrl+Alt+F13
                                                       ▼
                                        ┌──────────────────────────────┐
                                        │ Xournal++ 1.3.8              │
                                        │ plugin/penpad/main.lua       │
                                        │                              │
                                        │ 读命令 → 调 API              │
                                        │ 写 state.ini                 │
                                        └──────────────────────────────┘
```

## 关键设计

### 1. 单命令入口

Xournal++ 插件只注册一个加速键 `Ctrl+Alt+F13`。PenPad 把动作写入 `%LOCALAPPDATA%\PenPad\command.txt`，再模拟该组合键；插件读取文件并执行。新增动作只改 Lua 和 C# 的 action 名称，不需要改驱动。

### 2. 不抢焦点

圆盘窗口使用：

- `WS_EX_NOACTIVATE`：点击不激活窗口，Xournal++ 保持前台。
- `WS_EX_TOOLWINDOW`：不出现在 Alt+Tab。
- `Topmost`：覆盖在 Xournal++ 上。

### 3. 笔尖定位

`RawPenTracker` 从 RawInput 的 HID 报告解析 X/Y，按屏幕/板宽高比映射到物理像素，并做边缘夹取。`--cursor` 可回退到 `GetCursorPos`。

### 4. 状态机

```
Idle ──打开键──▶ Opening ──动画完──▶ Open
  ▲                                  │
  │                                  ├─点击扇区/中心──▶ Commit ──▶ Closing
  │                                  ├─Esc/失焦──────▶ Cancel  ──▶ Closing
  │                                  └─再按打开键────▶ Toggle  ──▶ Closing
  └──────────────── Closed ◀─────────┘
```

### 5. 配置

`config/default-config.json` 是只读默认值；用户配置在 `%LOCALAPPDATA%\PenPad\config.json`。运行时用 `FileSystemWatcher` 热重载，设置窗口保存后立即重建圆盘。

## 目录

| 目录 | 说明 |
|---|---|
| `%LOCALAPPDATA%\PenPad` | 程序、用户配置、日志、`command.txt`、`state.ini` |
| `%LOCALAPPDATA%\xournalpp\plugins\penpad` | Xournal++ 插件 |
| `%APPDATA%\GAOMON\data\EKeySetting.dt` | Gaomon 驱动键位（由脚本备份/修改） |

## 兼容性边界

- 插件 API 以 Xournal++ 1.3.8 为准；`app.uiAction` 等废弃 API 不使用。
- 圆盘依赖 Win32 分层窗口与 RawInput；Linux 需要另一套窗口/输入后端。
- 驱动键位是设备特定配置，不随程序自动修改；必须显式运行脚本。
