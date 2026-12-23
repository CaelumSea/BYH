# 07 · 构建 / 发布 / 运行

> **改构建配置/发布/启动/探针前先读本文件。**

---

## 构建

```powershell
Set-Location 'C:\dvr\gh-kb\MyProjects\BYH'
dotnet restore SelectionAssistant.slnx
dotnet build SelectionAssistant.slnx -c Release --no-restore /warnaserror --nologo  # 与 CI 同门禁，0 警告
dotnet test SelectionAssistant.slnx -c Release --no-build --nologo                  # 当前 981/981（Core 801 / Providers 51 / Windows 集成 129）
```

**ILCompiler / NU1903 注意**：`SelectionAssistant.App.csproj` 显式钉了 `<RuntimeFrameworkVersion>10.0.16</RuntimeFrameworkVersion>`。原因是 NativeAOT 的 `Microsoft.DotNet.ILCompiler` 跟随 `RuntimeFrameworkVersion` 解析（SDK 10.0.302 默认给 10.0.10），而 `<10.0.14` 的 ILCompiler 在 2026-11-03 披露 Brotli 高危漏洞 `CVE-2026-111497`（`GHSA-p3jp-9v83-76w9`），CI 开 `/warnaserror` 会直接报 `error NU1903`。以后升级 .NET SDK 时留意同步抬高此版本（不要靠关审计压警告）。

## NativeAOT 发布

```powershell
# 杀掉运行中的实例（否则 exe 被锁）
Get-Process -Name 'BYH' -ErrorAction SilentlyContinue | Stop-Process -Force

# 直接发布到标准产物路径
dotnet publish src\SelectionAssistant.App\SelectionAssistant.App.csproj `
  -c Release -r win-x64 --nologo -o artifacts\publish\win-x64-nativeuia
