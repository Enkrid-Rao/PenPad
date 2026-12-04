# PenPad 的 Apple 式设计语言

这不是把 macOS 截图搬过来，而是把 Apple HIG 里“怎么建立层级、怎么让控件退后、怎么用材质和动效表达深度”的方法，映射到一支数位板笔盘上。

## 1. 研究结论

Apple 的界面不是靠装饰取胜，而是靠四件事：

1. **一个字体系统**：用字号、字重、颜色建立层级，不混用多种字体。HIG 明确建议尽量减少字样数量，否则层级会变模糊。([Typography](https://developer.apple.com/design/human-interface-guidelines/typography))
2. **内容优先**：控件、边框、阴影都要为内容让路；相关元素用留白、形状和极弱分隔线分组，而不是堆卡片。([Layout](https://developer.apple.com/design/human-interface-guidelines/layout))
3. **语义色而不是固定色**：深色模式不是把浅色反相，而是用 base / elevated 两层背景和 label / secondary / tertiary 文本层级；正文对比度至少 4.5:1，小字尽量 7:1。([Dark Mode](https://developer.apple.com/design/human-interface-guidelines/dark-mode))
4. **材质与动效服务于层级**：材质让前景从背景里浮起来，动效只用来解释“发生了什么”，并且要可关闭。([Materials](https://developer.apple.com/design/human-interface-guidelines/materials)、[Motion](https://developer.apple.com/design/human-interface-guidelines/motion))

2025 年之后的 Apple 视觉更强调 Liquid Glass：半透明、边缘高光、内容从玻璃下透出。但 HIG 同时要求把这种效果限制在“最重要的功能元素”上，并保证文字可读。PenPad 是笔尖旁的效率工具，不适合满屏玻璃；我们只取“分层”和“边缘光”，不做假模糊。

## 2. 映射到 PenPad

### 字体

- **西文**：Segoe UI Variable Text / Segoe UI。它是 Windows 上最接近 SF Pro 的中性无衬线，且不需要授权。
- **中文**：Noto Sans SC。比微软雅黑更干净，字面更开阔；本机已安装，缺失时回退 Microsoft YaHei UI。
- **不捆绑 SF Pro**：SF Pro 是 Apple 授权字体，不能随 Windows 应用分发。我们取它的比例和层级，不复制字体文件。
- **等宽**：Cascadia Mono / Consolas，仅用于诊断状态值。

### 字阶（桌面密度，不是 iOS 的 17pt 触摸密度）

| 角色 | 字号 | 字重 | 用途 |
| --- | --- | --- | --- |
| Page Title | 26 | Semibold | 设置页大标题 |
| Section | 14 | Semibold | 卡片/分组标题 |
| Body | 13 | Regular | 输入框、正文 |
| Label | 12 | Regular | 表单标签、导航 |
| Caption | 11 | Regular | 辅助说明、状态 |
| Micro | 10.5 | Regular | 版本号、极次要信息 |

### 颜色

| 语义 | 值 | 说明 |
| --- | --- | --- |
| Window top | `#1C1C1E` | Apple 深色 elevated 基色附近 |
| Window bottom | `#0E0E10` | 给窗口一个很轻的重力 |
| Surface | `#FFFFFF10` | 分组面板，不用重阴影 |
| Separator | `#FFFFFF14` | 只在需要时出现 |
| Label | `#F5F5F7` | 主文本 |
| Secondary | `#A1A1A6` | 标签、说明 |
| Tertiary | `#6E6E73` | 版本号、脚注 |
| Accent | `#0A84FF` | 系统蓝，主按钮/选中态 |
| Danger | `#FF453A` | 删除、错误 |

浅色纸面仍是圆盘选中的核心：`#F7F2E8 → #E9EFF8`。它是“纸”，不是 UI 表面；这样笔盘和设置窗口不会互相抢。

### 间距与形状

- 8pt 基准，常用 4 / 8 / 12 / 18 / 24。
- 控件圆角 9–10，面板 18，窗口 24；不使用尖锐直角。
- 侧边栏 208，内容区左右 26；页面标题和内容之间 14–18。
- 设置页默认 1200×960：比 v2.3 的 1180×740 更舒展，行为页不用挤在 880 高度里；仍按工作区收缩并允许滚动。

### 动效

- 页面切换：180ms 淡入 + 8px 上移，CubicEase.Out。
- 圆盘打开：窗口淡入 + 内部 0.96→1 缩放，110–160ms。
- HUD：170ms 轻微回弹，生命线渐变。
- 不做的：持续漂浮、无意义的旋转、频繁交互的弹跳。HIG 明确说“不要为了动而动”，频繁操作应尽量少动画。([Motion](https://developer.apple.com/design/human-interface-guidelines/motion))

## 3. 界面决策

### 设置窗口

- 左侧 208px 侧边栏，选中项是**整行蓝色 tint**，不是左侧粗色条。
- 顶部大标题 + 一句说明，先告诉用户“这一页在调什么”。
- 三个分组面板用 6% 白表面和 1px 极弱描边，不再用重阴影和渐变卡片。
- 输入框改为 9px 圆角、34px 高、聚焦蓝色描边；布尔项改为 38×22 的开关。
- 主按钮用系统蓝填充；次级按钮用透明底 + 10% 白描边；“应用修改”用蓝色 tint，不跟保存按钮抢主次。
- 按键映射和行为参数用两列排布：13 个触发键和全部行为开关在默认窗口内一次可见，避免设置页内部滚动条。
- 驱动/诊断/关于页的分组面板按内容高度收起，不强行拉满窗口。

### 圆盘

- 选中扇区仍是暖纸面，但外圈、中心点和强调线改为系统蓝（旧默认紫蓝会迁移）。
- 外圈两道呼吸环，第二道更淡；未选中扇区是低对比玻璃，不再像仪表盘。
- 中心标题 15.5/17，副标题 10；保证 12 扇区时仍有层级。

### HUD

- 标题 18 semibold，副标题 11.5；石墨底替代原来的蓝黑底。
- 生命线用当前笔色渐变，不用纯色进度条。

## 4. 明确不抄的部分

- **不抄 SF Pro 字体文件**：授权不允许。
- **不做假 Liquid Glass 模糊**：WPF 分层透明窗口做实时背景模糊代价高、在远程桌面/旧显卡上不稳定；我们用半透明表面 + 边缘高光表达层级。
- **不照搬 iOS 44pt 触摸目标**：这是鼠标/笔的桌面工具，34–38px 控件更合适；但保留足够点击区域。
- **不做满屏大标题**：设置窗口是工具，不是营销页。

## 5. 验收

- 100% / 150% / 200% 缩放下，标题、标签、输入框不重叠、不裁切。
- 1280×720 @150% 下只允许纵向滚动，不出现横向裁切。
- 开关、输入框、按钮都有 hover / focus / pressed 三种可见状态。
- 圆盘 12/8/6 扇区文字不溢出，选中态在浅色纸面和深色背景上都能读。
- 关闭动画后，功能仍完整可用。

## 6. 来源

- [Apple HIG · Typography](https://developer.apple.com/design/human-interface-guidelines/typography)
- [Apple HIG · Layout](https://developer.apple.com/design/human-interface-guidelines/layout)
- [Apple HIG · Color](https://developer.apple.com/design/human-interface-guidelines/color)
- [Apple HIG · Dark Mode](https://developer.apple.com/design/human-interface-guidelines/dark-mode)
- [Apple HIG · Materials](https://developer.apple.com/design/human-interface-guidelines/materials)
- [Apple HIG · Motion](https://developer.apple.com/design/human-interface-guidelines/motion)
- [Apple HIG · Accessibility](https://developer.apple.com/design/human-interface-guidelines/accessibility)
