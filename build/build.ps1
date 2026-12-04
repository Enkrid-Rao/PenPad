# PenPad build script
# Usage: .\build\build.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $root 'src\PenPad\PenPad.csproj'
$out  = Join-Path $root 'dist'

$dotnet = $env:DOTNET
if (-not $dotnet) {
    $dotnet = 'dotnet'
}

Write-Host "dotnet: $dotnet"
Write-Host "project: $proj"

# 文档同步门槛：键位/配置改了但文档没改，就不让构建通过。
$docCheck = Join-Path $PSScriptRoot 'check-docs.ps1'
if (Test-Path $docCheck) {
    & $docCheck
    if ($LASTEXITCODE -ne 0) { throw "文档与 default-config.json 不同步，先更新 docs/keymap.md / docs/usage-guide.md" }
}

if (Test-Path $out) { Remove-Item $out -Recurse -Force }
& $dotnet publish $proj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=false -o $out -v:m
if ($LASTEXITCODE -ne 0) { throw "publish failed: $LASTEXITCODE" }

Copy-Item (Join-Path $root 'config\default-config.json') $out -Force
Write-Host "built -> $out"
Get-ChildItem $out | Select-Object Name, Length
