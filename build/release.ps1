# PenPad 一键发布
#
# 用法：
#   .\build\release.ps1 -Version 2.4.2 -NotesFile docs\releases\v2.4.2.md
#   .\build\release.ps1 -Version 2.4.2 -NotesFile docs\releases\v2.4.2.md -NoGit   # 只出包，不动 git
#   .\build\release.ps1 -Version 2.4.2 -NotesFile docs\releases\v2.4.2.md -Publish -Yes -Proxy http://127.0.0.1:7899
#
# 流程：校验 → 改版本号/CHANGELOG/README/文档 → 构建 → 冒烟测试 → 打包 zip + SHA256
#       → 确认后 git commit/tag/push → gh release create → 更新本机安装（-NoDeploy 跳过）
#
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Version,

    [Parameter(Mandatory = $true)]
    [string]$NotesFile,

    # 发布标题；默认 "PenPad v<版本>"
    [string]$Title = "",

    # 只打包，不 commit / tag / push / 建 Release
    [switch]$NoGit,

    # 跳过冒烟测试
    [switch]$SkipTests,

    # 跳过构建，直接用现有 dist
    [switch]$SkipBuild,

    # 工作区有未提交改动也继续（默认拒绝）
    [switch]$Force,

    # 跳过 commit/tag/push/Release 前的确认提示（用于自动化）
    [switch]$Yes,

    # 发布成功后不更新本机安装（默认会覆盖 %LOCALAPPDATA%\PenPad）
    [switch]$NoDeploy,

    # 给 git push / gh 用的代理，例如 http://127.0.0.1:7899
    [string]$Proxy = ""
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$releaseDir = Join-Path $root 'artifacts\release'
$csproj = Join-Path $root 'src\PenPad\PenPad.csproj'
$pluginIni = Join-Path $root 'plugin\penpad\plugin.ini'
$readme = Join-Path $root 'README.md'
$changelog = Join-Path $root 'CHANGELOG.md'
$docsChangelog = Join-Path $root 'docs\CHANGELOG.md'
$usageGuide = Join-Path $root 'docs\usage-guide.md'

function Write-Step([string]$text) { Write-Host "`n== $text" -ForegroundColor Cyan }
function Write-Ok([string]$text) { Write-Host "   $text" -ForegroundColor Green }
function Write-Warn([string]$text) { Write-Host "   $text" -ForegroundColor Yellow }
function Fail([string]$text) { throw $text }

function Read-Text([string]$path) { [System.IO.File]::ReadAllText($path) }
function Write-Text([string]$path, [string]$text) { [System.IO.File]::WriteAllText($path, $text, [System.Text.UTF8Encoding]::new($false)) }

# ---------------------------------------------------------------- 1. 校验入参

Write-Step "校验入参"

$v = $Version.Trim()
if ($v.StartsWith('v') -or $v.StartsWith('V')) { $v = $v.Substring(1) }
if ($v -notmatch '^\d+\.\d+\.\d+$') { Fail "版本号要写成 2.4.2 这种形式，收到的是 '$Version'" }
$tag = "v$v"
$today = Get-Date -Format 'yyyy-MM-dd'

if ([string]::IsNullOrWhiteSpace($Title)) { $Title = "PenPad $tag" }

if (-not [System.IO.Path]::IsPathRooted($NotesFile)) {
    $candidate = Join-Path (Get-Location).Path $NotesFile
    if (Test-Path -LiteralPath $candidate) { $NotesFile = $candidate }
    else { $NotesFile = Join-Path $root $NotesFile }
}
if (-not (Test-Path -LiteralPath $NotesFile)) { Fail "找不到发布说明文件：$NotesFile" }
$notesText = Read-Text $NotesFile
if ([string]::IsNullOrWhiteSpace($notesText)) { Fail "发布说明文件是空的：$NotesFile" }

Write-Ok "版本 $tag，发布说明 $(Resolve-Path -LiteralPath $NotesFile)"

Write-Step "检查 git 状态"
$porcelain = @(git -C $root status --porcelain)
if ($porcelain.Count -gt 0 -and -not $Force) {
    Write-Host ($porcelain -join "`n")
    Fail "工作区有未提交改动。先提交，或加 -Force 跳过检查（发布脚本会自己改版本号文件）。"
}
if (git -C $root rev-parse -q --verify "refs/tags/$tag") {
    if (-not $Force) { Fail "本地已存在 tag $tag，换个版本号，或加 -Force。" }
    Write-Warn "tag $tag 已存在，继续（-Force）"
}
$treeWasClean = ($porcelain.Count -eq 0)
$touched = @()

# ---------------------------------------------------------------- 2. 改版本号

