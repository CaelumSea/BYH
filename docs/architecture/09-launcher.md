# 09 · 快捷启动器与 Spotlight 搜索面板

> **作用（现役入口，2026-12-23 核对）**：
> - **启动器数据与执行层（原 R23）**：`LauncherEntry` 记录 + CRUD + 参数占位符 + `LauncherRunner` 仍然现役；在设置页 **启动器（Launcher）** 分区增删改、调顺序、配参数模板与快捷键。启动项分两类 `LauncherKind`：`LocalApp = 0`（本地程序，可带参数与工作目录；要跑命令行脚本就把 `.cmd`/终端 exe 作为目标并配参数，**没有独立的「命令」枚举值**）和 `WebUrl = 1`（默认浏览器打开 URL）。参数支持 `{clip}` / `{sel}` / `{prompt:提示语}` 占位符，图标支持 exe 提取与磁盘缓存。
> - **交互入口（R32 `SpotlightWindow`）**：独立搜索面板，默认快捷键 `Ctrl+Alt+Space`（可在设置→启动器页改，配置文件 `spotlight-trigger.json`）。顶部搜索框过滤（子串 → 连续首字母 → 拼音首字母三段匹配），↑↓ 选中、`Enter` 启动、`Ctrl+Enter` 去设置页编辑、`Esc` 或失焦关闭。
>
> **已退役（勿再引用）**：早期 R23 启动项曾嵌在 `QuickToolsWindow` 面板里；该面板在 **R40 已删除**。`Ctrl+Alt+Q` 现在只触发 Ocean Eyes 框选，不再显示启动器。`SettingsWindow` 第 7 个导航按钮是 `Launcher`（共 8 个，不是早期文档写的「第 5 个」）。

架构参照 R15 自定义功能系统（`04-prompt-templates.md`）—— Core record → Set → Store → Row → 编辑窗 → Runtime → App 接线 → 测试，每层都一一对应。读这一节前可先扫一眼 `04-prompt-templates.md` 摸整体模式。

## 数据流总览

```
用户在设置页"启动器"分区操作
  ├─ ＋ 新增启动项 → LauncherEntryEditWindow.ShowForNew() → EntryCreated 事件
  ├─ 编辑某条 → LauncherEntryEditWindow.ShowFor(id)       → EntrySaved 事件
  ├─ 删除某条 → DeleteCommand                            → LauncherEntryDeleted 事件
  └─ ↑/↓ 调序 → MoveUp/DownCommand                       → LauncherEntryMoved(id, delta)
       │
       ▼ (SettingsWindow raises these events)
App.axaml.cs (SettingsWindow launcher 事件 handlers)
  └─ await SelectionRuntime.Add/Save/Delete/MoveLauncherEntryAsync
       ├─ 改内存 _launcherEntries
       └─ LauncherEntryStore.Save → launcher-entries.json (原子写)
       │
       ▼
       ├─ SettingsWindow.SetLauncherEntries (刷新设置页列表)
       ├─ SpotlightWindow.SetLauncherEntries (刷新启动器面板列表)
       └─ App.LoadLauncherIconsAsync (先读 launcher-icons/ 磁盘缓存，未命中再异步提图/favicon，推回 UpdateLauncherIcon)

用户在 Spotlight 选中项按 Enter（或鼠标点击列表行）
  └─ SpotlightWindow.LaunchCurrentAsync → Hide() → LauncherRunRequested(entryId, selection, clip)
       │ （Spotlight 不抓选区上下文：selection = null；clip = 当前剪贴板文本）
       ▼
App.OnLauncherRunRequested（启动入口统一入口）
  └─ SelectionRuntime.StartLauncherLaunchAsync(id, clip, sel)
       ├─ ParameterReplace.Expand(args, clip, sel)
       │    ├─ {clip} → 剪贴板文本
       │    ├─ {sel}  → 选中文本
       │    └─ {prompt:...} → 保留 token + 加进 Prompts list
       ├─ if NeedsPrompt → 暂存 _pendingLaunch, 返回 Prompts
       │    └─ App.CollectPromptAnswersAndCompleteAsync
       │         └─ 逐个弹 ParameterInputDialog → 收集 answers
       │              └─ Runtime.CompleteLauncherLaunchAsync(answers)
       │                   └─ ParameterReplace.ApplyPromptValues(expandedArgs, answers)
       │                        └─ LauncherRunner.Start(entry, finalArgs)
       └─ else → 立即 LauncherRunner.Start(entry, expandedArgs)
            ├─ LocalApp → Process.Start(FileName=exe, Arguments=args, WorkDir=...)
            └─ WebUrl   → Process.Start(FileName=url, UseShellExecute=true)
```

