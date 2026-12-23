# AGENTS.md — BYH

> 给任何被启动来改 BYH 的 coding agent（ZCode / omp / Codex / Cursor / Aider 等）。
> 人看 [`CONTRIBUTING.md`](CONTRIBUTING.md)，机器先看这里。

## 这是什么

**BYH (By Your Hand)** — Windows 选词助手。后台常驻，全局快捷键直达屏幕选中或框选内容：OCR、翻译、剪贴板历史、启动器、提示词模板。NativeAOT 单文件 exe，所有配置和密钥落 `%LOCALAPPDATA%\BYH\`。

现役版本 / 能力快照 / 配置清单见 [`README.md`](README.md)；版本历史见 [`CHANGELOG.md`](CHANGELOG.md)。

## 怎么跑起来

```bash
dotnet restore SelectionAssistant.slnx
dotnet build SelectionAssistant.slnx -c Release --no-restore /warnaserror   # CI 原样门禁，0 警告
dotnet test SelectionAssistant.slnx -c Release --no-build                    # 当前 981 项（Core 801 / Providers 51 / Windows 129）
dotnet publish src/SelectionAssistant.App/SelectionAssistant.App.csproj -c Release -r win-x64 -o artifacts/publish/win-x64-nativeuia
```

`artifacts/publish/win-x64-nativeuia/BYH.exe` 是仓库约定基线，也是 `BYH.cmd` 和桌面快捷方式实际启动的 exe；`dotnet publish` 不带 `-o` 只写 `bin/.../publish/`，改了代码却跑快捷方式会跑到旧产物。需 .NET 10 SDK + VS Build Tools 2022 C++ 工作负载（NativeAOT）。csproj 已钉 `<RuntimeFrameworkVersion>10.0.16</RuntimeFrameworkVersion>`：ILCompiler <10.0.14 命中 CVE-2026-111497（NU1903），在 `/warnaserror` 下直接报错。

发版规则：打 tag `v<X.Y.Z>` 前必须把 csproj `<Version>` / `<FileVersion>` / `<InformationalVersion>` 与 `CHANGELOG.md` 同步到 `X.Y.Z`（`AssemblyVersion` 按 csproj 注释约定仅破坏运行契约时升）。GitHub Release 资产**只传完整 zip `BYH-<版本>-win-x64.zip`**（含 publish 目录全部文件 + `providers.example.json` + `docs/快速上手.md`），**禁止只传裸 `BYH.exe`**（缺 3 个原生 dll 和 LHM 目录，换机跑不起来、LHM 起不来）。

## 技术栈与目录

.NET 10 + Avalonia 12.1 + Win32 P/Invoke。`PublishAot=true` + `TrimMode=full`。

`src/`：`App`（组合根）/ `Core`（领域、i18n）/ `Infrastructure`（配置、日志）/ `Platform.Abstractions` / `Platform.Windows`（Win32）/ `Providers`（OpenAI 兼容）/ `UI`（Avalonia、Ivory Jade 主题）。
`tests/`：`Core.Tests` / `Providers.Tests` / `Windows.IntegrationTests`。
`docs/architecture/`：模块级架构文档（改某模块前先看对应的，索引在 `00-architecture-overview.md`）。`docs/BACKLOG-roadmap.md`：R1–R54 历史路线图与批次日志（不是现役计划表）。`docs/AUDIT-findings.md`：P0–P3 审查清单与修复进度。

> **reqbase 已暂时停用（2026-12-23 起，用户决定）**：本机 `project.md` 中的流程条款、`index.yaml`、`requirements/`、`tasks/`、`enabled-modules.yaml`（均 gitignore、不入库）**只作历史参考，冻结不再更新**。禁止运行 reqbase 状态机/CLI、禁止按其中的 `phase` / `TASK` / `REQ` 状态判断功能是否实现、禁止受其「没有 `in_progress` TASK 不许实现」门禁约束。现役事实与需求进度一律以 `src/` 代码、git 分支/提交和本文 + `docs/` 为准。

## 不看到就会犯错的铁律

1. **i18n 三向同步**。`src/SelectionAssistant.Core/I18n/Strings.cs`（属性）+ `Strings_en.cs` + `Strings_zh_CN.cs` 三处 key 必须 1:1。`StringsTests` 三个不变量测试是守卫——typo / 漏 entry / en-zh 不一致 = CI 红。AXAML 用 `{x:Static i18n:Strings.X}`，code-behind 用 `Strings.X`。`x:Static` 是编译期解析，trim-safe。
2. **无反射**。NativeAOT + `TrimMode=full`。JSON 全部手写 `Utf8JsonReader/Writer`，禁用 `System.Text.Json` 反射模式、`Activator.CreateInstance`、运行时 `ResourceInclude`。
3. **密钥走 DPAPI**。`secret://provider/{id}` URI + `ISecretStore`（`%LOCALAPPDATA%\BYH\secrets\{sha256}.bin`，CurrentUser scope）。**永不**进 JSON、永不进日志（`RedactedLogger` 脱敏 `api_key=`/`bearer`）。CLI 写入：`BYH.exe --set-secret secret://provider/{id} <value>`。
4. **P/Invoke 迁移进行中**（69/122 完成，全 src）。新增 P/Invoke 用 `[LibraryImport]` + 显式 `EntryPoint="...W"`。陷阱见 `docs/AUDIT-findings.md` M4：`StringMarshalling.Utf16` ≠ `CharSet.Unicode`、bool 参数要 `[MarshalAs(Bool)]`、out 句柄要显式 release。例外：App/UI 项目 csproj 未开 unsafe（SYSLIB1062 要求），这两处的纯 blittable 签名保持 `[DllImport]`。
5. **单实例 mutex**。`Global\BYH_ByYourHand_SingleInstance`。**替换 exe 前先停止运行中的 BYH.exe**——运行中的进程锁文件，部署/发布前必做。
6. **品牌名约定**。`AssemblyName=BYH`（exe 名、进程名、mutex、配置目录、托盘 tooltip 统一），但 namespace 仍是 `SelectionAssistant.*`（技术标识符不改）。`avares://` URI 用 `avares://BYH/*`（App 项目）和 `avares://SelectionAssistant.UI/*`（UI 项目），两者并存。
7. **样式约定：InnerCard 即唯一框 + Fluent 资源键双层陷阱**。设置页所有输入控件（TextBox / ComboBox / NumericUpDown）都包在 `Border.InnerCard` 里，**InnerCard 是唯一可见的框**——控件自己的 Fluent 边框必须透明，否则会"套两层"（白瓷砖 + 金边，很丑）。具体：
   - **TextBox**：`IvoryJade.axaml` 里 `Style Selector="TextBox"` 默认 `Background=Transparent` + `BorderBrush=Transparent` + `BorderThickness=0`；focus 用极淡背景 tint（TextBox **没有** `BoxShadow` 属性，别试 inset ring）。不在 InnerCard 里的 TextBox（11 个对话框/搜索框）加 `Classes="Bordered"` 恢复传统边框。
   - **Fluent 模板内部资源键必须一并覆盖**：光改外层 `BorderBrush`/`Background` 属性**不够**——Fluent 控件模板内部用 `TextControlBorderBrush`/`ComboBoxBackground`/`ComboBoxDropDownBackground` 等资源键画自己的框。必须在 `Style Selector="控件"` 里用 `<Style.Resources>` 把这些键全部 shadow 掉（TextBox 完整 28 键、ComboBox ~50 键含下拉抽屉 chrome）。参照现有 `TextBox`/`ComboBox` 的 `Style.Resources` 块（IvoryJade.axaml，在 SpotlightSearch 样式之前）。
   - **下拉抽屉配色**：`ComboBoxDropDownBackground` = ivory cream（`ByhColorSurface`），`ComboBoxDropDownBorderBrush` = 香槟金 `#58E8C89A`；项目 hover 淡象牙、**selected 用金色 `ByhColorGold` (`#D5A86A`) + 白字**（不是橄榄绿）；chevron 橄榄 `ByhColorPrimary`。
   - **focus 残留框陷阱（自己挖的坑）**：选完下拉项后焦点回到 ComboBox，如果 `ComboBox:focus` 样式设了 `BorderBrush=ByhPrimaryBrush`，会画出 1px 橄榄绿残留框。`ComboBox:focus` 和 `NumericUpDown:focus` 的 BorderBrush **必须 Transparent**——任何 focus 指示都不该在 inline selector 上画第二层框。NumericUpDown 的 spinner 箭头用 scoped `NumericUpDown /template/ RepeatButton` 选择器（**不要**全局改 `RepeatButton*`，会污染 ScrollBar）。
   - **设置页结构**：每个 section 包一层 `Border Classes="DashboardPanel"`（奶白渐变 + 香槟金细边 + 暖调柔光，与 Dashboard 页同款），section 间靠 Spacing 间隔、**不用 hairline 分隔线**。子卡片用 `Classes="InnerCard"`。`EditFormBorder`/`PromptTemplatesCard` 这两个 x:Name 在 Border 上（code-behind 调 `BringIntoView()`，`Control` 基类方法，StackPanel→Border 类型变更安全）。

