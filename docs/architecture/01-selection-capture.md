# 01 · 选词链路（Selection Capture）

> **改取词/钩子/手势/会话管理前先读本文件。**
> 架构总览见 `00-architecture-overview.md`。

---

## 职责一句话

从"用户拖选文字松开鼠标"到"拿到选中文本 + 显示工具条"的完整链路，含全局鼠标钩子、轴式手势判定、UIA 取词、剪贴板回退、并发会话管理。

## 关键文件

| 文件 | 职责 |
|---|---|
| `Platform.Windows/Hooks/LowLevelMouseHook.cs` | WH_MOUSE_LL 全局钩子；原生线程消息泵；始终放行（CallNextHookEx） |
| `Platform.Abstractions/IMouseHook.cs` | 鼠标钩子接口及同文件内的 `MouseEventData` record（坐标/类型/时间戳等） |
| `Core/Selection/ChordDetector.cs` | 左右键同按（chord）判定；触发后等双键释放才重置 |
| `Core/Selection/SystemMetricGestureClassifier.cs` | `IGestureClassifier` 实现：轴式拖拽判定（基于 `ISystemMetrics` 的系统拖拽矩形指标） |
| `Core/Selection/SelectionSessionManager.cs` | 取词会话生命周期；并发安全；75ms 防闪烁；过期会话 generation 守卫 |
| `Platform.Windows/Capture/WindowsSelectionTextCapture.cs` | UIA TextPattern2→TextPattern 取词 + 按进程策略选择剪贴板回退 |
| `Platform.Windows/Capture/Win32ClipboardCapture.cs` | 监听剪贴板序号、注入复制键、校验来源并恢复原剪贴板 |
| `Platform.Windows/Capture/SendInputHelper.cs` | 注入 Ctrl+Insert / Ctrl+C / Warp 的 Ctrl+Shift+C（以及 Ctrl+V）到源应用 |
| `Platform.Windows/Capture/WindowsDefaultCapturePolicies.cs` | 内置终端 / PDF / Warp / 微信 / Zed 的进程匹配策略 |
| `Core/Capture/ProcessCapturePolicyProvider.cs` | 内含接口 `IProcessCapturePolicyProvider` 与实现 `ProcessCapturePolicyProvider`（终端只注入 Ctrl+Insert、Warp Ctrl+Shift+C、微信 Ctrl+C、Zed ownerless；高完整性降级） |
| `App/SelectionRuntime.cs` | 组合根；`OnMouseEvent` 分发（chord 优先 → dismiss → 手势 → 取词） |

## 数据流

```
WH_MOUSE_LL 钩子（原生线程 HookCallback）
  → RaiseMouseEventSafely(MouseEventData)  // 投射成平台无关事件
  → SelectionRuntime.OnMouseEvent（钩子线程）
    ├── 先喂 ChordDetector（chord 优先，触发则 return）
    ├── 工具条可见且点在外部 → DismissCurrentSessionAsync
    └── SelectionGestureClassifier.Process → 若是"选择"手势
        → 进程策略检查 DetectionEnabled
        → SelectionSessionManager.StartOrReplaceSessionAsync
            ├── 立即启动 UIA 取词任务（并发）
            ├── Task.Delay(75ms) 防闪烁
            ├── ShowToolbar（Dispatcher 切 UI 线程）
            ├── 等 UIA 取词完成 → SetCaptureResult（generation 守卫）
            └── 取到的文本写入会话缓存（供工具条可见期间的快捷键动作复用）
```

### 剪贴板回退的进程策略

UIA 没有返回确定文本时，`WindowsSelectionTextCapture` 根据 `SourceProcessId` 解析 `ProcessCapturePolicy`，再由 `Win32ClipboardCapture` 监听剪贴板序号变化并注入该策略允许的复制键。默认链路是 `Ctrl+Insert → Ctrl+C`；传统终端只用 `Ctrl+Insert`。微信（含 `Weixin.exe --type=wxpublic` 和 `WeChatAppEx.exe`）使用单独的 `Ctrl+C`，避免 `Ctrl+Insert` 先消费公众号 WebView 的选区。

