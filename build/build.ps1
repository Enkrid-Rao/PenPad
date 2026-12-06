# PenPad build script
# Usage: .\build\build.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $root 'src\PenPad\PenPad.csproj'
$out  = Join-Path $root 'dist'

# 找可用的 dotnet：$env:DOTNET > PATH > 用户私有安装 > 系统安装。
# 本机 SDK 在 %USERPROFILE%\.dotnet，PATH 里的 dotnet 可能是没有 SDK 的空壳。
function Resolve-Dotnet {
    if ($env:DOTNET) { return $env:DOTNET }
    $candidates = @('dotnet')
    if ($env:USERPROFILE) { $candidates += (Join-Path $env:USERPROFILE '.dotnet\dotnet.exe') }
    if ($env:ProgramFiles) { $candidates += (Join-Path $env:ProgramFiles 'dotnet\dotnet.exe') }
    foreach ($c in $candidates) {
        if ($c -ne 'dotnet' -and -not (Test-Path -LiteralPath $c)) { continue }
        try {
            $sdks = & $c --list-sdks 2>$null
            if ($LASTEXITCODE -eq 0 -and $sdks) { return $c }
        } catch { }
    }
    throw "找不到可用的 .NET SDK。设置 `$env:DOTNET 指向 dotnet.exe，或安装 .NET 10 SDK。"
}

$dotnet = Resolve-Dotnet
if ($dotnet -ne 'dotnet' -and -not $env:DOTNET_ROOT) {
    $env:DOTNET_ROOT = Split-Path -Parent $dotnet
}

Write-Host "dotnet: $dotnet"
Write-Host "project: $proj"

# 文档同步门槛：键位/配置改了但文档没改，就不让构建通过。
$docCheck = Join-Path $PSScriptRoot 'check-docs.ps1'
if (Test-Path $docCheck) {
    & $docCheck
    if ($LASTEXITCODE -ne 0) { throw "文档与 default-config.json 不同步，先更新 docs/keymap.md / docs/usage-guide.md" }
}

# dist 里正在运行的 PenPad 会锁住自己加载的 DLL，导致删不掉旧 dist。
# 只停掉「从 dist 启动」的实例；部署到 %LOCALAPPDATA% 的那份不受影响。
$locked = @()
foreach ($p in @(Get-Process -Name PenPad -ErrorAction SilentlyContinue)) {
    $path = $null
    try { $path = $p.Path } catch { }
    if ($path -and $path.StartsWith($out, [System.StringComparison]::OrdinalIgnoreCase)) { $locked += $p }
}
if ($locked.Count -gt 0) {
    Write-Host "停止正在运行的 PenPad（占用了 dist）：pid $($locked.Id -join ', ')"
    $locked | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 800
}

if (Test-Path $out) {
    try {
        Remove-Item $out -Recurse -Force
    } catch {
        throw "清理 dist 失败：$($_.Exception.Message)`n如果还有 PenPad 从 dist 启动，先托盘退出再构建。"
    }
}
& $dotnet publish $proj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=false -o $out -v:m
if ($LASTEXITCODE -ne 0) { throw "publish failed: $LASTEXITCODE" }

Copy-Item (Join-Path $root 'config\default-config.json') $out -Force
Write-Host "built -> $out"
Get-ChildItem $out | Select-Object Name, Length