## 关键文件

### Core 层（业务实体 + 无 UI/Win32 依赖）

- `src/SelectionAssistant.Core/Launcher/LauncherEntries.cs`
  - `LauncherEntry` record（`Id`/`Name`/`Kind`/`Target`/`Arguments`/`WorkingDirectory`/`IconOverride`）
  - `LauncherKind` enum（`LocalApp=0`, `WebUrl=1`）
  - `LauncherEntryIds.IsLauncher(id)` — `launcher-` 前缀判断
  - `LauncherEntrySet` — 可变 List + CRUD：`Add`/`Update`/`Remove`/`Move`/`Find`/`AsList`/`FromList`
  - `LauncherEntryDefaults.CreateDefault()` — 返回空集（启动项无内置）

- `src/SelectionAssistant.Core/Launcher/ParameterReplace.cs`
  - `Expand(args, clipText, selectedText)` → `ParameterReplaceResult(ExpandedArguments, Prompts, NeedsPrompt)` 两阶段：先替换 `{clip}`/`{sel}`，**保留** `{prompt:...}` token 并收集提示语
  - `ApplyPromptValues(expandedArgs, answers)` — 把用户答案按顺序填进 `{prompt:...}` token
  - `StripPromptTokens(args)` — 删除所有 `{prompt:...}` token（取消弹框时用）

- `src/SelectionAssistant.Core/Launcher/LauncherLaunchResult.cs` — `record(Success, ErrorMessage, Prompts, NeedsPrompt)`，App 据此决定要不要弹输入框

### Infrastructure 层（持久化）

- `src/SelectionAssistant.Infrastructure/Configuration/LauncherEntryStore.cs`
  - `LoadIfExists(path)` / `Save(set, path)`
  - `CurrentSchemaVersion=1`、`MaximumFileBytes=256KB`
  - 原子写：temp + rename
  - 省略规则：`Arguments`/`WorkingDirectory`/`IconOverride` 为空时不写
  - 前向兼容：未知 id 前缀（非 `launcher-`）的条目忽略
  - 同 id 去重保留第一个

- `src/SelectionAssistant.Infrastructure/Configuration/ByhApplicationPaths.cs`
  - `LauncherEntriesFile` → `<BaseDirectory>/launcher-entries.json`
  - `LauncherIconsDirectory` → `<BaseDirectory>/launcher-icons/`（**真实使用的本地 exe 图标 PNG 磁盘缓存目录**，启动时自动创建）

### Platform.Windows 层（Win32 互操作 + 启动执行）

- `src/SelectionAssistant.Platform.Windows/Launcher/WindowsIconExtractor.cs`
  - `ExtractSmallIconPng(exePath)` → `byte[]?`（PNG bytes）
  - 链路：`SHGetFileInfo` 拿 HICON → `GetIconInfo` 拿 color/mask HBITMAP → 两遍 `GetDIBits`（第一遍填 BITMAPINFOHEADER，第二遍拷 32 位 BGRA 像素）→ 24/32bpp 时按需 apply AND mask 做 alpha → 复用 `PngEncoder`（同 ScreenRegionCapture）输出 PNG
  - 失败诊断字段：`LastDiagnostic` / `LastShGetFileInfoResult` / `LastShGetFileInfoError`（探针用）
  - **不用 System.Drawing.Common**（NativeAOT 不友好），全靠手写 DIB 读取 + 复用项目内 PNG 编码器
  - **不抓网页图标** —— 网页 favicon 由 App 层用 HttpClient 抓 Google S2 服务

- `src/SelectionAssistant.Platform.Windows/Launcher/LauncherRunner.cs`
  - `Start(entry, expandedArgs)` → `string?`（null=成功，非空=错误消息）
  - `LocalApp`：`UseShellExecute=false` + `FileName=exe` + `Arguments=expandedArgs` + `WorkingDirectory`（要支持工作目录 + 字面参数传递）
  - `WebUrl`：`UseShellExecute=true` + `FileName=url`（让系统默认浏览器处理）
  - 捕获 `Win32Exception`/`FileNotFoundException` 等并返回友好错误消息，不抛