#### Warp（REQ-029）

Warp 的 Windows 终端渲染面使用 `Ctrl+Shift+C` 复制选区，内置 `warp.exe` 规则映射到 `SimulatedCopyMode.CtrlShiftCOnly`，并使用 120ms 稳定等待。Warp 的 GPU/WebView 剪贴板在实测中会出现：一次逻辑复制产生多次序号/通知变化、`CF_UNICODETEXT` 可读，但 `GetClipboardOwner()` 返回空窗口，因此无法得到 owner PID。Warp 专用策略把 `historySuppressionCount` 提高到 8，覆盖这些中间写入；还原写入仍单独抑制 1 次。普通应用保留默认 2 次配额。

为兼容这一行为，`ClipboardCaptureInvocation.AllowOwnerlessResult` 在两种显式条件下开启：`CtrlShiftCOnly` 策略（Warp），或 `ProcessCapturePolicy.AllowOwnerlessClipboardResult` 策略开关（Zed，2026-08-15 加入，默认关闭）。ownerless 结果仍需同时满足：

1. 注入前前台窗口的 root HWND 与手势来源一致，且没有用户正在按下的修饰键；
2. 复制键发送成功，剪贴板序号在超时内变化并稳定；
3. 读取文本期间序号没有再次变化，且 owner 仍为空；
4. 读取文本非空后，所有内置策略都按序号保护恢复原剪贴板；工具条 `C` 或用户主动复制才改变系统剪贴板。

`PreserveCapturedClipboard` 保留为可选策略扩展，但 Warp 与微信的内置策略关闭它：划词捕获只临时读取选区，成功或失败都恢复用户原剪贴板；工具条 `C` 的显式复制和用户主动 Ctrl+C 由历史服务正常记录。Warp 的 ownerless 路径在严格恢复序列失配时，只要剪贴板仍是本次捕获文本且没有外部 owner，就在短窗口内重试恢复；文本改变或出现外部 owner 会立即放弃，避免覆盖主动复制。微信公众号的 `wxpublic` 与 `WeChatAppEx` 有时是同一主进程下的兄弟进程，owner 校验除直接后代外还允许双方均为微信宿主且共享祖先进程，禁止泛化为任意兄弟进程。

**Warp 源端配置前置条件（2026-08-06）**：必须在 Warp 中关闭 `terminal.copy_on_select`，即设置
`copy_on_select = false`。Warp 的 schema 默认值为 `true`；开启时，Warp 会在用户仅划词时自行写入剪贴板，
并可能在 BYH 临时捕获完成后继续以 ownerless 写入重复发布选区内容。此时即使 BYH 使用序号守卫、
恢复重试和历史抑制配额，也无法从剪贴板事件本身可靠区分“被动划词”和“主动 Ctrl+C”，因此这不是继续
增加 BYH 重试次数可以解决的问题。关闭该选项后，BYH 的 `Ctrl+Shift+C` 只做临时捕获并恢复原剪贴板，
用户主动 `Ctrl+C` 仍按正常路径进入剪贴板历史；若 Warp 仍出现自动复制，先检查此源端设置，再调整 BYH。

#### Zed（2026-08-15）

Zed 的 GPUI 渲染面**接受注入键盘**（`Ctrl+Insert` / `Ctrl+C` 都能在 3–8ms 内触发复制），但**忽略注入和 PostMessage 的鼠标**——不能替用户做合成选区，只能捕获已有选区。UIA 取词为空且无害（走不到文本）。其剪贴板发布与 Warp 一样没有 owner HWND（`GetClipboardOwner()` 返回空），一次逻辑复制产生 **7 个事务**：`CF_UNICODETEXT` + 两个 “GPUI internal text hash” / “GPUI internal metadata” 自定义格式 + 合成的 `CF_TEXT`/`CF_OEMTEXT`/`CF_LOCALE`。默认 owner 校验在读文本前即拒绝，表现为「Zed 里划词不弹工具栏」。