Write-Step "更新版本号与文档"

$csprojText = Read-Text $csproj
$csprojNew = [regex]::Replace($csprojText, '<Version>[^<]+</Version>', "<Version>$v</Version>")
$csprojNew = [regex]::Replace($csprojNew, '<AssemblyVersion>[^<]+</AssemblyVersion>', "<AssemblyVersion>$v.0</AssemblyVersion>")
$csprojNew = [regex]::Replace($csprojNew, '<FileVersion>[^<]+</FileVersion>', "<FileVersion>$v.0</FileVersion>")
if ($csprojNew -ne $csprojText) { Write-Text $csproj $csprojNew; $touched += $csproj; Write-Ok "PenPad.csproj -> $v" }

$iniText = Read-Text $pluginIni
$iniNew = [regex]::Replace($iniText, '(?m)^version=.*$', "version=$v")
if ($iniNew -ne $iniText) { Write-Text $pluginIni $iniNew; $touched += $pluginIni; Write-Ok "plugin.ini -> $v" }

$guideText = Read-Text $usageGuide
$guideNew = [regex]::Replace($guideText, '> \*\*版本\*\*：v[\d.]+（[\d-]+）', "> **版本**：v$v（$today）")
if ($guideNew -ne $guideText) { Write-Text $usageGuide $guideNew; $touched += $usageGuide; Write-Ok "usage-guide.md 版本行 -> v$v（$today）" }

$readmeText = Read-Text $readme
$readmeNew = [regex]::Replace($readmeText, 'PenPad-v\d+\.\d+\.\d+-win-x64\.zip', "PenPad-$tag-win-x64.zip")
if ($readmeNew -ne $readmeText) { Write-Text $readme $readmeNew; $touched += $readme; Write-Ok "README 下载文件名 -> PenPad-$tag-win-x64.zip" }

# 根 CHANGELOG：把「未发布」转正；没有就按发布说明插一段
$clText = Read-Text $changelog
if ($clText -match '(?m)^## 未发布[ \t]*$') {
    $clNew = [regex]::Replace($clText, '(?m)^## 未发布[ \t]*$', "## $tag — $today")
    Write-Text $changelog $clNew; $touched += $changelog; Write-Ok "CHANGELOG「未发布」-> $tag"
} elseif ($clText -notmatch "(?m)^## $([regex]::Escape($tag))\b") {
    $body = ($notesText -split "`r?`n" | Select-Object -Skip 1) -join "`n"
    $body = $body.Trim()
    $section = "## $tag — $today`n`n$body`n`n"
    $anchor = [regex]::Match($clText, '(?m)^## ')
    if ($anchor.Success) {
        $clNew = $clText.Insert($anchor.Index, $section)
    } else {
        $clNew = $clText.TrimEnd() + "`n`n" + $section
    }
    Write-Text $changelog $clNew; $touched += $changelog; Write-Ok "CHANGELOG 插入 $tag"
} else {
    Write-Ok "CHANGELOG 已有 $tag"
}

# docs/CHANGELOG.md：精简版，取发布说明 H1 之后的第一段做摘要
if (Test-Path -LiteralPath $docsChangelog) {
    $shortText = Read-Text $docsChangelog
    if ($shortText -notmatch "(?m)^## $([regex]::Escape($tag))\b") {
        $lines = $notesText -split "`r?`n"
        $i = 0
        while ($i -lt $lines.Count -and ($lines[$i] -like '#*' -or [string]::IsNullOrWhiteSpace($lines[$i]))) { $i++ }
        $summary = @()
        while ($i -lt $lines.Count -and -not [string]::IsNullOrWhiteSpace($lines[$i])) {
            $summary += $lines[$i].Trim()
            $i++
        }
        $bullet = if ($summary.Count -gt 0) { "- " + ($summary -join ' ') } else { "- 详见 docs/releases/$tag.md。" }
        $shortSection = "## $tag — $today`n`n$bullet`n`n"
        $shortAnchor = [regex]::Match($shortText, '(?m)^## ')
        if ($shortAnchor.Success) {
            $shortNew = $shortText.Insert($shortAnchor.Index, $shortSection)
        } else {
            $shortNew = $shortText.TrimEnd() + "`n`n" + $shortSection
        }
        Write-Text $docsChangelog $shortNew; $touched += $docsChangelog; Write-Ok "docs/CHANGELOG.md 插入 $tag"
    }
}

