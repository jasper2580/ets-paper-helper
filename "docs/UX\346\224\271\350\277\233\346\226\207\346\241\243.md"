# ETS 试卷助手 · UX 改进文档

> 版本：v1.1　日期：2026-12-30
> 基线：C# / Avalonia 版（`源码/`，26 文件约 7000 行）
> 范围：交互、信息架构、视觉一致性、可访问性、文案
> 说明：本文是**改进提案**，未改动代码。每项标注优先级、现状定位、改法与验收。
>
> **实施记录（2026-12-30）**：U-01 / U-02 / U-03 / U-04 / U-05 / U-08 / U-09 已落码；
> U-06 / U-07 仅落了低成本部分（图标按钮 AutomationProperties.Name、tooltip 补齐），深色/高对比主题留待专项迭代。
>
> **顺手度打磨（2026-12-30 第二轮）**：空格键播放/暂停、播放条滚轮调音量、复制改 Toast 反馈、
> 记住答案开关与侧栏折叠状态、搜索回车选中首个结果、导出后状态栏「打开文件夹」入口、
> 拖拽文件夹进窗口自动填目录（resources 子目录自动上跳两层）。
> TFM 改为 net9.0-windows 消除 CA1416 警告。`dotnet build -c Release`：0 警告 0 错误。

---

## 0. 总评

这是一个体验完成度高于一般工具软件的桌面应用，强项与短板都清晰：

**强项（保持）**
- 任务聚焦：选目录 → 看卷 → 听音频 → 导出，主路径短且顺
- 文案全口语化，错误/空态"说人话且给解法"（"不是坏了"、"把客户端完全关掉再扫一次"）
- 设计令牌统一（颜色/圆角/阴影收成资源刷），分层阴影有景深
- 空态、首次上手卡、步骤条三件套降低认知负担
- 复访路径极短：同意过即跳协议、记住目录即跳目录页

**短板（本文改进对象）**
- 播放器时长探测不可靠 → 进度条大量不可用（**P0**）
- 键盘可达性缺口：列表无方向键、>9 套无法逐套切（**P1**）
- 媒体条遮挡卷面末题（**P1**）
- `RenderCard` 大量硬编码色值未收口到令牌（**P2**）
- 导出双重反馈（弹窗 + Toast）（**P2**）
- 无高对比/深色模式、无 Automation 语义（**P3**）

---

## 1. 优先级总表

| # | 优先级 | 改进项 | 影响 | 工作量 |
|---|---|---|---|---|
| U-01 | P0 | 播放器时长回退 MCI | 核心"听听力"任务 | 小 |
| U-02 | P1 | 列表上下方向键选卷 | 键盘可达性 | 小 |
| U-03 | P1 | 媒体条出现时卷面让位 | 内容遮挡 | 中 |
| U-04 | P2 | 硬编码色值收口令牌 | 视觉一致性 | 中 |
| U-05 | P2 | 导出反馈去重 | 减少噪声 | 小 |
| U-06 | P3 | 高对比 / 深色 / 焦点环 | 可访问性 | 大 |
| U-07 | P3 | Automation 语义 | 屏幕阅读器 | 中 |
| U-08 | P3 | 顶栏窄屏 tooltip 兜底 | 响应式鲁棒 | 小 |
| U-09 | P4 | 副标题文案去术语 | 可理解性 | 极小 |

---

## 2. P0 — 播放器时长回退 MCI（U-01）

**现状**：`MediaBar.PlayBytes` 用 `GuessLengthMs`（`MediaBar.axaml.cs` L224-246）估时长：
- WAV 按头解析，尚可；
- MP3 用 `b.Length / 417` 硬估（假设 CBR 128k），VBR 文件误差极大；
- M4A/AAC 直接返回 0 → `SliderProgress.IsEnabled = false`（L116），**进度条不可用，用户只能盲听**。

`AudioPlayer.LengthMs`（`AudioPlayer.cs` L136）已能读 MCI `status length`，但加载时传的是 `autoPlay=false`，MCI 打开后时长才可知。

**改法**
1. `PlayBytes` 不再信任 `GuessLengthMs`，改为：`AudioPlayer.Load(tmp, false)` 成功后读 `AudioPlayer.LengthMs`；
2. 若 MCI 返回 0（个别容器探测失败），再回退 `GuessLengthMs`；
3. 时长确定后 `SliderProgress.Maximum`/`IsEnabled` 相应放开；
4. `Tick` 里 `total > 0` 才推进 slider（现有逻辑保留）。