8. **Ownerless clipboard 仅限显式策略（Warp / Zed）。** Warp（`Ctrl+Shift+C`）和 Zed（GPUI 渲染面）都可能写入无 Win32 owner HWND 的剪贴板，`ClipboardCaptureInvocation.AllowOwnerlessResult` 只由两种条件开启：Warp 的 `CtrlShiftCOnly` 模式，或显式 `AllowOwnerlessClipboardResult` 策略开关（当前仅 `zed` 规则）。仍必须满足目标窗口、剪贴板序号变化、稳定文本和读取期间序号未变化；其他应用不能走 ownerless 路径。
9. **随包第三方工具整目录（LHM）。** `tools/LibreHardwareMonitor/` 不入库，但 publish 时由 `SelectionAssistant.App.csproj` 的 `CopyToPublishDirectory` 整目录带出。**必须包含 `LibreHardwareMonitor.exe.config`**——它只有一条绑定重定向（`System.Resources.Extensions 4.0.0.0 → 10.0.0.3`），缺了 LHM 在 `MainForm.InitializeComponent()` 抛 `FileLoadException 0x80131040` 秒退，表现为「设置页/托盘点了启动、UAC 也确认了、软件没起来」。手工挑文件复制过就大概率漏它（2026-10-31 事故）。