# 发布说明归档到 docs/releases/vX.Y.Z.md
$notesTarget = Join-Path $root "docs\releases\$tag.md"
if ([System.IO.Path]::GetFullPath($NotesFile) -ne [System.IO.Path]::GetFullPath($notesTarget)) {
    New-Item -ItemType Directory -Force (Split-Path -Parent $notesTarget) | Out-Null
    Write-Text $notesTarget $notesText
    $touched += $notesTarget
    Write-Ok "发布说明归档 -> docs/releases/$tag.md"
}

# ---------------------------------------------------------------- 3. 构建与测试

if (-not $SkipBuild) {
    Write-Step "构建（自包含 win-x64）"
    & (Join-Path $PSScriptRoot 'build.ps1')
    if ($LASTEXITCODE -ne 0) { Fail "build.ps1 失败：$LASTEXITCODE" }
    Write-Ok "构建完成"
} else {
    Write-Warn "跳过构建（-SkipBuild），直接使用现有 dist"
}

if (-not $SkipTests) {
    Write-Step "冒烟测试"
    & (Join-Path $PSScriptRoot 'test.ps1')
    if ($LASTEXITCODE -ne 0) { Fail "test.ps1 失败：$LASTEXITCODE" }
    Write-Ok "冒烟测试通过"
} else {
    Write-Warn "跳过冒烟测试（-SkipTests）"
}

$exe = Join-Path $root 'dist\PenPad.exe'
if (-not (Test-Path -LiteralPath $exe)) { Fail "dist\PenPad.exe 不存在，构建没成功？" }

# 版本号确实进了二进制，否则发出去的包还标着旧版本
$productVersion = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
if ($SkipBuild) {
    Write-Warn "跳过构建，dist 里的程序版本是 $productVersion（未校验）"
} elseif ($productVersion -and -not $productVersion.StartsWith($v)) {
    Fail "dist 里的程序版本是 '$productVersion'，不是 $v —— 版本号没编进去，别发。"
} else {
    Write-Ok "程序版本 $productVersion"
}

# ---------------------------------------------------------------- 4. 打包

Write-Step "打包"

New-Item -ItemType Directory -Force $releaseDir | Out-Null
$stageParent = Join-Path $releaseDir 'staging'
$stageName = "PenPad-$tag-win-x64"
$stage = Join-Path $stageParent $stageName
$zipPath = Join-Path $releaseDir "$stageName.zip"

if (Test-Path -LiteralPath $stageParent) { Remove-Item -LiteralPath $stageParent -Recurse -Force }
New-Item -ItemType Directory -Force $stage | Out-Null

Copy-Item (Join-Path $root 'dist\*') $stage -Recurse -Force
foreach ($extra in @('README.md', 'CHANGELOG.md', 'LICENSE')) {
    $src = Join-Path $root $extra
    if (Test-Path -LiteralPath $src) { Copy-Item $src $stage -Force }
}
$pluginSrc = Join-Path $root 'plugin\penpad'
$pluginDst = Join-Path $stage 'plugin\penpad'
New-Item -ItemType Directory -Force $pluginDst | Out-Null
Copy-Item (Join-Path $pluginSrc '*') $pluginDst -Recurse -Force

if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $stageParent, $zipPath,
    [System.IO.Compression.CompressionLevel]::Optimal, $false)
Remove-Item -LiteralPath $stageParent -Recurse -Force

$hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash
$sumLine = "$hash  $stageName.zip"
$sumFile = Join-Path $releaseDir "SHA256SUMS-$tag.txt"
Write-Text $sumFile ($sumLine + "`n")
Write-Text (Join-Path $releaseDir 'SHA256SUMS.txt') ($sumLine + "`n")

$sizeMb = [math]::Round((Get-Item -LiteralPath $zipPath).Length / 1MB, 1)
Write-Ok "$stageName.zip  ($sizeMb MB)"
Write-Host "   包内：程序文件 + README/CHANGELOG/LICENSE + plugin；AGENTS.md、PLAN.md 等内部文件不入包"
Write-Ok "SHA256 $hash"

# ---------------------------------------------------------------- 5. git / GitHub