```

**必须带 `-o` 发布**：`BYH.cmd`、桌面快捷方式（`create-launchers.ps1` 生成）都指向 `artifacts\publish\win-x64-nativeuia\BYH.exe`。不带 `-o` 只写到 `bin\Release\net10.0-windows\win-x64\publish\`，快捷方式会启动旧构建。

**产物**：`artifacts\publish\win-x64-nativeuia\`
- `BYH.exe`（NativeAOT 原生二进制；exe 名跟随 `<AssemblyName>BYH</AssemblyName>`，任务管理器进程名亦为 `BYH`）
- `av_libglesv2.dll`、`libHarfBuzzSharp.dll`、`libSkiaSharp.dll`（3 个原生 dll 必须与 exe 同目录）
- `tools\LibreHardwareMonitor\`（顶层 30 个文件 + 11 个子目录，**递归共 41 个文件**；含 `LibreHardwareMonitor.exe.config`）

**要求**：0 AOT/裁剪警告（TrimMode=full）。

**`tools\LibreHardwareMonitor` 是随包第三方工具，必须整目录**：源目录不入库（见 `.gitignore`）。实测完整解压目录**顶层有 34 个文件 + 11 个子目录，递归共 45 个文件**；csproj 用 `CopyToPublishDirectory` 递归拷贝但 `Exclude` 掉 `LHM.zip`、`*.pdb`、`*.xml`（顶层正好各排掉 `LHM.zip`、2 个 `.pdb`、1 个 `.xml` 共 4 个文件，本地化子目录原样保留），所以发布目录**顶层 30 个文件 + 11 个子目录、递归共 41 个文件**。发版前保证本地源目录是完整的 45 文件解压结果即可。

**漏掉 `LibreHardwareMonitor.exe.config` 会让 LHM 建窗即崩**——里面只有一条绑定重定向（`System.Resources.Extensions 4.0.0.0 → 10.0.0.3`），缺了它 `Aga.Controls` 的嵌入资源抛 `FileLoadException 0x80131040`，用户看到的是「UAC 通过了但软件没起来」。新机器上：解压上游 LHM release 到 `tools\LibreHardwareMonitor\` 再 publish，**不要手工挑文件复制**。

## 正式 Release 包与分享包（dist）

自 **`v0.3.0`** 起，GitHub Release 正式资产与本地 `dist/` 分享包统一为**完整 zip**，命名 `BYH-<版本>-win-x64.zip`（例如 `BYH-0.3.0-win-x64.zip`）。发版步骤：

1. 确认 csproj `<Version>` / `<FileVersion>` / `<InformationalVersion>` 已改为 `<版本>` 并打对应 tag `v<版本>`（三者与 `CHANGELOG.md` 同步）。
2. 停掉运行中的 `BYH.exe`，跑上面的标准 `dotnet publish ... -o artifacts\publish\win-x64-nativeuia`。
3. 组包（**平铺根目录**，不要多套一层文件夹）：
   - publish 目录里的全部文件（`BYH.exe` + `av_libglesv2.dll` / `libHarfBuzzSharp.dll` / `libSkiaSharp.dll` + `tools\LibreHardwareMonitor\` 递归 41 文件，含 `LibreHardwareMonitor.exe.config`）；
   - `docs\providers.example.json` → 包根 `providers.example.json`；
   - `docs\快速上手.md` → 包根 `快速上手.md`（共 47 个条目）。
   用标准 Optimal Deflate 压缩（.NET `ZipFile.CreateFromDirectory(..., CompressionLevel.Optimal, ...)` 或等价工具，确保 Windows 资源管理器可直接解压）。
4. 校验：`BYH.exe` 与 publish 目录逐字节一致、zip CRC 通过、含 `exe.config`；算 zip 的 SHA-256 与字节数写进 `CHANGELOG.md` 对应版本的「发布」小节。
5. 上传 GitHub Release（附 `--latest`；notes 里写完整 SHA-256 与「**解压整个 zip 后运行，勿单独拷走 BYH.exe**」提示）：

```bash
gh release create "v<版本>" "dist/BYH-<版本>-win-x64.zip" --title "v<版本>" --notes-file release-notes.md --latest
```

`dist/` 不入库。历史 `v0.1.0` / `v0.2.0` Release 只传了裸 `BYH.exe`（缺原生 dll 与 LHM 目录），仅为历史保留；**不要再发裸 exe 作为 Release 资产**。

## 启动入口

| 方式 | 路径 |
|---|---|
| 桌面快捷方式 | `桌面\BYH.lnk`（`create-launchers.ps1` 生成） |
| 项目根脚本 | `BYH.cmd`（双击运行） |
| 直接 exe | `artifacts\publish\win-x64-nativeuia\BYH.exe` |
| 托盘重启 | 托盘右键 → "重启 BYH"（`RequestRestart`：spawn 新进程 + 退出旧的） |

**单实例锁**：`Program.Main` 命名 Mutex（`Global\BYH_ByYourHand_SingleInstance`）；第二个实例静默退出。托盘「重启 BYH」（`--restart` 参数链路）会先 spawn 新进程再退出旧进程，新进程对 Mutex 释放有一个短 grace 等待，不会因此自杀。

## 探针命令（CLI 工具，跳过单实例锁）

```
--open-settings                    启动后打开设置
--probe-uia                        UIA 可用性
--probe-bounds <x> <y>             UIA 元素边界
--probe-uia-region <x> <y> <w> <h> UIA 框内文本扫描
--probe-policy                     进程策略
--probe-process-policy <pid>       指定进程的捕获策略
--probe-translation                MyMemory 翻译
--probe-translate-speed [text]     真实联网测速（需配置 Provider + 密钥）
--probe-vision [x y w h]           R24 视觉 OCR 端到端（截图→OCR，需 vision.json + Provider + 密钥）
--probe-ocr-raw <x> <y> <w> <h>    输出 OCR 原始响应（模型诊断）
--probe-save-region <x> <y> <w> <h> 保存选区截图探针
--probe-ocean-eyes-save ...        Ocean Eyes 保存/剪贴板探针
--probe-ocean-eyes-history ...     Ocean Eyes 历史记录探针
--probe-clipboard <hwnd> <pid> <text>   剪贴板回退
--probe-capture <hwnd> <pid> <text>      取词
--probe-icon-extract ...           启动器图标提取探针
--probe-launcher-list              列出启动器条目
--probe-launcher-run ...           启动器执行探针
--set-secret <reference> <value>         写 DPAPI 密钥（不回显）
```

**R24 视觉 OCR 探针**（`--probe-vision`）：不经过选词会话，直接截屏幕区域 → PNG → 调 `vision.json` 配的 OCR 模型 → 打印识别文字 + 耗时。是验证轨道 B① 新代码（截图编码 + 多模态 OCR）的唯一 CLI 手段。退出码：0=有文字，2=空，3=配置/网络错。
- 用法：`--probe-vision`（默认截屏幕中心 300×150）或 `--probe-vision 100 100 50 50`
- 前提：`providers.json` 有对应 Provider 条目、`vision.json` enabled=true、密钥已 `--set-secret`
- 示例配置见 `docs/vision.example.json`、`docs/providers.example.json`

## create-launchers.ps1

项目根的 `create-launchers.ps1` 重新生成桌面快捷方式 + BYH.cmd（幂等，覆盖旧）。重新发布后路径不变则无需重跑。

## 启动流程（Program.Main → App）

```
Program.Main(args)
  ├── --probe-* / --set-secret 分支 → 执行后 return（不进单实例锁）
  ├── 命名 Mutex 单实例锁（第二实例退出；--restart 带 Mutex 释放等待）
  └── BuildAvaloniaApp().StartWithClassicDesktopLifetime(args)
        → App.OnFrameworkInitializationCompleted
          ├── 加载 ui-language.json 等语言设置（在 new 任何窗口之前）
          ├── 创建常驻 7 个 Window（Toolbar/Result/Settings/Prompt/Spotlight/ClipboardHistory/OcrText）+ RegionSelectOverlay + TrayIcon
          ├── 应用持久化的 Spotlight / 剪贴板窗口尺寸；接线各窗口事件（设置页 CRUD、剪贴板 Paste/Tag/Pin 等）
          ├── _regionOverlay 事件（RegionSelected → OnRegionSelected；ConfirmedEnterPressed → RequestOceanEyesSave；右键重画 → ResetForRedraw）
          ├── SelectionRuntime 启动：鼠标钩子、剪贴板监听（ClipboardHistoryService）、功耗监控轮询（默认关）
          └── 注册独立全局热键（WindowsGlobalHotKey，各自后台消息循环线程）：
                Ocean Eyes：ocean-eyes.json（旧 quick-tools.json 自动迁移）→ 默认 Ctrl+Alt+Q → OnOceanEyesTriggered → RegionSelectOverlay
                可选 chord：_chordDetector.ChordDetected（MouseChordEnabled，默认关）→ 同样进 Ocean Eyes
                启动器 Spotlight：spotlight-trigger.json → 默认 Ctrl+Alt+Space → OnSpotlightTriggered（toggle SpotlightWindow）
                剪贴板历史：clipboard-history-trigger.json → 默认 Ctrl+Alt+V → OnClipboardHistoryTriggered（toggle ClipboardHistoryWindow）
