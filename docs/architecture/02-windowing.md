# 02 · 窗口系统（Windowing）

> **改工具条/面板/弹窗的显示、定位、失焦、拖拽、全局快捷键或 chord 触发前先读本文件。**

---

## 职责一句话

管理常驻窗口、全屏框选遮罩与按需对话框/贴图的创建、定位、焦点行为与生命周期；核心契约有两条：
1. **`ToolbarWindow` 永不抢焦点**（`WS_EX_NOACTIVATE`），保住源应用选中高亮。
2. **各弹窗按各自策略处理 `Deactivated` 与 `Esc`**，不能一刀切「失焦即关」或「永不隐藏」。

> **历史提醒**：`QuickToolsWindow` 面板在 **R40 已退役删除**（`App.axaml.cs` 里只剩注释与旧文件名迁移引用）。`Ctrl+Alt+Q` 和可选左右键 chord 现在直接进入全屏 `RegionSelectOverlay`，不再弹任何中转面板。仓库其他旧文档若再出现 `QuickToolsWindow.ShowAt` / `QuickTools grace window`，均为历史残留。

## 关键文件

| 文件 | 职责 |
|---|---|
| `Platform.Windows/Windowing/NoActivateWindowHost.cs` | `ToolbarWindow` 的 Win32 宿主封装；`WS_EX_NOACTIVATE` 显示（`ShowAtNoActivate(x,y)` 带光标偏移；`ShowAtNoActivatePoint(left,top)` 直接按物理像素左上角摆位）、`Hide()` |
| `UI/Views/ToolbarWindow.axaml(.cs)` | 选词工具条（`AcrylicBlur` + `FloatingSurface`）；划词模式按钮：翻译/解释/总结/Prompt/复制/朗读 + `More` 展开自定义功能；`SetOceanEyesSignatureMode()` 切 Ocean Eyes 签名态；`ClampAnchor` 计算不越界锚点 |
| `UI/Views/RegionSelectOverlay.axaml(.cs)` | 全屏框选遮罩；暖棕遮罩 + 8 手柄调整 + 拖拽/移动/确认；可选 UIA 实时框选辅助（`EnableLiveTracking`）；`ConfirmedEnterPressed` 兜底保存；`HideForCapture()`/`RestoreAfterCapture()` |
| `UI/Views/ResultWindow.axaml(.cs)` | 流式结果窗口；`SourceTextBox` 可编辑 + Retry 重跑 + C 复制关闭（源框未聚焦时）；自带 400ms 防误隐藏 grace |
| `UI/Views/PromptWindow.axaml(.cs)` | 任意指令输入框；Topmost；关窗转隐藏复用 |
| `UI/Views/PromptTemplateEditWindow.axaml(.cs)` | 新建/编辑提示词模板（按需 `Show(owner)`） |
| `UI/Views/OcrTextWindow.axaml(.cs)` | OCR 文本弹窗；可编辑 TextBox + C 复制关闭（焦点门控）+ Esc；关窗转隐藏复用 |
| `UI/Views/SettingsWindow.axaml(.cs)` | 设置中心，默认 `1320×840`、最小 `1240×720`；8 个导航页（见下） |
| `UI/Views/SpotlightWindow.axaml(.cs)` | 启动器搜索面板（默认 `560×480`、CenterScreen、AcrylicBlur）；`Deactivated` 立即 `Hide()` |
| `UI/Views/ClipboardHistoryWindow.axaml(.cs)` | 剪贴板历史（尺寸由设置持久化，默认由 `ClipboardHistorySettings` 给）；`Deactivated` 取消长按、退出多选、`Hide()` 并释放行模型/位图缓存 |
| `UI/Views/GalleryWindow.axaml(.cs)` | 截图相册（按需创建，`SelectionRuntime` 持有引用；单击选中/双击大图/`Delete` 二次确认批量删） |
| `UI/Views/PinnedScreenshotWindow.axaml(.cs)` | 桌面贴图（`Topmost="True"`，可多开；双击或右键菜单关闭；**R97 起 Esc 不关贴图**，避免全局钩子吞掉用户其他程序的 Esc） |
| `UI/Views/LauncherEntryEditWindow` / `InstalledAppsScanDialog` / `ParameterInputDialog` / `ColorPickerLoupe` | 启动器编辑弹窗 / 扫描已装应用对话框 / `{prompt:…}` 参数输入框 / 取色放大镜（均按需创建） |
| `UI/Themes/IvoryJade.axaml` | 全部窗口共享主题；详见 `08-theme-system.md` |
| `App/App.axaml.cs` | 常驻窗口与 `_regionOverlay` 实例化 + 事件接线 + TrayIcon + 重启；按需窗口由其触发点创建 |

## 窗口焦点与关闭行为

