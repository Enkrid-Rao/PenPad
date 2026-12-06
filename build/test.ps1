# PenPad smoke test (no UI automation)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'dist\PenPad.exe'
if (-not (Test-Path $exe)) { $exe = Join-Path $root 'src\PenPad\bin\Release\net10.0-windows\PenPad.exe' }

Write-Host "exe: $exe"
$p = Start-Process -FilePath $exe -ArgumentList '--test' -PassThru -Wait
if ($p.ExitCode -ne 0) { throw "self-test failed: $($p.ExitCode)" }

$png = Join-Path $root 'docs\radial-preview-v2.png'
$p = Start-Process -FilePath $exe -ArgumentList @('--preview', $png) -PassThru -Wait
if ($p.ExitCode -ne 0) { throw "preview failed: $($p.ExitCode)" }
Write-Host "preview -> $png"
Get-Item $png | Select-Object Length, LastWriteTime
