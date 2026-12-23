# BYH 架构总览

> **这是改任何模块前的第一站。** 本文件给出全局架构图、模块速查表、"改 X 先看 Y"的导航。
> 各模块详细文档在同目录的 `01-` ~ `11-` 文件里（另有 `04-theme-system.md` 主题架构提案）。

---

## 一句话定义

`BYH`（By Your Hand）= Windows NativeAOT 选词翻译 + AI 动作工具。选中文字 → 不抢焦点的工具条/面板 → 翻译/总结/解释/自定义功能。多厂商 Provider（DeepSeek/OpenAI 兼容），DPAPI 密钥加密，全局可编辑提示词预设。

---

## 项目分层（7 个项目）

```
SelectionAssistant.App              ← 组合根 + 生命周期 + 常驻窗口/托盘/热键接线
  ├── SelectionAssistant.UI          ← Avalonia 窗口与视图（无业务逻辑）
  ├── SelectionAssistant.Core         ← 领域模型 + 选词会话 + 翻译契约（纯逻辑，无 Win32）
  ├── SelectionAssistant.Infrastructure ← 持久化（JSON 配置/密钥/原子写）
  ├── SelectionAssistant.Providers    ← OpenAI 兼容流式 Provider + SSE 解析
  ├── SelectionAssistant.Platform.Windows ← Win32 互操作（钩子/UIA/剪贴板/窗口宿主）
  └── SelectionAssistant.Platform.Abstractions ← 平台无关接口（鼠标事件/取词/密钥）
```

**依赖方向**：App → 所有；UI → Core + Abstractions；Core → Abstractions；Infrastructure → Core；Providers → Core + Abstractions；Platform.Windows → Abstractions + Core。**Core 永远不依赖 UI/Platform.Windows**（保持可测试）。

---

## 模块速查表（改 X 先看 Y）

| 你要改的功能 | 先读这份文档 |
|---|---|
| 选词不灵 / 鼠标钩子 / 手势判定 / 取词失败 | `01-selection-capture.md` |
| 工具条/面板/弹窗的显示、定位、失焦、拖拽、chord 触发 | `02-windowing.md` |
| Provider 配置 / 翻译流式 / SSE / 热切换 / 联网失败 | `03-translation-provider.md` |
| 统一多模态模型 / 截图直译 / Vision Action | `10-multimodal-actions.md`（计划 + 本地未合入分支原型状态） |
| 提示词预设 / 自定义功能（增删改）/ 翻译总结解释 | `04-prompt-templates.md` |
| 启动器条目 / 占位符参数 / Spotlight 启动器 | `09-launcher.md` |
| providers.json / prompt-templates.json / 密钥存储 / 原子写 | `05-configuration-persistence.md` |
| 安全规则（密钥/重定向/钩子不吞事件/NativeAOT） | `06-security-invariants.md` |
| 构建命令 / 发布 / 启动 / 探针 / 单实例锁 | `07-build-publish-run.md` |
| 主题色 / 控件状态 / 卡片材料 / 窗口视觉（现役 Token） | `08-theme-system.md`（设计提案背景见 `04-theme-system.md`） |
| 功耗/温度显示 / LHM 轮询 / 能量积分 / 一键启动 LHM | `11-power-monitoring.md` |

---

## 窗口职责（详见 `02-windowing.md`）

**已退役**：`QuickToolsWindow` 面板在 R40 已删除。现在 `Ctrl+Alt+Q`（及可选左右键 chord）直接打开全屏 `RegionSelectOverlay`。

**App 常驻持有的 8 个窗口/遮罩字段**（`App.axaml.cs` 字段，Show/Hide 复用）：

| 实例字段 / 类型 | 触发方式 | 职责 | 焦点行为 |
|---|---|---|---|
| `_toolbarWindow`（`ToolbarWindow`） | 划词选中；Ocean Eyes 框选确认 | 划词模式：翻译/解释/总结/Prompt/复制/朗读 + `More` 自定义菜单；Ocean Eyes 模式：签名提示（懒 OCR 按键触发） | **否**（`NoActivateWindowHost` / `WS_EX_NOACTIVATE`） |
| `_regionOverlay`（`RegionSelectOverlay`） | `Ctrl+Alt+Q`（或 chord，默认关） | 全屏框选、移动/缩放手柄、UIA 框选辅助（可选）、确认后锁定态保活 | Topmost 全屏 |
| `_resultWindow`（`ResultWindow`） | 翻译/动作完成 | 流式结果 + 重跑 + C 复制关闭 | `Topmost=true` + `Activate()`（焦点给复制按钮）；400ms grace 后非 busy 失焦自动隐藏 |
| `_settingsWindow`（`SettingsWindow`） | 托盘菜单 / 启动参数 `--open-settings` | 8 页设置中心（Dashboard / 常规 / 动作 / 视觉 / 朗读 / 功耗 / 启动器 / 剪贴板） | 手动关闭（关窗转隐藏复用） |
| `_promptWindow`（`PromptWindow`） | 工具条 Prompt 按钮 / `R` | 输入任意指令对选中文字执行 | Topmost，手动关闭（关窗转隐藏） |
| `_ocrTextWindow`（`OcrTextWindow`） | 工具条 OCR 文本入口（Q 快捷键链路） | 可编辑 OCR 文本 + C 复制关闭 / Esc | Topmost，手动关闭（关窗转隐藏） |
| `_spotlightWindow`（`SpotlightWindow`） | 启动器快捷键（默认 `Ctrl+Alt+Space`，用户可改） | 启动器搜索面板（拼音三段匹配，`Ctrl+Enter` 编辑，`Enter` 启动） | Topmost，`Deactivated` 立即隐藏 |
| `_clipboardHistoryWindow`（`ClipboardHistoryWindow`） | 剪贴板历史快捷键（默认 `Ctrl+Alt+V`） | 剪贴板历史（文本+图片、标签、分组、多选批量） | Topmost，`Deactivated` 立即隐藏并退出多选 |