| 窗口 | 抢焦点？ | 显示方式 | 失焦 / 关闭行为 |
|---|---|---|---|
| `ToolbarWindow` | **否**（NOACTIVATE） | `NoActivateWindowHost.ShowAtNoActivate(Point)` | 窗口自身无 `Deactivated` 隐藏；由 `SelectionRuntime` 处理（点外部、Esc、或用户在源应用开始打字/编辑/导航时隐藏工具条并放行按键） |
| `ResultWindow` | **是**：`Topmost=true` + `Activate()`，焦点放到 `CopySourceButton`（**不是** `SourceTextBox`，避免误打字覆盖原文） | `Show()`（未可见时）+ `Activate()` | 400ms grace 结束后，非 `IsBusy`（非加载/流式中）时 `Deactivated` → 自动隐藏 |
| `RegionSelectOverlay` | Topmost 全屏（框选期） | 覆盖主屏 `WorkingArea` 显示 | 未确认时 Esc / 再按一次触发键取消；确认后进入锁定态保留在屏幕上（截图瞬间临时移出屏幕），会话结束统一收起 |
| `PromptWindow` / `OcrTextWindow` / `SettingsWindow` | 正常激活（Settings 由托盘 `ShowAndActivate` 恢复） | `Show()` / `Activate()` | 无 `Deactivated` 隐藏；`Closing` 拦截转为 `Hide()` 复用（关闭逻辑各自在 code-behind 处理） |
| `PromptTemplateEditWindow` / `LauncherEntryEditWindow` / `ParameterInputDialog` | Topmost 模态/带 owner 显示 | `Show(owner)` / `ShowDialog` 类用法 | 用户关闭即销毁（按需新建，不走单实例复用） |
| `SpotlightWindow` | Topmost | `Show()`，`Opened` 里聚焦 `SearchInput` | `Deactivated` → 立即 `Hide()`；`Esc` → `Hide()` |
| `ClipboardHistoryWindow` | Topmost | `Show()` + 刷新列表 | `Deactivated` → 取消长按、`ExitMultiSelectMode()`、`Hide()`、清行缓存；`Esc` 分层（先关 Popup → 退多选 → 收展开行 → 隐藏窗口） |

## 坐标与 DPI 不变量

- **Win32 / 屏幕物理像素来源直接用，绝不乘 `RenderScaling`**：
  - `LowLevelMouseHook` 坐标、`RegionSelectOverlay` 确认回调传入的 `(x, y, w, h)` 均已是物理像素。
  - `ToolbarWindow.ClampAnchor(anchorX, anchorY)` 返回物理像素 `PixelPoint`，交给 `_windowHost.ShowAtNoActivatePoint(topLeft.X, topLeft.Y)`。
- **Avalonia 逻辑坐标转屏幕物理像素要乘 `RenderScaling`**：
  - `RegionSelectOverlay` 内部画布选框是逻辑坐标（DIP），确认时乘 `RenderScaling` 转成物理像素截图区域（方向别搞反）。
- **工具条防越界**：默认放锚点右下偏移处，超出屏幕工作区右/下边缘则翻转到对侧，再钳制到 `WorkingArea` 内，避开任务栏。

## Ocean Eyes 截图瞬间的遮罩隐藏（重要踩坑，勿改回 `Hide()`）

确认选区后 overlay 进入锁定态（用户仍看得到选框），但 `BitBlt` 截图不能把遮罩/手柄/提示文字拍进去：

1. **不能用 `overlay.Hide()` 去抢这一帧**：Avalonia 的 `IsVisible=false` 经 DirectComposition 异步提交，部分驱动上 `BitBlt` 时遮罩仍在合成图里（实测顶部提示文字混进截图导致 OCR 乱码）。
2. **现役做法**：`RegionSelectOverlay.HideForCapture()` 用 Win32 **`SetWindowPos` 同步把窗口移到屏幕外**，`await WaitForCompositorSettleAsync()`（3 次 `DispatcherPriority.Background` 泵帧 + `Task.Delay(150)`）排空 DWM 队列后截图，再 `RestoreAfterCapture()` 恢复锁定选框。
3. `OnRegionSelected` 外层有 `_oceanEyesCaptureInProgress` CAS 门，防止 settle 等待期间二次确认/热键重入并发截图覆盖 `_oceanEyesPng` / `_oceanEyesBgra`。

## `ResultWindow` 的 400ms grace window（真实现役机制）

老文档把 grace window 写在 `QuickToolsWindow` 上；**现在代码里的 grace window 属于 `ResultWindow`**：

- **要解决的问题**：`Show()` + `Activate()` 切换焦点时，Windows 会补发一次短暂的 `Deactivated`（前一个窗口回收焦点），若立即隐藏就会出现「第一次触发窗口闪一下不见」。
- **实现**（`ResultWindow.axaml.cs`）：
  - 单一字段 `_armTimer`（`DispatcherTimer`，400ms）+ `volatile bool _autoCloseArmed`；`ShowAndActivate` 先 `_autoCloseArmed = false`，再重启同一个 timer（先 `Stop()` 再 `Start()`，防快速连弹多个 timer），到点置 `true` 并自停；`Hide`/`Closing` 停掉 timer。
  - `Deactivated` 里两道门：`IsBusy`（加载或流式输出中）直接 return；`!_autoCloseArmed`（grace 期内）直接 return；其余才 `Hide()` 并触发 `CloseRequested`。
  - **不在 grace 里调 `Activate()` 抢焦点**（会跟源应用/菜单互相抢焦点导致重入）。

