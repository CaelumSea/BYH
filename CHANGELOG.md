# Changelog

本文件记录 BYH（By Your Hand）的版本演进。格式参考 [Keep a Changelog](https://keepachangelog.com/)，版本号遵循 [Semantic Versioning](https://semver.org/)。

每个版本的完整开发细节见 `docs/BACKLOG-roadmap.md` 对应批次段落；审查与修复进度见 `docs/AUDIT-findings.md`。

---

## [Unreleased]

---

## [0.3.0] — 2026-12-23

自 `v0.2.0`（tag `b0d8a17`）以来的正式版本。**首个随 Release 附带完整 zip（含原生库 + 完整 `tools\LibreHardwareMonitor` + 快速上手）的版本**——此前 `v0.2.0` 只传裸 `BYH.exe`，不含 LHM 与原生库目录。本节条目均已核对提交在 `v0.2.0` 之后。

### 新增

- **剪贴板多选批量标签与分组。** 多选模式下右键不再空转：在选中的条目上右键弹出批量菜单（未选中的条目被右键时先单选它，资源管理器习惯），包含「添加标签…」（带历史标签自动补全，图文通用）、「移除标签 ›」（按选中项共有标签并集列出，部分携带时标 `(k/n)`）、「移动到… ›」（上半内置分类自动/链接/代码/命令/敏感仅对文字项生效、全图片选择置灰；下半左侧自定义分组 tab 图文通用，点击未全部分配的分组=全部加入，已全部分配显示 `✓` 点击=全部移出，底部「新建分组并加入选中项…」一步建 tab 并归入）和原有「删除 N 项」（仍走二次确认）。底部多选工具条新增「加标签」「移动到…」按钮；多选下 `Ctrl+T`/`Ctrl+M`/`Ctrl+R` 从单条光标行改为作用于整个选区；新增 `Ctrl+单击` 进入/增减多选（不再只有 500ms 长按一条路）。批量打标签/分组后**保持多选模式**，可连续整理；若条目因当前 tab/标签筛选变化而离开视图，会自动从选区中剔除，防止误操作不可见条目。底层新增纯函数 `ClipboardEntryBatch` 与 `ClipboardTagStore.AssignMany/UnassignMany`，服务层一批一次锁、一次落盘并写 `[ClipboardHistory]` 批量日志（替代逐条写 N 次全量历史 JSON）。
- **剪贴板图片上限可关闭（2026-10-30）。** 「最大图片条数」填 **0 = 不限**（中英 i18n 同步）：关闭按张数淘汰后不再自动删图，旧图片由用户手动删除。语义落在 `ClipboardHistorySettings.Normalize/Validate`（0 原样保留，非 0 值仍夹在 [5,500]），淘汰规则抽成 Core 纯函数 `ClipboardHistoryStore.EvictImagesToMax`（`maxImages <= 0` 直接原样返回，最老非置顶优先、置顶豁免、文本不受影响）。**注意**：总量上限 `maxEntries`（默认 1000）仍然生效，条数到顶时最老的图片照样会被 LRU 挤掉并删除文件（该路径同样写日志）。
- **截图相册多选 + 一键批量删除。** `Ctrl+单击` 增减选中、`Shift+单击` 连选区间、`Ctrl+A` 全选、`Esc` 取消选择、点空白清空；选中 ≥2 张时左下角浮出「已选 N 张 · Delete 删除 · Esc 取消」。`Delete` 作用于整个选区，**再按一次 `Delete` 一次删完**（松开开框按键后才武装、按住不连删）。实现上把「光标」（`_selected`）与「选区」（`HashSet`）拆开，`IsSelected` 通过 `Classes.selected` 绑定到卡片，选中态用 2px 深棕外框 + 2px 香槟金内环 + 12% 金色蒙层 + 右上角金色 ✓ 角标四层叠加（全部 `IsHitTestVisible=False`）。逐张 try/catch 删除：单张被占用不中断整批，失败图保留选中状态供重试并写日志；右键在选区内删整组、否则只删右键那张；取消悬停即选中，避免划过网格时清掉多选；进入大图或翻页时选区同步收敛/跟随。
- **截图相册删除确认支持键盘 `Delete` 二次确认。** 相册按 `Delete` 弹确认框后，松开再按一次 `Delete` 即直接删除；确认按钮与第二次 `Delete` 走同一 action，按钮 `Focusable=false` 保持键盘焦点在相册窗口。
- **托盘右键菜单「启动 LHM 温度监控」。** 与设置页按钮共用 `SelectionRuntime.StartLhm` → `LauncherRunner` → `ShellExecuteEx runas`（UAC 提权），路径取设置值、留空回退到随包 `tools\LibreHardwareMonitor\LibreHardwareMonitor.exe`；LHM 在线时该项置灰（每拍轮询刷新），同步结果写进托盘 tooltip。菜单构建抽成 `BuildTrayMenu()` 便于独立检查。
- **功耗「启动 LHM」按钮、`LhmExePath` 设置与随包默认回退。** 功耗设置卡片新增「启动 LHM」与路径选择（落 `power-monitoring.json`），离线时可手动选 exe 拉起；后续（`7be683f`）支持留空自动回退到随包目录，开箱即用，且多选工具条移到列表底部第 4 行不再遮挡条目（`44ea255`）。
- **TTS 音色拆分中文 / 英文 / 混合。** 朗读设置从单一音色下拉拆为中、英、混合三个音色选项（`99d91d0`）。

### 调整

- **截图相册点击语义互换与预览联动**：单击 = 只选中（移除原 220ms 延迟开图机制），**双击 = 打开大图**；取消「双击删除」，删除只保留 `Delete` 键与右键菜单；删除当前正在预览的图片时自动关闭大图（不再出现图没了预览还在、计数停在旧值）。
- **设置页 Provider 入口与剪贴板快捷键整理。** Provider 增删改并入「动作」（`Functions`）页，OCR 保持在「视觉」（`Vision`）页（移除旧 `Translation` 独立导航页，形成现役 8 导航页结构）；剪贴板行支持 `Ctrl+T` 加标签、`Ctrl+M` 移动到、`Ctrl+R` 移除标签（本版本多选下已升级为批量）；托盘点击恢复/置顶已打开的设置窗口；右键菜单构建逻辑抽成 `PopulateMoveToItems` 等纯函数。

### 性能

- **托盘空闲时裁剪工作集。** 新增 3 分钟 DispatcherTimer，仅在无弹窗可见（应用回到托盘）时调用 psapi `EmptyWorkingSet` 归还物理工作集，绝不在动作中途触发；失败静默吞掉，不承载逻辑。

### 兼容性

- **Zed（GPUI）选区捕获。** 新增 opt-in 策略开关 `ProcessCapturePolicy.AllowOwnerlessClipboardResult`（默认关闭），在 `WindowsSelectionTextCapture` 中与 Warp 的 `CtrlShiftCOnly` 并列下发；内置 `zed` 进程规则开启该开关并把 `HistorySuppressionCount` 提高到 8，覆盖 GPUI 无 owner HWND 的多事务剪贴板写入，复制键链保持默认 `Ctrl+Insert → Ctrl+C`。Warp 行为不变，其他应用仍拒绝 ownerless 写入。

### 修复

- **剪贴板多选按 `Esc` 退不出、只能点「取消」。** 三个叠加原因：① 右键批量菜单（或任何 `Popup`）用 `Esc` 关闭后，Avalonia 键盘焦点停留在已脱离视觉树的菜单/弹出框根上；多选下 `SearchInput` 已禁用、行 `Border` 不可获焦，后续所有按键都被死菜单吞掉。修复：窗口内加 0×0 焦点锚点 `KeyFocusSink`，所有 `ContextMenu`/`Popup` 统一经 `CreateContextMenu()`/`OpenPopup()` 打开并在关闭后回落焦点到锚点（无其他弹窗且窗口可见时），进入多选禁用搜索框后立刻聚焦锚点，弹窗卡片补隧道 `Esc`。② `OnWindowKeyDown` 把「退多选」排在「关弹窗」之前，确认框弹出时按 Esc 先退了多选却把确认框留在屏幕上；改为严格分层（先关确认框/输入框等弹窗 → 退多选 → 收展开行 → 隐藏窗口），`ExitMultiSelectMode()` 兜底关闭确认框。③ `RefreshClipboardHistoryWindow` 默认 `preserveMultiSelect: true`（仅新打开窗口传 `false`），避免后台剪贴板变动或刷新把选区静默冲掉。实机截图逐步核对通过。
- **截图相册 / 置顶截图「复制」实际粘贴不出图。** 原两条路径只写注册格式 `PNG`，而 Word/Paint/资源管理器读 `CF_DIB`；且 `PngToDibConverter` 用 Avalonia 12.1 `Bitmap.CopyPixels` 对普通截图抛 `stride` 异常被吞，导致静默降级。改为 `GalleryImageClipboard.CopyPng` → `SetImageDibAndPng`（CF_DIB + CF_PNG 同一次剪贴板开闭原子写入，校验返回值），PNG 解码改用 SkiaSharp（AOT 安全），超 32 MiB 才降级为 PNG-only。
- **「启动 LHM」确认 UAC 后软件没起来（LHM `exe.config` 缺失）。** 随包 LHM 曾只有部分文件，漏了 `LibreHardwareMonitor.exe.config`（其中 `System.Resources.Extensions 4.0.0.0 → 10.0.0.3` 绑定重定向缺失会让 `Aga.Controls` 嵌入资源加载抛 `FileLoadException 0x80131040`、LHM 建窗前秒退）。已改为 csproj `CopyToPublishDirectory` **整目录随包拷贝**（排除 `LHM.zip`/`*.pdb`/`*.xml`，发布目录递归 41 文件，含全部卫星语言目录与 `exe.config`）。
- **剪贴板图片设置不落盘。** `ClipboardHistorySettingsStore` 漏读写 `captureImagesEnabled` 与 `maxImageEntries`，导致改完重启即回默认，且把上限填小保存会当场永久删掉超出部分的旧图。已补齐读写（缺键回退默认）并加往返单测。
- **剪贴板图片采集补上 `BI_BITFIELDS`。** `DibToPngConverter` 原先只认 `BI_RGB`，带 alpha/掩码来源（System.Drawing、部分浏览器、截图工具）的 32bpp `BI_BITFIELDS` 图被静默跳过。现支持尾随 12/16 字节掩码与 V2–V5 内嵌头掩码、按位宽缩放、全零 alpha 按不透明处理（新增 7 项单测）。
- **剪贴板图片生命周期日志。** 补齐采集、按图片上限淘汰、总量 LRU 淘汰、单删/批量删/清空/清除更老等全路径日志，并把 `maxImages=0` 在日志里输出为 `unlimited`。
- **剪贴板交互细节修复：** 非搜索刷新（tag/group/pin/favorite）按 Id 保持选中不再跳回顶部；图片条目去掉重复的 tag/徽章行；移除位置错乱的底部快捷键提示行并清理 4 个孤儿 i18n key；搜索框持焦时 `Ctrl+Tab` 切换分类 tab 失效修复（`72b02a6`）。

### 工程、构建与文档

- **CI 门禁 `NU1903` 修复**：`ILCompiler <10.0.14` 命中 Brotli 高危漏洞 `CVE-2026-111497`（SDK 10.0.302 默认解析 `10.0.10`，在 `/warnaserror` 下直接报错）。csproj 显式钉 `<RuntimeFrameworkVersion>10.0.16</RuntimeFrameworkVersion>`（ILCompiler 升到 10.0.16），本地 CI 原样 restore + build **0 警告 0 错误**。
- **CI Actions 升级消 Node 20 警告**：`actions/checkout@v4 → @v7`、`actions/setup-dotnet@v4 → @v6`（均使用 `node24` 运行时）；`bug_report.yml` 版本占位同步为 `0.3.0`；csproj `Version` / `FileVersion` / `InformationalVersion` 升到 `0.3.0`（`AssemblyVersion` 按约定保持 `0.1.0.0`）。
- **大面积过期文档一次性对齐代码真相**：清理 7 篇架构文档中已退役的 `QuickToolsWindow` 现役描述，改为现役 `RegionSelectOverlay` → `ToolbarWindow`（R41 懒 OCR，按动作键才识别）链路；核准设置页 8 页结构与 Provider CRUD 所在 `Functions` 页、`ResultWindow` 焦点/grace、工具栏键位（`R/C/S` 内置，`F/Z/J` 模板默认）、归档只在非空搜索可见、原子写 `File.Move(..., overwrite: true)`、Spotlight 拼音搜索与图标缓存等事实；删除 `08` 中 20 多个不存在的 `artifacts/qa/*.png` 死路径。
- **reqbase 暂时停用与分支状态写实**：reqbase 自 2026-12-23 起暂时停用（`project.md` / `AGENTS.md` 标明其 YAML 与 `phase`/`TASK` 状态仅供参考，不再走状态机）；`REQ-036` 明确标注 `main` 未实现、原型在本地未推送分支 `feat/REQ-036-screenshot-direct-translate`（先保留不推，以后先同步 `main` 再继续），`REQ-027` 运行时换肤明确未实现。
- **已知特性备注与快速上手入库**：内置模板快捷键清空后重载会被 `PromptTemplateSet.FromList` 回填默认 `F`/`Z`/`J`（代码注释与 `04` 文档已写明，行为未改）；`docs/快速上手.md` 自 `dist/` 移入版本库并随发布 zip 分发。

### 发布

- **正式 Release 包 `BYH-0.3.0-win-x64.zip`**（30,420,956 字节，SHA-256 `B371B93775E1F8F9AF61626B190A8FC11B9C8DC0216FD61BDACFE0725D162251`，47 条目，标准 Optimal Deflate，CRC 与逐字节比对通过）：包含 `BYH.exe`（`FileVersion` `0.3.0.0`、`ProductVersion` `0.3.0+736bd992c5…`，SHA-256 `11563BC0F90922A5255362003948C15D86B0ECC6F9C7C23D6483B24657028F5B`）+ `av_libglesv2.dll` / `libHarfBuzzSharp.dll` / `libSkiaSharp.dll` + `tools\LibreHardwareMonitor` 完整目录（41 文件，含 `LibreHardwareMonitor.exe.config`）+ `providers.example.json` + `快速上手.md`。zip 由 tag `v0.3.0` 指向的发布提交 `736bd99` 编译（`ProductVersion` 内嵌该 commit 前缀）；本条 SHA-256 回填提交在其之上，不改变 zip 内容。分发于 GitHub Release `v0.3.0`（Latest）与本地 `dist/BYH-0.3.0-win-x64.zip`（同一份字节，替代旧 `BYH-v0.1.0-post-20261030-内测.zip` 命名）；旧 `v0.2.0` Release 页顶部附裸 exe 警示并指向本版完整包。

### 验证

- 本地 Release `build /warnaserror` 0 警告 0 错误，测试 **981/981**（Core 801 / Providers 51 / Windows 129）通过；NativeAOT publish 0 IL 警告（ILCompiler 10.0.16）。zip 在独立临时目录解压后 `BYH.exe --probe-policy` 探针正常运行，`BYH.exe` 与部署到 `artifacts/publish/win-x64-nativeuia` 的现役构建逐字节一致。
- 历史验证记录（均晚于 `v0.2.0` tag）：2026-08-09 手机卡片功耗数据 + 托盘两行 tooltip 合并后 i18n 三向对齐、954 项测试全绿、NativeAOT 发布 0 IL 警告；2026-08-15 Zed ownerless + 图片行修复 + 启动 LHM + 空闲工作集裁剪后 **956/956 通过**（Core 783 / Windows 122 / Providers 51），Zed 真机 `ownerless=True` 捕获成功。

---

## [0.2.0] — 2026-08-09

Tag `b0d8a17`（2026-08-09 07:21 +0800）。以下特性均在 tag 树内（当年 CHANGELOG 未切 `0.2.0` 段，一直留在 `Unreleased` 里，本次按 `git merge-base` 祖先关系归位）。**此 tag 的 GitHub Release 只上传了裸 `BYH.exe`，不含 `tools\LibreHardwareMonitor`**。

### 产品方向

- **macOS 移植已取消。** BYH 核心能力（全局快捷键、UIA 文本捕获、低级鼠标/键盘 hook、DPAPI 密钥加密）深度依赖 Win32，定位为 **Windows 专属**工具；`Platform.Abstractions` 作为 Windows 内部解耦保留。

### 新增

- **选词工具栏「朗读」快捷播报（TTS）。** 工具栏新增「朗读」按钮（默认 `S`），走 MiniMax T2A 合成并用 Windows MCI 播放；语音按书写体系路由（CJK / 拉丁），缺 mmx key 时回退全局密钥。
- **功耗监控（PowerMonitoring，默认关闭）。** HTTP 轮询用户配置的 Libre Hardware Monitor Web Server 拉取实时功率/温度，托盘 tooltip 显示 W/kWh，梯形积分累计 Wh/kWh，超温播 mp3 警音（5°C 滞回），每分钟写 `power-history.jsonl`；纯 HTTP、无 LHM 客户端依赖、NativeAOT 安全。
- **开机自启选项（设置 → 通用）。** 写 `HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run`（免管理员），以注册表为真相源回写 `startup-options.json`，拦截时优雅降级提示。新增 `IAutoStartManager` / `WindowsRunAutoStartManager`。
- **剪贴板长按多选（REQ-031）。** 长按进入批量编辑状态，支持逐项选择、全选、取消全选和批量删除；普通单击、双击与右键保持原行为。
- **剪贴板 tag 徽章可点击过滤 + 搜索 tag 命中前置（REQ-043）。** 点击行内 tag 徽章弹出过滤 chip 收窄列表；搜索命中 tag 的条目排在只命中正文之前（`ClipboardMatchScore` / `ClipboardMatchRanker`）。

### 性能

- **剪贴板超长内容检索（REQ-030）。** 索引构建与查询移出 UI 线程，带查询版本取消与按需正文匹配，超长条目不再卡输入。
- **剪贴板搜索二次提速（REQ-033）。** 取消固定 100ms 等待，预览改常量级分配、正文按需生成，首批只实例化 12/16 条并复用控件，消除打开窗口时的重复索引构建。

### 兼容性

- **Warp 选区捕获（REQ-029）。** `warp.exe` 使用专用 `Ctrl+Shift+C` 策略与 120ms 稳定等待，受控接受 ownerless 结果（其他应用仍严格校验 owner）；新增 `--probe-process-policy <pid>` 探针。

### 修复

- **大尺寸 Ocean Eyes 截图稳定性（REQ-028）。** BGRA/DIB/PNG 路径加尺寸上限与 checked 算术，修正 `SetClipboardData` 句柄所有权竞态，超大尺寸安全返回诊断失败而非崩溃。
- **剪贴板 Delete 键删条目有时失效（REQ-044）。** `SearchInput` 隧道订阅裸 `Delete`，在 `TextBox` 吞键前处理；修饰键组合与 Backspace 仍归文本编辑。
- **选词工具栏打字/编辑时自动隐藏。** 工具栏可见时按非动作字符/编辑/导航键立即隐藏工具栏，按键照常交给源应用。
- **Ocean Eyes 注释框 Enter 保存偶发失败（REQ-040）。** 幂等 gate 去重 + 毫秒时间戳稳定幂等键，单次写盘成功。
- **Speak 设置选项卡崩溃与密钥状态不准（REQ-041 / REQ-042）。** 补 `ShowSettingsPage` 的 `Tts` 路由分支消除空引用崩溃；新增 `TtsCredentialSource`（ByhSecret / MmxConfig / None）如实显示密钥来源。

### 验证（v0.2.0 tag 时点记录）

- 2026-08-01 主线合并后 **736/736**（Core 581 / Windows 105 / Providers 50）；2026-08-02 合并 REQ-030/031 后 **752/752**、REQ-033 验收 **754/754**。
- 2026-08-09 TTS / PowerMonitoring 合并（v0.2.0 tag 基线）：全量测试 **954/954**（Core 784 / Windows 119 / Providers 51），Release build 0 警告，NativeAOT 发布 0 IL 警告。

---

## [0.1.0] — 2026-07-27

首个标记版本（"事实上的 v0.1"）。在此之前的演进全部汇总在 `docs/BACKLOG-roadmap.md` 的 120 个批次里；本条目只描述 v0.1.0 标记时刻的能力快照与关键质量门槛。

### 能力快照

- **Ocean Eyes**（区域截图 OCR）：`Ctrl+Alt+Q`，拖框选 → OCR → 标注 / 翻译 / 识别 / 贴图，UIA 辅助预填，截图自动落盘。
- **Spotlight 启动器**：`Ctrl+Alt+Space`，全局快速搜索 + 启动配置的应用/网页/命令。支持 `.lnk` 解析与 UAC 提权 fallback（`ShellExecuteEx`）。
- **剪贴板历史**：`Ctrl+Alt+V`，文本 + 图片、自动分类、手动 `GroupOverride`（联动 Sensitive DPAPI 加密）、置顶、标签、自定义 tab、全文搜索、按月归档（`clipboard-archive/YYYY-MM.json`）、schema v5。
- **工具栏**：选词后浮出，按提示词模板（翻译 / 总结 / 解释 / 自定义）调用 provider，CJK 路由检测扩展至假名 / 谚文。
- **主题**：内置 Ivory Jade 主题系统（REQ-027），CSS 变量驱动，可恢复。
- **i18n**：中英双语全覆盖，代码内手写字典（NativeAOT 安全），`StringsTests` 三向同步守卫。
- **托盘**：设置 / 配置目录 / 截图画廊 / 重启 / 退出。

### 质量门槛（v0.1.0 验证状态）

- `dotnet build` 0 警告 0 错误
- `dotnet test` **661/661** 通过（Core 532 + Providers 35 + Windows Integration 94）
- NativeAOT publish **0 trim/AOT 警告**
- 单文件 exe **28,589,568 字节**（~27.2 MB）
- 全代码库审查（P0/P1/P2/P3 共 33 条）已修 19 条，SKIP 5 条，DEFER 9 条到后续版本

### 关键架构决策（已落地）

- **NativeAOT + TrimMode=full**：所有 JSON 序列化手写 `Utf8JsonReader/Writer`，零反射；`RegexOptions.Compiled` 全部改 `[GeneratedRegex]`。
- **配置全落 `%LOCALAPPDATA%\BYH\`**：12 个 JSON store，原子替换写入（`File.Move(overwrite:true)`），4 个 store 补齐 `Validate()`。
- **Provider 安全**：API key 走 `secret://provider/{Id}` + `ISecretStore` + DPAPI，从不出现在 URL / 日志 / 异常。
- **日志滚动**：`RedactedLogger` 按 1MB 滚动保留 5 份，API key / bearer token 脱敏，启动时归档超阈值老文件。
- **单实例**：mutex `Global\BYH_ByYourHand_SingleInstance`。
- **P/Invoke 现代化（部分）**：66/112 处 `[DllImport]` → `[LibraryImport]`（Platform.Windows 项目），剩余 46 处（hook/launcher/icon 核心高风险）留作机会性迁移。

### DEFER 到后续版本的项

- **M1/M2** god-class 拆分（`ClipboardHistoryWindow.axaml.cs` ~2900 行 / `App.axaml.cs` ~2095 行）
- **L3** 无障碍 `AutomationProperties.Name`（13 个 AXAML 0 标注，需屏幕阅读器验证）
- **L8** `IManagedWindow` 公共接口（与 M1/M2 耦合）
- **M4** 剩余 46 处 LibraryImport 迁移
- 开机自启、LICENSE 文本、安装包