### UI 层（Avalonia）

- `src/SelectionAssistant.UI/Views/LauncherEntryRow.cs` — public sealed top-level ViewModel（NativeAOT 编译绑定要求）：`Id`/`Name`/`Kind`/`Target`/`Arguments`/`Icon` + 5 个 `ICommand?`（Run/Edit/Delete/MoveUp/MoveDown）
- `src/SelectionAssistant.UI/Views/LauncherEntryEditWindow.axaml(.cs)` — 编辑/新建弹窗
  - `ShowForNew()` / `ShowFor(id, existing)` 双模式
  - 字段：类型 RadioButton / 名称 / 目标（+ 浏览 exe）/ 参数 / 工作目录 / 图标预览
  - 事件：`EntryCreated(name, kind, target, args, workDir)` / `EntrySaved(id, name, kind, target, args, workDir)`
  - 文件浏览用 `Avalonia.Platform.Storage.StorageProvider`（不调 Win32）
- `src/SelectionAssistant.UI/Views/ParameterInputDialog.axaml(.cs)` — `{prompt:...}` 运行时输入小弹窗（只有提示语 + 输入框 + 确定/取消）
- `src/SelectionAssistant.UI/Views/SettingsWindow.axaml(.cs)` — "启动器"分区 `LauncherSection`（第 7 个 SettingsNav）
  - `LauncherList` ItemsControl 绑 `_launcherRows`
  - 启动项 CRUD 事件：`LauncherEntryAdded`/`Saved`/`Deleted`/`Moved`
  - `SetLauncherEntries(entries)` + `UpdateLauncherIcon(id, bitmap)`（App 异步推图标用）
  - 同页还放 Spotlight 快捷键配置卡（`SpotlightKeyboardShortcutToggle` 等）
- `src/SelectionAssistant.UI/Views/SpotlightWindow.axaml(.cs)` — **唯一的快捷启动器面板**（承接了原 QuickTools 的启动项列表角色，同时支持键盘搜索）
  - `SetLauncherEntries(entries)` / `UpdateLauncherIcon(id, bitmap)` / `LauncherRunRequested(id, sel, clip)` 事件
  - 行点击或 `Enter` 直接启动；`Ctrl+Enter` 触发 `LauncherEditRequested(id)` 跳设置页编辑
  - `QuickToolsWindow.axaml` **已不存在**，不要再去改它的 Row 5 或高度

### App 层（组合根）

- `src/SelectionAssistant.App/SelectionRuntime.cs`
  - `_launcherEntries` 字段，构造时 `LoadLauncherEntries(paths)`
  - 公共方法：
    - `GetLauncherEntries()` — 快照
    - `AddLauncherEntryAsync(name, kind, target, args, workDir)` → `Task<string?>`（返新 id）
    - `SaveLauncherEntryAsync(id, name, kind, target, args, workDir)` → `Task<bool>`
    - `DeleteLauncherEntryAsync(id)` → `Task<bool>`
    - `MoveLauncherEntryAsync(id, delta)` → `Task<bool>`
    - `StartLauncherLaunchAsync(id, clip, sel)` → `Task<LauncherLaunchResult>`（展开 `{clip}`/`{sel}`，若有 `{prompt:}` 则暂存 `_pendingLaunch` 返回 NeedsPrompt）
    - `CompleteLauncherLaunchAsync(answers)` → `Task<string?>`（用答案填 token 后启动）
    - `CancelPendingLaunch()` — 用户取消弹框时调
  - 持久化失败不回滚内存（和 PromptTemplates/Vision 一致）

