# Contributing to PenPad

感谢愿意改进 PenPad。这个项目很小，但把“能用”和“好用”分开的往往是细节，欢迎从真实使用场景出发提 issue/PR。

## 开发环境

- Windows 10 22H2 / Windows 11 x64
- .NET SDK **10.0.x**（`global.json` 已固定 10.0.400，`rollForward: latestFeature`）
- Xournal++ **1.3.8**
- PowerShell 7
- 可选：Python 3（只用于驱动键位脚本）

```powershell
dotnet --version
dotnet build src\PenPad\PenPad.csproj -c Release
.\build\test.ps1
```

如果 `dotnet` 不在 PATH，可设置：

```powershell
$env:DOTNET = "C:\path\to\dotnet.exe"
.\build\build.ps1
```

## 代码结构

| 路径 | 职责 |
|---|---|
| `src/PenPad/Core` | 配置、命令协议、日志、状态 |
| `src/PenPad/Input` | 键盘钩子、RawInput 笔坐标、五向环 |
| `src/PenPad/UI` | 圆盘、HUD、设置窗口 |
| `src/PenPad/Platform` | Win32 P/Invoke |
| `plugin/penpad` | Xournal++ Lua 插件（单命令入口） |
| `build` | 构建、部署、测试、文档检查、驱动脚本 |

## 提交规范

使用 [Conventional Commits](https://www.conventionalcommits.org/)：

```
feat(radial): 增加扇区惯性跟随
fix(plugin): 修复橡皮状态下 HUD 不回落
docs: 补充 Ubuntu 限制
build: 固定 .NET 10 SDK
```

- 一个 PR 只做一件事；格式化/重命名单独提交。
- UI 改动请附截图或 3–5 秒录屏（圆盘开启/选取/关闭）。
- 行为改动请说明：触发键、前置状态、预期结果、回退方式。
- 不要提交 `dist/`、`artifacts/`、`backups/`、个人 `config.json` 或日志。

## PR 检查清单

- [ ] `dotnet build` 通过
- [ ] `.\build\test.ps1` 通过（exit 0）
- [ ] `.\build\check-docs.ps1` 通过
- [ ] 新增/修改的触发键已同步 `config/default-config.json`、`docs/keymap.md`、`docs/usage-guide.md`、`README.md`
- [ ] 没有硬编码个人路径、账号、设备序列号
- [ ] 涉及插件协议时，说明与旧版 `state.ini` 的兼容性

## 发布流程（维护者）

1. 更新 `CHANGELOG.md` 与版本号（`PenPad.csproj`、`plugin.ini`）。
2. `.\build\build.ps1`、`.\build\test.ps1`、`.\build\check-docs.ps1`。
3. 提交并打 tag：`git tag -a vX.Y.Z -m "vX.Y.Z"`。
4. 推送：`git push origin main --tags`。
5. GitHub Actions 构建产物；用 `gh release create vX.Y.Z dist\...zip --notes-file ...` 创建 Release，附 SHA256。