内置 `zed` 进程规则开启 `AllowOwnerlessClipboardResult` 并设 `HistorySuppressionCount = 8` 覆盖多事务写入；复制键链保持默认 `Ctrl+Insert → Ctrl+C`（Zed 不需要 Warp 的 `Ctrl+Shift+C`）。ownerless 结果走与 Warp 完全相同的四条保护（目标窗口 / 序号稳定 / 读取期间序号不变 / 恢复原剪贴板）。

**已知边界**：Explorer 预览窗格（.txt preview handler）是只读视图——真实 `Ctrl+C` 也不复制、UIA 为空，划词捕获不可达；用 Ocean Eyes 框选 OCR（`Ctrl+Alt+Q`）兜底。Zed 侧同样：键盘焦点在聊天输入框（无选区）时划 agent 面板消息文本也捕获不到。

其他进程和其他复制键仍要求 owner PID 等于手势来源进程，不能通过 ownerless 路径。`Program --probe-process-policy <pid>` 可检查 Warp/微信进程解析到的模式；运行日志的 `CaptureDebug` 类别只记录策略、发送结果、序号、owner 和长度，不记录选中文本正文。

**共享监听不变量（REQ-037）**：剪贴板历史服务与划词捕获共用同一个长生命周期的
`Win32Clipboard`。历史服务保留 legacy 订阅；每次模拟复制由
`IScopedClipboardChangeAccess.SubscribeChangesScoped` 获取可释放的临时订阅，完成后只移除
自己的回调。不要让捕获路径再次调用单订阅的 `SubscribeChanges`，否则会在发送复制键之前
抛出“已有订阅”，异常会被降级为空捕获，表现为 Warp 适配突然失效。

**历史抑制配额不变量（REQ-038）**：捕获在发送模拟复制键前可以向历史服务预留两次
`WM_CLIPBOARDUPDATE` 抑制，但预留必须有明确的回收路径：没有序列变化、检测到外部复制、
或还原竞争失败时立即回滚；检测到稳定变化后先结清注入复制配额，再为
`RestoreOriginalClipboard` 单独预留配额；只有显式配置 `PreserveCapturedClipboard=true` 时才跳过
目标写入的抑制。恢复原剪贴板时只预留一个通知配额；否则固定预留两个会在正常单通知
应用里把一个配额留给下一次真实复制，导致用户主动复制的内容不进入剪贴板历史。

## 关键方法/类

- `LowLevelMouseHook.HookCallback` — **绝不在回调里碰 UI**；只投射事件后立即 CallNextHookEx。
- `ChordDetector.OnMouseEvent` — down 事件 TryFire（双键在 600ms 内）；up 事件重置 `_bothDown`。
- `SelectionSessionManager.SessionCoreAsync` — 取词 + 防闪烁并发；每次 UI 写入前 `IsCurrent(session)` 守卫防旧会话复活。
- `SelectionRuntime.OnMouseEvent` — **chord 优先于 dismiss**（chord 触发时 return，不走 dismiss 逻辑）。

## 不变量 / 踩坑

- **钩子始终放行**：CallNextHookEx 永远调用，否则源应用右键菜单失效。
- **取词立即启动**，不等 75ms（防闪烁延迟与取词并发）。
- **generation 守卫**：每次 UI 写入检查 session id；热切换/新会话后旧 chunk 被丢弃。
- **chord up 事件必须到达检测器**才能重置——UI 线程卡死会影响 chord 状态复位；左右键 chord 默认关闭（`ocean-eyes.json` 的 `MouseChordEnabled`），开启后与全局快捷键走同一个 `OnOceanEyesTriggered`。
- 工具条动作快捷键的回退文本来自 `GetLastCapturedText`；若当前会话没取到词，会回退读取剪贴板文本——因此 `OnToolbarKeyPressed` 只在 `_toolbarVisible == true` 时分发 A–Z 动作键，避免不可见时误触翻译。

## 改动检查清单