**验收**
- [ ] MP3 / WAV / M4A 三类文件进度条均可拖、时间戳实时
- [ ] 无法探测时回退估值而非禁用
- [ ] 拖动 seek 后时间戳不跳变（配合已删的 `_seeking` 死代码）

---

## 3. P1 — 列表方向键选卷（U-02）

**现状**：`SetList` 是 Avalonia `ListBox`，Tab 可达、鼠标可选，但**没有键盘上下方向键逐套切换**；唯一的键盘入口是 `Alt+1~9`（`MainWindow.OnKeyDown` L107-112），超过 9 套就失效。

**改法**
- `MainView` 构造里给 `SetList` 加 `KeyDown`：`Up/Down` → `SelectedIndex ±1`（夹取边界），`Home/End` → 首/末套；
- 选中后调 `SyncHeadState` + `RenderSet`（复用现有 `SelectionChanged` 路径即可，ListBox 自带方向键选 item，重点是**确认焦点行为**并补 Home/End）。

> Avalonia 的 ListBox 默认方向键即移动选中项，本条实际工作量在于：确认 `SelectionMode=Single` 下方向键生效、补 Home/End、并保证选中后右侧渲染跟随（`SelectionChanged` 已接）。

**验收**
- [ ] Tab 进列表后 ↑/↓ 逐套切卷，右侧同步刷新
- [ ] Home/End 跳首末
- [ ] >9 套时不再依赖 Alt+数字

---

## 4. P1 — 媒体条让位（U-03）

**现状**：`MediaBar` 固定 `Grid.Row=1`（`MainWindow.axaml` L26），播放时出现会**盖住卷面最后一题**；`PaperStack` 底部只留了 26px 留白（`MainView.axaml` L195），媒体条高约 60px，不够。

**改法**
- 方案 A（推荐）：媒体条显示/隐藏时，给 `PaperStack` 底部 padding 动态加/减媒体条高度（订阅 `MediaBar` 的 `IsVisible` 变化，或加事件 `VisibilityChanged`）；
- 方案 B：媒体条改为悬浮（右下角浮动，`ZIndex` 高 + 圆角 + 阴影），不占布局流；
- 方案 C：媒体条常驻底部（不隐藏），卷面区默认给足高度。

**验收**
- [ ] 播放中滚动到最底，最后一题不被播放器遮挡
- [ ] 停止播放后布局回到原样，无跳变

---

## 5. P2 — 硬编码色值收口（U-04）

**现状**：`MainView.axaml.cs` 的 `RenderCard`/`Answer`/`Info`/`Block`/`BrokenImage` 用 `Brush.Parse("#...")` 写死大量色（`#10B981`、`#047857`、`#e6eaf0`、`#F0FDF4` 等，L467-726），与 `App.axaml` 的令牌并存。换主题（蓝/靛/青）时这些**不跟随**，是视觉一致隐患；将来加深色模式时是重灾区。

**改法**
1. 在 `App.axaml` 增补缺失令牌：`AnswerBgBrush`、`AnswerFgBrush`、`AnswerBarBrush`、`CardBorderBrush`、`CardShadow`、`CardTitleInk`、`SubInk`、`BrokenBg/Fg` 等（按现有值命名）；
2. `MainView.axaml.cs` 中把 `Brush.Parse("#...")` 替换为 `AccentTheme.BrushOf("XxxBrush", fallback)`（该 helper 已存在，见 `ToggleAnswers` L324 的用法）；
3. 题型色（`TypeColor` 字典 L457）保留为语义常量，但改走令牌。

**验收**
- [ ] 切到靛/青主题，题卡/答案块/边框色调随之协调
- [ ] grep `Brush.Parse("#` 在 `MainView.axaml.cs` 应为 0（保留个别纯中性灰可白名单）

---

## 6. P2 — 导出反馈去重（U-05）

**现状**：导出成功后**同时**弹 `SimpleDialog`（"要打开文件夹吗？"，`ExportDone` L343-359）和 Toast（"导出好了…"，`MainWindow.OnExport` L441），双重反馈。