- `src/SelectionAssistant.App/App.axaml.cs`
  - 订阅 `SettingsWindow` 的 launcher CRUD 事件与 `SpotlightWindow.LauncherRunRequested` / `LauncherEditRequested`（以及启动时给 `spotlightWindow` 初始化 `SetLauncherEntries`）
  - 启动项变更后推给 **两个**消费者：`SettingsWindow` 和 `SpotlightWindow`，并触发异步图标加载 `LoadLauncherIconsAsync`
  - `LoadLauncherIconsAsync`：LocalApp 先查 `GetLauncherIconCacheFile(target)` 磁盘缓存（miss 再后台调 `WindowsIconExtractor` 并写入 PNG 缓存），WebUrl 用 favicon → 推回 `_settingsWindow.UpdateLauncherIcon` 与 `_spotlightWindow.UpdateLauncherIcon`
  - `OnLauncherRunRequested`：调 `StartLauncherLaunchAsync`，若 `NeedsPrompt` 则 `CollectPromptAnswersAndCompleteAsync`（逐个弹 `ParameterInputDialog`）
  - 失败处理以当前代码为准（`LauncherLaunchResult.ErrorMessage` 返回，不抛后台崩溃异常）

### CLI 探针

- `--probe-icon-extract <exePath> [out.png]` — 验证 HICON → PNG 链路
- `--probe-launcher-list` — 列出所有启动项
- `--probe-launcher-run <id> [--clip text] [--sel text]` — 直接跑指定启动项（不弹框，{prompt:} 会返回 exit 2）

## 测试

- `tests/SelectionAssistant.Core.Tests/Launcher/LauncherEntryStoreTests.cs` — 18 个 Fact（missing/roundtrip/省略/原子/前向兼容/去重/CRUD/Move/IsLauncher 分类）
- `tests/SelectionAssistant.Core.Tests/Launcher/ParameterReplaceTests.cs` — 14 个 Fact（Expand 各占位符 + ApplyPromptValues 边界 + StripPromptTokens）

## JSON Schema（launcher-entries.json）

```json
{
  "schemaVersion": 1,
  "entries": [
    {
      "id": "launcher-abc12345",
      "name": "Chrome 打开选中网址",
      "kind": "localApp",
      "target": "C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe",
      "arguments": "{sel}",
      "workingDirectory": "",
      "iconOverride": ""
    },
    {
      "id": "launcher-def67890",
      "name": "GitHub",
      "kind": "webUrl",
      "target": "https://github.com"
    }
  ]
}
```

`kind` 取值：`"localApp"` 或 `"webUrl"`（大小写不敏感，未知值当 LocalApp）。空可选字段（`arguments`/`workingDirectory`/`iconOverride`）省略不写。

## 参数占位符语法

| Token | 含义 | 何时替换 |
|---|---|---|
| `{clip}` | 当前剪贴板文本 | `Expand()` 即时替换 |
| `{sel}` | 当前选中文本 | `Expand()` 即时替换 |
| `{prompt:提示语}` | 运行时弹框，让用户输入 | 两阶段：`Expand()` 收集提示语 + 保留 token；用户填答案后 `ApplyPromptValues()` 替换 |

示例：
- `"https://dict.example.com/?q={sel}"` — 选中单词 → 打开词典查这个词
- `"{clip}"` — 复制了长 URL → 启动浏览器打开它
- `"--api-key {prompt:输入 API key}"` — 启动 CLI 工具时弹框让用户填密钥

`{prompt:}` 可多个：`"{prompt:first} - {prompt:second}"` 会弹两次框，按顺序替换。

## 关键不变量（⚠️ 改这个模块前必读）