- [ ] 改钩子：确认仍 CallNextHookEx；确认不在回调碰 UI。
- [ ] 改手势判定：轴式（矩形），不用欧氏距离。
- [ ] 改会话管理：每次 UI 写入前 generation 守卫；过期会话不复活。
- [ ] 改取词：UIA 失败有剪贴板回退；高完整性进程安全降级。
- [ ] 改进程兼容策略：新增 ownerless 例外必须绑定明确进程策略，并保留序号 / 目标窗口 / 恢复保护。

---

## R24 / R40+ Ocean Eyes 视觉框选（现役链路：全局快捷键直达画框 + 懒 OCR）

> 视觉 OCR 从划词路径**完全移除**（划词只走 UIA → 剪贴板回退，空文本不出工具条）。
> **R40 起 `QuickToolsWindow` 面板已删除**：`Ctrl+Alt+Q`（及可选 chord）不再弹中转面板，而是直接进入全屏 `RegionSelectOverlay`。
> **R41 起懒 OCR**：框选确认后**不会自动调 OCR**，先在选区右上角弹出签名工具条，等用户按下动作键才跑一次 OCR。

### 划词路径（纯文本）
```
UIA(TextPattern→选区→DocumentRange→Value) → 剪贴板(Ctrl+Insert/Ctrl+C 或进程策略 Ctrl+Shift+C / Ctrl+C)
有文本 → 出 ToolbarWindow（快路径）
无文本 → 不显示（无自动 OCR）
```

### Ocean Eyes 现役流程（`App.axaml.cs` + `SelectionRuntime.cs`）
```
触发：全局热键 Ctrl+Alt+Q（默认，可配）或可选左右键 chord
  → App.OnOceanEyesTriggered：overlay 已可见则 Cancel()（toggle），否则 EnterOceanEyesAt(x,y)
  → EnterOceanEyesAt：用 zero-interval DispatcherTimer 延后一帧再开 RegionSelectOverlay
     （先让前一个浮层从合成器消失，避免 UIA ElementFromPoint 命中 BYH 自己）
     ├─ overlay 框选辅助开关：ocean-eyes-capture.json 的 uiaAssistEnabled（设置→常规页 OceanEyesUiaAssistToggle，默认开）
     │   开启且前台非 BYH 自身时：EnableLiveTracking 实时 UIA 框跟随光标；用户一按下画/移/调即 _userTouchedRect 锁存停跟
     └─ 框选操作：空白拖拽=画框 / 拖框内=移动 / 拖 8 手柄=调整 / Enter 或双击=确认 / Esc=取消 / 确认后右键=重画(Redraw)
  确认 → App.OnRegionSelected(x,y,w,h)（物理像素；CAS _oceanEyesCaptureInProgress 防重入）
       → RunOceanEyesCaptureAsync：
         1) _regionOverlay.HideForCapture()：Win32 SetWindowPos 同步把 overlay 移到屏幕外（不能用 Hide()，见 02 踩坑）
         2) await WaitForCompositorSettleAsync()（3 次 Background yield + 150ms）
         3) ScreenRegionCapture.CaptureAsPngAndBgra(x,y,w,h) 拿干净 PNG + 原始 BGRA（BGRA 供标注烧录，绕开 CopyPixels stride bug）
         4) _regionOverlay.RestoreAfterCapture() 恢复锁定态选框
       → SelectionRuntime.ShowToolbarForOceanEyes(...)：
         - 缓存 _oceanEyesPng / _oceanEyesBgra / _oceanEyesRect，重置保存门 _oceanEyesSaveRequested=0 与 OCR 缓存
         - ToolbarWindow 进 OceanEyes 签名模式（隐藏常规按钮，显示 "未识别 · 按 F/J/Z/R/C/G 开始"），ClampAnchor 放选区右上角（NOACTIVATE）
         - 开启低层键盘钩子的工具条键分发，【不启动 OCR】
```

#### 签名工具条下的按键（`OnToolbarKeyPressed`，仅 `_oceanEyesActive` 时生效）

