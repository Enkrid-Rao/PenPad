# PenPad 完整使用指南

> **版本**：v2.7.0（2026-12-13）
> **设备**：Gaomon M7（驱动条目 `GM001_T220`，13 硬键 + 16 软键 + 2 笔侧键）  
> **依赖**：Windows 10/11、Xournal++ **1.3.8**、Gaomon 驱动 16.x  
> **项目**：PenPad 仓库根目录  
> **本文档与代码同步**：任何键位、交互、默认值、UI、驱动配置的改动，都必须同时更新本文件、`docs/keymap.md` 和 `docs/CHANGELOG.md`，并运行 `build/check-docs.ps1`。这是本项目的硬约定。

---

## 1. PenPad 是什么

PenPad 把数位板变成一个「笔控遥控器」：

```
Gaomon 驱动 ──F12..F24 / F3 / F4──▶ PenPad.exe
                                      │ 低级键盘钩子：只匹配触发键，吞掉
                                      │ RawInput：读笔的 HID 坐标（圆盘跟随笔尖）
                                      │ 圆盘状态机 / HUD / JSON 配置
                                      ▼
                        写 command.txt + 模拟 Ctrl+Alt+F13
                                      ▼
                    Xournal++ 插件 penpad/main.lua
                    读命令 → 切工具/颜色/粗细、撤销、翻页、缩放、保存
                                      ▼
                              写 state.ini
```

- 圆盘是 **12 扇区**，每个扇区是一套「工具 + 颜色 + 粗细 + 线型」预设。
- 圆盘窗口是透明、置顶、`WS_EX_NOACTIVATE`，**不会抢 Xournal++ 焦点**。
- 插件只注册 **一个** `Ctrl+Alt+F13`；所有功能由 `command.txt` 表达，所以新增功能不用再改驱动键位。
- 笔侧键是 **脉冲**（按下+抬起紧挨着），不是可保持的按键；因此交互是「点开 → 移动 → 停留/再按确认」，而不是「按住-松开」。

---

## 2. 安装与首次运行

### 2.1 驱动

1. 确认 Gaomon 驱动已安装，板子能正常压感书写。
2. 本项目已经把 **Xournal++ 应用档案** 改成 F12–F24、笔侧键 F3/F4，并关闭 16 个笔触软键。  
   配置在：

   ```
   %APPDATA%\GAOMON\data\EKeySetting.dt
   ```

3. 如果换机器/重装驱动，先退出 `GaomonTablet.exe`，再运行：

   ```powershell
   python build\apply_driver_config.py   # 在仓库根目录执行
   Start-Process "$env:APPDATA\GaomonTablet\GaomonTablet.exe"
   ```

4. 回滚方法见 [driver-config.md](driver-config.md)。

### 2.2 Xournal++ 插件

插件目录：

```
%LOCALAPPDATA%\xournalpp\plugins\penpad
```

应包含 `main.lua`、`plugin.ini`。`plugin.ini` 的 `enabled=true`。

部署：

```powershell
Copy-Item .\plugin\penpad\* `
          "$env:LOCALAPPDATA\xournalpp\plugins\penpad\" -Force
