# Gaomon 驱动配置：应用、验证、回滚

> 本机设备：**Gaomon M7**（VID_256C&PID_0064，驱动条目 `GM001_T220`，13 硬键 + 16 软键 + 2 笔侧键）。
> 修改对象：`%APPDATA%\GAOMON\data\EKeySetting.dt`（JSON，尾部 1 个 `\0`）。
> 只改 **Xournal++ 应用档案** 与 **笔侧键**；OneNote / ONENOTEM 档案保持原样。

## 1. 已做的修改

| 对象 | 修改 |
|---|---|
| `GM001_T220.Apps[2]`（xournalpp.exe）HKeys key0–key12 | F12–F24（见 [keymap.md](keymap.md)），`CombKeyMask=0`、`EKFunc=1`、`MouseKeyFun=0` |
| `GM001_T220.PenKeys` + Xournal++ 档案的 `PenKeys` | key1=F3（手型），key2=F4（笔盘） |
| `GM001_T220.EnableSKey` | `false`（关闭 16 个笔触软键，消除 Win+L 等误触） |
| OneNote / ONENOTEM 档案 | **未改** |
| 其他 153 个设备条目 | **未改** |

> 注意：`Apps` 里的每个应用都有一份完整的 `HKeys/PenKeys/SKeys`，不是差量；所以必须改 **Apps[2]** 里的副本，
> 只改设备级 HKeys 不会影响 Xournal++ 前台。

## 2. 备份

已生成两份：

- 目录备份：`backups\gaomon_<时间>\EKeySetting.dt（本地备份）`
- 同目录备份：`...\EKeySetting.dt.bak-20261203-222034`（首次应用）
- 同目录备份：`...\EKeySetting.dt.bak-20261203-230141`（中心键改名为“橡皮/确认”时）

回滚时优先用第一份（含修改前的原始文件）。

## 3. 修改流程（不要直接热改）

```powershell
# 1) 退出驱动 UI，它会带走 TabletServer/TabletDriver
Get-Process GaomonTablet -ErrorAction SilentlyContinue | Stop-Process
Start-Sleep -Seconds 2
Get-Process GaomonTablet,TabletDriver,TabletServer -ErrorAction SilentlyContinue

# 2) 改 JSON（脚本会先备份）
python build\apply_driver_config.py

# 3) 读回确认（UTF-8）
$env:PYTHONIOENCODING='utf-8'
python build\read_driver_config.py

# 4) 重新启动驱动
Start-Process "$env:APPDATA\GaomonTablet\GaomonTablet.exe"
Start-Sleep -Seconds 3
Get-Process GaomonTablet,TabletDriver,TabletServer

# 5) 确认文件没有被驱动改回去
Get-Item "$env:APPDATA\GAOMON\data\EKeySetting.dt" | Select-Object Length,LastWriteTime
python build\read_driver_config.py
```

**为什么必须先停驱动**：GaomonTablet 持有内存 JSON，运行时通过 `WM_COPYDATA` 推给驱动；
外部改文件后不重启不生效，而且 UI 在“应用/退出”时会把内存状态整份写回，覆盖你的修改。

## 4. 键值速查

### 4.1 `CombKeyMask`

| 位 | 值 | 键 |
|---|---|---|
| bit0 | 1 | Ctrl |
| bit1 | 2 | Shift |
| bit2 | 4 | Alt |
| bit3 | 8 | Win |

例：`10` = Win+Shift，`5` = Ctrl+Alt，`7` = Ctrl+Alt+Shift。

### 4.2 `EKFunc` / `MouseKeyFun`

| EKFunc | 含义 |
|---|---|
| 0 | 无功能 |
| 1 | 键盘组合键（`CombKeyMask` + `Keys`/`KeyValue`） |
| 2 | 鼠标按键（`MouseKeyFun`：1 左 / 2 右 / 3 中 / 4 前滚轮 / 5 后滚轮） |
| 4 | 切换功能（`SwitchFun`：1 笔刷 / 2 屏幕） |
| 16 | 多媒体 |