| 按键 | 作用 | 是否触发懒 OCR |
|---|---|---|
| `Enter` | `RequestOceanEyesSave()`：按常规页设置决定是否存盘（`autoSaveEnabled`）和是否复制图片到剪贴板（`copyToClipboardEnabled`），随后结束会话 | 否 |
| `T` | 把当前 PNG 贴成桌面置顶贴图（`PinnedScreenshotWindow`），随后结束会话；贴图用**双击或右键**关闭（R97 起 Esc 不关贴图） | 否 |
| `P` | 开关取色放大镜（`ColorPickerLoupe`） | 否 |
| `A` | 进入/退出标注模式；标注内 `0`–`5` 切工具（序号/矩形/椭圆/箭头/画笔/高亮），`Ctrl+Z` 撤销，`Esc` 只退出标注模式 | 否 |
| `G` | 打开截图相册（`GalleryWindow`），不关当前 Ocean Eyes 会话 | 否 |
| `F` / `Z` / `J` | 默认模板快捷键：翻译（Fānyì）/ 总结（Zǒngjié）/ 解释（Jiěshì）；**用户可在设置里改绑其他字母或改到其他模板** | **是** |
| `R` / `C` / `S` | 内置回退：Prompt 输入 / 复制文字 / 朗读（仅在无模板占用该键时生效） | **是**（`S` 同理） |
| 其他自定义模板 `Shortcut` 字母 | 执行对应自定义提示词 | **是** |
| `Esc` | 退出整个 Ocean Eyes 会话并清缓存（先退标注，再退会话）；按住修饰键的组合键（如 `Ctrl+C`）一律放行给源应用 | 否 |

**懒 OCR 执行**（`EnsureOceanEyesOcrAsync`，每个选区最多跑一次 `Task` 并缓存结果）：
- 首次动作键被吞掉记下 `pendingKey`，后台跑 `CaptureAndRecognizeRegionAsync(rect)`（`vision.json` 的 `enabled` 为 false 直接返回 null）：
  - 默认 `uiaPrefillEnabled=false`：直接 `OpenAiCompatibleVisionOcrClient` 走多模态 OCR。
  - 若 `vision.json` 的 `uiaPrefillEnabled=true`（设置→视觉页 `VisionUiaPrefillToggle`）：先 UIA `GetTextsInRegion` 扫框内文字，非空直接返回（更快），为空再回退模型 OCR。
- 成功后 `FeedOceanEyesCapture` 在 UI 线程调 `ToolbarWindow.SetCaptureResult`（恢复常规按钮）+ `SeedLastCapturedText`，再 `DispatchToolbarActionKey(pendingKey)` 重新执行原按键动作；期间用户按 Esc 取消了会话则丢弃结果。
- OCR 失败：签名工具条状态改为「识别失败」，用户可 Esc 或右键重画；不抛异常崩后台。

**Enter 保存可靠性（REQ-040，2026-08-07）**：确认选区后 `RegionSelectOverlay` 会继续保持焦点，
而工具条是 no-activate 窗口；在焦点/激活切换瞬间，Enter 可能绕过持久低级键盘钩，直接送到
overlay。overlay 的 `ConfirmedEnterPressed` 现在作为本地兜底，和全局钩子共同调用
`SelectionRuntime.RequestOceanEyesSave()`。该入口用原子 gate（`_oceanEyesSaveRequested`）保证一次
Enter 只保存一次，不会重新进入截图流程或覆盖缓存 PNG。自动保存文件使用毫秒时间戳，并以
`FileMode.CreateNew` + 序号后缀分配唯一名称，避免同秒重复 Enter 或旧文件造成碰撞。

**配置口径**：源码/新建配置默认仍是 `Qwen/Qwen3.5-4B` + `disableThinking=true`；2026-07-24 针对 SiliconFlow 视觉通道的真机稳定性对比后，当前用户运行配置已切到 `nex-agi/Nex-N2-Pro`。接手时应同时检查 `VisionCaptureSettings.Default` 和 `%LOCALAPPDATA%\BYH\vision.json`，不要把源码默认值当成用户当前值。`deepseek-ai/DeepSeek-OCR` 因桌面截图幻觉已弃。

