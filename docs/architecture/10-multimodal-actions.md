# 10 · 统一多模态动作（计划 + 未合入分支原型）

> **截至 2026-12-23 的状态：计划已合入 `main`，`main` 代码未实现；原型代码在未推送的本地分支 `feat/REQ-036-screenshot-direct-translate` 上。**
> 历史编号来自本机 reqbase `REQ-036` / `TASK-053–055`（**reqbase 已于 2026-12-23 暂时停用**，相关 YAML 与任务状态冻结、仅供参考，不再走状态机）。本文与 git 分支才是可交接的依据；**当前运行的 `main` 实例没有截图直译功能**。

## 分支现状（接手前必看）

- **分叉点**：`6f935b8`（`2026-08-02`，计划文档 merge 进 `main`）。
- **分支 `feat/REQ-036-screenshot-direct-translate`** 有 3 个 `main` 上无等价补丁的独有提交（`git cherry` 全为 `+`）：
  1. `97d4347` `feat(REQ-036): screenshot-direct translate via multimodal model` —— 核心原型：扩展 `ITranslationProvider` / `OpenAiCompatibleStreamingProvider` 支持图像请求，新增 `DirectTranslateResponseParser`、`VisionCaptureSettings` 直译开关、`ResultWindow` 原文/译文展示、`SettingsWindow` 入口，带约 400 行新增单测（合计 22 文件，+1101/−26 行）。
  2. `0f5b755` `fix(vision): refresh model list when switching provider` —— 切换视觉 Provider 时刷新模型列表。
  3. `641b438` `fix(REQ-036): non-streaming HTTP for image requests (mmx/M3 500 workaround)` —— 图像请求改走非流式 HTTP，绕开 MiniMax M3 流式 500。
- **与 `main` 的距离**：相对当前 `main` 已落后 **60+ 个提交**（`main` 侧 63 个独有提交），未推送 `origin`（远端无此分支）。
- **用户已拍板的处理方式**：分支先**不推送、不删除、不合并**；后续继续做该功能时，**先把分支同步到最新 `main`**（解决 `ResultWindow` / `SettingsWindow` / `ITranslationProvider` 等处的冲突并跑全量测试与 NativeAOT），再继续完成剩余验收。
- 下文「目标选路 / 产品合同 / 验收证据」是计划目标，不是 `main` 当前行为。

---

## 目标

让同一个兼容文本与图像输入的 Provider/Model/Secret 同时服务于 Vision 和翻译，并为 Ocean Eyes 增加单次多模态的“Translate Screenshot”。

“统一”是配置和执行能力的复用，不是将所有请求都变成图像请求。

## `main` 当前链路

```text
截图
  → OpenAiCompatibleVisionOcrClient
  → OCR 文本
  → OpenAiCompatibleStreamingProvider
  → 翻译 / 解释 / 总结
```

两个 client 可以指向同一 Provider 甚至同一 model id，但仍然是两次 HTTP 请求。OCR 丢失的排版、图标、图表上下文无法在第二次请求中恢复。

## 目标选路

| 用户操作 | 输入 | 执行路径 | 保留原因 |
|---|---|---|---|
| 普通划词翻译/动作 | 纯文本 | 文本模式，不传图 | 最低延迟、最小上传量 |
| Ocean Eyes 识别文字/复制 | 截图 | 纯 OCR 模式 | 结果可编辑、复制和复用 |
| Ocean Eyes Translate Screenshot | 截图 + 指令 | 单次直接视觉动作 | 利用排版、图标、表格和混合语言上下文 |
| 直接视觉动作失败 | 截图 | OCR → 文本动作 | 兼容不支持图像输入或结构化输出的模型 |

## 首版产品合同

- Ocean Eyes 增加 **Translate Screenshot**。一次请求返回可分别复制的原文与译文。
- 请求契约预留 Explain/Summarize 复用，首版不为每个动作复制一套传输层。
- 结构化输出不完整时降级显示原始答案，不得导致后台进程退出。
- Provider 需明确图像输入能力；不能因 `/models` 返回了某个 id 就默认视觉通道可用。
- API Key 仍只通过 `secret://provider/{id}` + DPAPI 存储，不新增多模态专用明文配置。
- 日志可记录 provider/model、耗时、输入字节数和错误类别，不记录密钥、图片 base64、OCR 正文或翻译正文。
- 沿用现有超时、取消、generation 守卫、禁止重定向和 URI-aware 路径拼接不变量。

## 任务拆分

1. **子任务 1（原编号 TASK-053）· 能力感知的统一多模态请求层**
   扩展 OpenAI 兼容请求契约，让同一 Provider/Model/Secret 可按文本或图像输入调用。
2. **子任务 2（原编号 TASK-054）· Ocean Eyes 截图直译与回退交互**
   增加入口、原文/译文结果展示和两段式回退，不改变现有纯 OCR 与划词行为。
3. **子任务 3（原编号 TASK-055）· 直达/两段式对比验收**
   用固定样本比较成功率、响应时间、原文完整性和翻译可用性，并通过 Release、全量测试与 win-x64 NativeAOT。

## 非目标

- 不删除纯 OCR。
- 不将普通划词强制转换为截图上传。
- 不假定“视觉模型”必然是优秀的文本翻译模型。
- 不在没有真机样本对比前删除独立文本 Provider 选择能力。

## 验收证据

- 固定截图样本覆盖：普通文段、混合中英文、表格/UI、小字与特殊排版。
- 同一环境记录直达与两段式的成功率、中位/尾部延迟和输出完整性。
- 验证取消、超时、不支持图像的模型、无效结构化返回和 Provider 热切换。
- Release build 0 warning，全量测试通过，win-x64 NativeAOT 发布通过，真机完成至少一轮新旧链路对比。

## 相关文档

- `01-selection-capture.md` — Ocean Eyes 截图、OCR 与回退不变量。
- `03-translation-provider.md` — 文本 Provider、SSE、密钥与热切换不变量。
- `06-security-invariants.md` — 密钥、日志、重定向和 NativeAOT 边界。
