# Changelog

本项目遵循 [Semantic Versioning](https://semver.org/lang/zh-CN/)。日期为 UTC+8。

## v2.2.1 — 2026-12-04

### 构建

- 迁移到 **.NET 10 LTS**（`net10.0-windows`），固定 SDK `10.0.400`（`global.json`）。
- 修复 `build.ps1` 对已不存在的本地 .NET 9 SDK 路径的依赖；改用 `DOTNET` 环境变量或 PATH。
- `build/deploy.ps1` 改为 `-Target` 参数，默认 `%LOCALAPPDATA%\PenPad`，不再硬编码个人目录。

### 仓库与发布

- 新增 `README.md`、`ROADMAP.md`、`.gitignore`、`.gitattributes`、`.editorconfig`。
- 新增贡献指南、安全策略、行为准则、issue/PR 模板与 GitHub Actions 构建。
- 设置窗口的“打开项目目录/使用指南”改为打开应用目录与 GitHub 页面，移除本机路径。
- 插件 `plugin.ini` 版本更新为 2.2.1，作者改为项目署名。

### 兼容性

- 功能与 v2.2 一致；Windows 10/11 x64 自包含目录版。
- Xournal++ 插件 API 基线仍为 1.3.8。

## v2.2 — 2026-12-03

完整说明见 [docs/CHANGELOG.md](docs/CHANGELOG.md)。

- 默认点击选取；新增松开选取、再按一次、停留选取。
- 圆盘可点击；F18 在圆盘打开时确认，无高亮时橡皮 ↔ 回笔。
- 扇区文字按需显示；HUD 工具状态修复。
- 设置窗口重做为深色侧边栏 + 实时圆盘预览。

## v2.1 — 2026-12-03

- 修复 RawInput 笔坐标解析、圆盘首次显示偏移、左右键选格。
- 圆盘以笔尖为中心；HUD 增加缩放入场与底部生命线。
- 新增完整使用指南与文档同步检查。

## v2.0 — 2026-12-03

- 基于 XpPenPad 重写为 PenPad。
- 12 扇区圆盘、HUD、JSON 配置。
- Lua 插件改为单命令 `Ctrl+Alt+F13` + `command.txt` / `state.ini`。
- Gaomon M7 驱动重排：13 硬键 `F12–F24`、笔侧键 `F3/F4`、软键带关闭。