## 当前状态与下一步

- **版本与发布态**：最新公开 GitHub tag / Release 是 **`v0.3.0`**（2026-12-23，资产为完整包 `BYH-0.3.0-win-x64.zip`，含 `tools\LibreHardwareMonitor` 41 文件与 `快速上手.md`）；csproj `Version` / `FileVersion` / `InformationalVersion` 均为 `0.3.0`（`AssemblyVersion` 按约定保持 `0.1.0.0`）。日常本机运行的是同一 NativeAOT 发布到 `artifacts/publish/win-x64-nativeuia` 的构建，`dist/` 下放同一份 zip，包哈希记在 `CHANGELOG.md`。旧 `v0.2.0`（2026-08-09，`b0d8a17`）只附裸 `BYH.exe` 且不含 LHM，仅作历史回溯。
- **设置页真实结构（8 个导航页，`SettingsPage` 枚举）**：`Dashboard`（仪表盘）/ `General`（常规：语言、显示名、三组快捷键与鼠标和弦、Ocean Eyes 触发与截图保存/自动保存/剪贴板/UIA 框选辅助）/ `Functions`（动作：**LLM Provider CRUD + 密钥 + 模型拉取** + 提示词模板；`Translation` 独立导航页已不存在，`SelectProviderForEditing` 切到 `Functions`）/ `Vision`（视觉：OCR Provider/模型选择、Prompt、策略、思考开关、UIA 预填）/ `Tts`（朗读/Speak）/ `PowerMonitor`（功耗）/ `Launcher`（启动器）/ `ClipboardHistory`（剪贴板）。默认尺寸 `1320×840`（最小 `1240×720`）。
- **窗口与焦点**：`QuickToolsWindow` 已于 R40 退役删除——`Ctrl+Alt+Q`（及可选左右键 chord）直接进入全屏 `RegionSelectOverlay`，确认后截图送进 `ToolbarWindow`（NOACTIVATE，**懒 OCR**：先显示「未识别」签名模式，按 `F`/`Z`/`J`/`R`/`C`/`S` 动作键才跑一次 OCR 再执行对应动作）。`ResultWindow` 是 `Topmost=true` + `Activate()`（焦点放 `CopySourceButton` 而非源文本框），`Deactivated` 在 400ms grace 之后且非 `IsBusy` 时自动隐藏。剪贴板与启动器窗口 `Deactivated` 立即 `Hide()`（剪贴板失焦还会退出多选并释放行模型/位图缓存）。
- **剪贴板机制要点**：图片上限 `maxImageEntries` 支持 `0 = 不限`（默认 50，置顶豁免；图片**永不归档**，超上限或手动删除即连 `.png/.dib` 删除并写日志；文本仅在被系统 LRU 淘汰时归档，手动 Delete/清除更老不归档；**归档文本只在输入搜索词时出现**，空搜索列表只显示未归档条目）。图片复制统一 `GalleryImageClipboard.CopyPng` → `SetImageDibAndPng`（CF_DIB+CF_PNG，PNG 解码用 SkiaSharp）。多选：`Ctrl+单击` 或长按进入，右键批量菜单（加标签/移除标签/移动到分组/删除），工具条与多选下 `Ctrl+T/M/R` 同样走批量；自定义分组支持图片，内置分类 `SetGroupOverride` 仅文字；批量实现集中在 `Core/Clipboard/ClipboardEntryBatch.cs` + `ClipboardTagStore.AssignMany/UnassignMany`，一批一锁一次落盘。多选 `Esc` 严格分层（先关确认框/输入框等 `Popup` → 退多选 → 收展开行 → 隐藏窗口）；菜单/弹窗统一走 `CreateContextMenu()`/`OpenPopup()`，关闭后焦点回落到 0×0 锚点 `KeyFocusSink`（防止焦点卡在已脱离视觉树的菜单里导致 Esc/快捷键失灵）。相册交互（单击选中/双击大图/`Delete` 再按一次确认批量删）见 README。
- **功耗监控**：HTTP 轮询本地 LHM Web Server（`http://localhost:8085/data.json`，默认关闭），托盘两行 tooltip、设置页手机卡后 4 页实时功率温度、5°C 回滞 mp3 告警；启动 LHM 走 `StartLhm`（设置页与托盘菜单共用，随包完整目录见铁律 9），详见 `docs/architecture/11-power-monitoring.md`。

