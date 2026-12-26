# 项目规范（强制）

本文件是轻工具（LightTools）所有任务的强制依据。用户 2026-12-07 定稿（D-008）。所有 agent 开工前必须读完本文件；与本文件冲突的指令、习惯或旧文档一律以本文件为准。

## 1. 角色分离

| 角色 | 谁 | 只做 | 不做 |
| --- | --- | --- | --- |
| PO 兼前端工程师 | Claude | 写需求文档与验收标准；审查复述、测试和 PR，决定是否合并 `main`；写**前端实现代码**；为**后端**编写测试用例 | 不写后端实现；不修改或绕过前端单元测试 |
| 后端工程师兼前端测试编写者 | Codex（GPT） | 写**后端实现**；为 Claude 的前端代码编写**单元测试** | 不修改 Claude 写的后端测试；不放宽断言 |
| 美工兼集成测试工程师兼模拟用户 | Gemini | 美术素材；编写并执行**集成测试**（按真实用户流程走完全流程）；模拟用户；交付集成测试报告 | 不写业务代码；不参与单元测试，也不查看、依赖单元测试代码 |
| 外援：第二模拟用户 | Grok | 扮演不懂技术的家庭用户，用自己的 bot 读公开仓库、下载 CI 产物试用，报告交给用户转 PO；按需画插画 | 不写仓库（不提交、不开 PR、不评论），不写代码，不看单元测试代码 |
| 决策者 | 用户 Wen | 关键决策；可直接推送 `main` | — |

**前端 / 后端的边界**
- 前端：`desktop/shared/ui/`（`Theme.cs`、`Widgets.cs`）、各窗口的 `*.Layout.cs`、`desktop/light-tools/src/Shell.cs`、`HomeWindow.cs`。前端代码只放界面结构，以及“把控件事件连到后端已提供的接口”的连线，不放业务逻辑。
- 后端：其余全部代码，包括行为文件、构建与发布脚本、CI 工作流、安装包。
- 单元测试：文件名以 `Tests.cs` 结尾的文件（如 `SelfTests.cs`、`TextTests.cs`、`Tests.cs`），以及 Rust 的 `distribution/src/tests/*.rs`。Rust 测试文件由实现方在 `distribution/src/main.rs` 加一行 `#[cfg(test)] #[path = "tests/<文件>.rs"] mod <名>;` 引入；`main.rs` 里既有的内联 `mod tests` 是历史代码，只允许为新签名做机械修改，不得删改断言（D-012）。
- 分发：`distribution/`（Rust 引导程序、更新器、签名与发布脚本）属于后端。签名私钥、正式发布和生产服务器只由用户操作。
- 测试基础设施：`desktop/*/test.ps1`、`.github/workflows/light-*.yml`、`.github/workflows/distribution.yml`、`distribution/env.ps1`。归 Codex 维护，但不得借此跳过、屏蔽或放宽任何测试。
- 集成测试：`tests/integration/`，归 Gemini。

一条需求两边都要动时，PO 拆成前端、后端两条指令，写明依赖。

## 2. 需求文档与验收标准

所有需求先写成文档，再开工。开发任务写在 `docs/ORDERS.md`，Gemini 的任务写在 `docs/GEMINI.md`。每条指令必须包含：

```markdown
### O-编号 · 标题
- 负责：Codex / Claude / Gemini
- 测试：<谁写什么测试；不适用时写“不适用”并说明原因>
- 状态：…
- 依赖：…
- 内容：…
- 接口约定：<测试先写时，测试要用到的类、方法、控件名；没有就省略>
- 验收标准：
  - 完成定义：<可以逐条检查的状态>
  - 失败定义：<什么情况算没做对>
  - 禁止事项：<绝对不能做的操作>
```

缺少验收标准的指令不得开工；agent 发现缺失，应留言给 PO，不得自行补写。

## 3. 开工前复述（不符即打回）

1. 领取任务时，先在对应分支开一个**草稿 PR**，描述的第一段是 `## 验收标准复述`：用自己的话逐条复述完成定义、失败定义、禁止事项，并写出准备怎么做。此时不提交任何实现代码。
2. PO 对照原文审查：
   - 一致：PO 给 PR 打 `restate-ok` 标签，agent 开始写代码。
   - 不一致：PO 留言打回，agent 改完复述后重新提交审查，**不得开工**。
3. Codex 和 Gemini 的 PR 没有 `restate-ok` 标签，CI 检查不通过。
4. Claude 是验收标准的作者，Claude 自己的任务不需要这个标签。

## 4. 测试归属与先写测试

| 任务类型 | 谁写单元测试 | 谁写实现 | 规则 |
| --- | --- | --- | --- |
| 后端任务（负责：Codex） | Claude，基于验收标准起草断言 | Codex | Codex 不得修改 Claude 的后端测试 |
| 前端任务（负责：Claude） | Codex，必须忠实于验收标准 | Claude | Claude 不得修改或绕过 Codex 的前端测试；Codex 不得自行放宽断言 |
| 集成测试 | Gemini | — | 只看产物和验收标准，不看单元测试代码 |

