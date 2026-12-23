# Changelog

本文件记录 BYH（By Your Hand）的版本演进。格式参考 [Keep a Changelog](https://keepachangelog.com/)，版本号遵循 [Semantic Versioning](https://semver.org/)。

每个版本的完整开发细节见 `docs/BACKLOG-roadmap.md` 对应批次段落；审查与修复进度见 `docs/AUDIT-findings.md`。

---

## [Unreleased]

### 产品方向

- **macOS 移植已取消。** 经 Mac 端实际调研，BYH 的核心能力（全局快捷键、UIA 文本捕获、低级鼠标/键盘 hook、DPAPI 密钥加密）深度依赖 Win32，跨平台移植成本远超收益。BYH 定位为 **Windows 专属**工具；Mac 上的同类需求由独立项目按 Mac 原生范式专项开发，不再共用代码库。`Platform.Abstractions` 抽象层作为 Windows 内部的解耦设计保留，但不再以「Mac 移植」为目标。

### 新增

- **剪贴板多选批量标签与分组。** 多选模式下右键不再空转：在选中的条目上右键弹出批量菜单（未选中的条目被右键时先单选它，资源管理器习惯），包含「添加标签…」（带历史标签自动补全，图文通用）、「移除标签 ›」（按选中项共有标签并集列出，部分携带时标 `(k/n)`）、「移动到… ›」（上半内置分类自动/链接/代码/命令/敏感仅对文字项生效、全图片选择置灰；下半左侧自定义分组 tab 图文通用，点击未全部分配的分组=全部加入，已全部分配显示 `✓` 点击=全部移出，底部「新建分组并加入选中项…」一步建 tab 并归入）和原有「删除 N 项」（仍走二次确认）。底部多选工具条新增「加标签」「移动到…」按钮；多选下 `Ctrl+T`/`Ctrl+M`/`Ctrl+R` 从单条光标行改为作用于整个选区；新增 `Ctrl+单击` 进入/增减多选（不再只有 500ms 长按一条路）。批量打标签/分组后**保持多选模式**，可连续整理；若条目因当前 tab/标签筛选变化而离开视图，会自动从选区中剔除，防止误操作不可见条目。底层新增纯函数 `ClipboardEntryBatch` 与 `ClipboardTagStore.AssignMany/UnassignMany`，服务层一批一次锁、一次落盘并写 `[ClipboardHistory]` 批量日志（替代逐条写 N 次全量历史 JSON）。
- **托盘右键菜单「启动 LHM 温度监控」。** 和设置页按钮共用同一条链路（`SelectionRuntime.StartLhm` → `LauncherRunner` → `ShellExecuteEx runas`，照常弹 UAC），路径取当前设置、留空回退到随包 `tools\LibreHardwareMonitor`；LHM 在线时该项置灰，避免再起一个实例，由功耗轮询循环每一拍刷新。设置窗通常没开，所以同步结果（"正在启动…" / "找不到程序"）写进托盘 tooltip，下一拍会被实时功耗覆盖。菜单构建同时抽成 `BuildTrayMenu()`，从此条目可以脱离托盘外壳单独检查。实测：右键托盘图标读到的条目顺序为 Open BYH Settings / Open Config Folder / Open Screenshot Gallery / **Start Libre Hardware Monitor（在线时 enabled=False）** / Restart / Exit。
- **截图相册多选 + 一键批量删除。** `Ctrl+单击` 增减选中、`Shift+单击` 连选区间（锚点为上一次普通单击的图）、`Ctrl+A` 全选、`Esc` 取消选择、点空白清空；选中 ≥2 张时左下角浮出「已选 N 张 · Delete 删除 · Esc 取消」。`Delete` 作用于整个选区：确认框文案按数量切换「删除 N 张截图？」，**再按一次 `Delete` 一次删完**（沿用既有的两次确认 + 按住不连删保护）。实现上把「光标」（`_selected`，预览/复制/置顶/Enter 作用的对象）与「选区」（`HashSet`）拆开，`IsSelected` 通过 `Classes.selected="{Binding IsSelected}"` 绑定到卡片 —— 顺带补上了此前**完全没有视觉反馈**的选中状态。选中标记做到一眼可辨（第一版只有一圈淡金描边，实测太淡）：卡片外框 2px 深棕 `ByhAccentBrush` + 缩略图上 2px 香槟金内环 + 12% 金色蒙层 + 右上角金色 ✓ 角标，四层叠加且全部 `IsHitTestVisible=False`，不影响点击命中的落点。删除改为逐张 try/catch：某张被占用不会中断整批，失败的图连同它的选中状态一起留在列表里供重试，并写 `Gallery delete: N of M file(s) could not be removed` 日志。右键菜单：右键的图在当前选区内则删整个选区，否则只删右键那张。同时**取消悬停即选中**（悬停只留金色高亮）——悬停驱动光标会在鼠标划过网格时悄悄清掉多选。进入大图会把选区收敛为该图；`←/→` 翻页时选区随之移动。

### 调整

- **截图相册点击语义互换**：单击 = 只选中（不再延迟 220ms 弹大图），**双击 = 打开大图**；原来的「双击删除」取消，删除只保留 `Delete` 键与右键菜单两条路径。顺带删掉 `SingleClickOpenDelayMs` / `_pendingOpenTimer` / `CancelPendingOpen` 整套延迟开图机制，点击路径不再有「第二击要赶在 220ms 内」的隐式约定。相册底部提示同步改为「单击选中 · 双击查看 · Delete 删除 · Esc 关闭」。
- **删除当前预览图时自动关闭大图**：`PerformDelete` 在移除条目前判断大图是否正显示该文件，是则 `ClosePreview()` —— 不再出现「图已删掉但大图还开着、`N / M` 计数也停在旧值」的状态。

### 修复

- **构建门禁修复与知识收尾（neat-freak，2026-12-23）。**
  - **CI `/warnaserror` 因 `NU1903` 挂掉的隐患**：`ILCompiler <10.0.14` 命中 2026-11-03 披露的 Brotli 高危漏洞 `CVE-2026-111497`（`GHSA-p3jp-9v83-76w9`），SDK 10.0.302 默认解析 ILCompiler `10.0.10`，`dotnet build -c Release /warnaserror` 本地实测报错。在 `SelectionAssistant.App.csproj` 显式钉 `<RuntimeFrameworkVersion>10.0.16</RuntimeFrameworkVersion>`（ILCompiler 随之升到 10.0.16），已验证 CI 原样 `restore` + `/warnaserror` build **0 警告 0 错误**，NativeAOT publish 0 警告且二进制 `--probe-policy` 正常。
  - **大面积过期文档一次性对齐代码真相**（清理 `QuickToolsWindow` 退役、Ocean Eyes 懒 OCR、设置页 8 导航页与 Provider CRUD 所在页、REQ-036 未合并分支状态等错误信息）：
    - 退役面板清理：R40 起 `QuickToolsWindow` 已删除，但 `00/01/02/04/07/08/09` 共 7 篇架构文档仍在描述「`Ctrl+Alt+Q` 弹 QuickTools 面板 → 点按钮 → 回弹面板 OCR」。统一改为现役链路：`Ctrl+Alt+Q` → `RegionSelectOverlay` → `HideForCapture()`（Win32 同步移屏）→ `ToolbarWindow` 签名模式（**R41 懒 OCR**：按键才 OCR）→ 动作键分发。自定义功能现在在工具条 `More` 展开区。
    - 更正的错误事实：① 设置页是 **8 页**（Dashboard / General / Functions / Vision / Tts / PowerMonitor / Launcher / ClipboardHistory），Provider CRUD 在 **`Functions`（动作）** 页而非已不存在的「Translation」页；`SelectProviderForEditing` 切 `Functions`；默认尺寸 `1320×840`（最小 `1240×720`）。② `ResultWindow` 是 `Topmost + Activate` 且带 400ms grace（不是 NOACTIVATE）；工具条内置键默认 `R`/`C`/`S`，`V` 粘贴已于 R41 删除；模板默认键 `F` 翻译 / `Z` 总结 / `J` 解释。③ 归档文本**只在非空搜索时可见**，只有系统淘汰进归档（手动删除/清除不进，无 30 天定时规则）。④ `clipboard-history.json` 同时存文本和图片元数据；README 补 `tts.json`/`models-cache.json`。⑤ `05` 原子写示例从「先 `File.Delete` 再 `Move`」改为真实代码的 `File.Move(temp, path, overwrite: true)`，修正两个不存在的 Loader 路径。⑥ `09` 修正 Spotlight 用 `PinyinSearchHelper` 三段匹配（非 `Contains`）、图标走 `launcher-icons/` 磁盘缓存、Spotlight 启动 `selection=null`。⑦ 删除 `08` 末尾 20 多个从未入库且磁盘已不存在的 `artifacts/qa/*.png` 死路径清单，修正 `TextBox` focus 样式描述（默认透明边框 + tint，仅 `.Bordered` 用 2px 边框）与两个 UIA 开关混淆的代码注释。⑧ `AGENTS.md` 当前状态段去掉 6 段日期流水账，压缩为现役机制要点；`CONTRIBUTING`/`ci.yml` 测试数（981）与 P/Invoke（69/122）同步。
  - **REQ-036 / REQ-027 状态写实**：各文档原先统一写「REQ-036 未实现」会误导接手者从零重写——`main` 上确实未实现，但本地未推送分支 `feat/REQ-036-screenshot-direct-translate` 上有 3 个独有提交（`97d4347`/`0f5b755`/`641b438`）的原型实现（落后 main 63 个提交，用户决定先保留不推、以后先同步 main 再继续）；已在 `AGENTS.md`、`README.md`、`00`、`10`、`BACKLOG` 头部和本机 `project.md` 统一写明精确位置与处理方式。reqbase YAML 状态未手改（状态机领地），其漂移（如 `REQ-039` 代码已上线但仍 `dispatched`/`in_progress`）已如实标注。
  - **顺带记录已知的模板快捷键持久化特性**：内置模板 shortcut 清空（省略字段）后重载会被 `PromptTemplateSet.FromList` 回填默认 `F`/`Z`/`J`（代码注释与文档已写明，未改行为）。
- **剪贴板多选按 `Esc` 退不出、只能点「取消」（2026-12-23）。** 三个叠加原因：① 右键批量菜单（或任何 `Popup`）用 `Esc` 关闭后，Avalonia 的键盘焦点停留在已脱离视觉树的菜单/弹出框根上；多选下 `SearchInput` 已被禁用、行 `Border` 不可获焦，于是后续所有按键（Esc、`Ctrl+A`、快捷键）都被死菜单吞掉，只有点到「Cancel」等真按钮才能拿回焦点。修复：窗口内加一个 0×0 不可见的 `KeyFocusSink` 焦点锚点，所有 `ContextMenu`/`Popup` 统一经 `CreateContextMenu()`/`OpenPopup()` 打开，关闭后若无其他菜单/弹窗且窗口仍可见则把焦点拉回锚点；进入多选禁用搜索框后立刻聚焦锚点；弹窗卡片补隧道 `Esc` 处理。② `OnWindowKeyDown` 的 `Esc` 把「退出多选」排在「关闭已打开弹窗」之前，导致删除确认框弹出时按 Esc 先把多选退掉、确认框却留在屏幕上；改为严格分层（先关确认框/输入框等弹窗 → 再退多选 → 再收起展开行 → 最后隐藏窗口），并在 `ExitMultiSelectMode()` 兜底关掉确认框。③ `RefreshClipboardHistoryWindow` 默认改为 `preserveMultiSelect: true`（仅新打开窗口显式传 `false`），避免多选期间后台剪贴板变动或置顶/标签刷新把选区静默冲掉。实机截图逐步核对通过。
- **设置页「启动 LHM」按了没反应（2026-10-31）。** 按钮本身是好的：`StartLhm` 确实发出了提权启动，UAC 也弹了（日志 `launch issued ... (UAC prompted)`）。真正没起来的是 LHM 自己——随包分发的 `tools\LibreHardwareMonitor` 只有 45 个文件里的 16 个，**漏掉了 `LibreHardwareMonitor.exe.config`**，而它唯一的绑定重定向是 `System.Resources.Extensions 4.0.0.0 → 10.0.0.3`。缺了这条，`Aga.Controls` 的嵌入资源在 `MainForm.InitializeComponent()` 里加载时抛 `FileLoadException 0x80131040`（清单定义与引用不匹配），进程在主窗体构造完成前就崩了，Windows 事件日志留下两次 CLR20r3（12:02:56 / 12:03:50）。已补全整个目录（41 文件，含 exe.config、satellite 目录与全套依赖 DLL），并把「整目录随包拷贝」写进 `SelectionAssistant.App.csproj`（`CopyToPublishDirectory`，排除 `LHM.zip` / `*.pdb` / `*.xml`），publish 不再依赖手工复制。验证：用 .NET Framework 4.8 宿主直接读 `Aga.Controls.Properties.Resources.check` —— 无重定向时 `FileLoadException 0x80131040`，带上 exe.config 后返回 `Bitmap`。
- **截图相册 / 置顶截图「复制」实际粘贴不出图（2026-10-30）。** 两条复制路径都只调 `Win32Clipboard.SetPng`，写的是注册格式 `PNG`；Word / Paint / 资源管理器粘贴图片读的是 `CF_DIB`（格式 8）——于是写入"成功"、日志写 "copied"、剪贴板里却没有任何进程能粘出来的图。改为统一走 `GalleryImageClipboard.CopyPng` → `SetImageDibAndPng`（CF_DIB + CF_PNG 在同一个 open/empty/set 序列里原子写入，与 Enter 保存同一条路径），并**校验返回值**：放不上时日志明确写 `clipboard rejected the image`，不再谎报成功。**根因还有第二层**：`PngToDibConverter` 依赖 Avalonia 12.1 的 `Bitmap.CopyPixels`，对普通截图抛 `ArgumentOutOfRangeException("stride")`（实测 2776×1525 / Bgra8888 / stride=width*4 即抛），异常被吞成 `null`，导致所有图片复制静默降级为 CF_PNG。PNG 解码现改用 SkiaSharp（Avalonia 自带、AOT 安全、不依赖窗口平台），4K 以内截图可稳定写出 DIB；超过 32 MiB 上限时仍自动降级为 PNG-only 而不是失败。验证：同一张图用旧路径写入后外部进程 `Clipboard.GetImage()` 拿到空，用新路径写入后读到 2776×1525 位图。
- **截图相册删除确认支持键盘 `Delete` 二次确认。** 相册里按 `Delete` 先弹确认框，**松开后再按一次 `Delete` 即直接删除**（原来第二次按 `Delete` 只是把确认框关掉重开）；确认框的「删除」按钮与第二次 `Delete` 走同一个 action，不会出现两条路径行为分叉。防误触：确认框只在**开框那次按键松开后**才武装（`KeyUp` 武装），**按住 `Delete` 不会连删**；取消/点框外关闭都会清掉捕获的删除目标，不会隔次误删。确认框按钮改为 `Focusable=false`，键盘焦点始终留在相册窗口，避免鼠标点过按钮后按键丢失。提示文案同步说明「再按一次 Delete 也可确认」。

### 发布

- **2026-12-23 内测发布包刷新（含 ILCompiler 10.0.16 补丁与修订后的快速上手）。** 同名 `dist/BYH-v0.1.0-post-20261030-内测.zip` 原地重打（30,420,935 B，SHA-256 `469D6C46…`，47 条目，标准 Optimal Deflate，CRC 校验通过）：`BYH.exe`（29,502,976 B，SHA-256 `6CDB109A…`，与 `artifacts/publish/win-x64-nativeuia` 现役逐字节一致；基于 `RuntimeFrameworkVersion=10.0.16` / ILCompiler 10.0.16 构建）+ 3 个原生 dll + `tools\LibreHardwareMonitor`（递归 41 文件，含 exe.config）+ `providers.example.json` + **已修订的 `快速上手.md`**（与 `docs/快速上手.md` 逐字节一致）。现役进程已用该构建重启并实机确认钩子、剪贴板服务正常启动。
- **2026-12-23 内测发布包刷新（含多选 Esc 焦点修复）。** 同名 `dist/BYH-v0.1.0-post-20261030-内测.zip` 原地重打（30,419,152 B，SHA-256 `FAD2FDEA…`，47 条目，标准 Deflate）：`BYH.exe`（29,501,440 B，SHA-256 `99112C1E…`，与 `artifacts/publish/win-x64-nativeuia` 现役构建逐字节一致）+ 三个原生库 + `tools\LibreHardwareMonitor`（41 文件）+ `providers.example.json` + `快速上手.md`。
- **2026-12-23 内测发布包刷新（含剪贴板多选批量标签/分组）。** 同名 `dist/BYH-v0.1.0-post-20261030-内测.zip` 原地重打（30,417,536 B，SHA-256 `75A336A8…`，47 条目，标准 Deflate 压缩以保证 Windows 资源管理器直接可解压）：`BYH.exe`（29,495,808 B，SHA-256 `E5E88191…`，与 `artifacts/publish/win-x64-nativeuia` 现役构建逐字节一致）+ 三个原生库 + `tools\LibreHardwareMonitor`（41 文件）+ `providers.example.json` + 更新后的 `快速上手.md`。CRC 校验通过。
- **2026-10-31 内测发布包刷新（含托盘「启动 LHM」）。** `dist/BYH-v0.1.0-post-20261030-内测.zip`（27,439,218 B，SHA-256 `978BFA60…`，47 条目）：`BYH.exe`（29,414,912 B，SHA-256 `36FE5C0C…`，等于 `artifacts/publish/win-x64-nativeuia` 的现役构建）+ `av_libglesv2` / `libHarfBuzzSharp` / `libSkiaSharp` 三个原生库 + `tools\LibreHardwareMonitor`（41 文件完整目录，含 `LibreHardwareMonitor.exe.config`）+ `providers.example.json`（取 `docs/` 现役版）+ `快速上手.md`。压缩包 CRC 校验通过、exe 与发布目录逐字节一致；旧的内测包（7-29 `v0.1.0`）与 `dist/` 里的散装旧 exe/dll 已删除。
- **`docs/快速上手.md` 入库。** 原 `dist/快速上手.md` 是内测用户上手说明且**从未进过版本控制**（与 README 中文内容 92% 不重叠），现移入 `docs/`：补当前构建标识、剪贴板图片上限（0=不限）/Pin/图片不归档的说明、开机自启改到「设置 → 通用 → 开机自启」、发布包与快速上手互相指路。


- **剪贴板图片上限可关闭（2026-10-30）。** 「最大图片条数」填 **0 = 不限**（新增提示文案，中英三件套同步）：关闭按张数淘汰后不再自动删图，旧图片由用户手动删除。语义落在 `ClipboardHistorySettings.Normalize/Validate`（0 原样保留，非 0 值仍夹在 [5,500]），淘汰规则抽成 Core 纯函数 `ClipboardHistoryStore.EvictImagesToMax`（`maxImages <= 0` 直接原样返回，最老非置顶优先、置顶豁免、文本不受影响）以便脱离 Win32 单测；服务层只负责删文件与记日志。**注意**：总量上限 `maxEntries`（默认 1000）仍然生效，条数到顶时最老的**图片**照样会被 LRU 挤掉并删除文件——现在这条路径也会写日志。
- **剪贴板图片生命周期日志（2026-10-30）。** 此前图片的采集、淘汰、删除**全程无日志**，导致「图片怎么不见了」事后完全无法追溯（本次排查即卡在这里）。现在记录：① `Image captured: clip-<hash>.png <w>x<h> png=<n>B dib=<n>B source=<proc>`；② `Image cap eviction: dropped N image(s) (cap=50|unlimited, remaining=M). Removed: <id(image,file)>…`；③ `Total cap eviction: …`（总量 LRU 挤掉的图片）；④ 用户删除类：`Deleted entry <id> (kind=image|text, imageFile=…)`、`Deleted N selected entries (M image file(s))`、`Cleared all non-pinned entries (X text, Y image)`、`Cleared N entries older than the selected one (…, M image file(s) deleted)`；⑤ 启动/设置日志把 0 渲染成 `maxImages=unlimited`，避免把 0 读成缺陷。每条最多列 10 个条目，避免大批量操作刷爆日志。
- **开机自启选项（设置 → 通用）。** 新增「开机自启」开关：开启后写入 `HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run`（用户级注册表，无需管理员），登录 Windows 时自动拉起 BYH。注册表为真相源——若用户在任务管理器 / Windows 设置里手动禁用，启动时以注册表为准回写 `startup-options.json`，开关显示与实际一致。组策略或杀毒软件拦截写入时优雅降级，提示「启用失败」而非崩溃。新增 `IAutoStartManager` 平台抽象 + `WindowsRunAutoStartManager` 实现，沿用了 Ocean Eyes / 剪贴板历史的设置流水线（record → store → App 接线 → 设置卡片 + i18n）。
- **剪贴板长按多选（REQ-031）。** 长按条目进入批量编辑状态，支持逐项选择、选择全部、取消全选和批量删除；普通单击、双击与右键菜单保持原行为。
- **剪贴板 tag 徽章可点击过滤 + 搜索 tag 命中前置（REQ-043）。** 行内的粉色 EntryTag（如 `AWS`）和橄榄色 CustomTag（如 `#工作`）徽章现在可点击——点任意徽章即在搜索框上方出现一个过滤 chip（`🏷 <name> ✕` / `# <name> ✕`），列表立即只显示带该 tag 的条目；chip 单一互斥，点别的徽章替换，点 chip 或 ✕ 清除。搜索时凡是 token 命中 tag 字段的条目整组排在只命中正文的前，组内仍按时间倒序。新增 `ClipboardMatchScore` + `ClipboardMatchRanker`（Core 纯函数三键稳定排序），`ClipboardSearchIndex.ScoreMatch` 在原布尔 `IsMatch` 基础上附带 TagHit 信号（语义不变，14 例 parity 测试保护）。纯 UI/视图行为，App 层零改动，过滤 chip 会话级不持久化。
- **选词工具栏「朗读」快捷播报（TTS）。** 选词工具栏新增「朗读」按钮，默认 `S` 快捷键，把当前选区文本送 MiniMax T2A 合成语音并通过 Windows MCI 播放。语音按书写体系自动路由（CJK / 拉丁），缺 mmx key 时回退到全局密钥；同 R99 一样受 i18n + 焦点吞键哨位保护。
- **功耗监控（PowerMonitoring，默认关闭）。** BYH 周期性 HTTP 轮询用户配置的 Libre Hardware Monitor Web Server 拉取实时功率 / 温度，托盘 tooltip 显示 W / kWh，按梯形积分把瞬时功率累计成 Wh / kWh 落盘，温度超过阈值时 TTS 播报 mp3 警音（5°C 滞回防抖），每分钟写入 `power-history.jsonl`。纯 HTTP、无 LHM 客户端依赖、无提权，NativeAOT 安全。
- **手机卡片接入实时功耗数据 + 托盘两行 tooltip。** 设置中心右侧的「手机式状态卡」原先后 4 页是翻译/视觉/剪贴板/启动器的功能摘要，现在改为功耗实时数据页（CPU / GPU / System / Energy），与已上线的 PowerMonitoring 同源。底部 dock 4 个按钮换名但图标外观保持原样（五边形/树叶/信封/齿轮），Overview 第一页不动。字段映射直接取自 `PowerSnapshot` 的 dock 分组：CPU 页（封装功率/核心温度/总负载/最大核心负载/频率）、GPU 页（功耗/温度/负载/核心频率/显存频率）、System 页（12V/5V/3.3V/内存功耗与温度/CPU 与 GPU 风扇/电池功率与百分比/两块 SSD 温度）、Energy 页（仅瞬时合计功率）。传感器字段为 null（测不到）时整行隐藏，LHM 离线时 4 页统一显离线提示。同时把托盘 hover tooltip 从单行 W/kWh 改为两行——上排 CPU/GPU 功率 + SSD1 温度，下排 CPU/GPU 温度 + SSD2 温度（SSD 只有温度字段、无功率）。实现：`App.axaml.cs` 的 `PowerMonitorLoopAsync` 轮询回调在原 `UpdateTrayTooltip(snap)` 后增调 `_settingsWindow?.UpdatePhonePowerViews(snap)`；`SettingsWindow.axaml.cs` 新增公共方法按页/按行做 null-aware 显隐；i18n 三件套删 21 旧 phone key、新增 power key（最终 36/36/36 对齐）。
- **剪贴板行快捷键 + 托盘点击恢复设置窗口（2026-08-10）。** 剪贴板行新增 `Ctrl+T` 添加标签、`Ctrl+M` 移动到（分类+自定义标签扁平列表）、`Ctrl+R` 移除标签三个快捷键；托盘点击恢复/置顶已打开的设置窗口；「翻译」+「视觉」导航合并为单一「模型」页（Provider 增删改 + 视觉/OCR 子卡片，控件 x:Name 与数据模型零改动）。右键菜单构建逻辑提取为 `PopulateMoveToItems` / `BuildMoveToMenu` 等纯函数，菜单行为不变。
- **功耗「启动 LHM」按钮 + `LhmExePath` 路径设置。** 功耗设置卡片新增「启动 LHM」按钮和 LibreHardwareMonitor.exe 路径字段（文本框 + 浏览选择）。LHM 离线（8085 不可达）时点击即可按管理员拉起——LHM 清单自带 `requireAdministrator`，复用 LauncherRunner 既有的 740→runas→UAC 回退，零新增平台代码。按钮仅在 LHM 真正可达（Connected）时置灰，卡死的 LHM 仍可重新拉起。`LhmExePath` 落 `power-monitoring.json`（无 schemaVersion 变更，缺省空串）。

### 性能

- **剪贴板超长内容检索（REQ-030）。** 将搜索索引构建和查询移出 UI 线程，加入查询版本取消与按需正文匹配；27 万字符级条目不再随每次键入同步扫描全文。
- **剪贴板搜索二次提速（REQ-033）。** 普通历史取消固定 100ms 输入等待，超长正文预览改为常量级分配、展开正文按需生成，并消除打开窗口时的重复索引构建。搜索/默认列表分别只实例化首批 12/16 条，退格扩大结果集时复用现有控件，清空最后一个搜索字符不再同步重建约 60 个复杂条目。
- **托盘空闲时裁剪工作集。** 托盘常驻应用呈突发负载（选词捕获、剪贴板缩略图、设置窗口），随后数小时空闲；GC 回收对象但不主动归还工作集，任务管理器长期显示峰值内存。新增 3 分钟 DispatcherTimer，仅在无弹窗可见（应用回到托盘）时调用 psapi `EmptyWorkingSet`，绝不在动作中途触发。纯提示性调用——失败静默吞掉，不承载任何逻辑（新增 P/Invoke 按惯例用 `[DllImport]`，与 App 层既有两处一致）。

### 兼容性

- **Warp 选区捕获（REQ-029）。** 对 `warp.exe` 增加专用 `Ctrl+Shift+C` 复制策略与 120ms 剪贴板稳定等待；Warp 的 GPU/WebView 剪贴板没有 Win32 owner 时，在明确的 Warp 策略中按序号变化 + 稳定文本受控接受，其他应用仍保留严格 owner 校验。新增 `--probe-process-policy <pid>` 诊断探针。
- **Zed（GPUI）选区捕获。** Zed 的 GPUI 渲染面发布复制时不带 owner HWND（一次逻辑复制产生 7 个剪贴板事务：`CF_UNICODETEXT` + 两个 “GPUI internal *” 自定义格式 + 合成的 `CF_TEXT`/`CF_OEMTEXT`/`CF_LOCALE`），owner 校验无法把写入归因到源进程，默认策略在读文本前即拒绝，表现为「Zed 里划词不弹工具栏」。新增 opt-in 的 `ProcessCapturePolicy.AllowOwnerlessClipboardResult` 策略开关（默认关闭），在 `WindowsSelectionTextCapture` 中与既有 Warp 的 `CtrlShiftCOnly` 条件并列下发；内置 `zed` 进程规则开启该开关并把 `HistorySuppressionCount` 提高到 8 覆盖多事务写入，复制键链保持默认 `Ctrl+Insert → Ctrl+C`（Zed 接受注入键盘）。Warp 行为不变，其他应用仍拒绝 ownerless 写入。

### 修复

- **剪贴板图片采集补上 BI_BITFIELDS（2026-10-30）。** `DibToPngConverter` 原先只认 `BI_RGB` 24/32bpp，而 .NET/System.Drawing、部分浏览器和带 alpha 的截图工具往剪贴板放的是 **`BI_BITFIELDS`**（32bpp 带 RGBA 掩码，或 16bpp 5-6-5）——这类图会被静默跳过，日志只留一行 `Image capture skipped: unsupported DIB format.`，等于根本没进历史。现在支持：掩码在 40 字节头之后（12/16 字节尾随，用「payload 长度 − 像素字节数」精确判定 3 还是 4 个掩码，不靠猜像素数据）或内嵌于 V2/V3/V4/V5 头（`biSize` ≥ 52，掩码固定偏移）；按掩码取通道并按位宽缩放到 8bit；带 alpha 掩码但 alpha 字节全 0 的生产者按不透明处理（否则贴出来是全透明图）；`BI_JPEG`/`BI_PNG` 等仍返回 null 由调用方跳过。**实测**：同一张 32bpp 掩码图修复前记 `unsupported DIB format`，修复后 `Image captured: clip-…png 64x40 png=172B dib=10292B`。新增 7 个单测（32bpp 掩码与 BI_RGB 输出逐字节一致、16bpp 565 缩放、V5 头、全零 alpha、24bpp 掩码/无掩码/截断拒绝）。
- **剪贴板图片设置不落盘（2026-10-30）。** `ClipboardHistorySettingsStore` 的 `Load`/`Save` 只处理 `enabled / autoPasteEnabled / maxEntries / excludeProcessNames / maskSensitiveEnabled / windowWidth / windowHeight`，完全漏了 `captureImagesEnabled` 与 `maxImageEntries`——设置页的「图片上限」「采集图片」开关只写进内存里的 record，重启即回默认值（50 / 开），用户看不出自己改过；而同一张卡的「保存」会立刻触发 `EvictImagesToMax()`，若把上限填小再保存，最老的一批图片**当场连 `.png`/`.dib` 永久删除**，事后设置页又显示默认 50，等于删除得无声无息且无痕迹。补上两个字段的读写（缺键回退默认，旧文件照常加载），新增 `ClipboardHistorySettingsStoreTests`（保存→加载往返、旧格式文件回退默认、`0` 往返）。
- **大尺寸 Ocean Eyes 截图稳定性（REQ-028）。** 为 BGRA/DIB/PNG 路径增加尺寸上限和 checked 算术，修正 `SetClipboardData` 句柄所有权释放竞态，并加入 `tools/monitor-byh-crash.ps1` 监控探针。受控 2880×1620、3840×2160、4000×3000 和 6000×4000 场景均未复现崩溃；6000×4000 会安全返回诊断失败。
- **剪贴板 Delete 键删条目有时失效（REQ-044）。** 窗口打开焦点落在搜索框、方向键导航不移走焦点，导致焦点始终在 `TextBox` 内，裸 `Delete` 被 `TextBox` 当作「向前删一个字符」吃掉并标记 Handled，事件不冒泡到窗口级 `OnWindowKeyDown`——只有搜索框为空 / 光标在末尾时 Delete 才生效，这就是「有时」失效的来源。与此前 R99「加 tag 偶尔失效」是同一焦点吞键根因。复用 R99 的 Tunnel 修法：在 `SearchInput` 上以 `InputElement.KeyDownEvent` + `RoutingStrategies.Tunnel` + `handledEventsToo: true` 订阅，在 `TextBox` 冒泡处理之前先拿到键，只拦裸 `Delete`（`KeyModifiers.None`），调共享的 `HandleDeleteKey`。修饰键组合（Ctrl/Ctrl+Shift + Delete）仍归文本编辑；Backspace 故意不拦，永远是文本编辑键。
- **选词工具栏打字/编辑时自动隐藏。** 此前选中文字弹出工具栏后，若用户直接打字、按 Backspace/Delete 删除、或按方向键移动光标，工具栏会一直浮在原处挡住输入。现在工具栏可见时，按下任意「非动作」的字符键 / 编辑键 / 导航键（且无 Ctrl/Alt/Shift/Win 修饰键按下）会立即隐藏工具栏，同时按键照常生效给源应用。动作键（翻译/总结/复制等）、修饰键组合（Ctrl+C 等）、Esc、Ocean Eyes 模式行为不变。
- **Ocean Eyes 注释框 Enter 保存偶发失败（REQ-040）。** 注释对话框按 Enter 偶发「已保存但未落盘」——快速连按的 Enter 会触发两次保存路径，且对同一注释的两次写入按毫秒时间戳争抢。加固：先做幂等 gate（同 Id + 同 Content 的编辑直接去重），再以毫秒时间戳做稳定幂等键，强制单次写盘成功。
- **Speak 设置选项卡崩溃（REQ-041）。** 设置 → Speak 打开后偶发白屏，根因在 `ShowSettingsPage` 路由表缺少 `Tts` title 的分支，路由落入默认 catch → 触发对未初始化 view-model 的 null 解引用。补齐 Tts 分支，与 Vision / Translation 对齐。
- **Speak 密钥状态显示与实际不符（REQ-042）。** 之前 Speak 设置只显示「已配 / 未配」二值化状态，实际来源可能不同（`ByhSecret` BYH 私钥库 / `MmxConfig` MiniMax 配置文件）。改为 `TtsCredentialSource` 枚举（ByhSecret / MmxConfig / None），UI 同步显示来源，避免用户误以为未配。
- **剪贴板右下角快捷键提示跑位。** 剪贴板历史弹窗底部的快捷键提示行（↑↓ 选择 / 双击粘贴 / 右键菜单 / Esc 关闭）位置错乱，直接移除该 `NormalFooter`；同区的长按批量操作栏（`MultiSelectToolbar`）保留。进/出多选模式时切换该提示显隐的两行引用一并删除，4 个随之成为孤儿的 i18n key（`Clip_FooterSelect/Paste/Menu/Close`）从三件套同步移除（32/32/32）。
- **非搜索刷新把剪贴板选中条目重置回顶部（2026-08-10）。** `ApplyFilterResults` 在 tag/group/pin/favorite 等非搜索刷新时把选中条目重置回列表顶部；改为按 Id 找回保持选中，真正的搜索仍跳到首个匹配。
- **剪贴板图片条目 tag/徽章行重复。** 图片条目渲染了两排相同的 tag/徽章行：IsImage 块内自有的 meta 行 + 未按 `!IsImage` 过滤的通用文本行 meta 行（且 ToRow 把 GroupLabel 设为 “Image”，徽章也跟着重复）。将通用 meta 行用 `!IsImage` 门控；文本行不变，图片永不归档故 Archived 徽章无损失。

### 验证

- 2026-08-01 主线合并后的全量测试：**736/736 通过**（Core 581、Windows Integration 105、Providers 50）；Release build 0 warning / 0 error；REQ-029 NativeAOT QA 发布成功。Warp 真机日志在 20:34–21:08 多次确认 `source=SimulatedCopyCtrlShiftC`、`ownerless=True`，成功捕获 5–1636 字符。
- 2026-08-02 将当前 `main` 重新 NativeAOT 发布并同步到 `artifacts/publish/win-x64-nativeuia`；正式实例从该路径重启，Warp 进程策略探针确认 `CtrlShiftCOnly`、稳定等待 120ms，用户随后确认正式版本真机测试正常。
- 2026-08-02 合并 REQ-030 / REQ-031 后全量测试：**752/752 通过**（Core 597、Windows Integration 105、Providers 50）；Release build 0 warning / 0 error；NativeAOT 正式产物 SHA-256 `3787A04A0C91FE8A02FE335C6071DE545DCA6000678E38CEDED2A9F6DD30CE17`。
- 2026-08-02 REQ-033 支线验收：**754/754 通过**（Core 599、Windows Integration 105、Providers 50）；Release build 0 warning / 0 error；NativeAOT 发布成功，用户确认剪贴板连续检索及清空查询恢复流畅。
- 2026-08-09 TTS / PowerMonitoring 合并后全量测试：**954/954 通过**（Core 784、Windows Integration 119、Providers 51）；Release build 0 warning / 0 error；NativeAOT 发布成功（29.3 MB，0 IL 警告）。新增 TTS 朗读功能、功耗监控功能、Ocean Eyes Enter 保存修复、Speak 选项卡崩溃修复与密钥状态修复。
- 2026-08-09 手机卡片功耗数据 + 托盘两行 tooltip 合并后：i18n 三向 36/36/36 对齐，Release build 0 warning / 0 error，954 项测试全绿（i18n parity 守卫未动），NativeAOT 发布 0 IL 警告。已部署 `artifacts/publish/win-x64-nativeuia/BYH.exe`。
- 2026-08-15 Zed ownerless 捕获 + 图片行修复 + 启动 LHM + 空闲工作集裁剪合并后全量测试：**956/956 通过**（Core 783、Windows Integration 122、Providers 51）。Zed 真机验证：12:32 运行日志 `ownerless=True`，划词成功捕获并弹工具栏；图片条目单排 meta 行确认；已部署 `dist/BYH.exe` 与 `artifacts/publish/win-x64-nativeuia/BYH.exe`（当前运行实例即该构建）。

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
