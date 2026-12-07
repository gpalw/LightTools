# AGENTS.md · 协作规则

所有 agent（Claude、Codex、Gemini 及以后加入的）开工前读本文件。

## 角色
| 角色 | 谁 | 负责 | 主要写 |
| --- | --- | --- | --- |
| PO + 前端 | Claude | 需求、排期、验收分流；界面（`desktop/shared/ui`、各 `*.Layout.cs`）、使用者文档 | `docs/`、界面代码 |
| 后端 + 测试 | Codex（GPT，台式机） | 功能逻辑、构建与发布流水线、回归测试、稳定性、合并 PR | 行为代码、`*Tests.cs`、脚本、CI |
| 美术 + 业务测试 + 用户视角 | Gemini | 图标与素材；按使用者视角验收截图、流程和文档 | `assets/`、`docs/GEMINI.md` 里的报告 |
| 拍板 | 用户 Wen | 关键决策 | 在对话里回答 `docs/DECISIONS.md` |

`docs/ORDERS.md` 是唯一的开发队列，每条写明“负责”。每个 agent 只领自己名下的指令；Gemini 的任务在 `docs/GEMINI.md`。
前后端分界：`*.Layout.cs`、`Theme.cs`、`Widgets.cs` 归 Claude；其余代码归 Codex。一条需求两边都要动时，拆成两条指令并写明依赖。

## 工作方式（Codex 与 Claude 相同）
1. `git pull`，在 `docs/ORDERS.md` 里找第一条负责人是自己、状态“待执行”、依赖已完成的指令，改为“执行中（名字，日期）”并推送。
2. 新建分支 `o-编号-简短英文`，只做这一条的范围。范围外发现的问题登记到 `docs/AGENT_LOG.md` 的“问题”，不要顺手改。
3. 本地跑 `.\desktop\light-tools\build.ps1` 和 `.\desktop\light-tools\test.ps1`（Claude 无 Windows 环境时以 CI 为准），全部通过再开 PR。改了界面的，PR 描述里附截图。
4. CI 三个 Windows 流水线全绿后合并。**Claude 的前端 PR 由 Codex 跑本地测试并合并**；Codex 自己的 PR 可自行合并。合并用 squash，删除分支。
5. 在指令下写“完成（日期，PR #）”和一两句结果；在 `docs/AGENT_LOG.md` 的“执行记录”追加一行。然后做下一条。
6. 遇到需要用户决定的事（见下方“必须停下”），写进 `docs/DECISIONS.md`，把该指令标为“阻塞（Q-编号）”，跳到下一条可做的。

## Gemini 的工作方式
- 素材（A-xxx）：按 `docs/GEMINI.md` 的要求交付到 `assets/`。
- 业务验收（U-xxx）：以第一次用这个工具的普通 Windows 用户身份，看截图、README 和操作流程，报告“看不懂、找不到、不顺手”的地方。只报告现象和期望，不提代码方案。报告写在 `docs/GEMINI.md` 对应条目下，PO 负责分流。

## 必须停下来等用户
- 新功能、改变已记录的设计决定（D-xxx）。
- 对外发布：打正式 tag、发 GitHub Release、改仓库公开设置。
- 花钱、改写 git 历史、删除用户数据或仓库内容。
- 需要人工手感或视觉判断才能取舍的事。

## 代码约束
- 构建用 Windows 自带的 .NET Framework 编译器，**只能用 C# 5 语法**：不要 `?.`、`$""`、`nameof`、`=>` 成员、自动属性初始化、`out var`。
- 不引入第三方运行库或 NuGet 包。
- 回归测试通过反射引用私有字段名、控件 `Name` 和部分按钮文字。改这些之前先搜 `*Tests.cs`，必要时同步改测试并在 PR 说明。
- 界面分层：配色、字体、尺寸只改 `desktop/shared/ui/Theme.cs`；控件画法在 `desktop/shared/ui/Widgets.cs`；每个窗口 `Xxx.Layout.cs` 只放布局，`Xxx.cs` 只放行为。像素尺寸用 `Theme.S()` 包裹。详见 `desktop/shared/ui/README.md`。
- 默认离线：除了用户主动触发的截图 AI，不联网、不上传、不读剪贴板历史。新增联网行为属于“必须停下”。
- 不提交密钥、个人数据、`bin/`、测试产物。

## 文件
- `docs/ROADMAP.md`：版本目标与 1.0 完成标准。
- `docs/ORDERS.md`：开发队列（O-xxx，Codex 与 Claude 共用，按“负责”领取）。
- `docs/GEMINI.md`：Gemini 的素材（A-xxx）与业务验收（U-xxx）。
- `docs/AGENT_LOG.md`：设计决定（D-xxx）、问题（I-xxx）、执行记录。
- `docs/DECISIONS.md`：待用户决定（Q-xxx）。
- `docs/RELEASE-CHECKLIST.md`：发布前检查（由 O-004 建立）。

编号只增不复用。完成项留在原文件，超过约 40 条再移到 `docs/archive/`。
