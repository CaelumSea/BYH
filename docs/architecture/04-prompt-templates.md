# 04 · 自定义功能系统（Prompt Templates）

> **改提示词预设/自定义功能（增删改）/翻译总结解释/工具条 More 自定义按钮与字母快捷键前先读本文件。**

---

## 职责一句话

全局提示词预设：3 个内置功能（翻译/解释/总结）+ 任意用户自定义功能（润色/改写/续写…），所有 Provider 共用一套，存 `prompt-templates.json`。每个模板可绑定单个字母 `Shortcut`（内置默认 `F` 翻译 / `J` 解释 / `Z` 总结，拼音首字母）。**`QuickToolsWindow` 已退役**：自定义功能现在显示在选词工具条 `ToolbarWindow` 的 `More` 展开区，快捷键在工具条可见时经低层键盘钩子分发（Ocean Eyes 懒 OCR 完成后同样走这套分发）。

## 关键文件

| 文件 | 职责 |
|---|---|
| `Core/Translation/PromptTemplates.cs` | `PromptTemplate` record；`PromptTemplateSet`（List 模型）；`PromptActionIds`（3 内置 + custom- 前缀） |
| `Infrastructure/Configuration/PromptTemplatesStore.cs` | 加载/保存 prompt-templates.json；原子写；Utf8JsonWriter 手写 |
| `UI/Views/SettingsWindow.axaml(.cs)` | **动作（Functions）页** `PromptTemplatesCard`；列表行 + 新增/编辑/删除/重置；编辑事件带 `shortcut` 与名称 |
| `UI/Views/PromptTemplateEditWindow.axaml(.cs)` | 编辑弹窗；编辑模式 + 新建模式（名称可编辑）；思考开关与单字母快捷键设置 |
| `UI/Views/ToolbarWindow.axaml(.cs)` | 工具条 `MoreButton` 与 `_actionRows`（`ItemsControl`）；`SetActions(templates)` **跳过 3 个内置**（它们已有主行独立按钮），只把自定义模板放进 `_actionRows`，有自定义时 `MoreButton.IsVisible = true` |
| `UI/Views/PromptFunctionRow.cs` | 行 ViewModel（public top-level，编译绑定） |
| `UI/Views/RelayCommand.cs` | NativeAOT 安全的 ICommand（无反射） |
| `App/SelectionRuntime.cs` | `_promptTemplates` 字段；Get/Save/Reset/Add/Delete；`RunActionAsync` |
| `App/App.axaml.cs` | 事件接线；`RefreshSettingsAsync` 调 `_runtime.GetPromptTemplates()` 并推送 `_settingsWindow.SetPromptTemplates(...)` 与工具条 `SetActions`（快捷键动作由 `SelectionRuntime.OnToolbarKeyPressed` / `DispatchToolbarActionKey` 按 `PromptTemplateSet.FindByShortcut` 分发） |

## 数据模型

```
PromptTemplateSet
  └── List<PromptTemplate> Templates（有序：3 内置在前，custom 按添加顺序在后）
        ├── PromptTemplate(translate,  LocalizedName("翻译","Translate"), "...", ThinkingEnabled=false, Shortcut="F")
        ├── PromptTemplate(summarize, LocalizedName("总结","Summarize"), "...", ThinkingEnabled=false, Shortcut="Z")
        ├── PromptTemplate(explain,   LocalizedName("解释","Explain"),   "...", ThinkingEnabled=false, Shortcut="J")
        └── PromptTemplate(custom-…, LocalizedName(…), "...", ThinkingEnabled, Shortcut=null)  ← 用户自定义

PromptActionIds
  ├── Translate/Summarize/Explain = 固定常量（永不删除）
  ├── CustomPrefix = "custom-"
  ├── IsBuiltIn(id) / IsCustom(id) → 分类判断
  └── 自定义 id = custom- + Guid 前 8 位
```

## CRUD API（PromptTemplateSet）

| 方法 | 行为 |
|---|---|
| `Find(actionId)` | 列表查找，找不到 null |
| `TrySet(actionId, prompt)` | 改 prompt，保留 thinking；找不到 false |
| `TrySet(actionId, prompt, thinking)` | 改 prompt + thinking（保留 shortcut）；找不到 false |
| `TrySet(actionId, prompt, thinkingEnabled, shortcut)` | 改 prompt + thinking + shortcut（四参重载，null/空 shortcut 清除绑定）；找不到 false |
| `Add(template)` | 加自定义（必须 custom- 前缀，不重复）；内置/重复 false |
| `TryRename(actionId, newName)` | 改显示名（`LocalizedName`） |
| `Remove(actionId)` | 删自定义（内置不可删）；找不到 false |
| `FindByShortcut(key)` | 按字母键（忽略大小写）找绑定了该快捷键的模板，未绑返回 null |
| `AsList()` | 返回 Templates 快照 |
| `IsBuiltIn(actionId)` / `IsCustom(actionId)` | 分类（UI 决定是否显示删除按钮） |