```

## 关键文件

| 文件 | 职责 |
|---|---|
| `App/Program.cs` | 入口；探针分支；单实例 Mutex；启动 Avalonia |
| `App/App.axaml.cs` | 常驻窗口 + RegionSelectOverlay + TrayIcon + 四路热键；事件接线；重启；退出 |
| `App/SelectionRuntime.cs` | 组合根；钩子/会话/Provider/PromptTemplate 生命周期 |
| `App/SelectionAssistant.App.csproj` | NativeAOT 配置；AvaloniaResource（图标） |
| `App/App.axaml` | FluentTheme + 跨程序集 Ivory Jade StyleInclude |
| `UI/Themes/IvoryJade.axaml` | 主题资源；必须由 NativeAOT 正确嵌入 |
| `create-launchers.ps1` | 生成桌面快捷方式 + BYH.cmd |

## 改动检查清单

- [ ] 改构建：保持 `/warnaserror` 0 警告；TrimMode=full；升级 SDK 时确认 `RuntimeFrameworkVersion`（ILCompiler）≥ 已修补漏洞版本。
- [ ] 改发布：先停旧 `BYH.exe` 进程再 `dotnet publish ... -o artifacts\publish\win-x64-nativeuia`（不带 `-o` 时快捷方式跑旧版）；确认 `tools\LibreHardwareMonitor\LibreHardwareMonitor.exe.config` 在发布目录里。
- [ ] 改启动：保持单实例锁；探针分支在锁之前 return。
- [ ] 改图标：替换 Assets/app-icon.png + .ico；csproj AvaloniaResource；重发布。