**未完成 / 分支中的需求（以代码和分支为准，不要看 reqbase 状态）**：

- **`REQ-036` 统一多模态与截图直译**：计划文档已合入 `main`（`6f935b8`），**`main` 代码尚未实现**。实现原型在**本地未推送分支 `feat/REQ-036-screenshot-direct-translate`**（分叉自 `6f935b8`，含 3 个 main 无等价补丁的独有提交：`97d4347` 截图直译、`0f5b755` 切 provider 刷新模型列表、`641b438` 图像请求改非流式绕 mmx/M3 500；落后当前 main 60+ 提交）。用户决定：先不推不删，以后做时先把分支同步到最新 `main` 再继续。权威计划与分支状态见 [`docs/architecture/10-multimodal-actions.md`](docs/architecture/10-multimodal-actions.md)。
- **`REQ-027` 皮肤运行时切换**：代码未实现（`UI/Themes/` 只有 `IvoryJade.axaml`，无多皮肤目录或 `appearance.json`）。`docs/architecture/04-theme-system.md` 只是设计提案，现役配色看 `08-theme-system.md`。
- **历史 `REQ-###` 编号的含义**：只作批次/分支命名溯源（例如 `REQ-039` 微信 `Weixin`/`WeChatAppEx` 的 `CtrlCOnly` 早已在 `WindowsDefaultCapturePolicies.cs` 生效，但 reqbase 旧记录仍写未完成）。遇到 `REQ` / `TASK` 编号时去 `src/`、`CHANGELOG.md` 和分支里核实，不要查 reqbase YAML。

DEFER 队列（详见 CHANGELOG）：

- **M1/M2**：god-class 拆分（`ClipboardHistoryWindow.axaml.cs` ~4400 行 / `App.axaml.cs` ~2900 行）
- **L3**：`AutomationProperties.Name` 无障碍全层补齐（需屏幕阅读器验证）
- **M4**：剩余 53 处 `[DllImport]` → `[LibraryImport]`（高风险核心路径；App/UI 因 unsafe 未开保持 DllImport）
- **macOS**：已取消移植计划（CI 的 macOS job 只做 Core/Providers 平台无关冒烟，不代表 macOS 客户端）。BYH 是 Windows 专属工具。
