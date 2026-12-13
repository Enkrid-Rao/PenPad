# PenPad · 数位板径向笔盘

**A radial pen menu + HUD for Xournal++, built for Gaomon pen tablets.**

把数位板侧键和硬键变成 Xournal++ 的高效笔控：一个圆盘完成换笔、换色、换粗细、橡皮、手型、圈选、翻页与撤销，配合不抢焦点的 HUD 和可编辑 JSON 配置。

![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D6)
![.NET](https://img.shields.io/badge/.NET-10-512BD4)
![Xournal++](https://img.shields.io/badge/Xournal%2B%2B-1.3.8-2C3E50)
![License](https://img.shields.io/badge/license-MIT-green)

![PenPad 圆盘 v3](docs/radial-v3.png)

## 特性

- **12 扇区径向笔盘**：颜色笔迹预览、工具图标、选中态、贴边夹取；默认以笔尖为中心。
- **三种选取方式**：点击选取（默认）、松开选取（笔离开板/抬笔）、再按一次；停留选取可选。
- **不抢焦点**：圆盘窗口使用 `WS_EX_NOACTIVATE + WS_EX_TOOLWINDOW`，打开时 Xournal++ 保持前台。
- **HUD 反馈**：换笔后在笔尖附近显示当前工具、颜色与粗细，1.2s 自动消失。
- **光标跟随笔尖**：笔悬空移动时系统光标跟笔走，根治换笔时冒出窗口缩放双箭头（↔）；设置 → 行为可关。
- **单命令插件协议**：PenPad 写 `command.txt` + 模拟一次 `Ctrl+Alt+F13`；插件执行后写 `state.ini`。新增动作不用再加驱动快捷键。
- **JSON 配置 + 图形设置**：预设、触发键、停留时间、HUD、强调色都可编辑；保存后热重载。
- **驱动键位重排**：Gaomon M7 的 13 个硬键统一发 `F12–F24`，笔侧键发 `F3/F4`，软键带默认关闭，减少 `Win+L` 等误触。
- **开机静默启动**：`build\autostart.ps1` 注册登录触发的计划任务，以最高权限静默启动（无 UAC、无窗口）。

![设置窗口](docs/settings-v3.png)

设计语言与 Apple HIG 的映射见 [docs/design-language.md](docs/design-language.md)。

## 环境要求

| 项 | 要求 |
|---|---|
| 系统 | Windows 10 22H2 / Windows 11 |
| 运行库 | 无需安装：Release 为自包含 .NET 10 目录版 |
| Xournal++ | **1.3.8**（插件 API 基线） |
| 数位板 | Gaomon M7（`VID_256C&PID_0064`，13 硬键 + 2 笔侧键）；其他型号需改键位 |
| 驱动 | Gaomon 驱动 16.x；需要 Python 3 才能运行驱动配置脚本 |
| 构建 | .NET SDK 10.0.x |

## 安装（Release）

1. 从 [Releases](https://github.com/Enkrid-Rao/PenPad/releases) 下载 `PenPad-v2.7.0-win-x64.zip`。
2. 解压到 `%LOCALAPPDATA%\PenPad`（或任意目录，路径不要含中文/空格更稳）。
3. 把 `plugin/penpad` 复制到 `%LOCALAPPDATA%\xournalpp\plugins\penpad`，重启 Xournal++。
4. 如需重排 Gaomon 驱动键位：在仓库根目录运行 `python build\apply_driver_config.py`（先退出 `GaomonTablet.exe`，详见 [docs/driver-config.md](docs/driver-config.md)）。
5. 运行 `PenPad.exe`，托盘出现图标；在 Xournal++ 里按 **F12** 或笔侧键 2 打开圆盘。

> 配置保存在 `%LOCALAPPDATA%\PenPad\config.json`，升级/覆盖程序不会清空配置。

## 从源码构建

```powershell
# 需要 .NET SDK 10.0.x；如果 dotnet 不在 PATH，可设置 $env:DOTNET
dotnet --version

# 构建自包含 win-x64 目录版 -> dist\
.\build\build.ps1

# 冒烟测试 + 渲染预览图
.\build\test.ps1

# 部署到 %LOCALAPPDATA%\PenPad，并复制插件到 Xournal++ 插件目录
.\build\deploy.ps1 -Target "$env:LOCALAPPDATA\PenPad"

# 改完代码：构建 → 停旧实例 → 自检 → 启动 → 打印日志
.\build\dev.ps1

# 一键发布：给版本号和发布说明，其余自动完成
.\build\release.ps1 -Version 2.4.2 -NotesFile docs\releases\v2.4.2.md
```

> 单文件 WPF 发布在部分环境下会启动失败，因此正式产物采用目录版（约 160 MB，250 个文件）。这是稳定性取舍。

发布由 `build\release.ps1` 负责：把版本号写进 `PenPad.csproj` / `plugin.ini` / 文档版本行 / README 下载名，把 CHANGELOG 的「未发布」转正，构建并冒烟测试后生成 `artifacts\release\PenPad-vX.Y.Z-win-x64.zip` 与 `SHA256SUMS`；确认后提交、打 tag、推送并创建 GitHub Release（`-NoGit` 只打包，`-Proxy` 让 git/gh 走代理）。`dist\` 与 `artifacts\` 已在 `.gitignore` 中，构建产物不进仓库。

## 使用

### 圆盘

1. 按 `F12`（左上第 1 键）或笔侧键 2（`F4`）打开圆盘。
2. 移动笔到扇区，点击扇区/中心/再按打开键确认。
3. 圆盘打开时，五向环左/右（`F17/F19`）切上一格/下一格；中心键（`F18`）无高亮时 = 橡皮 ↔ 回笔。
4. `Esc` 或目标窗口失焦会取消。

### M7 键位速查

```
左上条（从上到下）       五向环                 左下条（从上到下）
key0  F12 笔盘          key4  F16 笔刷 +        key9  F21 撤销
key1  F13 橡皮          key5  F17 上一支笔      key10 F22 重做
key2  F14 手型          key6  F18 橡皮 / 确认   key11 F23 上一页
key3  F15 圈选          key7  F19 下一支笔      key12 F24 下一页
                        key8  F20 笔刷 −
笔侧键 1（靠近笔尖）F3 = 手型 / 平移切换
笔侧键 2（上方）    F4 = 笔盘
```

完整键位、配置字段、驱动回滚和故障排查见 [docs/usage-guide.md](docs/usage-guide.md) 与 [docs/keymap.md](docs/keymap.md)。

## 配置

`%LOCALAPPDATA%\PenPad\config.json` 首次运行自动生成。

| 字段 | 作用 |
|---|---|
| `triggers` | 键 → 动作，例如 `F12 = radial`、`F13 = toggleEraser` |
| `presets` | `id / label / tool / size / color / lineStyle / inCycle / enabled` |
| `cycle` | 五向环左右循环的预设 id 列表 |
| `menu` | 外径/内径、停留时间、超时、开启/关闭动画、提交模式、文字时机、强调色 |
| `hud` | 是否显示、时长、相对笔尖偏移 |

图形设置：托盘「设置…」，或运行 `PenPad.exe --settings`。

## 架构

```
Gaomon 驱动 ──F12..F24 / F3 / F4──▶ PenPad.exe
                                      │ 键盘钩子：匹配触发键、吞掉、入队
                                      │ RawInput：读笔 HID 坐标（圆盘跟随笔尖）
                                      │ Dispatcher：圆盘状态机 / HUD
                                      ▼
                        写 command.txt + SendInput Ctrl+Alt+F13
                                      ▼
                    Xournal++ 插件 penpad/main.lua
                    读命令 → select-tool / changeToolColor / tool-size /
                    activateAction("undo" / "goto-next" / "zoom-fit" ...)
                                      ▼
                              写 state.ini（工具/颜色/粗细/预设）
```

- 插件只注册 **一个** `Ctrl+Alt+F13` 加速键；所有动作通过 `command.txt` 传递。
- 插件不使用已废弃的 `app.uiAction`，只用 1.3.8 的 `changeActionState` / `activateAction` / `getActionState`。
- 坐标系：RawInput HID 报告；`--cursor` 可强制使用光标坐标做回退。

## 已知限制

- **设备特定**：默认键位针对 Gaomon M7；其他 Gaomon/XP-Pen 型号需要改 `apply_driver_config.py` 或手动映射。
- **笔侧键是脉冲**：驱动按下+抬起紧挨着，不能做“按住-松开”手势；当前交互是“点开 → 点选/再按确认”。
- **RawInput 兼容性**：若固件把笔报告放在 vendor collection，需要调整 `RawPenTracker.DeviceFilter`；用 `--watch-pen 10` 排查。
- **Linux/Ubuntu 暂未支持**：WPF/Windows 专属；Ubuntu 26.04 的 Wayland-only 适配在 v3 路线中单独设计。
- **设置窗口仍是 v2 结构**：已完成第一轮视觉整理（卡片、动效、预览摘要）；三栏信息架构会在 v3 继续重做。
- **不要从带 Low 完整性标签的目录运行**：沙箱、安全软件、部分开发/AI 工具会给目录打低完整性标签，从这种目录启动的 PenPad 会“进程在跑但完全没效果”（写不了 `%LOCALAPPDATA%`，也发不了键给 Xournal++）。先跑 `PenPad.exe --diagnose` 看完整性级别，详见 [usage-guide §8.4](docs/usage-guide.md)。

## Roadmap

- **v3 · 视觉与交互重构**：Ink Well 扇区、统一图标系统、60fps 动效、HUD 三态、三栏设置。
- **配置 v2**：profile、迁移、校验、草稿/撤销。
- **命令协议 v2**：ack、超时、幂等 toggle，消除“假成功”。
- **Ubuntu 26.04 LTS**：先做 Xournal++ 原生工具栏调色板，Shell 扩展作为可选完整悬浮方案。

详见 [ROADMAP.md](ROADMAP.md)。

## 参与贡献

- 提交前请阅读 [CONTRIBUTING.md](CONTRIBUTING.md)。
- 安全问题请按 [SECURITY.md](SECURITY.md) 私下报告，不要开公开 issue。
- 提交信息使用 Conventional Commits（`feat:`, `fix:`, `docs:`, `build:`, `chore:`）。

## License

MIT。基于 XpPenPad（MIT）重写；Xournal++ 插件 API 参考 1.3.8 官方定义与源码。

Xournal++ 是独立的开源项目，本项目不包含其源代码。