**改法**
- 二选一。推荐**保留 Toast**（非模态、不挡操作），`SimpleDialog` 仅在用户点 Toast 上的"打开文件夹"链接时才弹；或 Toast 文案直接带路径，去掉弹窗。

**验收**
- [ ] 导出成功只有一条反馈
- [ ] 仍可直接定位到导出文件

---

## 7. P3 — 可访问性（U-06 / U-07）

**现状**：`RequestedThemeVariant="Light"` 固定（`App.axaml` L4）；按钮多为图标、未设 `AutomationProperties.Name`/`HelpText`；无键盘焦点环强化；音频无文本替代。

**改法（分批做）**
- U-06：加深色/高对比两套刷（`AppBgBrush` 等令牌双主题），顶栏调色板旁加"对比度"切换；焦点态加 2px 品牌色环（`Selector="Button:focus /template/ ..."`）
- U-07：所有图标按钮补 `AutomationProperties.Name`（"导出 HTML"、"播放音频"等）；`SetList` 项补 `ItemContainerTheme` 的 Name；听力区加"显示音频文本"开关（有 `it.Keypoint`/`Translate` 时）
- 音频逐句文本：朗读/看图说话题的 `Models`/`Translate` 已可显示，作为听障替代

**验收**
- [ ] 高对比下文字/图标可辨识
- [ ] 读屏能报出每个图标按钮名称
- [ ] 纯键盘可完成 选卷/切答案/导出/播放 全流程

---

## 8. P3 — 顶栏窄屏 tooltip（U-08）

**现状**：`OnLayoutSize`（`MainView.axaml.cs` L129-141）按宽度把顶栏文字 `TxExport/TxRescan/TxDir/TxAns` 设 `IsVisible=false`，只留图标。`BtnExport` 已有 tooltip，但**图标自明性不一**（如 `settings` 图标代表"目录"）。

**改法**
- 隐藏文字时统一确保对应按钮 `ToolTip.Tip` 完整；`BtnDir` 的 tip 改为"换安装目录（Ctrl+B）"明确语义；`BtnCollapse`/`BtnExpandSide` 补 tip。

**验收**
- [ ] 任意窄宽下 hover 每个顶栏图标都有自明 tooltip

---

## 9. P4 — 文案微调（U-09）

- 窗口副标题 `本地缓存整卷提取（含答案）`（`MainWindow` L293）→ 建议 `本地看卷 · 含答案 · 可导出`，去术语
- 空态步骤 2 文案"安装目录选的是客户端那一层（里面有 resources 或 log 的那一层）"略绕，可补一句示例路径

---

## 10. 落地顺序与回归

**批次建议**
1. 第一批（本迭代，~半天）：U-01、U-02、U-05、U-09 —— 高频、低风险
2. 第二批（下个迭代）：U-03、U-04、U-08
3. 第三批（可访问性专项）：U-06、U-07

**回归清单（改动后必跑）**
- 编译 0 错 0 警（`dotnet build -c Release`）
- 首次启动 → 协议 → 目录 → 看卷 全链路
- 切蓝/靛/青三主题，题卡/答案块不串色
- 播放 MP3/WAV/M4A，进度条可用
- 窄窗（820px）下顶栏图标有 tooltip、不溢出
- 键盘：Tab→列表→↑↓→Home/End→Ctrl+D/E 全程不碰鼠标

---

## 附：现状定位速查

| 项 | 文件 / 行 |
|---|---|
| 播放器时长 | `MediaBar.axaml.cs` L224 `GuessLengthMs`、L104-117 |
| 列表键盘 | `MainView.axaml.cs` L65 `SetList.SelectionChanged`；`MainWindow.axaml.cs` L107 `OnKeyDown` |
| 媒体条布局 | `MainWindow.axaml` L26 `MediaBar`；`MainView.axaml` L195 `PaperStack` |
| 硬编码色 | `MainView.axaml.cs` L457 `TypeColor`、L467-726 `RenderCard`/`Answer`/`Info`/`Block` |
| 导出双反馈 | `MainView.axaml.cs` L343 `ExportDone`；`MainWindow.axaml.cs` L441 |
| 主题/可访问 | `App.axaml` L4 `RequestedThemeVariant`、L36 起 Styles |
| 窄屏隐藏 | `MainView.axaml.cs` L129 `OnLayoutSize` |
| 副标题 | `MainWindow.axaml.cs` L293 |
