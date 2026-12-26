#!/usr/bin/env bash
# 评审分支的基础检查。由 .github/workflows/review.yml 调用，也可本地运行：
#   BASE=origin/main HEAD_REF=review/codex/O-123 PR_BODY="..." LABELS="" .github/scripts/review-policy.sh
# 失败项写 ::error::（让检查失败），提醒项写 ::warning::（只提示）。
set -uo pipefail

BASE="${BASE:-origin/main}"
HEAD_REF="${HEAD_REF:?HEAD_REF is required}"
PR_BODY="${PR_BODY:-}"
LABELS="${LABELS:-}"
DRAFT="${DRAFT:-false}"
MAX_LINES="${MAX_LINES:-500}"
fail=0
err()  { echo "::error::$*"; fail=1; }
warn() { echo "::warning::$*"; }
has_label() { case ",$LABELS," in *",$1,"*) return 0;; esac; return 1; }

if ! git rev-parse --verify --quiet "$BASE" >/dev/null; then echo "::error::找不到基准分支 $BASE"; exit 1; fi

# 1. 分支名：review/<agent>/<task-id>
if [[ "$HEAD_REF" =~ ^review/(codex|gemini|claude)/([A-Z]+-[0-9]{3})(-[a-z0-9-]+)?$ ]]; then
  agent="${BASH_REMATCH[1]}"; task="${BASH_REMATCH[2]}"; rest="${BASH_REMATCH[3]:-}"
  echo "agent=$agent task=$task"
else
  err "分支名必须是 review/<codex|gemini|claude>/<任务号>，例如 review/codex/O-006，当前是 $HEAD_REF"
  agent="unknown"; task=""; rest=""
fi

suffix="$rest"
# 单元测试文件：C# 的 *Tests.cs；Rust 的 distribution/src/tests/*.rs（由 main.rs 的 #[cfg(test)] #[path] 引入）。
# main.rs 里既有的内联 mod tests 属于历史代码，不按测试文件识别，改动由 PO 在评审时把关。
is_test()  { [[ "$1" =~ Tests\.cs$ || "$1" =~ ^distribution/src/tests/[^/]+\.rs$ ]]; }
is_infra() { [[ "$1" =~ ^desktop/[^/]+/test\.ps1$ || "$1" =~ ^\.github/workflows/(light-[a-z]+|distribution)\.yml$ || "$1" =~ ^distribution/env\.ps1$ ]]; }

# 任务负责人：O- 任务看 docs/ORDERS.md 的“负责”，A-/U- 任务属于 Gemini
owner=""
if [[ "$task" =~ ^[AU]- ]]; then owner="gemini"
elif [[ -n "$task" ]]; then
  owner=$(git show "$BASE:docs/ORDERS.md" 2>/dev/null | awk -v id="$task" '
    index($0, "### " id " ")==1 {f=1; next}
    f && /^### / {exit}
    f && /^- 负责：/ {sub(/^- 负责：/, ""); print; exit}' | awk '{print tolower($1)}')
fi
echo "owner=${owner:-none} suffix=${suffix:-none}"

# 2. PR 描述里必须有验收标准复述
if ! grep -q "验收标准复述" <<<"$PR_BODY"; then
  err "PR 描述缺少“## 验收标准复述”段落（逐条复述对应指令的完成定义、失败定义、禁止事项）"
fi

# 2b. 开工前复述必须经 PO 确认（Claude 是验收标准作者，除外）
if [[ "$agent" == "codex" || "$agent" == "gemini" ]] && [[ "$DRAFT" != "true" ]] && ! has_label restate-ok; then
  err "验收标准复述尚未经 PO 确认（缺少 restate-ok 标签），不能提交审查"
fi

files=$(git diff --name-only "$BASE"...HEAD)

# 2c. 角色与测试归属（AGENTS.md 第 1、4 节）
if [[ "$suffix" == "-tests" ]]; then
  case "$owner:$agent" in
    codex:claude|claude:codex) ;;
    *) err "测试分支必须由任务负责人的对方编写：任务 $task 负责人是 ${owner:-未知}，当前是 $agent";;
  esac
  while IFS= read -r f; do
    [[ -z "$f" ]] && continue
    is_test "$f" || err "测试分支只能改单元测试文件（*Tests.cs 或 distribution/src/tests/*.rs）：$f"
  done <<<"$files"