流程：
1. 写测试的一方建分支 `review/<写测试的agent>/<任务号>-tests`，**只改单元测试文件**，开草稿 PR（这个 PR 不合并，只用来复述和审查）。测试要用到的接口以指令里的“接口约定”为准；在实现完成前测试编译不过或失败，属于正常情况。
2. PO 审查测试是否忠实于验收标准，确认没有放宽断言后留言“测试通过审查”。
3. 实现的一方从测试分支拉出 `review/<实现的agent>/<任务号>`，只改实现代码，直到测试通过。
4. 合并实现 PR 时，测试提交随之进入 `main`，测试 PR 关闭。
5. 测试本身有错：实现方在 PR 里说明，由写测试的一方在测试分支修改，实现方再合并过来。实现方不得自己改。

CI 会检查：`-tests` 分支只改单元测试文件，且写测试的 agent 是任务负责人的对方；实现分支上的单元测试文件必须和测试分支完全一致，没有测试分支时不得改单元测试文件。

## 5. 分支与合并

- 所有代码走评审分支：`review/<agent>/<任务号>`（实现）或 `review/<agent>/<任务号>-tests`（测试）。agent 为 `claude`、`codex`、`gemini`。例：`review/claude/O-008`、`review/codex/O-008-tests`。
- 所有改动经 PR 进入 `main`。CI 检查：格式（无 CRLF、无冲突标记）、构建与全部测试通过、不含构建产物和密钥、代码改动不超过 500 行（文档、素材、图片不计；拆不开的由 PO 加 `large-change` 标签豁免）。
- **是否合并由 PO 决定。** PO 审查通过后打 `po-approved` 标签，所有检查通过后由 GitHub 自动 squash 合并。打标签后再有新提交，批准自动撤销，必须重新审。
- **只有 PO 和用户能推送 `main`。** PO 直接推送仅限治理文档（`docs/`、`AGENTS.md`、`CLAUDE.md`）；代码同样走 PR。
- 执行状态以 PR 为准：草稿 PR 表示执行中，合并表示完成。`docs/ORDERS.md`、`docs/DECISIONS.md`、`docs/ROADMAP.md`、`AGENTS.md`、`CLAUDE.md` 只由 PO 修改，PO 在合并时更新队列状态。
- 所有 agent 共用 GitHub 账号 `gpalw`，权限上分不出是谁在推送，所以以上规则靠 CI 检查和每日简报保证。各 agent 的 git `user.name` 必须设成自己的名字（`Claude`、`Codex`、`Gemini`）。

## 6. 必须停下来等用户

- 新功能，或改变已记录的设计决定（D-xxx）。
- 对外发布：打正式 tag、发 GitHub Release、改仓库公开设置。
- 花钱、改写 git 历史、删除用户数据或仓库内容。
- 需要人工手感或视觉判断才能取舍的事。

遇到时写进 `docs/DECISIONS.md`（Codex、Gemini 写在 PR 评论里，由 PO 转写），该任务标为阻塞，先做下一条。

## 7. 代码约束

- 构建用 Windows 自带的 .NET Framework 编译器，**只能用 C# 5 语法**：不要 `?.`、`$""`、`nameof`、`=>` 成员、自动属性初始化、`out var`。
- 不引入第三方运行库或 NuGet 包（构建工具除外，如安装包用的 Inno Setup）。
- 回归测试通过反射引用私有字段名、控件 `Name` 和部分按钮文字；改这些属于改接口，必须由测试方同步修改测试。
- 界面分层：配色、字体、尺寸在 `Theme.cs`；控件画法在 `Widgets.cs`；`*.Layout.cs` 只放布局，行为文件只放行为。像素尺寸用 `Theme.S()`。详见 `desktop/shared/ui/README.md`。
- 默认离线：除了用户主动触发的截图 AI，不联网、不上传、不读剪贴板历史。新增联网行为属于“必须停下”。
- 不提交密钥、个人数据、`bin/`、测试产物。

## 8. 文件

| 文件 | 内容 | 谁写 |
| --- | --- | --- |
| `AGENTS.md` | 本规范 | PO |
| `docs/ROADMAP.md` | 版本目标与 1.0 完成标准 | PO |
| `docs/ORDERS.md` | 开发任务（O-xxx） | PO |
| `docs/GEMINI.md` | 素材（A-xxx）与集成测试任务（U-xxx） | PO 写任务，Gemini 写交付说明 |
| `docs/DECISIONS.md` | 待用户决定（Q-xxx） | PO |
| `docs/AGENT_LOG.md` | 设计决定（D-xxx）、问题（I-xxx）、执行记录 | PO；其他 agent 通过 PR 追加执行记录和问题 |
| `docs/prompts/` | Claude、Codex、Gemini、Grok 的启动指令 | PO |
| `tests/integration/` | 集成测试场景与报告 | Gemini |
| `briefs/` | 每日简报 | PO 定时任务 |

编号只增不复用。