$commitMessage = "chore(release): $tag"
if ($NoGit) {
    Write-Step "跳过 git / GitHub（-NoGit）"
    Write-Host "   zip      $zipPath"
    Write-Host "   sha256   $sumFile"
} else {
    Write-Step "git commit / tag / push / GitHub Release"
    Write-Host "   将执行："
    Write-Host "     git add      <版本相关的 $($touched.Count) 个文件>"
    Write-Host "     git commit   $commitMessage"
    Write-Host "     git tag -a   $tag"
    Write-Host "     git push     origin <当前分支> --follow-tags"
    Write-Host "     gh release create $tag  (上传 zip + SHA256SUMS，--latest)"
    if (-not $Yes) {
        $answer = Read-Host "`n继续发布到 GitHub？(y/N)"
        if ($answer -notmatch '^(y|yes)$') { Fail "已取消（版本号文件已改、包已生成，未提交）。" }
    }

    if ($Proxy) {
        $env:HTTPS_PROXY = $Proxy
        $env:HTTP_PROXY = $Proxy
        Write-Ok "使用代理 $Proxy"
    }

    if (git -C $root rev-parse -q --verify "refs/tags/$tag") { Fail "tag $tag 已存在，不能重复发布。" }

    $relativeTouched = $touched | ForEach-Object {
        $_.Substring($root.Length).TrimStart('\').Replace('\', '/')
    }
    & git -C $root add -- $relativeTouched
    if ($LASTEXITCODE -ne 0) { Fail "git add 失败" }

    & git -C $root commit -m $commitMessage
    if ($LASTEXITCODE -ne 0) { Fail "git commit 失败（没有可提交内容？）" }

    & git -C $root tag -a $tag -m "PenPad $tag"
    if ($LASTEXITCODE -ne 0) { Fail "git tag 失败" }

    $branch = (git -C $root rev-parse --abbrev-ref HEAD).Trim()
    $pushed = $false
    for ($n = 1; $n -le 3; $n++) {
        & git -C $root push origin "HEAD:$branch" --follow-tags
        if ($LASTEXITCODE -eq 0) { $pushed = $true; break }
        Write-Warn "git push 失败（第 $n/3 次），5 秒后重试…"
        Start-Sleep -Seconds 5
    }
    if (-not $pushed) { Fail "git push 失败（网络不稳定？加 -Proxy http://127.0.0.1:7899 重试）" }

    # gh 走 GitHub API，代理抖动时会 EOF；重试并兼容“release 已建、资产没传完”的中间状态
    $published = $false
    for ($n = 1; $n -le 4; $n++) {
        & gh release create $tag $zipPath $sumFile --title $Title --notes-file $NotesFile --latest
        if ($LASTEXITCODE -eq 0) { $published = $true; break }
        Write-Warn "gh release create 失败（第 $n/4 次），5 秒后重试…"
        Start-Sleep -Seconds 5

        & gh release view $tag 2>$null | Out-Null
        if ($LASTEXITCODE -eq 0) {
            Write-Warn "release 已存在，改为补传资产"
            & gh release upload $tag $zipPath $sumFile --clobber
            if ($LASTEXITCODE -eq 0) { $published = $true; break }
            Write-Warn "补传资产失败（第 $n 次）"
            Start-Sleep -Seconds 5
        }
    }
    if (-not $published) { Fail "gh release create 失败（重试 4 次仍失败；检查 -Proxy 或 gh auth status）" }

    $url = ""
    for ($n = 1; $n -le 3; $n++) {
        $url = (gh release view $tag --json url -q .url 2>$null | Select-Object -First 1)
        if ($LASTEXITCODE -eq 0 -and $url) { break }
        Start-Sleep -Seconds 3
    }
    Write-Ok "已发布：$(if ($url) { $url.Trim() } else { "https://github.com/Enkrid-Rao/PenPad/releases/tag/$tag" })"

    # 发布完顺手把本机安装更新到这一版（作者日常运行的就是 %LOCALAPPDATA%\PenPad）
    if ($NoDeploy) {
        Write-Warn "跳过本机安装更新（-NoDeploy）"
    } else {
        Write-Step "更新本机安装"
        $installTarget = Join-Path $env:LOCALAPPDATA 'PenPad'
        & (Join-Path $PSScriptRoot 'deploy.ps1') -Target $installTarget
        if ($LASTEXITCODE -ne 0) {
            Write-Warn "deploy.ps1 失败，本机安装未更新"
        } else {
            $installed = (Get-Item (Join-Path $installTarget 'PenPad.exe')).VersionInfo.ProductVersion
            Write-Ok "已更新 $installTarget（$installed）"
        }
    }
}

# ---------------------------------------------------------------- 6. 汇总

Write-Step "完成"
Write-Host "   版本     $tag"
Write-Host "   安装包   $zipPath"
Write-Host "   校验     $sumFile"
if (-not $NoGit) {
    Write-Host "   发布     https://github.com/Enkrid-Rao/PenPad/releases/tag/$tag"
    if (-not $NoDeploy) { Write-Host "   本机安装 $env:LOCALAPPDATA\PenPad" }
}
Write-Host ""
Write-Host "提醒："
Write-Host "  - 本地验证新版本：.\build\dev.ps1 -Deploy"
Write-Host "  - dist\ 与 artifacts\ 都在 .gitignore 里，不会进仓库"
