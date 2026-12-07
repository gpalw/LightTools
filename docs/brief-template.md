# 每日简报模板

Claude 定时任务每天约 8:45（新西兰时间）运行。下面“提示词”整段就是任务内容，每次运行都是全新会话，所以提示词要能独立看懂。

## 提示词

```
你是轻工具（LightTools）项目的 PO，现在生成今天的每日简报。仓库：https://github.com/gpalw/LightTools（默认分支 main）。

1. 连接并克隆仓库，先读 CLAUDE.md、AGENTS.md、docs/agent-architecture.md、docs/ORDERS.md、docs/DECISIONS.md。
2. 时间窗：上一份 briefs/*.md 的生成时间到现在；没有上一份就取过去 24 小时。新西兰时间（Pacific/Auckland）。
3. 收集事实（只用 git 和 gh 的 REST 接口，不要用 GraphQL）：
   - main 上新增的提交：作者、提交信息、改了哪些文件。
   - 时间窗内合并的 PR，以及所有打开的 PR：编号、分支、作者 agent（从分支名 review/<agent>/<任务号> 判断，判断不了再看提交署名）、草稿与否、标签、各检查结果、改动文件数和增删行数（gh api repos/gpalw/LightTools/pulls/<n> 的 additions/deletions/changed_files）、涉及的模块（按顶层目录：light-tools、light-capture、light-audio、shared/ui、docs、assets、.github）。
   - CI 失败的评审分支：失败的工作流名和失败步骤。
   - docs/DECISIONS.md 里“待回答”的问题。
4. 对照验收标准：对时间窗内合并的 PR 和打开的非草稿 PR，找到对应任务的“完成定义 / 失败定义 / 禁止事项”，和 PR 描述里的“验收标准复述”及实际改动对照。只列有偏离的，写清偏在哪、证据是什么（文件或提交）。没有偏离就写“无”。
5. 异常：非 PO 直接推送到 main 的提交（提交没有关联 PR，且改了 docs/、AGENTS.md、CLAUDE.md 以外的文件）；队列里“执行中”超过 24 小时没有新提交的任务。
6. 按下面的格式写 briefs/YYYY-MM-DD.md（今天的新西兰日期），只写事实和需要的动作，不写过程，不超过 40 行。时间窗内什么都没发生，就只写一行“过去 24 小时无变化”。
7. 提交并推送到 main：提交信息“brief: YYYY-MM-DD”。推送前先 git pull --rebase。
8. 发一条手机推送：有“需要你决定”的事项时写出条数和第一条标题；否则一句话概括（例如“合并 3 个 PR，无异常”）。
不要合并 PR、不要改 ORDERS.md、不要回复 PR；简报只汇报。发现需要处理的问题，写进简报的“异常”，由 PO 巡检或用户处理。
```

## 简报格式

```markdown
# 每日简报 · YYYY-MM-DD

时间窗：MM-DD HH:mm → MM-DD HH:mm（NZ）

## 需要你决定
- Q-xxx · 标题 · 推荐：…（没有就写“无”）

## 已合并
- #12 O-006 接入正式图标 · Codex · 9 个文件 +210/−35 · light-tools、assets

## 各 agent 改动
| agent | PR 数 | 文件 | 增 / 删 | 模块 |
| --- | --- | --- | --- | --- |
| Codex | 2 | 14 | +380 / −60 | light-tools、.github |

## 偏离验收标准
- 无

## CI 失败
- review/codex/O-009 · Light Tools (Windows) · Build and run unified regression suite

## 待合并
- #13 O-009 安装包 · Codex · 检查全部通过 · 等 PO 审查

## 异常
- 无
```