笔侧键实测：**只发脉冲，修饰键不生效**；硬键/软键的修饰键有效。

### 4.3 本配置用到的 VK

| 键 | VK | 键 | VK |
|---|---|---|---|
| F3 | 114 (0x72) | F4 | 115 (0x73) |
| F12 | 123 (0x7B) | F13 | 124 (0x7C) |
| F14 | 125 (0x7D) | F15 | 126 (0x7E) |
| F16 | 127 (0x7F) | F17 | 128 (0x80) |
| F18 | 129 (0x81) | F19 | 130 (0x82) |
| F20 | 131 (0x83) | F21 | 132 (0x84) |
| F22 | 133 (0x85) | F23 | 134 (0x86) |
| F24 | 135 (0x87) | | |

## 5. 验证清单（30 秒）

先开诊断日志（可选）：

```powershell
%LOCALAPPDATA%\PenPad\PenPad.exe --watch-keys 10
# 按 key0 / 笔侧键 1/2，日志会显示实际 VK

%LOCALAPPDATA%\PenPad\PenPad.exe --watch-pen 10
# 移动笔/按侧键，日志会显示 RAW hid bytes 和坐标
```

1. 打开 Xournal++，确认插件菜单有 **PenPad · 执行命令**。
2. 按板子左上第 1 键（key0）：PenPad 日志应出现 `menu open`；圆盘出现。
3. 按笔侧键 2（上方）：也应打开圆盘；笔侧键 1：应切换手型（HUD 显示“手型/平移”）。
4. 移动笔到扇区，停住约 0.2s：插件日志 `[INFO] apply preset=...`，`state.ini` 变色。
5. 按环左/右（key5/key7）：应循环上一支/下一支笔，HUD 更新。
6. 按环上/下（key4/key8）：笔刷变粗/变细。
7. 按左下第 1/2（key9/key10）：撤销/重做。
8. 按软键带（顶部）：默认不应有任何反应（`EnableSKey=false`）。
9. 打开 OneNote：硬键仍走 OneNote 档案（Alt+7/Alt+2/V/W/方向键/U/Ctrl+Z/Y/Delete），不应被 Xournal++ 键位污染。

若第 2/3 步无反应：

- 看 `%LOCALAPPDATA%\PenPad\penpad.log` 有没有 `KEY`/`menu open`；
- 没有：驱动没发键或前台判定失败；检查驱动是否重启、Xournal++ 是否在前台；
- 有 `menu open` 但圆盘不在笔尖：RawInput 坐标问题，用 `--watch-pen` 进一步确认；
- 驱动发错键：用 `--devices` / 键盘记录工具确认实际 VK。

## 6. 回滚

```powershell
Get-Process GaomonTablet -ErrorAction SilentlyContinue | Stop-Process
Start-Sleep -Seconds 2
Copy-Item "backups\gaomon_<时间>\EKeySetting.dt（本地备份）" `
          "$env:APPDATA\GAOMON\data\EKeySetting.dt" -Force
Start-Process "$env:APPDATA\GaomonTablet\GaomonTablet.exe"
```

回滚后：Xournal++ 档案恢复 Ctrl+Alt+ 旧键位，笔侧键恢复修改前的值（本机修改前设备级 PenKeys 为空，
Xournal++ 档案里是 Ctrl+OEM 键；以备份为准），软键带恢复启用且含 Win+L 等危险键。
建议回滚后至少把软键带重新关闭。

## 7. 备注

- 驱动 UI 可能不显示 F13–F24 的下拉项，但 JSON 里的 `Keys` 数组是驱动实际使用的值；
  本配置已写入并重启读回。若驱动版本升级后清洗了这些值，需要重新应用。
- 不要改 `Apps` 的顺序（0 OneNote / 1 ONENOTEM / 2 Xournal++）；驱动按顺序和 `AppPath` 匹配。
- 不要改 `AppPath` 字符串，否则匹配不到 Xournal++。
- 不要动其他 153 个设备条目；只改 `GM001_T220`。