elif [[ "$agent" != "unknown" ]]; then
  if [[ -n "$owner" && "$owner" != "$agent" ]]; then
    err "任务 $task 的负责人是 $owner，不能由 $agent 实现"
  elif [[ -z "$owner" && "$agent" != "claude" ]]; then
    err "任务 $task 不在 docs/ORDERS.md 中，先由 PO 写需求文档"
  fi
  testbranch=$(git for-each-ref --format='%(refname)' "refs/remotes/origin/review/*/${task}-tests" | head -1)
  while IFS= read -r f; do
    [[ -z "$f" ]] && continue
    if is_test "$f"; then
      if [[ -z "$testbranch" ]]; then
        err "实现分支不得修改单元测试：$f（测试由对方在 review/<agent>/${task}-tests 编写）"
      elif ! git diff --quiet "$testbranch" HEAD -- "$f"; then
        err "单元测试与测试分支 ${testbranch#refs/remotes/origin/} 不一致，实现方不得修改测试：$f"
      fi
    fi
    if [[ "$agent" == "claude" ]] && is_infra "$f"; then
      err "前端实现不得修改测试基础设施：$f"
    fi
    if [[ "$agent" == "gemini" ]] && ! [[ "$f" =~ ^(assets/|tests/integration/|docs/GEMINI\.md$) ]]; then
      err "Gemini 只能修改 assets/、tests/integration/、docs/GEMINI.md：$f"
    fi
  done <<<"$files"
  if [[ -n "$testbranch" ]]; then
    for f in $(git diff --name-only "$BASE"..."$testbranch"); do
      is_test "$f" && ! git diff --quiet "$testbranch" HEAD -- "$f" && err "缺少测试分支的测试或已被改动：$f"
      # Rust 测试靠 main.rs 顶层的一行 #[path] 引入；没接上时 cargo test 根本不编译它，检查却会通过。
      if [[ "$f" =~ ^distribution/src/(tests/[^/]+\.rs)$ ]]; then
        rel="${BASH_REMATCH[1]}"
        hook="^#\[cfg\(test\)\][[:space:]]*#\[path[[:space:]]*=[[:space:]]*\"${rel//./\\.}\"\][[:space:]]*mod[[:space:]]+[a-z0-9_]+;[[:space:]]*$"
        git show HEAD:distribution/src/main.rs 2>/dev/null | grep -Eq "$hook" \
          || err "distribution/src/main.rs 顶层缺少引入测试的一行：#[cfg(test)] #[path = \"$rel\"] mod <名>;"
      fi
    done
  fi
fi

# 3. 禁止提交的文件
while IFS= read -r f; do
  [[ -z "$f" ]] && continue
  if [[ "$f" =~ (^|/)(bin|obj|artifacts)/ || "$f" =~ \.(exe|dll|pdb|pfx|snk|p12|key)$ || "$f" =~ (^|/)\.env ]]; then
    err "不允许提交构建产物或密钥文件：$f"
  fi
done <<<"$files"

# 4. 只有 PO（claude）能改的治理文件
if [[ "$agent" != "claude" ]]; then
  while IFS= read -r f; do
    case "$f" in
      docs/ORDERS.md|docs/DECISIONS.md|docs/ROADMAP.md|AGENTS.md|CLAUDE.md|.github/workflows/review.yml|.github/workflows/automerge.yml|.github/scripts/review-policy.sh)
        err "$f 只能由 PO 修改。执行状态写在 PR 里，PO 合并时更新队列。";;
    esac
  done <<<"$files"
fi

# 5. 新增内容里的密钥特征（公开仓库）
added=$(git diff "$BASE"...HEAD --unified=0 --no-color | grep -E '^\+[^+]' || true)
if grep -Eq '(sk-[A-Za-z0-9_-]{20,}|ghp_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,}|AKIA[0-9A-Z]{16})' <<<"$added"; then
  err "新增内容疑似包含密钥或令牌，请删除并作废该密钥"
fi

# 6. 冲突标记、CRLF、行尾空格
if grep -Eq '^\+(<<<<<<<|>>>>>>>)( |$)' <<<"$added"; then err "存在未解决的合并冲突标记"; fi
if grep -q $'\r$' <<<"$added"; then err "新增内容含 CRLF 行尾，仓库统一用 LF"; fi
ws=$(git -c core.whitespace=blank-at-eol,cr-at-eol diff --check "$BASE"...HEAD 2>/dev/null | grep -c 'trailing whitespace' || true)
if [[ "${ws:-0}" -gt 0 ]]; then warn "有 $ws 处行尾空格"; fi

# 7. C# 5 语法提醒（真正的判断以 Windows 编译为准）
cs_added=$(git diff "$BASE"...HEAD --unified=0 --no-color -- '*.cs' | grep -E '^\+[^+]' || true)
if grep -Eq '(\?\.[A-Za-z_]|\$@?"|nameof\()' <<<"$cs_added"; then
  warn "新增 C# 代码疑似使用 C# 6+ 语法（?. / \$\"\" / nameof），构建器只支持 C# 5"
fi

# 8. 代码改动行数上限（文档、素材、图片不计）
lines=$(git diff --numstat "$BASE"...HEAD | awk '
  $1=="-" {next}
  $3 ~ /^(docs|assets|briefs)\// {next}
  $3 ~ /\.(md|svg|png|ico|jpg|jpeg|gif)$/ {next}
  {sum+=$1+$2} END {print sum+0}')
echo "code_lines_changed=$lines"
if [[ "$lines" -gt "$MAX_LINES" ]]; then
  if has_label large-change; then warn "代码改动 $lines 行，超过 $MAX_LINES，已有 large-change 标签豁免"
  else err "代码改动 $lines 行，超过 $MAX_LINES 行上限：请拆分，或由 PO 加 large-change 标签豁免"; fi
fi

exit $fail