```

然后重启 Xournal++。验证：

- 菜单「插件」里出现 **PenPad · 执行命令**；
- `%LOCALAPPDATA%\xournalpp\plugin-settings\penpad\penpad.log` 有 `initUi:`；
- 旧插件 `TabletTools` 已备份并 `enabled=false`。

### 2.3 小工具

自包含目录版：

```
%LOCALAPPDATA%\PenPad\PenPad.exe
```

不要使用 `PublishSingleFile` 的产物：本机 .NET 9 + WPF 单文件会启动失败（`0xC000...`/`-2147450721`）。目录版约 159MB，稳定。

运行后托盘出现图标。若没有，检查是否有另一个 `PenPad` 实例（单实例互斥）。

### 2.4 首次验证（1 分钟）

1. 打开 Xournal++，确认 PenPad 插件已加载。
2. 按板子左上第 1 个硬键（key0）：应弹出圆盘，圆盘中心在笔尖附近。
3. 用笔在圆盘上移动：高亮扇区应跟着笔移动；停住约 0.17s 自动应用。
4. 按五向环 **左/右**：圆盘打开时切换上一格/下一格；圆盘关闭时循环上一支/下一支笔。
5. 按五向环 **中心**：圆盘关闭时切换橡皮；圆盘打开时确认当前高亮。
6. 按笔侧键 2（上方）：打开圆盘；笔侧键 1（下方）：手型/平移切换。
7. 换笔后笔尖旁出现 HUD（色点 + 名称 + 工具/粗细）。

---

## 3. 日常操作

### 3.1 打开圆盘

| 入口 | 键 | 说明 |
|---|---|---|
| 左上第 1 硬键 | key0 → **F12** | 主入口 |
| 笔侧键 2（上方） | **F4** | 笔上最顺手 |
| 托盘「测试笔盘」 | 鼠标位置 | 不依赖板子 |

> 五向环 **中心键** 不再打开圆盘：它是「橡皮 / 圆盘确认」键。  
> 轮盘中心圆只是显示区域，不是按钮。

### 3.2 选择扇区

1. **用笔移动**：圆盘打开后，把笔移到扇区上；RawInput 实时读取笔的 HID 坐标，高亮跟随。  
   - 圆盘位置以笔为中心；贴近屏幕边缘时自动夹进工作区，保证完整可见。
   - 初始只显示颜色/图标，不显示所有文字；移到某个扇区后才出现该格的名称（可设置文字时机）。
2. **用五向环左/右**：`F17`/`F19`。圆盘打开时：
   - 第一次按左/右：从中心进入第 1 格 / 第 12 格；
   - 继续按：上一格/下一格，循环；
   - 此时短暂冻结笔的命中（约 2.5s），给确认留时间；笔明显移动后自动让笔重新接管。
3. **点击扇区**：圆盘窗口现在接收点击。用鼠标/笔点击某个扇区，或按中心键 F18（确认当前高亮）、
   打开键 F12/F4、笔侧键 1（F3，菜单打开时作为确认）。

### 3.3 选取方式（可在设置「行为」里改）

| 方式 | 行为 | 适用 |
|---|---|---|
| **点击选取**（默认） | 圆盘打开后不自动提交；点击扇区 / 按 F12/F4/F18/F3 确认 | 最可控，不会误触 |
| **松开选取** | 笔在板上时高亮；**离开板**或**抬笔**时提交（可选判定） | 你偏好的方式 |
| **再按一次** | 只有再按打开键/中心才提交 | 只想看，不怕多点 |
| **停留选取** | 停在扇区 `dwellMs` 后自动提交 | 旧行为，可关闭 |

- 中心死区：没有高亮时按 F12/F4/F18 → 快速橡皮。
- 取消：Esc、圆盘超时（默认 8s）、托盘暂停。

> 「松开选取」的判定在设置里可选：离开板 / 抬笔 / 两者。  
> 离开板依赖 HID `byte[1]` 的 in-range 位；抬笔依赖笔尖位。若你的固件不更新 in-range 位，会退回点击/按键确认。

### 3.4 HUD

换笔/切工具后，笔尖旁出现 340×84 的 HUD：

- 左侧色点（取**真实**笔色）；
- 名称（预设名；名字里带「细/中/粗」时按**真实粗细**替换）；
- 副标题（工具 · 粗细 · 线型）；
- 底部生命线随剩余时间收缩；
- 默认显示 1.2s，淡出 0.24s；
- **跟真实状态走**：PenPad 发完命令后会等插件把 `state.ini` 写回来（同一 `seq`），
  再按里面的工具/粗细/线型/颜色显示；所以 +/− 调整过之后 HUD 会写「钢笔 · 中」，
  不会永远喊「粗」。
- **状态感知**：已经处于橡皮/手型/圈选时再按中心，HUD 显示“已回到上一支笔 + 笔名”，
  不会继续显示“橡皮”。
- HUD 窗口带 `WS_EX_TRANSPARENT`，不参与命中测试：笔/鼠标从它下面穿过时不会改变光标。

> 「横虚线」：预设工具选 **直线（drawLine）** + 线型 **虚线** 即可。Xournal++ 的
> 「直线」绘图类型只画起笔→落笔的直线；配合默认开启的 **snapRotation**，接近水平
> 的拖动会被吸附成完全水平，就是一条不歪的横虚线。插件更新后需要**重启 Xournal++
> 一次**（插件在启动时加载）。

#### 光标跟随笔尖（v2.7.0 新增，默认开启）

Windows Ink 模式下，笔悬空移动时系统光标不会跟笔走，而是停在上一次鼠标/落笔的位置。
如果这个停点恰好在 Xournal++ 窗口的左右缩放边框里，换笔时 HUD/圆盘显隐会让 Windows
重新求值光标，冒出「↔ / ↕」双箭头。

v2.7.0 起：**笔在板面范围内时，系统光标跟随笔尖**。你会看到 Xournal++ 的笔尖圆点跟着笔走，
不会再出现窗口缩放箭头。规则：

- 笔停住、离开板面、Xournal++ 不在前台 → 不跟随；
- 物理鼠标刚动过 1.2s 内 → 鼠标优先，不跟随；
- 笔在板面上（或刚离开 3s 内）如果光标被系统求值成缩放箭头，会立刻压回工具光标。

可在 **设置 → 行为** 里关闭「光标跟随笔尖」，或关闭「笔扫过窗口边框时保持工具光标」。

### 3.5 其他键

| 键 | 圆盘关闭 | 圆盘打开 |
|---|---|---|
| F12 | 打开圆盘 | 确认 |
| F13 | 橡皮 ↔ 回笔 | —（打开键/中心才确认） |
| F14 | 手型 ↔ 回笔 | — |
| F15 | 圈选 ↔ 回笔 | — |
| F16 | 当前工具加粗 | — |
| F17 | 上一支笔（cycle） | 上一格 |
| F18 | 橡皮 ↔ 回笔 | 确认当前高亮 / 无高亮=橡皮 |
| F19 | 下一支笔（cycle） | 下一格 |
| F20 | 当前工具变细 | — |
| F21 / F22 | 撤销 / 重做 | — |
| F23 / F24 | 上一页 / 下一页 | — |
| F3（笔侧键 1） | 手型 ↔ 回笔 | 确认当前高亮 |
| F4（笔侧键 2） | 打开圆盘 | 确认当前高亮 |

### 3.6 托盘菜单

- 设置…（打开新设置窗口）
- 重载配置（热重载 JSON）
- 在鼠标处测试笔盘
- 暂停 / 退出

---

## 4. 键位表（M7）

物理布局：

```
左上条: key0(上) key1 key2 key3(下)
五向环: key4 上 / key5 左 / key6 中 / key7 右 / key8 下
左下条: key9(上) key10 key11 key12(下)
```

| 物理键 | key | 驱动发送 | PenPad 动作 |
|---|---|---|---|
| 左上 1 | key0 | F12 | 打开圆盘 |
| 左上 2 | key1 | F13 | 橡皮 ↔ 回笔 |
| 左上 3 | key2 | F14 | 手型 ↔ 回笔 |
| 左上 4 | key3 | F15 | 圈选 ↔ 回笔 |
| 环 上 | key4 | F16 | 笔刷 + |
| 环 左 | key5 | F17 | 上一支 / 圆盘上一格 |
| 环 中 | key6 | F18 | 橡皮 / 圆盘确认 |
| 环 右 | key7 | F19 | 下一支 / 圆盘下一格 |
| 环 下 | key8 | F20 | 笔刷 − |
| 左下 1 | key9 | F21 | 撤销 |
| 左下 2 | key10 | F22 | 重做 |
| 左下 3 | key11 | F23 | 上一页 |
| 左下 4 | key12 | F24 | 下一页 |
| 笔侧键 1 | PenKeys.key1 | F3 | 手型 |
| 笔侧键 2 | PenKeys.key2 | F4 | 圆盘 |

软键带（绘图区顶部 16 格）默认关闭；不要重新启用出厂的 Win+L/Win+E/Win+Tab 组合。  
OneNote 档案保持原样（Alt+7/Alt+2/V/W/方向键/U/Ctrl+Z/Y/Delete），不受 Xournal++ 键位影响。

---

## 5. 设置界面（托盘「设置…」或 `PenPad.exe --settings`）

新设置窗口是深色无边框窗口，左侧导航：

### 笔盘

- 左侧预设列表：颜色点 + 名称 + 工具；点击选中。
- 中间「当前预设」：名称、工具、粗细、颜色、线型、左右循环、启用；「应用修改」。
- 右侧实时预览：12 扇区圆盘；点击扇区可直接选中对应预设；修改后预览更新。
- 下方：新增、删除、上移、下移。

### 按键

- 每行一个触发键 + 动作；可新增/删除。
- 键支持 `F12`、`F3`、`Ctrl+Alt+PageUp` 等；动作列表见页面底部。
- 保存时会校验键名和动作非空。

### 行为

- 目标进程（默认 `xournalpp.exe`，`*` 为全局）。
- **选取方式**：点击 / 松开 / 再按一次 / 停留。
- **松开判定**：离开板 / 抬笔 / 两者（仅在“松开”模式生效）。
- **扇区文字**：仅当前 / 全部 / 不显示；文字出现延迟 0–400ms；中心提示开关。
- 停留确认、圆盘超时、HUD 时长、开启动画（滑块）。
- **光标跟随笔尖**（v2.7.0）：笔悬空时系统光标跟笔走，根治换笔时的 ↔ 双箭头。
- **笔扫过窗口边框时保持工具光标**（v2.7.0）：笔在板面上时，出现缩放箭头就立即压回工具光标。
- 强调色（6 位十六进制）+ 6 个快捷色块。

### 驱动

- 设备/档案摘要、配置文件路径、驱动运行状态。
- 打开驱动配置目录、复制应用/回滚命令。
- 改驱动前的安全提醒。

### 诊断

- 复制 `--watch-keys` / `--watch-pen` 命令；
- 打开 PenPad 日志、插件日志、`state.ini`；
- 刷新并显示插件写回的状态。

### 关于

- 版本、架构说明、项目/指南/测试报告快捷入口。

---

## 6. 配置文件

路径：`%LOCALAPPDATA%\PenPad\config.json`

```json
{
  "version": 1,
  "targetProcess": "xournalpp.exe",
  "triggers": {
    "F12": "radial",
    "F13": "toggleEraser",
    "F14": "toggleHand",
    "F15": "toggleLasso",
    "F16": "sizeUp",
    "F17": "cyclePrev",
    "F18": "toggleEraser",
    "F19": "cycleNext",
    "F20": "sizeDown",
    "F21": "undo",
    "F22": "redo",
    "F23": "pagePrev",
    "F24": "pageNext",
    "F3": "toggleHand",
    "F4": "radial"
  },
  "menu": {
    "outerRadius": 176,
    "innerRadius": 62,
    "dwellMs": 170,
    "timeoutMs": 8000,
    "openMs": 180,
    "closeMs": 110,
    "gapDeg": 1.8,
    "showHints": false,
    "commitMode": "click",
    "releaseTrigger": "leave",
    "textMode": "hover",
    "textDelayMs": 80,
    "accent": "0A84FF"
  },
  "hud": { "enabled": true, "durationMs": 1200, "offsetX": 30, "offsetY": 30 },
  "cursor": { "followPen": true, "suppressResizeCursor": true },
  "cycle": ["black-thin", "black-medium", "red-medium", "blue-medium", "green-medium", "orange-medium", "hl-yellow", "hl-blue"],
  "presets": [
    { "id": "black-thin", "label": "黑 细", "tool": "pen", "size": "thin", "color": "111111", "lineStyle": "plain", "inCycle": true, "enabled": true }
  ]
}
```

工具：`pen / highlighter / drawLine / eraser / hand / selectRegion / selectRect / text / laser`。  
粗细：`veryThin / thin / medium / thick / veryThick`。  
颜色：6 位十六进制，不带 `#`。  
修改后保存即热重载（**预设/颜色/粗细**不需要重启；改了 `plugin/penpad/main.lua` 才需要重启 Xournal++）。