### 关键文件
- `WindowsUiAutomationBackend.cs` — 轨道 A 三趟 + `GetElementBoundsAt`（UIA 预填，opt-in）+ 🆕 `GetTextsInRegion`（框内文字 BFS 扫描，opt-in）+ `FindSmallestContainingAncestor`（走祖先找最小容器）
- `ScreenRegionCapture.cs` — Win32 `BitBlt` → 手写 PNG → base64（复用，不变）
- `OpenAiCompatibleVisionOcrClient.cs` — 多模态 OCR + `CleanOcrText`（去 `<think>`）+ `RecognizeRawAsync`（诊断用原始 body）+ 🆕 `disableThinking` 参数（按需发 `enable_thinking:false`）
- `RegionSelectOverlay.axaml(.cs)` — 全屏遮罩 + 8 手柄调整 + 拖拽画框 + `EnableLiveTracking`/`TryLiveTrack`（节流 UIA 跟踪）+ `MarkInvisibleToUia`（设 `UIA_WindowVisibilityOverridden=2` prop）+ `HideForCapture`/`RestoreAfterCapture` + `ConfirmedEnterPressed`
- `SelectionRuntime.cs` — `GetInitialRegionAt`（UIA 框选辅助）+ `ShowToolbarForOceanEyes` / `EnsureOceanEyesOcrAsync` / `FeedOceanEyesCapture` / `RequestOceanEyesSave` + `CaptureAndRecognizeRegionAsync`（UIA tier opt-in → 模型 OCR 默认，两阶段）
- `ToolbarWindow.axaml(.cs)` — 承载划词按钮栏与 Ocean Eyes 签名模式（`SetOceanEyesSignatureMode` / `SetDiagnosticStatus`），不再有独立面板窗口
- `App.axaml.cs` — overlay 构造 + `OnOceanEyesTriggered` / `EnterOceanEyesAt`（按 `UiaAssistEnabled` 接 live tracker）/ `OnRegionSelected` / `RunOceanEyesCaptureAsync` + `WaitForCompositorSettleAsync`（3 次 Background yield + 150ms）
- `Program.cs` — `--probe-ocr-raw`（原始 body 诊断）+ 🆕 `--probe-uia-region`（UIA 框内扫描诊断）+ `--probe-bounds`/`--probe-save-region`/`--probe-vision`
- `SelectionSessionManager.SessionCoreAsync` — **删除** phase 2（划词不再 OCR）；`ISelectionSessionView.ShowVisionPending` 已清
- `vision.json` / `VisionCaptureStore.cs` / `VisionCaptureSettings.cs` — 视觉设置（enabled/providerId/model/ocrPrompt/uiaPrefillEnabled/disableThinking）；源码默认 SiliconFlow + Qwen3.5-4B + 关思考，用户实际值以 `%LOCALAPPDATA%\BYH\vision.json` 为准
- 设置页两张卡分工：常规（General）页 Ocean Eyes 卡管热键与 `OceanEyesUiaAssistToggle`（框选时的 UIA 实时跟框）与截图保存路径/自动保存/复制剪贴板；视觉（Vision）页管 OCR Provider/模型/提示词与 `VisionUiaPrefillToggle`（OCR 前先用 UIA 扫框内文字层）