1. **完全复用 PromptTemplates 模式** — 不要重新发明 CRUD/Store/Row 模式。改之前先看 `04-prompt-templates.md`。
2. **图标提取是 best-effort** — 失败 fallback 到无图标（bitmap=null），**绝不阻塞 UI 线程**。所有 `WindowsIconExtractor` 调用必须在 `Task.Run` 里。
3. **参数替换在 Launch 时做，不在保存时做** — 保证保存的就是用户原始模板。
4. **网页启动用 `UseShellExecute=true`** — 让系统默认浏览器处理，不假设 Chrome 路径。
5. **本地软件启动用 `UseShellExecute=false`** — 要支持工作目录 + 字面参数传递。
6. **本地 exe 图标走磁盘缓存，键是 target 路径哈希**（不是 entryId）：`GetLauncherIconCacheFile(target)` = `launcher-icons/<SHA256_hex(UTF16LE(target.ToLowerInvariant()))>.png`。因此用户把条目改指到新 exe 时会自然换缓存文件、不会命中旧图标；同名路径仅大小写变化共享缓存。
7. **NativeAOT 0 警告** — 所有 DllImport 显式 `CharSet.Unicode` + `SetLastError=true`；不用 `System.Drawing.Common`；Avalonia Bitmap 通过 `new Bitmap(stream)` 构造（AOT 安全）。
8. **`_pendingLaunch` 是单槽** —— 同一时间只能有一个待完成的启动操作。因为 ParameterInputDialog 是模态的，UI 上不会并发。如果未来改成非模态，需要改成按 entryId 索引的字典。
9. **`LauncherRunRequested` 签名带 `(id, sel, clip)` 三参数** —— UI 层在调事件前读剪贴板，App 不直接读剪贴板。**注意 Spotlight 的 `LaunchCurrentAsync` 把 `selection` 写死为 `null`**（注释：Spotlight doesn't capture selection context），所以从 Spotlight 启动时 `{sel}` 展开为空、`{prompt:…}` 不受影响、`{clip}` 用当前剪贴板文本；需要 `{sel}` 的场景要另接传入选区的调用方，不要假设 Spotlight 会自动提供选词。
10. **HICON → Avalonia Bitmap 转换链** — `SHGetFileInfo` → `GetIconInfo` → 两遍 `GetDIBits`（第一遍填尺寸，第二遍拷像素）→ apply alpha mask（24bpp 时）或 force-opaque（32bpp alpha=0 时）→ `PngEncoder.Encode` → `new Bitmap(MemoryStream)`。**不要试图用 `System.Drawing.Icon.ExtractAssociatedIcon`** —— 它在 NativeAOT TrimMode=full 下会被裁剪。

## 踩坑记录（实现期）

1. **`GetObject` 对 SHGetFileInfo 返回的 HBITMAP 返 0（err=203）** —— SHGetFileInfo 的 color bitmap 可能是 DIB 而非 DDB，`GetObject(BITMAP)` 行为不一致。**解法**：用两遍 `GetDIBits`，第一遍 lpvBits=NULL + biWidth/biHeight=0 让 GDI 填 BITMAPINFOHEADER 拿尺寸，第二遍才拷像素。
2. **Win32Bitmap 结构布局要严格按 Win32 `BITMAP`** —— `bmType/bmWidth/bmHeight/bmWidthBytes` 是 LONG(4字节)，`bmPlanes/bmBitsPixel` 是 WORD(2字节)。布局错会导致 `GetObject` 返 0。
3. **`SHGetFileInfo` 不开 `SetLastError` 时 `GetLastPInvokeError` 不可靠** —— 显式 `[DllImport(..., SetLastError=true)]`。
4. **HICON 拿到但 `ConvertIconToPng` 失败（err=6 ERROR_INVALID_HANDLE）** —— 实际是 `GetObject` 返 0 让代码以为 colorBitmap 是 0 才报的；修了 GetObject 之后这一步也通了。
5. **ValueTuple 不可空** —— `_pendingLaunch = (string, string)?` 用 nullable，`?? default` 改成 `is { } pending` 模式匹配。

---

# R32 SpotlightWindow（独立启动器搜索面板）

## 设计要点

- **独立的启动器窗口与热键**：独立窗口（`SpotlightWindow`）、独立全局快捷键（默认 `Ctrl+Alt+Space`，存 `spotlight-trigger.json`）。它与 Ocean Eyes 的 `RegionSelectOverlay` 相互独立（不再存在 `QuickTools` 面板）。
- **共用同一份启动项数据**：`SelectionRuntime.GetLauncherEntries()` 是单一数据源，推给 `SettingsWindow` 和 `SpotlightWindow` 两个消费者。
- **Ivory Jade 主题**：亮色瓷器配色，`TransparencyLevelHint="AcrylicBlur"`，`Topmost="True"`，`WindowStartupLocation="CenterScreen"`（默认 `560×480`，宽高读取自 `spotlight-trigger.json`）。
- **键盘导航**：↑↓ 移动选中（钳制 `0..count-1`，不循环），`Enter` 启动选中项，`Ctrl+Enter` 跳设置页编辑该项，`Esc` 或 `Deactivated` 关闭。
- **搜索过滤**：走 `PinyinSearchHelper.MatchesQuery(r.Name, query)`（`Core/Clipboard`，**三段匹配：子串包含 → 连续首字母扫描 → 拼音首字母匹配**，不是简单的 `Contains`）。空搜索框 = 显示全部。
- **鼠标也能用**：列表项 PointerPressed 直接启动（不强制键盘）。