---

## 7. 驱动配置与回滚

详见 [driver-config.md](driver-config.md)。摘要：

- 改 `EKeySetting.dt` 前必须退出 `GaomonTablet.exe`（会带走 TabletDriver/TabletServer）。
- 改完重启 `GaomonTablet.exe`，再读回确认。
- 备份：`backups\gaomon_<时间>\EKeySetting.dt（本地备份，不随仓库发布）`。
- 不要改 `Apps` 顺序和 `AppPath`；只改 `GM001_T220.Apps[2]`（Xournal++）和 `PenKeys`。
- 软键带 `EnableSKey=false`；OneNote 档案未改。

---

## 8. 诊断与故障排查

### 8.1 先看日志

| 日志 | 路径 |
|---|---|
| PenPad | `%LOCALAPPDATA%\PenPad\penpad.log` |
| 插件 | `%LOCALAPPDATA%\xournalpp\plugin-settings\penpad\penpad.log` |
| 插件状态 | `%LOCALAPPDATA%\xournalpp\plugin-state\penpad\state.ini` |

### 8.2 三个诊断命令

```powershell
# 一键自检：路径、写权限、完整性级别、插件是否安装、目标进程是否在跑
%LOCALAPPDATA%\PenPad\PenPad.exe --diagnose

# 按硬键/笔侧键，看实际发出的键
%LOCALAPPDATA%\PenPad\PenPad.exe --watch-keys 10

# 移动笔/按侧键，看原始 HID 报告
%LOCALAPPDATA%\PenPad\PenPad.exe --watch-pen 10
```