**按需创建/多开的其他窗口**：`GalleryWindow`（截图相册，托盘菜单或 Ocean Eyes 内 `G`）、`PinnedScreenshotWindow`（桌面贴图，可多开；双击或右键关闭，Esc 不关）、`PromptTemplateEditWindow` / `LauncherEntryEditWindow`（设置页编辑弹窗）、`InstalledAppsScanDialog`（扫描已装软件）、`ParameterInputDialog`（`{prompt:…}` 参数收集）、`ColorPickerLoupe`（Ocean Eyes `P` 取色放大镜）。

---

## 主链路数据流

```
用户选中文字（拖选）
  → WH_MOUSE_LL 钩子捕获坐标（Platform.Windows，原生线程）
  → 手势分类器判定为"选择"（Core）
  → SelectionSessionManager 启动取词会话（Core）
    ├── UIA TextPattern 取词（Platform.Windows）+ 剪贴板回退
    └── 75ms 防闪烁后显示 ToolbarWindow（UI，Dispatcher 切线程）
  → 取词完成 → 工具条按钮可用
  → 用户点"翻译" → RunActionAsync(translate)（App）
    → 读 PromptTemplateSet 找提示词（Core）
    → 构造 TranslationRequest（Core）
    → OpenAiCompatibleStreamingProvider 流式请求（Providers）
    → SSE 解析 → 每个 chunk generation 守卫 → ResultWindow（UI）
```

**Ocean Eyes 链路**（`QuickToolsWindow` 退役后的现役版）：
`Ctrl+Alt+Q`（或可选 chord → `ChordTriggered`）→ `OnOceanEyesTriggered`（已可见则取消，否则 `EnterOceanEyesAt`）→ 延后一帧开 `RegionSelectOverlay`（可选 UIA 框选辅助）→ 确认触发 `OnRegionSelected`（CAS 防重入）→ overlay `HideForCapture()`（Win32 同步移出屏幕）+ 等合成器稳定 → `CaptureAsPngAndBgra` → `RestoreAfterCapture` → `SelectionRuntime.ShowToolbarForOceanEyes` 在选区右上角显示签名工具条并缓存 PNG → 用户按 `Enter`/`T`/`P`/`A`/`G` 直接做图像操作，或按 `F`/`J`/`Z`/`R`/`C`/自定义模板键触发懒 OCR（`EnsureOceanEyesOcrAsync` → `FeedOceanEyesCapture` → 重新派发该键走正常动作链）。详见 `01-selection-capture.md`。

**主题链路**：`App.axaml` → `FluentTheme` → `UI/Themes/IvoryJade.axaml` → Views 通过 `DynamicResource` + 语义 Classes 消费。主题规则和不变量见 `08-theme-system.md`。

## 当前 AI 边界与下一步

当前为两条独立请求链：`OpenAiCompatibleVisionOcrClient` 负责“图片 → 文本”，`OpenAiCompatibleStreamingProvider` 负责“文本 → 翻译/解释/总结”。把两处配成同一模型只是配置复用，不会自动合并成一次请求。

`REQ-036`（统一多模态与截图直译）：计划已合入 `main`，但 `main` 代码仍是 OCR → 文本的两段式链路；原型实现在本地未推送分支 `feat/REQ-036-screenshot-direct-translate`（未同步当前 `main`，暂不合并）。分支详情与目标设计见 `10-multimodal-actions.md`。

---

## 关键不变量（违反必出 bug，详见 `06-security-invariants.md`）

1. 钩子回调**绝不直接访问 UI**——必须 `Dispatcher.UIThread.Post` 切线程。
2. 钩子**始终 CallNextHookEx 放行**——绝不吞事件，否则破坏源应用右键菜单。
3. ToolbarWindow 用 `WS_EX_NOACTIVATE`——**永不 SetForegroundWindow**（会抢焦点，选中高亮消失）。
4. API 密钥**绝不进明文 JSON**——DPAPI 加密，providers.json 只存 `secret://` 引用。
5. **0 警告**（TrimMode=full）——不用反射绑定；DataTemplate 绑定类型必须 public top-level。
6. 配置文件**原子写入**（temp + File.Move）。
7. JSON 用 **Utf8JsonWriter 手写**（AOT 安全，不用反射序列化）。
