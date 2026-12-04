# Changelog

## v2.2.1 — 2026-12-04

- 构建迁移到 .NET 10 LTS；`global.json` 固定 SDK 10.0.400。
- 部署脚本改为 `-Target` 参数，默认 `%LOCALAPPDATA%\PenPad`。
- 仓库规范化：README、ROADMAP、CI、贡献/安全/行为准则、issue/PR 模板。
- 设置窗口的目录/文档按钮改为应用目录与 GitHub 链接。

## v2.2 — 2026-12-03

### 交互

- **默认改为点击选取**：不再“停住自动换笔”；点击扇区 / F12 / F4 / F18 / F3（笔侧键 1）确认。
- **新增松开选取**：`commitMode=release`，可选 `releaseTrigger=leave|tipUp|both`；
  笔离开板（HID in-range 位）或抬笔（笔尖位）时提交。
- 保留「再按一次」「停留」作为可选项；停留不再默认启用。
- 圆盘窗口现在接收鼠标/笔点击（`WS_EX_NOACTIVATE` 仍不抢焦点），点击扇区直接提交。
- 五向环中心 F18 在圆盘打开时作为确认；无高亮时=橡皮。

### 文字/视觉

- 新增 `textMode`（hover/always/never）与 `textDelayMs`：
  初始不显示所有扇区文字，只在当前高亮扇区显示名称；中心初始只留呼吸点。
- 设置 → 行为新增「选取方式」「松开判定」「扇区文字」「文字延迟」「中心提示」。
- 圆盘关闭动画/呼吸环/HUD 状态感知（见 v2.1）。

### 修复

- **HUD 状态不同步**：切橡皮后已经回到笔，HUD 仍显示“橡皮”。现在 `ToggleTool` 先读
  `state.ini` 的 `tool`，如果已经是橡皮则显示上一支笔的 `pen_label`/`pen_color`。
- 插件 `state.ini` 的 `label`/`pen_label` 现在使用实际预设名（如“蓝 中”），不再只写 `pen`。

### 文档

- 更新 `usage-guide.md`、`keymap.md`、`README.md`、`test-report.md`、`CHANGELOG.md`。

## v2.1 — 2026-12-03

### 修复

- **笔坐标偏移/笔不居中**：`RawPenTracker.ReadU16` 的边界判断把报告长度误当绝对偏移，导致所有 HID 坐标解析为 `(0,0)`。
  现在按 `dataOff + len` 判断，笔 HID 报告 `08 02 ...` 的 X/Y 正常解析；圆盘以笔尖为中心。
- **左右键不能选格**：圆盘打开时，五向环左/右（F17/F19）改为上一格/下一格；保留短时间键盘导航冻结，笔明显移动后交还笔。
- **中心键行为**：五向环中心（F18）从“打开圆盘”改为“橡皮 ↔ 回笔”；圆盘打开时作为确认键。
  打开圆盘改为左上 key0（F12）、笔侧键 2（F4）或托盘测试。
- **圆盘位置/尺寸**：`Show` 后补一次布局后重定位；以 `GetWindowRect` 实际矩形为准，避免第一次显示偏移。
- **关闭动画**：圆盘淡出 110ms；HUD 增加缩放入场与底部生命线。
- **设置窗口**：重写为无边框深色侧边栏 UI，含实时圆盘预览、点击扇区选预设、滑块/色板/驱动/诊断页。

### 视觉

- 圆盘外径 176、内径 62、窗口 2×(R+56)；开启 180ms `EaseOutBack`。
- 增加呼吸外环、冷色环境光、选中扇区光晕、刻度、径向渐变阴影。
- HUD 340×84，玻璃底、双色点光晕、底部进度线。

### 文档

- 新增 [usage-guide.md](usage-guide.md)（完整使用指南）。
- 新增 `build/check-docs.ps1` 文档同步检查。
- 更新 `README.md`、`keymap.md`、`test-report.md`、`driver-config.md`。

### 待实机确认

- F13–F24 是否被当前驱动/固件全部发出（`--watch-keys`）。
- 按住笔侧键时 HID `byte[1]` 的位是否保持（未来做真正按住交互）。
- RawInput 在真实笔移动下的坐标与屏幕映射（本版已用日志验证 HID 解析，笔移动由用户确认）。

## v2.0 — 2026-12-03

- 基于 XpPenPad 重写为 PenPad。
- 12 扇区圆盘、停留/二次确认、HUD、JSON 配置。
- Lua 插件改为单命令 `Ctrl+Alt+F13` + `command.txt` / `state.ini`。
- Gaomon M7 驱动重排：13 硬键 F12–F24、笔侧键 F3/F4、软键带关闭。
- 自包含目录版构建/部署脚本。