`--diagnose` 的报告会打印到控制台，同时写到 `%TEMP%\PenPad\diagnose.txt`（写不了就退到
exe 同目录）。正常时退出码 `0`，命令目录不可写时退出码 `3`。

`--watch-pen` 现在**不过滤设备**，日志里的 `dev=tablethid&Col03` 是笔；`bytes=[08 02 B1 1F 4F 69 ...]`：

- byte[0] 报告 ID（08）
- byte[1] 笔尖/侧键位
- byte[2..3] X（小端）
- byte[4..5] Y（小端）
- 坐标量程 0..32767

### 8.3 症状表

| 症状 | 先看 | 处理 |
|---|---|---|
| 双击后进程在跑，但完全没反应 | `--diagnose` 的“完整性级别”和“写入检查” | 级别是 `Low` 或目录不可写见 §8.4 |
| 按硬键没反应 | `--watch-keys` 有没有对应 VK | 没有=驱动没发键/驱动未重启；有=PenPad 未前台或钩子未装 |
| 圆盘不在笔尖 | PenPad 日志 `menu open @ pen=`；`--watch-pen` | 若 pen 值与笔实际位置不符，检查 RawInput 过滤/偏移；临时 `--cursor` |
| 笔移动不换高亮 | `--watch-pen` 是否有 RAW 报告 | 没有报告→HID 过滤/驱动；有报告→检查 `PenSource.Get`/窗口 DPI |
| 左右键不选格 | 圆盘是否打开、按的是 F17/F19 | 圆盘关闭时它们是循环笔；打开时才切格 |
| 选了笔但 Xournal++ 没变 | 插件日志/`state.ini`、焦点 | 插件日志没有=命令没到；有=`select-tool/changeToolColor` 问题 |
| HUD 不出现 | 配置 `hud.enabled`、日志 | 检查 `ShowHudText` 是否被调用 |
| HUD 名称/粗细和实际不符 | 日志 `hud:` 行、`state.ini` 的 `size` | 旧版是硬编码；v2.6.1 起按插件回写的真实状态显示（等不到状态才退回配置值） |
| 切完笔光标还是上一支的形状（如 ↔ / ↕） | 光标是否停在窗口边缘 | 圆盘改成立刻收起再发命令，并在状态回写后补一次 `WM_SETCURSOR`；若仍停在窗口边框的双箭头，把笔移开边框即可 |
| 设置窗口打不开/在后面 | 是否已有实例、是否被前台锁 | 重新打开；窗口会短暂 Topmost 并 Activate |

