# 开发队列

所有任务以 `AGENTS.md`（项目规范）为强制依据。格式：负责、测试、状态、依赖、内容、接口约定（测试先行时）、验收标准（完成定义 / 失败定义 / 禁止事项）。
状态：待执行 / 执行中（看对应草稿 PR） / 阻塞（Q-编号或原因） / 完成（日期，PR #）。状态只由 PO 更新。

**新规范生效**：2026-12-07 起，O-006 已按旧流程收尾（PR #6），O-010 是最后一条旧流程任务；之后领取的任务都按 `AGENTS.md` 执行：先开草稿 PR 复述验收标准，等 PO 打 `restate-ok` 再开工；测试先行；由 PO 合并。

**当前优先顺序**
- Codex：O-008 的前端测试 → O-003（PR #11）→ O-004；O-009 等 U-003
- Claude：O-008 实现（等 Codex 的测试）→ O-005 → 发布检查清单
- Gemini：见 `docs/GEMINI.md`

此顺序优先于下方条目的排列顺序。

---

### O-001 · 本机验收并合并 PR #1（界面改版）
- 负责：Codex
- 状态：完成（2026-12-07，PR #1）
- 来源：PO 2026-12-07
- 内容：
  1. 拉取分支 `ui-redesign`，本地构建并跑 `test.ps1`。
  2. 实际运行，逐个打开：主窗口、设置（6 页）、轻转换（含拖入图片）、轻文本（JSON 和 Base64）、截图编辑工具栏、截图历史、预览卡、AI 结果窗口、录音列表、录音完成提示、托盘菜单。
  3. Windows 显示缩放分别用 100% 和 150% 各看一遍。
  4. 把截图贴在 PR #1 的评论里（不要提交进仓库）。
  5. 无明显错位就 squash 合并。有问题的：小问题直接在该分支修；大问题登记 I-xxx 后再合并。