## 数据流

```
用户按 Ctrl+Alt+Space
  └─ WindowsGlobalHotKey 触发 → App.OnSpotlightTriggered
       └─ if (IsVisible) Hide() else Show()    ← toggle 行为
            └─ SpotlightWindow.Show()
                 ├─ Opened 事件 → SearchInput.Focus()（确保搜索框聚焦）
                 └─ ReapplyFilter() → _filteredRows = _allRows（空查询 = 全部）

用户输入查询
  └─ SearchInput.TextChanged → ReapplyFilter()
       └─ _filteredRows = _allRows.Where(name.Contains(query, OrdinalIgnoreCase))
            └─ _selectedIndex = 0 + ApplySelectionVisual()

用户按 ↑↓
  └─ OnWindowKeyDown → MoveSelection(delta)
       └─ _selectedIndex = Clamp(_selectedIndex + delta, 0, count-1)
            └─ ApplySelectionVisual() + ScrollSelectedIntoView()

用户按 Enter
  └─ OnWindowKeyDown → LaunchCurrentAsync()
       └─ 读剪贴板（selection 固定为 null）→ Hide() → LauncherRunRequested(id, null, clip)
            └─ App 复用 OnLauncherRunRequested（同一个 runtime 入口）

用户按 Ctrl+Enter
  └─ OnWindowKeyDown → LauncherEditRequested?.Invoke(id)
       └─ App.OnSpotlightLauncherEditRequested
            └─ Hide() + RefreshAndShowSettings() + ShowAndScrollToLauncher() + RequestLauncherEdit(id)

用户按 Esc 或点别处
  └─ OnWindowKeyDown / Deactivated → Hide()
```

## 关键文件

### Core + Infrastructure

- `src/SelectionAssistant.Core/Input/SpotlightTriggerSettings.cs` — record（Enabled / 修饰键 / Key / 窗口宽高 `WindowWidth`、`WindowHeight` 等；不含鼠标和弦开关），默认 `Ctrl+Alt+Space`。
- `src/SelectionAssistant.Infrastructure/Configuration/SpotlightTriggerStore.cs` — `LoadIfExists`/`Save`，原子写 `spotlight-trigger.json`。
- `ByhApplicationPaths.SpotlightTriggerFile`

### UI

- `src/SelectionAssistant.UI/Views/SpotlightWindow.axaml(.cs)` — 独立窗口（560×480，CenterScreen，Topmost，AcrylicBlur，无装饰）
  - 字段：`_allRows`（全量）/`_filteredRows`（过滤后）/`_selectedIndex`
  - 公开方法：`SetLauncherEntries(entries)` / `UpdateLauncherIcon(id, bitmap)` / `PrepareForShutdown()`
  - 公开事件：`LauncherRunRequested(id, sel, clip)` / `LauncherEditRequested(id)` / `SettingsRequested`
  - 关键私有：`ReapplyFilter` / `MoveSelection` / `ApplySelectionVisual` / `LaunchCurrentAsync` / `LaunchRowAsync`
- `src/SelectionAssistant.UI/Views/SettingsWindow.axaml(.cs)` — "启动器"分区内的 Spotlight 快捷键卡片（位于 `LauncherSection`，不在常规页）
  - AXAML 字段：`SpotlightKeyboardShortcutToggle` / `SpotlightCtrlModifierCheckBox` / `SpotlightAltModifierCheckBox` / `SpotlightShiftModifierCheckBox` / `SpotlightWinModifierCheckBox` / `SpotlightShortcutKeyComboBox` / `SpotlightShortcutStatusText`
  - 后端：`SetSpotlightTriggerSettings(settings, status, isError)` + `OnSaveSpotlightTriggerClick` + 事件 `SpotlightTriggerSettingsSaved` + `ShowAndScrollToLauncher()` + `RequestLauncherEdit(id)`
- `src/SelectionAssistant.UI/Themes/IvoryJade.axaml` — 新增 `Border.SpotlightRow` / `Border.SpotlightRow:pointerover` / `Border.SpotlightRow.Active` / `TextBox.SpotlightSearch` 样式

### App 接线