### 8.4 从“低完整性”目录启动（最常见的“没生效”）

有些工具会给工作目录打一个 **Low 完整性标签**（沙箱、安全软件、某些开发/AI 环境都会这么做；
标签会**继承**到该目录下的所有文件，而且常常在工具退出之后仍然保留）。Windows 从这种目录里
启动可执行文件时，会把整个进程降到 **Low 完整性**。低完整性进程：

- 写不了 `%LOCALAPPDATA%\PenPad`（配置、日志）和 `%LOCALAPPDATA%\xournalpp\plugin-state`（命令文件）；
- 也无法把 `Ctrl+Alt+F13` 注入到以管理员身份运行的 Xournal++（被 UIPI 拦下）。

表现就是“进程在跑、托盘有图标，但圆盘和按键一点效果都没有”，而且日志里什么都看不到。

判断：`PenPad.exe --diagnose` 里 `完整性级别` 是 `Low`，`[写入检查]` 全部“不可写”。

处理（任选其一）：

1. **把程序放到普通目录**（推荐）：`build\deploy.ps1` 会复制到 `%LOCALAPPDATA%\PenPad`，
   从那里启动；`dist\` 只作为构建产物。
2. **清掉该目录的低完整性标签**：需要管理员 PowerShell，
   ```powershell
   icacls "D:\Projects" /setintegritylevel (OI)(CI)Medium /T
   ```
   如果标签是某个沙箱工具加的，它下次运行可能又加回来。

> PenPad 2.4.1 起，启动自检发现命令目录不可写会直接弹窗说明原因并退出，
> 不再出现“后台在跑但软件没生效”的静默失败。

### 8.5 已知限制

- 笔侧键是脉冲；当前没有做“按住-松开”确认。若要做，需要读 HID byte[1] 的侧键位，尚待实笔验证。
- RawInput 依赖驱动把笔报告放在 `tablethid` 集合；若你的固件不同，`--watch-pen` 会显示实际设备名，改 `RawPenTracker.DeviceFilter` 即可。
- 光标跟随笔尖只在该目标进程（默认 Xournal++）前台时生效；其他应用保持系统默认。鼠标刚动过 1.2s 内不跟随。
- 单文件 WPF 发布在本机不可用，使用目录版。
- `F13–F24` 需要驱动支持；若某些键不生效，用 `--watch-keys` 确认，再改成 F1–F12 或 Ctrl+Alt 方案。

---

## 9. 构建、部署、升级

```powershell
# 构建（自包含 win-x64 目录版）-> dist\
.\build\build.ps1

