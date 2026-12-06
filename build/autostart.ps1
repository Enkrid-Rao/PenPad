# PenPad 开机静默启动（计划任务）
#
# 用法：
#   .\build\autostart.ps1              # 查看状态
#   .\build\autostart.ps1 -Install     # 注册：登录时以最高权限静默启动（无窗口、无 UAC）
#   .\build\autostart.ps1 -Uninstall   # 取消
#   .\build\autostart.ps1 -Run         # 立即用这个任务跑一次（测试用）
#
# 为什么不是「启动文件夹放快捷方式」：登录时启动的普通进程只有 Medium 完整性，
# 既压不住以管理员运行的 Xournal++，也发不了键给它；放进计划任务并设为 Highest，
# 登录时会静默拿到管理员令牌，不弹 UAC。真正的 Windows 服务跑在 Session 0，
# 看不到托盘、也收不到本地键盘钩子，所以这里采用「登录触发 + 最高权限」的计划任务，
# 效果等价于 MyDockFinder 那种服务式自启。
#
[CmdletBinding()]
param(
    [switch]$Install,
    [switch]$Uninstall,
    [switch]$Run,
    [string]$Exe = ""
)

$ErrorActionPreference = 'Stop'
$taskName = 'PenPad'
$statusFile = Join-Path $env:TEMP 'penpad-autostart-status.txt'
if (-not $Exe) { $Exe = Join-Path $env:LOCALAPPDATA 'PenPad\PenPad.exe' }
$user = "$env:USERDOMAIN\$env:USERNAME"

function Say([string]$text) {
    Write-Host $text
    Add-Content -Path $statusFile -Value $text -Encoding utf8
}

function Test-Admin {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    return ([Security.Principal.WindowsPrincipal]$id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Show-State {
    $task = Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
    if (-not $task) {
        Say "未注册开机启动（任务 $taskName 不存在）"
        return
    }
    $info = Get-ScheduledTaskInfo -TaskName $taskName -ErrorAction SilentlyContinue
    Say "任务：$taskName"
    Say "  程序：$($task.Actions[0].Execute) $($task.Actions[0].Arguments)"
    Say "  触发：登录时（$($task.Triggers[0].UserId)）"
    Say "  权限：$(if ($task.Principal.RunLevel -eq 'Highest') { '最高（管理员令牌，静默无 UAC）' } else { '普通' })"
    if ($info) {
        Say ("  上次运行：{0}   结果：0x{1:X}" -f $info.LastRunTime, $info.LastTaskResult)
    }
    $running = @(Get-Process -Name PenPad -ErrorAction SilentlyContinue)
    if ($running.Count -gt 0) {
        Say "  当前进程：$($running.Id -join ', ')（$($running[0].Path)）"
    } else {
        Say "  当前进程：未运行"
    }
}

# 注册/删除任务需要管理员；不是管理员就提权重跑一次，结果通过临时文件带回来
if (($Install -or $Uninstall) -and -not (Test-Admin)) {
    Remove-Item $statusFile -ErrorAction SilentlyContinue
    $childArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $PSCommandPath)
    $childArgs += $(if ($Install) { '-Install' } else { '-Uninstall' })
    $childArgs += @('-Exe', $Exe)
    Write-Host "需要管理员权限注册计划任务，正在提权…"
    $shell = 'powershell.exe'
    $pwsh = Get-Command pwsh.exe -ErrorAction SilentlyContinue
    if ($pwsh) { $shell = $pwsh.Source }
    $proc = Start-Process $shell -Verb RunAs -ArgumentList $childArgs -Wait -PassThru
    if (Test-Path $statusFile) { Get-Content $statusFile -Encoding utf8 | ForEach-Object { Write-Host $_ } }
    if ($proc.ExitCode -ne 0) {
        Write-Host "提权执行失败（退出码 $($proc.ExitCode)）" -ForegroundColor Red
        exit $proc.ExitCode
    }
    exit 0
}

if ($Install) {
    if (-not (Test-Path -LiteralPath $Exe)) {
        Say "找不到 $Exe；先运行 .\build\deploy.ps1 部署安装版。"
        exit 1
    }
    $action = New-ScheduledTaskAction -Execute $Exe -Argument '--autostart'
    $trigger = New-ScheduledTaskTrigger -AtLogOn -User $user
    $principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Highest
    $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
        -MultipleInstances IgnoreNew -ExecutionTimeLimit ([TimeSpan]::Zero) -StartWhenAvailable
    Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger `
        -Principal $principal -Settings $settings `
        -Description 'PenPad 开机静默启动（登录时触发，最高权限，无 UAC）' -Force | Out-Null
    Say "已注册：登录时静默启动 $Exe"
    Show-State
    exit 0
}

if ($Uninstall) {
    if (Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue) {
        Unregister-ScheduledTask -TaskName $taskName -Confirm:$false
        Say "已取消开机启动（任务 $taskName 已删除）"
    } else {
        Say "本来就没有注册（任务 $taskName 不存在）"
    }
    exit 0
}

if ($Run) {
    if (-not (Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue)) {
        Say "还没注册，先运行 .\build\autostart.ps1 -Install"
        exit 1
    }
    Start-ScheduledTask -TaskName $taskName
    Start-Sleep -Seconds 3
    Say "已通过计划任务启动"
    Show-State
    exit 0
}

Say "PenPad 开机启动状态"
Show-State