- 验收：PR #1 已合并；PR 评论里有两种缩放的截图。
- 结果：100% 与 150% 显示缩放各通过 112 项回归。修复了高缩放下窗口可能超出屏幕可用区域的问题，四张验收截图见 [PR #1 评论](https://github.com/gpalw/LightTools/pull/1#issuecomment-7478172980)。

### O-002 · 单一版本号与发布流水线
- 负责：Codex
- 状态：完成（2026-12-07，PR #3）
- 依赖：O-001
- 来源：PO 2026-12-07
- 内容：
  1. 按 Q-001，公开版本从 `1.0.0` 开始：VERSION 改为 `1.0.0-dev`，README 一句话说明此前 1.x 为内部版本。`desktop/light-tools/VERSION` 作为唯一版本来源；`build.ps1` 构建时据此生成程序集版本信息（替代手写的 `ProductInfo.cs` 版本号），并把 git 提交短号写进 InformationalVersion。加一条测试或构建检查：程序显示的版本与 VERSION 一致。
  2. 新增 `.github/workflows/release.yml`：推送 `v*` tag 时构建、跑完整测试，打包 `LightTools-版本-win-x64.zip`（`LightTools.exe`、两个兼容入口、使用说明、许可证），生成 `SHA256SUMS.txt`，创建 **Release 草稿**（不自动发布）。tag 与 VERSION 不一致时失败。
  3. 用一个测试 tag（如 `v0.0.0-test.1`）在分支上验证流程，验证完删除该 tag 和草稿。
- 验收：测试 tag 产出完整草稿；正式 tag 由用户决定何时打。
- 结果：`VERSION` 统一生成显示版本与 EXE 版本信息。临时 tag 的 [Windows 发布流程](https://github.com/gpalw/LightTools/actions/runs/47794988049)通过，已下载核对 ZIP 内容和 SHA-256，并清理测试草稿与 tag。

### O-003 · 诊断信息导出（后端）
- 负责：Codex
- 测试：Claude 写后端单元测试（分支 `review/claude/O-003-tests`，PR #8，已就绪）
- 状态：执行中（Codex，PR #11，复述已通过 2026-12-09）
- 依赖：O-010（已完成）
- 来源：PO 2026-12-07
- 内容：新增 `desktop/light-tools/src/Diagnostics.cs`，汇总版本、提交号、Windows 版本、各显示器的分辨率与缩放、各工具加载状态、Alt+A / Alt+V 注册结果、最近 200 行活动日志，并能导出成 UTF-8 文本文件；提供打开数据目录、打开日志的方法。供 O-008 的“关于”页调用。现有 `--diagnose`（写 `runtime.txt`）改为复用它。
- 接口约定：
  - `internal static class LightTools.Diagnostics`
  - `internal static string[] Collect(Toolkit toolkit)`：每项一行 `键=值`。`version=` 等于 `ProductInfo.Version`，`commit=` 等于 `ProductInfo.Commit`；每个显示器一行 `monitor=`；`audio-loaded=`、`convert-loaded=`、`text-loaded=` 的值是 `True` / `False`（与现有 `runtime.txt` 相同），`toolkit` 为 `null` 时写 `unavailable`。活动日志行原样附在后面，但其中出现的当前 API Key 必须替换掉（例如 `[redacted]`）。
  - `internal static void Export(string path, Toolkit toolkit)`：写入 `Collect` 的结果，UTF-8 无 BOM，覆盖同名文件。
  - `internal static string DataDirectory { get; }`：等于 `Program.DataDir`。
  - `internal static string LogPath { get; }`：`Program.DataDir` 下的 `activity.log`。
  - `internal static void OpenDataDirectory()`、`internal static void OpenLog()`：用资源管理器、默认程序打开；文件不存在时先创建空日志，不抛异常。
- 验收标准：
  - 完成定义：以上接口存在并通过 Claude 写的测试；导出内容包含 `version=`、`commit=`、`os=`、每个显示器一行 `monitor=`、`audio-loaded=`、`convert-loaded=`、`text-loaded=`、`Alt+A=`、`Alt+V=`，以及活动日志最后 200 行（不足 200 行时全部）；`--diagnose` 的输出与 `Collect` 一致；本机和 CI 全部测试通过。
  - 失败定义：导出内容出现 API Key（哪怕部分）、截图或录音文件名以外的文件内容、剪贴板内容；日志超过 200 行时导出了更早的行；`toolkit` 为 `null` 时抛异常；导出时触发任何工具加载（录音、转换、文本会话被创建）。
  - 禁止事项：不得修改 Claude 写的测试；不得联网；不得直接读取 `ai-settings.json`，只能通过 `AiSettingsStore` 取得当前密钥用于脱敏，且不得输出设置文件的任何内容（设置读不出时写 `ai-settings=unreadable`，不抛异常）；不得改界面文件（`*.Layout.cs`、`shared/ui`）。

### O-004 · 发布前稳定性：异常输入与首次运行（后端）
- 负责：Codex
- 测试：Claude 写后端单元测试（分支 `review/claude/O-004-tests`，PR #10，已就绪）；快捷键被占用、多显示器、录音中退出或注销等需要真实桌面的场景，由 Gemini 做集成测试（U-004）
- 状态：待执行（Codex 从测试分支拉出 `review/codex/O-004`）
- 依赖：O-010（已完成）
- 来源：PO 2026-12-07，2026-12-09 按现有设计收窄
- 内容：
  1. 保存 AI 设置时，如果旧的 `ai-settings.json` 读不出来（格式损坏，或密钥不属于当前 Windows 用户），先把它改名为 `ai-settings.json.corrupt-yyyyMMddHHmmss` 保留，再写入新设置，并用 `LightCapture.Program.Log` 记一行（包含 `ai-settings` 和 `corrupt`，不得包含密钥）。读取时保持现有的“读不出就报错提示”（fail closed），不得改成静默回到默认值。
  2. Alt+A 或 Alt+V 注册失败时程序继续运行，托盘提示写明哪个快捷键不可用，同一次运行只提示一次，并写日志。
  3. 首次运行、数据目录不可写、行格式设置文件损坏（`toolbar.settings`、`retention-days.txt`）、损坏的录音和截图文件：保持现有的容错行为，由测试固定下来，不得改坏。
  4. PO 另写 `docs/RELEASE-CHECKLIST.md`，列出发布前要人工走一遍的步骤。
- 接口约定：不新增接口，沿用 `AiSettingsStore.Save`、`LightCapture.Program.Log`、`ToolbarPreferences`、`HistoryStore`、`ClipStore`、各模块的 `Program.DataDir` 和 `Program.Log`。
- 验收标准：
  - 完成定义：Claude 写的 7 项测试全部通过（其中“保存前保留损坏文件”在实现前会失败，属于正常）；快捷键被占用时的行为在 PR 里写明本机验证结果，并交给 U-004 复测；本机和 CI 全部测试通过。
  - 失败定义：任一情况导致崩溃、卡死、弹出未处理异常对话框；损坏的设置文件被直接覆盖或删除；读取损坏的 AI 设置时静默回到默认值；日志里出现 API Key；同一个快捷键问题反复弹出提示。
  - 禁止事项：不得修改 Claude 写的测试和现有回归测试；不得删除用户的截图、录音、设置文件；不得为了通过测试而吞掉异常却不写日志；不得改界面文件。

### O-005 · 使用者 README 与开发文档拆分（文档）
- 负责：Claude
- 测试：单元测试不适用（纯文档）；Gemini 按 README 做一次新用户集成测试（U-002）
- 状态：待执行
- 依赖：O-009（README 要写安装包）
- 来源：PO 2026-12-07
- 内容：根目录 `README.md` 改为面向使用者：一句话介绍、主界面截图、四个工具各一句、下载与安装（安装包和便携版）、SmartScreen 提示的处理、隐私（默认离线，AI 只在主动使用时调用用户自己的 API）、开机启动与卸载、常见问题；末尾附简短英文介绍。现有构建、安装脚本、轻文本细节移到 `docs/DEVELOPMENT.md`，`desktop/light-tools/README.md` 指向它。截图放 `docs/images/`，单张不超过 200 KB。
- 验收标准：
  - 完成定义：README 不含任何构建命令；所有链接有效；截图来自当前版本；`docs/DEVELOPMENT.md` 包含原 README 的全部技术内容，没有丢失；U-002 报告里没有“阻断”级问题。
  - 失败定义：使用者需要打开 PowerShell 才能完成安装；隐私描述与实际行为不符；英文简介与中文内容矛盾。
  - 禁止事项：不得删除技术说明，只能迁移；不得放入未发布的功能；不得改代码。

### O-006 · 接入正式图标
- 负责：Codex
- 状态：完成（2026-12-07，PR #6）
- 依赖：O-001
- 来源：PO 2026-12-07
- 素材：用户选定方案 A（D-005）。先 squash 合并 Gemini 的 PR #2（只含 `assets/brand/` 和 `docs/GEMINI.md`，PO 已审过），合并后把 `docs/GEMINI.md` 里 A-001 的状态改为“已选定方案 A（2026-12-07，用户）”。母版 `assets/brand/icon-a.svg`；16 像素用 `icon-a-16.svg`，32 像素用 `icon-a-32.svg`，其余尺寸由母版生成。
- 内容：用 A-001 选定的 SVG 生成多尺寸 `.ico`（16/20/24/32/48/64/256），放 `desktop/light-tools/app.ico`；`build.ps1` 用 `/win32icon` 给三个 exe 加图标；托盘图标和窗口图标改为加载该资源，替代 `CreateIcon()` 运行时绘制。录音中托盘图标保留红色状态区分：把右上角薄荷绿圆点换成录音红 `#FF5967`，其余不变。生成 ico 的脚本一并提交（不引入第三方运行库；构建机上可用的工具即可）。
- 验收：资源管理器、任务栏、托盘、Alt+Tab 都显示新图标；浅色、深色任务栏下都清晰。

### O-007 · 许可证
- 负责：Codex
- 状态：完成（2026-12-07，PR #4）
- 来源：PO 2026-12-07
- 内容：添加 MIT `LICENSE`（版权人 gpalw，2026），README 注明（Q-002）。
- 结果：MIT 许可证和 README 链接已合入。113 项本机回归与三个 Windows CI 通过，便携包内的许可证与仓库文件哈希一致。

### O-008 · 设置“关于”页（前端）
- 负责：Claude
- 测试：Codex 写前端单元测试（分支 `review/codex/O-008-tests`）
- 状态：待执行
- 依赖：O-003
- 来源：PO 2026-12-07
- 内容：设置侧栏最后加“关于”页：程序图标、名称、版本、提交号；按钮“打开数据目录”“打开日志”“导出诊断信息”（调用 O-003 的接口，导出时用保存对话框选位置）；“项目主页”“问题反馈”两个链接，只在点击时用默认浏览器打开。
- 接口约定：
  - `SettingsWindow.SelectPage("about")` 选中该页；侧栏最后一项标题为“关于”。
  - 控件 `Name`：`AboutVersion`（文字包含 `Application.ProductVersion`）、`AboutCommit`、`OpenDataFolder`、`OpenLogFile`、`ExportDiagnostics`、`OpenProjectPage`、`OpenIssuePage`。
  - 打开该页本身不得调用 `Diagnostics.Collect`，也不得加载任何工具会话。
- 验收标准：
  - 完成定义：Codex 写的测试全部通过；100% 和 150% 缩放下文字不截断、不重叠（截图附 PR）；按钮调用的是 O-003 的接口，界面代码里没有业务逻辑。
  - 失败定义：打开设置或切到“关于”页时联网、读取诊断信息或加载工具；版本号与 `VERSION` 不一致。
  - 禁止事项：不得修改或绕过 Codex 写的测试；不得改后端文件（`Diagnostics.cs` 等）；不得在启动时或后台访问网络。

### O-009 · 安装包（setup.exe）
- 负责：Codex
- 测试：单元测试不适用（打包脚本，没有可单元测试的逻辑）；Gemini 做安装、升级、卸载的集成测试（U-003）
- 状态：待合并（PR #7 代码审查通过、CI 通过，等 U-003 无阻断问题）
- 依赖：O-006、O-010
- 来源：用户 2026-12-07（要给家人用，不能依赖 agent 或 PowerShell 脚本）
- 内容：
  1. 用 Inno Setup 生成 `LightTools-Setup-版本.exe`，安装界面为中文。Inno Setup 只是构建工具，不进入程序运行时。
  2. 按当前用户安装，不需要管理员权限，装到 `%LOCALAPPDATA%\Programs\LightTools`；创建开始菜单快捷方式；可选“登录 Windows 时启动”（复用现有 `LightTools.lnk --startup` 启动项，和设置里的开关一致）；完成页可选“立即运行”。
  3. 升级：覆盖安装前先让正在运行的轻工具正常退出（`--quit`，录音中会先保存），超时则提示用户手动退出，不强杀。
  4. 卸载：出现在“设置 → 应用”；删除程序和启动项。截图、录音、API 设置默认保留，卸载时可勾选一并删除。
  5. 发布流水线（O-002）同时产出 setup.exe 和便携版 zip，两者都列进 `SHA256SUMS.txt`；PR 的 CI 也产出 setup.exe 作为构建产物，供 Gemini 测试。
  6. 现有 `install.ps1` / `rollback.ps1` 保留给开发者自用。
- 验收标准：
  - 完成定义：CI 产出 setup.exe；在没有装过轻工具的 Windows 用户下，安装 → 首次运行 → 截图 → 开机启动 → 升级安装 → 卸载，全程不需要命令行和管理员权限（Codex 在 PR 里写本机验证结果）；U-003 没有“阻断”级问题。
  - 失败定义：安装需要管理员权限；升级时强杀正在录音的进程或丢失录音；卸载后残留启动项；卸载默认删除了用户的截图、录音或设置。
  - 禁止事项：不得在安装包里加入联网、遥测或自动更新；不得写注册表 `HKLM`；不得改界面文件；不得修改现有回归测试来适配安装流程。

### O-010 · 切换到新流程（一次性）
- 负责：Codex
- 测试：不适用（仓库配置）
- 状态：完成（2026-12-07，PR #5 合并、三个标签已建）
- 依赖：O-006 合并完成，且没有其他打开中的旧流程 PR
- 来源：PO 2026-12-07（D-008）
- 内容：这是最后一条按旧流程执行的任务，由 PO 授权 Codex 执行一次合并。
  1. 合并 PR #5（`review/claude/ARCH-001`，评审检查、自动合并工作流、简报模板），合并前不得修改其内容。
  2. 在仓库建三个标签：`restate-ok`、`po-approved`、`large-change`。
  3. 本机 git 设置 `user.name=Codex`、`user.email=13569232+gpalw@users.noreply.github.com`。
  4. 在 `docs/AGENT_LOG.md` 追加一行执行记录后，从此不再直接推送 `main`。
- 验收标准：
  - 完成定义：`main` 上有 `.github/workflows/review.yml`、`automerge.yml`、`.github/scripts/review-policy.sh`；三个标签存在；之后 Codex 的提交署名为 `Codex`。
  - 失败定义：PR #5 内容被改动后才合并；标签名拼写不一致。
  - 禁止事项：不得改 PR #5；不得设置分支保护或改仓库设置（需用户决定）；O-010 之后不得再直接推送 `main`。