# 改完代码一条龙自测：构建 → 停旧实例 → 自检 → 启动 → 打印日志
.\build\dev.ps1

# 部署到 %LOCALAPPDATA%\PenPad + Xournal++ 插件目录
.\build\deploy.ps1

# 冒烟测试（--test + 预览图）
.\build\test.ps1
```

### 9.1 第一手验证改动（dev.ps1）

```powershell
.\build\dev.ps1              # 构建 + 部署到 %LOCALAPPDATA%\PenPad + 从安装版启动
.\build\dev.ps1 -NoBuild     # 不重新构建，只重新部署 + 重启
.\build\dev.ps1 -Local       # 例外：只从 dist 启动（纯内部实验）
.\build\dev.ps1 -NoStart     # 只构建 + 部署 + 自检，不启动
```

默认会**先装到 `%LOCALAPPDATA%\PenPad` 再启动**：作者平时用的就是安装版，只更新 `dist` 打开软件看不到变化。
部署会停掉正在运行的 PenPad（旧实例会占着 DLL），然后跑一次 `--diagnose`：写权限或命令链路有问题就直接
停下并打印原因，不会让你对着一个“在跑但没生效”的进程发呆。启动后打印 pid、最近 12 行日志和下一步提示。

> `build.ps1` 也会先停掉「从 `dist` 启动」的 PenPad，否则正在运行的程序锁住自己的 DLL，旧 `dist` 删不掉。

### 9.2 一键发布（release.ps1）

```powershell
.\build\release.ps1 -Version 2.4.2 -NotesFile docs\releases\v2.4.2.md
```

只需要版本号和发布说明文件（格式参考 `docs/releases/v2.4.1.md`），脚本会依次做：

1. 校验版本号、tag 是否已存在、工作区是否干净（不干净会拒绝，`-Force` 跳过）。
2. 改版本号：`PenPad.csproj`（Version/AssemblyVersion/FileVersion）、`plugin.ini`、
   `docs/usage-guide.md` 的版本行、README 的下载文件名。
3. CHANGELOG：把「未发布」转成 `## vX.Y.Z — 日期`；`docs/CHANGELOG.md` 插一段摘要；
   发布说明归档到 `docs/releases/vX.Y.Z.md`。