### 不变量 / 踩坑
- **配置全在 UI**：设置 → **动作（Actions）** 页 "Add Provider / 添加 Provider" → 选预设或自定义（生成 `secret://provider/{id}`）→ 填密钥保存；再到 **视觉（Vision）** 页选该 Provider 与实际可用的多模态模型。
- **OCR Provider 必须和模型匹配**：不要只看 `/models` 列表；要用 BYH 真实 image_url 请求验证视觉通道。当前用户配置为 SiliconFlow + `nex-agi/Nex-N2-Pro`。
- **DeepSeek-OCR 已弃**（第十二批）：`deepseek-ai/DeepSeek-OCR` 在桌面截图上严重幻觉（输出完全不相关内容如百度贴吧、菜谱）。Qwen3.5-4B 是随后的源码默认；后续因平台视觉通道时好时坏，用户运行配置又切到 Nex-N2-Pro。
- **`enable_thinking:false` 按模型开关发送**：`OpenAiCompatibleVisionOcrClient.BuildRequestBody` 在 `VisionCaptureSettings.DisableThinking = true`（默认 true）时写 `enable_thinking: false`（SiliconFlow/Qwen 约定，避免多秒 `reasoning_content` 拖慢响应）；`DisableThinking = false` 则不写。纯 OCR 专用模型（DeepSeek-OCR、PaddleOCR-VL 等）会拒绝未知参数报 HTTP 400（SiliconFlow code 20015）——这类模型必须把思考开关关掉（`disableThinking=false`），且不发 `"thinking"` 字段。
- **PNG chunk 顺序**：`WriteChunk` 按 spec `[length][type][data][CRC]`（曾写反导致全失败）。
- **坐标缩放方向别反**：`RegionSelectOverlay` 内部选框是逻辑坐标，确认换算成截图区域要乘 `RenderScaling` 得物理像素；而钩子回调/热键回调传进来的光标坐标本来就是物理像素，不能再乘。
- **overlay 单屏**：先覆盖主屏 WorkingArea；多屏拖拽以后处理。
- **UIA 自动框查询时机**（踩坑，曾导致"没有预填框"）：`GetInitialRegionAt(x,y)` → `ElementFromPoint` **必须在其它 BYH 浮层从合成器消失之后**查。Avalonia `Hide()` 只翻 `IsVisible=false`，下一帧才从合成图里拿掉；同 tick 查 UIA 会命中 BYH 自己的浮层返 null。现役 `EnterOceanEyesAt` 已用一个 zero-interval `DispatcherTimer` 延后一帧再查 UIA + 显示 overlay（R40 后面板已删，这条延后规则保留用于防其他浮层遮挡）。
- **截图捕获竞态**（踩坑，曾导致"OCR 文字全乱"）：`BitBlt` 读的是**当前合成后的屏幕**。遮罩 + 手柄 + 尺寸徽章 + 提示文字若还在屏幕上就会混进截图（`--probe-vision` 不经过 overlay，所以机器侧探针正常、真机乱码）。现役修法：先 `HideForCapture()`（Win32 `SetWindowPos` 同步移出屏幕，不用异步生效的 `Hide()`）+ `WaitForCompositorSettleAsync()`（3 次 Background yield + 150ms），截图后 `RestoreAfterCapture()`；且签名工具条是在截图完成后才弹出的，不会把自己拍进选区。
- **COM apartment 冲突**（踩坑，最深层根因）：`WindowsUiAutomationBackend.EnsureInitialized()` 调 `CoInitializeEx(0, COINIT_MULTITHREADED)`，但 Avalonia UI 线程是 STA（`[STAThread]`），返回 `RPC_E_CHANGED_MODE` → `_automation` 从未创建 → UIA 后端整条路径静默失败。phase-1 能工作是因为它跑在专用 MTA worker 线程（`UiAutomationWorker._thread.SetApartmentState(MTA)`）。修法：`GetElementBoundsAt` 通过专用 MTA worker 线程（`_boundsThread` + `BlockingCollection<Action>`）分发，`EnsureBoundsThread()` lazy 启动，`Dispose()` 时 `CompleteAdding()` 退出。
- **vtable 槽位错误**（踩坑，曾导致"自动框位置全错"）：`get_CurrentBoundingRectangle` 原用 slot 89（远超 vtable 末尾 → 调垃圾内存返 S_OK 但数据乱）。按头文件数出 slot 42 也返垃圾（off-by-one）。**暴力扫描 slot 38-55** 确认正确槽位是 **43**。教训：不要信手数 vtable，用暴力扫描验证。
- COM vtable 槽位全部从 `UIAutomationClient.h` 逐个数出（GetRootElement=5/ElementFromPoint=7/GetFocusedElement=8/CreateTreeWalker=14/GetCurrentPatternAs=14/get_CurrentProcessId=20/**get_CurrentBoundingRectangle=43**（非 89/42——经暴力扫描确认）/GetSelection=5/get_DocumentRange=7/GetText=12/SetValue+get_CurrentValue=4）。
- **预填框实时跟随必须"用户一碰就停"**（第十一批踩坑）：UIA 自动框若只在触发时查一次，框就钉死；若改成 MouseMove 持续跟踪但不停止，用户开始画框时会出现"我画，模型也在挪"的拉锯。修法：`RegionSelectOverlay.EnableLiveTracking` 接 tracker；`OnCanvasPointerMoved` 在 `_mode == None` 时调 `TryLiveTrack`（40ms 节流），PointerPressed 在画/移/调三处都 latch `_userTouchedRect = true`。**永远让手动编辑赢**。⚠️ 第十二批：整个 UIA 预填框默认关闭（`UiaPrefillEnabled=false`），因为手动画框更精确。
- **UIA 让 overlay 不可见的正确方法**（第十二批踩坑，⚠️ 关键）：`ElementFromPoint` 默认返 overlay 自己（全屏 Topmost）。三种尝试：
  - ❌ `SW_HIDE/SW_SHOW`（RunHidden）：能用但闪烁
  - ❌ `WS_EX_TRANSPARENT + WS_EX_LAYERED`：点击穿透，UI 卡死（Avalonia 用 `WS_EX_NOREDIRECTIONBITMAP` 不是 LAYERED，单独 TRANSPARENT 是 no-op，两个一起才生效但破坏事件路由）
  - ✅ `UIA_WindowVisibilityOverridden=2` prop（`MarkInvisibleToUia`）：让 UIA 跳过 overlay，不闪不卡。但只返大框不深入细节（教训 2）。
- **画框场景 UIA 不可靠，默认走 OCR**（第十二批最重要教训）：UIA 的"框内即所得"在很多软件里不成立——UIA 树结构和视觉框不一致，祖先容器远大于画框，扫到框外内容。用户报"UIA 把软件其他部分放到剪贴板"。**结论**：画框默认必须走 OCR（框内即所得），UIA 改为可选开关。历史过程见 `docs/BACKLOG-roadmap.md` 的 R24 记录。
- **OCR 多余文字优先怀疑模型**：DeepSeek-OCR 在桌面截图上**严重幻觉**；Qwen3.5-4B 曾解决输出污染，但后来又暴露 SiliconFlow 视觉通道稳定性问题。`OpenAiCompatibleVisionOcrClient.CleanOcrText` 移除 `<think>` 块；`--probe-ocr-raw <x y w h>` 探针打印原始 SSE body。诊断时先看原始 body，再用真实请求对比候选模型，不只依赖模型列表或二手搜索。

### REQ-036（`main` 未实现，原型在本地未推送分支）

下一步是在不删除本节 OCR 链路的前提下，增加“选区截图 → 直接翻译/解释/总结”的多模态动作。同一 Provider/Model/Secret 可按输入类型复用，但普通划词仍发纯文本；截图直达失败时保留“OCR → 文本动作”回退。详见 `10-multimodal-actions.md` 与本地分支 `feat/REQ-036-screenshot-direct-translate`（reqbase 已暂时停用，旧任务编号 TASK-053–055 仅作历史参考）。
- **Qwen3.x 必须关思考**（第十二批踩坑）：混合推理模型开思考 9-14s，关思考 <1s。但纯 OCR 模型不认 `enable_thinking` 会报 HTTP 400。做成 per-model 可配开关（`VisionCaptureSettings.DisableThinking`）。
- **截图捕获延迟加大**（第十一批调整）：`WaitForCompositorSettleAsync` 从 2 帧 + 80ms 加到 **3 帧 + 150ms**，覆盖慢驱动 / 后台 tab throttling / BitBlt round-trip。遮罩没消失干净 → OCR 拿到脏屏 → 乱码。