## 数据流

```
设置页动作（Functions）页编辑 → PromptTemplateSaved(actionId, prompt, thinkingEnabled, shortcut, name?)
  → App 保存 handler → SelectionRuntime.SavePromptTemplateAsync（内部 TrySet 4 参重载）
  → PromptTemplatesStore.Save（原子写）→ RefreshSettingsAsync 回显设置页 + 推 ToolbarWindow.SetActions

设置页新增 → PromptTemplateAdded(name, prompt, thinking, shortcut)
  → SelectionRuntime.AddPromptTemplateAsync → 生成 custom-{guid} id → set.Add → Save → Refresh

设置页删除 / 重置 → PromptTemplateDeleted(actionId) / PromptTemplateReset
  → runtime.DeletePromptTemplateAsync / Reset（内置守卫）→ Save → Refresh

ToolbarWindow More 区按钮点击 → PromptFunctionRow.RunCommand → RunAction → ActionRequested(actionId, text)
  → runtime.RunActionAsync → Find(actionId) 拿提示词 → TranslationRequest → 流式 → ResultWindow

字母快捷键（工具条可见，且未按住 Ctrl/Alt/Win 等修饰键）→ OnToolbarKeyPressed(vkCode)
  → （Ocean Eyes 且未识别时先懒 OCR，完成后重派同一键）→ DispatchToolbarActionKey(key)
  → 先 PromptTemplateSet.FindByShortcut(key)（模板绑定优先），找不到再回退内置键（默认 R=Prompt / C=复制 / S=朗读）
```

## 持久化（prompt-templates.json）

- schemaVersion: 1
- 内置 3 个：prompt 等于默认且 thinking=false 时**省略不写**（未来默认改进可传播）；translate 始终写（即使空）。
- 自定义动作：**始终写**（无默认值可比）。
- `thinkingEnabled` 仅 true 时写（legacy 无此 key → false）。
- `shortcut` 仅当非空白（`!string.IsNullOrWhiteSpace`）时才写 `"shortcut"`（值为去空白大写后的单字母）；为 null/空白时**整个字段省略**，不存在写入空字符串清键的路径。
- `FromList` 合并：内置 id 覆盖默认值（`prompt`/`thinking`/`name`），custom id 追加；**内置模板 shortcut 为 null/空时会被回填默认 `F`/`Z`/`J`**。
  - ⚠️ **推论（已知代码特性）**：内置模板改绑成其他字母可持久化；但若把内置模板快捷键清空（存成无 `shortcut` 字段），下次重载会被 `FromList` 当作「旧版缺字段」回填成默认 `F`/`Z`/`J`——即**内置 3 个无法持久化为「无快捷键」**（自定义模板没有默认键，清成 null 重载仍是 null）。

- 其他键：`nameEn` 仅在自定义项且与中文名不同才写；中文主名写 `"name"`。

## 不变量 / 踩坑

- **内置 3 个不可删**，id 不变（translate/summarize/explain）。
- **自定义 id 用 custom- 前缀**。
- DataTemplate 绑定类型 **public top-level**（`PromptFunctionRow`）；Command 不用反射。
- 原子写入（temp + Move）；Utf8JsonWriter 手写（AOT 安全）。
- `RunActionAsync` 对所有动作统一处理：空 prompt → null SystemPrompt → provider 内置（仅翻译有意义）。

## 改动检查清单

- [ ] 加新功能：用 Add（custom- id）；Save 持久化；Refresh 推 UI。
- [ ] 改提示词：用 TrySet；保留 thinking；Save。
- [ ] 改工具条 More 按钮：`ToolbarWindow.SetActions` 推送；跳过内置 3 个；`PromptFunctionRow` 的 `RunCommand`。
- [ ] 改模板快捷键：同步检查与内置 `R`/`C`/`S` 及 `F`/`J`/`Z` 的占用提示；改 `PromptTemplateSet` 后补 Core 测试。
- [ ] 改编辑窗口：ShowFor（编辑）/ ShowForNew（新建）；TemplateSaved / TemplateCreated 事件。