4. `build.ps1` → `test.ps1`，并检查 dist 里的程序版本确实变成本次版本。
5. 打包 `artifacts\release\PenPad-vX.Y.Z-win-x64.zip`（程序 + 插件 + README/CHANGELOG/LICENSE）
   并生成 `SHA256SUMS-vX.Y.Z.txt`。
6. 确认后 `git add/commit` → `git tag` → `git push` → `gh release create`（`--latest`）。

常用开关：

| 开关 | 作用 |
|---|---|
| `-NoGit` | 只出包，不 commit/tag/push/建 Release |
| `-Yes` | 跳过第 6 步的确认提示（自动化用） |
| `-Proxy http://127.0.0.1:7899` | 让 `git push` 和 `gh` 走代理（大文件上传更稳） |
| `-SkipBuild` / `-SkipTests` | 复用现有 `dist` / 跳过冒烟测试 |
| `-Title "PenPad vX — 一句话"` | 自定义 Release 标题 |

> `dist\`、`artifacts\` 都在 `.gitignore` 里：构建产物和安装包不进仓库，只发布到 GitHub Releases。

### 9.3 开机静默启动（autostart.ps1）

```powershell
.\build\autostart.ps1              # 查看状态
.\build\autostart.ps1 -Install     # 注册：登录时静默启动（最高权限，无 UAC）
.\build\autostart.ps1 -Run         # 立即用这个任务跑一次（测试）
.\build\autostart.ps1 -Uninstall   # 取消
```

不是「启动文件夹放快捷方式」：登录时启动的普通进程只有 Medium 完整性，压不住也发不了键给以管理员
运行的 Xournal++。脚本注册的是**计划任务**：登录触发 + 最高权限（HighestAvailable），登录时静默拿到
管理员令牌，不弹 UAC、不出窗口，等价于 MyDockFinder 那种服务式自启。

真正的 Windows 服务跑在 Session 0，看不到托盘、也收不到本地键盘钩子，所以这里不用服务，而用「登录触发
的高权限任务」。任务名 `PenPad`，动作是 `%LOCALAPPDATA%\PenPad\PenPad.exe --autostart`；注册/删除需要
管理员权限，脚本会自己提权一次，状态查询不需要。

升级流程：

1. 关闭 PenPad（托盘退出）。
2. `build.ps1` → `deploy.ps1`。
3. 重启 PenPad；插件如无改动可不重启 Xournal++。
4. 若改了驱动键位：退出驱动 → `apply_driver_config.py` → 重启驱动。
5. 更新文档（见 §10）。

---

## 10. 文档同步规则（重要）

本项目要求**文档跟着代码走**：

- 改键位：更新 `docs/keymap.md` 的表格 + 本指南 §4 + `docs/CHANGELOG.md`。
- 改交互/默认值：更新本指南 §3/§6 + `docs/CHANGELOG.md`。
- 改 UI/设置：更新本指南 §5 + 截图 `docs/settings.png`。
- 改驱动：更新 `docs/driver-config.md` + 备份路径。
- 改测试结论：更新 `CHANGELOG.md` 的「验证」小节或 PR 描述。

每次改完运行：

```powershell
.\build\check-docs.ps1
```

它会检查 `config/default-config.json` 里的触发键/动作是否出现在 `docs/keymap.md` 和 `docs/usage-guide.md` 中；缺项会报错。

变更记录见 [CHANGELOG.md](CHANGELOG.md)。

---

## 11. 常见问题

**Q：为什么圆盘中心不是按钮？**  
A：圆盘是透明不抢焦点窗口；笔的点击仍会落到 Xournal++，所以中心只做视觉/状态显示。中心键是物理五向环 key6。

**Q：为什么五向环中心按下去是橡皮，不是打开圆盘？**  
A：按你的预期改成「中心=橡皮 / 圆盘打开时=确认」；打开圆盘用左上 key0（F12）、笔侧键 F4 或托盘测试。

**Q：笔侧键能按住出圆盘吗？**  
A：当前驱动只发脉冲，不能。可以点开 + 停留/再点确认。若要做真正按住，需要读 HID 侧键位并改写交互。

**Q：为什么圆盘刚打开没有文字？**  
A：默认「扇区文字=仅当前」：初始只显示颜色/图标，移到某格才显示该格名称。  
   想要全部显示：设置 → 行为 → 扇区文字 → 全部；想完全不显示：选“不显示”。

**Q：怎么改成“松开选取”？**  
A：设置 → 行为 → 选取方式 → 松开选取；再选松开判定（离开板 / 抬笔 / 两者）。  
   默认是“点击选取”，不会因为停住而自动换笔。

**Q：为什么按中心键还显示“橡皮”？**  
A：已修复。现在会先读插件 `state.ini` 判断当前是否已经是橡皮：  
   如果已经是橡皮，再按中心会回到上一支笔，HUD 显示上一支笔的名字（如“蓝 中”），不会继续显示橡皮。

**Q：换笔时为什么会出现「↔」双箭头？**  
A：v2.7.0 已修复。原因是 Windows Ink 下笔悬空不驱动系统光标，光标停在上一次鼠标位置；
   换笔时 HUD/圆盘显隐让 Windows 在停点重新求值，停点落在窗口缩放边框里就显示 ↔。
   现在笔在板面范围内时系统光标跟随笔尖（可在 设置 → 行为 关闭），
   另外还会在 HUD 显隐后补 `WM_SETCURSOR`、出现缩放箭头时立即压回工具光标。

**Q：圆盘为什么有时贴边？**  
A：笔在屏幕边缘时窗口会夹进工作区，避免被裁掉；圆盘中心会略微偏离笔尖，但整个圆盘可见。

**Q：设置窗口预览和实际圆盘不一样？**  
A：预览用 150/54 的缩小尺寸和深色底，实际圆盘用 176/62；布局/颜色/标签一致。

**Q：TabletTools 还要吗？**  
A：已被 PenPad 替代，默认禁用；备份在 `backups\TabletTools_...（本地备份）`。

---

## 12. 相关文件

- [README](../README.md)
- [架构](architecture.md)
- [键位/协议](keymap.md)
- [驱动配置/回滚](driver-config.md)
- [变更记录](CHANGELOG.md)