## 设置页结构与跳转（8 页）

`SettingsWindow.axaml.cs` 的 `SettingsPage` 枚举与 `ShowSettingsPage(page)` 一一对应（左侧 `Nav` 按钮同步 `SetNavigationState`）：

| `SettingsPage` | 左侧按钮 | 内容分区 StackPanel |
|---|---|---|
| `Dashboard` | `DashboardNavButton` | `DashboardSection`（总览 + 右侧手机式状态卡） |
| `General` | `GeneralNavButton` | `GeneralSection`（语言、显示名、Ocean Eyes 热键/鼠标和弦、Ocean Eyes 截图保存与 `OceanEyesUiaAssistToggle`） |
| `Functions` | `FunctionsNavButton` | `FunctionsSection`（**LLM Provider CRUD：`EditFormBorder`** + 提示词列表 `PromptTemplatesCard`） |
| `Vision` | `VisionNavButton` | `VisionSection`（OCR Provider/模型/Prompt/策略/思考开关/`VisionUiaPrefillToggle`） |
| `Tts` | `TtsNavButton` | `TtsSection`（MiniMax TTS 配置） |
| `PowerMonitor` | `PowerMonitorNavButton` | `PowerMonitorSection`（LHM 轮询与告警、`LhmExePath`、启动 LHM） |
| `Launcher` | `LauncherNavButton` | `LauncherSection`（启动项 CRUD + Spotlight 快捷键卡 `SpotlightKeyboardShortcutToggle`） |
| `ClipboardHistory` | `ClipboardHistoryNavButton` | `ClipboardHistorySection` |

- 代码跳转必须用 `ShowSettingsPage(...)` 切对页：
  - `SelectProviderForEditing()` 切到 **`SettingsPage.Functions`（动作页）**（不是已不存在的「翻译服务页」）。
  - 跳提示词编辑（`ShowAndScrollToPromptTemplates()`）同样切 `Functions`（`PromptTemplatesCard` 在此页）。
- 新增 `SettingsPage` 枚举值时，`ShowSettingsPage` 的 `IsVisible` 映射、`SetNavigationState` 和标题 switch 三处都要加分支——漏 switch 分支会落 `_ => throw new ArgumentOutOfRangeException` 直接闪退（REQ-041 事故，NativeAOT 未处理异常直接结束进程）。

## 键盘焦点与 Clipboard 弹窗铁律

- **Clipboard 窗口的键盘焦点锚点**：多选会禁用 `SearchInput`，行 `Border` 不可获焦。若右键菜单/弹窗关闭后焦点留在已脱离视觉树的菜单上，所有后续按键（`Esc`/`Ctrl+T`/`Ctrl+A`）都会丢失。因此：
  - 所有 `ContextMenu` / `Popup` 必须走 `CreateContextMenu()` / `OpenPopup()` 打开（或遵守同等 `Closed` 回调）。
  - 弹窗全关且窗口可见时，焦点统一拉回 0×0 不可见锚点 `KeyFocusSink`；弹窗卡片已接隧道 `Esc` 关闭。
- **裸 `Delete` 键**：`SearchInput` 聚焦时也要支持 `Delete` 删条目，删除处理走 `SearchInput` 上的 tunnel 订阅（`HandleDeleteKey` 共享实现），不要被文本框字符删除吞掉。

## 通用不变量

- **`ToolbarWindow` 永不 `SetForegroundWindow` / `Activate()`**——一律走 `NoActivateWindowHost`。
- **`DataTemplate` 绑定类型必须 `public top-level`**（NativeAOT 编译绑定要求；如 `PromptFunctionRow`、`ProviderOption`）。
- **常驻窗口关窗即隐藏复用**：`Closing` 里 `e.Cancel = true; Hide();`（退出程序走统一 `PrepareForShutdown` / `_allowClose` 路径）；按需编辑对话框用完即弃。
- **配色只消费 `IvoryJade.axaml` 的 `DynamicResource` 和语义 `Classes`**，不在 code-behind 构造品牌色（运行时状态用 `FeedbackSuccess` 等 class 切换）。

## 改动检查清单

- [ ] 改定位：区分物理像素（不乘缩放）与逻辑像素（乘缩放）；`ToolbarWindow` 用 `ClampAnchor` 防越界。
- [ ] 改 `ToolbarWindow`：保持 NOACTIVATE；保持工具栏动作键只在工具条可见时分发。
- [ ] 改 `ResultWindow`：保持 400ms `_armTimer` 单实例复用；`IsBusy` 时不因失焦关闭。
- [ ] 改截图：overlay 截图前用 `HideForCapture()`（Win32 移出屏）+ `WaitForCompositorSettleAsync()`，不要退回 `Hide()`。
- [ ] 改设置页：新增 `SettingsPage` 同步补齐 `ShowSettingsPage` 的三处映射；窗口默认 `1320×840` / 最小 `1240×720`。
