# PenPad 开发自测：构建 → 装到安装目录 → 重启 → 自检 → 打印日志
#
# 默认先把新构建部署到 %LOCALAPPDATA%\PenPad 再启动：作者平时用的就是安装版，
# 只更新 dist 他打开软件看不到变化。
#
# 用法：
#   .\build\dev.ps1                # 构建 + 部署到安装目录 + 从安装版启动
#   .\build\dev.ps1 -NoBuild       # 不重新构建，只重新部署 + 重启
#   .\build\dev.ps1 -Local         # 例外：只从 dist 启动（纯内部实验）
#   .\build\dev.ps1 -NoStart       # 只构建 + 部署 + 自检，不启动
#
[CmdletBinding()]
param(
    [switch]$NoBuild,
    [switch]$Local,
    [string]$Target = (Join-Path $env:LOCALAPPDATA 'PenPad'),
    [switch]$NoStart,
    [int]$TailSeconds = 3
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$log = Join-Path $env:LOCALAPPDATA 'PenPad\penpad.log'

function Write-Step([string]$text) { Write-Host "`n== $text" -ForegroundColor Cyan }
function Write-Ok([string]$text) { Write-Host "   $text" -ForegroundColor Green }
function Write-Warn([string]$text) { Write-Host "   $text" -ForegroundColor Yellow }

function Stop-PenPad {
    $running = @(Get-Process -Name PenPad -ErrorAction SilentlyContinue)
    if ($running.Count -gt 0) {
        foreach ($p in $running) { Write-Warn "停止旧实例 pid=$($p.Id)" }
        $running | Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 800
    }
}

Write-Step "准备"
Stop-PenPad

if (-not $NoBuild) {
    Write-Step "构建"
    & (Join-Path $PSScriptRoot 'build.ps1')
    if ($LASTEXITCODE -ne 0) { throw "build.ps1 失败：$LASTEXITCODE" }
    Write-Ok "构建完成"
} else {
    Write-Warn "跳过构建（-NoBuild）"
}

if ($Local) {
    Write-Warn "从 dist 启动（-Local，仅内部实验；交付测试请用默认模式）"
    $exe = Join-Path $root 'dist\PenPad.exe'
} else {
    Write-Step "部署到 $Target"
    & (Join-Path $PSScriptRoot 'deploy.ps1') -Target $Target
    if ($LASTEXITCODE -ne 0) { throw "deploy.ps1 失败：$LASTEXITCODE" }
    $exe = Join-Path $Target 'PenPad.exe'
}

if (-not (Test-Path -LiteralPath $exe)) { throw "找不到 $exe，先构建一次。" }

# 启动前先自检：权限/目录写不进去就别启动，直接说原因
Write-Step "启动自检"
$reportPath = Join-Path (Join-Path $env:TEMP 'PenPad') 'diagnose.txt'
Remove-Item -LiteralPath $reportPath -ErrorAction SilentlyContinue
$diag = Start-Process -FilePath $exe -ArgumentList '--diagnose' -PassThru -Wait
if ($diag.ExitCode -eq 3) {
    if (Test-Path -LiteralPath $reportPath) {
        Write-Host (Get-Content -LiteralPath $reportPath -Encoding UTF8 | Select-Object -First 12 | Out-String)
    }
    throw "自检未通过：命令目录不可写，圆盘/按键不会生效。详见 $reportPath"
}
if ($diag.ExitCode -ne 0) { throw "自检失败，退出码 $($diag.ExitCode)" }
Write-Ok "写权限与命令链路正常"

if (Test-Path -LiteralPath $reportPath) {
    $report = Get-Content -LiteralPath $reportPath -Encoding UTF8
    $integrity = $report | Where-Object { $_ -like '完整性级别：*' } | Select-Object -First 1
    $conclusion = $report | Where-Object { $_ -match '^  写入与命令链路|^  命令目录不可写|^  写入正常' } | Select-Object -First 1
    if ($integrity) { Write-Ok $integrity.Trim() }
    if ($conclusion) { Write-Ok $conclusion.Trim() }
}

if ($NoStart) {
    Write-Step "完成（-NoStart，未启动）"
    Write-Host "   程序 $exe"
    return
}

Write-Step "启动 $exe"
$before = if (Test-Path -LiteralPath $log) { (Get-Item -LiteralPath $log).Length } else { 0 }
$proc = Start-Process -FilePath $exe -PassThru
Start-Sleep -Seconds $TailSeconds

if ($proc.HasExited) {
    Write-Warn "进程退出了（退出码 $($proc.ExitCode)）。最近日志："
} else {
    Write-Ok "已启动 pid=$($proc.Id)，托盘图标可能收在顶栏右侧的展开按钮里"
}

if (Test-Path -LiteralPath $log) {
    Write-Step "日志（$log）"
    Get-Content -LiteralPath $log -Tail 12 | ForEach-Object { Write-Host "   $_" }
} else {
    Write-Warn "还没有日志文件：$log"
}

Write-Host ""
Write-Host "下一步："
Write-Host "  - 在 Xournal++ 里按 F12（或笔侧键 2）验证圆盘"
Write-Host "  - 看实时日志：Get-Content '$log' -Wait -Tail 20"
Write-Host "  - 退出程序：Get-Process PenPad | Stop-Process -Force"