- `src/SelectionAssistant.App/App.axaml.cs`：
  - 新字段 `_spotlightWindow` / `_spotlightHotKey` / `_spotlightTriggerSettings` / `_spotlightLoadWarning`
  - `ToOceanEyesShape(SpotlightTriggerSettings)` 适配器 — `WindowsGlobalHotKey` 构造函数只接受 `OceanEyesTriggerSettings`（Platform 层共用一个热键实现），App 层用该适配器转换
  - `RegisterInitialSpotlightHotKey` + `CreateStartedSpotlightHotKey` + `OnSpotlightTriggered`（toggle：可见则 `Hide()`，不可见则 `Show()`）
  - `OnSpotlightTriggerSettingsSaved`（事务性热切换：注册失败或写盘失败保留旧热键）
  - `OnSpotlightLauncherEditRequested` + `OnSpotlightSettingsRequested`
  - 启动项 CRUD 与 `LoadLauncherIconsAsync` 都把 `SpotlightWindow` 当消费者同步推送
  - 退出路径 dispose `_spotlightHotKey` 并清理 `_spotlightWindow`

## 关键不变量

1. **Spotlight 与 Ocean Eyes 入口相互独立** — Spotlight 管启动器搜索，Ocean Eyes（`Ctrl+Alt+Q` / chord）直接管框选遮罩 `RegionSelectOverlay`；各自的快捷键配置与 toggle 各管各的（`OnSpotlightTriggered` toggle `SpotlightWindow`，`OnOceanEyesTriggered` toggle `RegionSelectOverlay`）。
2. **快捷键 toggle 幂等** — 连按两次快捷键第二次关闭自己对应的面板/遮罩。
3. **Ctrl+Enter 在 Spotlight 里 = 编辑当前选中项** — 触发 `LauncherEditRequested` 跳到 SettingsWindow 启动器分区并打开该 entry 的编辑窗；普通 Enter 启动。
4. **搜索过滤走 `PinyinSearchHelper.MatchesQuery`** — 与剪贴板历史共用同一套子串/首字母/拼音匹配，不要退回简单 `Contains` 造成拼音搜索倒退。
5. **↑↓ 越界钳制** — 到顶/到底不循环（避免误操作）。
6. **`WindowsGlobalHotKey` 构造函数只收 `OceanEyesTriggerSettings`** — Spotlight 在 App 层用 `ToOceanEyesShape` 适配器转换，**不修改 Platform.Windows 层**（保持 Platform 层稳定）。
7. **`ApplySelectionVisual` 走 ItemsControl.ContainerFromIndex** — 因为用 ItemsControl 而不是 ListBox（参考图样式高度定制，ListBox 默认样式会冲突），需要手动给 container 加/移除 `Active` class。

## 踩坑记录（R32）

1. **`IClipboard.TryGetTextAsync` 需要 `using Avalonia.Input.Platform`** — 缺这个 using 会报 "IClipboard 不包含 TryGetTextAsync" 错误（看似该方法是 IClipboard 的，实际是扩展方法）。
2. **`SearchInput.Focus()` 不能在构造函数调** — 窗口未显示，焦点设不上。要在 `Opened` 事件里调（每次 re-show 都重新 focus）。
3. **`_suppressFilterOnce` 等未用字段会触发 CS0649 警告** — NativeAOT 要求 0 警告，删掉未用字段。
4. **`LauncherCard` 名字不存在** — 早期 plan 里假设有 LauncherCard 控件，实际 SettingsWindow 里启动器分区叫 `LauncherSection`（StackPanel），BringIntoView 调它即可。
5. **`EntrySaved` 签名必须带 name**（R23 已踩过）— R32 Spotlight 复用同一套，无新坑。

## 测试

- `tests/SelectionAssistant.Core.Tests/Input/SpotlightTriggerSettingsTests.cs` — 9 个 Fact（Default/Normalize/Validate/ToDisplayText）
- `tests/SelectionAssistant.Core.Tests/Configuration/SpotlightTriggerStoreTests.cs` — 10 个 Fact（missing/roundtrip/disabled/atomic/schemaVersion/not-object/corrupt/invalid-settings/partial/too-large）

## CLI 探针

无新探针。Spotlight 是纯 UI 消费者，所有底层路径已被 R23 探针覆盖（`--probe-launcher-list` / `--probe-icon-extract`）。
