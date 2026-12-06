# PenPad deploy script
# Copies the self-contained app to a target directory and the Lua plugin into Xournal++'s plugin dir.
# Does NOT overwrite the user config (stored in %LOCALAPPDATA%\PenPad).
param(
    [string]$Target = (Join-Path $env:LOCALAPPDATA 'PenPad')
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
$pluginSrc = Join-Path $root 'plugin\penpad'
$pluginDst = Join-Path $env:LOCALAPPDATA 'xournalpp\plugins\penpad'

if (-not (Test-Path (Join-Path $dist 'PenPad.exe'))) {
    throw "dist 不存在或不完整，先运行 build\build.ps1"
}

# 停掉旧版 PenPad（只按进程名，避免误杀 dotnet/构建进程）
Get-Process PenPad -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 600

New-Item -ItemType Directory -Force $Target | Out-Null
# 保留用户的 config.json（在 LocalAppData，不在 target），这里只同步程序文件。
Copy-Item (Join-Path $dist '*') $Target -Recurse -Force

New-Item -ItemType Directory -Force $pluginDst | Out-Null
Copy-Item (Join-Path $pluginSrc '*') $pluginDst -Force

Write-Host "app   -> $Target"
Write-Host "plugin-> $pluginDst"
Write-Host ""
Write-Host "下一步："
Write-Host "1. 重启 Xournal++（或至少确认插件菜单里出现 PenPad）"
Write-Host "2. 运行 $(Join-Path $Target 'PenPad.exe')"
Write-Host "3. 驱动键位由 build\apply_driver_config.py 写入；回滚见 docs\driver-config.md"
