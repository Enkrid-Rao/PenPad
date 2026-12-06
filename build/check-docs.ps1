# 文档同步检查：保证 default-config.json 的触发键/动作出现在 keymap 与 usage-guide 中。
# 用法：.\build\check-docs.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$cfgPath = Join-Path $root 'config\default-config.json'
$keymap  = Join-Path $root 'docs\keymap.md'
$guide   = Join-Path $root 'docs\usage-guide.md'
$readme  = Join-Path $root 'README.md'

$cfg = Get-Content $cfgPath -Raw | ConvertFrom-Json
$keymapText = Get-Content $keymap -Raw
$guideText  = Get-Content $guide -Raw
$readmeText = Get-Content $readme -Raw

$errors = @()
$keys = @($cfg.triggers.PSObject.Properties.Name)
$actions = @($cfg.triggers.PSObject.Properties.Value | Sort-Object -Unique)

foreach ($k in $keys) {
    if ($keymapText -notmatch [regex]::Escape($k)) { $errors += "keymap.md 缺少触发键 $k" }
    if ($guideText  -notmatch [regex]::Escape($k)) { $errors += "usage-guide.md 缺少触发键 $k" }
}
foreach ($a in $actions) {
    if ($keymapText -notmatch [regex]::Escape($a)) { $errors += "keymap.md 缺少动作 $a" }
}
foreach ($needle in @('F18', 'toggleEraser', 'tablethid', 'dwellMs', '8000',
                      'commitMode', 'releaseTrigger', 'textMode', 'textDelayMs',
                      '点击选取', '松开选取')) {
    if ($guideText -notmatch [regex]::Escape($needle)) { $errors += "usage-guide.md 缺少关键说明 $needle" }
}
foreach ($needle in @('F12', 'F18', 'M7')) {
    if ($readmeText -notmatch [regex]::Escape($needle)) { $errors += "README.md 缺少 $needle" }
}

if ($errors.Count -gt 0) {
    Write-Host "DOC CHECK FAILED:" -ForegroundColor Red
    $errors | ForEach-Object { Write-Host " - $_" -ForegroundColor Red }
    exit 1
}
Write-Host "DOC CHECK OK ($($keys.Count) triggers, $($actions.Count) actions)" -ForegroundColor Green
exit 0
