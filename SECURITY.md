# Security Policy

## Supported versions

| Version | Supported |
|---|---|
| 2.2.x | ✅ |
| < 2.2 | ❌ |

## Reporting a vulnerability

请**不要**在公开 issue 中披露安全问题。优先使用 GitHub 的私密漏洞报告：

1. 打开仓库 **Security** 标签页。
2. 点击 **Report a vulnerability**。
3. 说明影响版本、复现步骤、影响范围；如可能，附最小复现工程或日志。

如果私密报告不可用，请发邮件到维护者 GitHub 主页公开的邮箱，并在主题中注明 `PenPad security`。

我们会在 7 天内确认收到，30 天内给出修复或缓解计划。请给修复留出合理时间，再公开细节。

## 范围

- 键盘钩子/全局快捷键导致的输入拦截或权限问题。
- 插件协议（`command.txt` / `state.ini`）的路径穿越、命令注入、任意文件写入。
- 安装包/更新过程的可执行文件替换、签名/校验缺失。
- 配置解析导致的崩溃或拒绝服务。

不在范围：Xournal++ 本身、Gaomon 驱动、Windows 系统组件的漏洞；请向对应上游报告。
