# 轻工具 / LightTools

轻截图、轻录音、轻转换、轻文本和轻计时共用一个托盘入口和设置窗口。体积小，用完即走，默认离线。适用于 Windows 10/11 x64，自带的 .NET Framework 4.x 即可运行，无第三方运行库。

## 获取源码

源码版本见 [VERSION](VERSION)。仅截图常驻，其他工具按需加载，包含本地图片转换和 JSON / Base64 处理。

主窗口显示 VERSION 中的版本号，EXE 的产品版本同时带有构建时的 Git 提交短号。历史内部版本见 [BASELINE.md](BASELINE.md)。

在 Windows PowerShell 中执行：

```powershell
git clone https://github.com/gpalw/LightTools.git
cd LightTools
git rev-parse HEAD
Get-Content .\desktop\light-tools\VERSION
.\desktop\light-tools\build.ps1
.\desktop\light-tools\test.ps1
```

构建使用 Windows 自带的 .NET Framework 编译器。API 密钥只用于主动调用截图 AI。

构建和离线测试不会安装程序或配置登录启动。先取得并验证源码，笔记本安装更新另行操作；运行统一程序前需要退出旧版轻截图、轻录音，避免快捷键冲突。不要从台式机复制 API 配置：密钥按当前 Windows 用户加密，应在笔记本设置窗口重新填写。

## 日常使用

- **Alt+A**：截图。保留微信优先与独立截图两种模式，可在设置切换。
- **Alt+V**：开始录制系统播放声音，再按一次停止保存。默认不打开麦克风。
- **轻转换**：从托盘打开，拖入/选择一张 PNG、JPEG 或 BMP，选目标格式并另存。不会覆盖原文件或已存在的目标。
- **轻文本**：从托盘打开，粘贴/打开 JSON，格式化、压缩、校验、按树节点定位；另有 UTF-8 Base64 编码/解码页。
- 双击托盘打开轻工具；右键菜单按工具分组，每组直接列出操作，最多两层。
- 统一设置包括“常规”“轻截图”“轻录音”“轻转换”“轻文本”“共享 API”。修改后点击“保存设置”。
- 截图的文字提取、翻译及图片原位翻译共用“共享 API”。模型支持刷新列表与手动输入，联网 AI 仍需主动操作。
- 轻录音当前提供本地声音片段，不调用 AI；未来工具可以复用同一配置，不需要各自保存密钥。

## 按需生命周期与图片转换

登录启动参数和原 `LightTools.lnk --startup` 保持兼容，但登录时只初始化轻截图、Alt+A 和主壳。主壳只做一次轻量 Alt+V 注册，不创建录音库、恢复录音、播放器或录音引擎；打开主页、设置、诊断也不加载录音或转换会话。第一次 Alt+V 或录音入口才加载录音；采集引擎在保存结束时释放，通知结束、列表关闭且试听停止后释放整个会话。退出主壳会等待录音保存。

轻转换窗口只在点击入口时创建，关闭即释放。选择文件只读取受限文件头，不解码预览；确认转换后启动短暂的同程序工作进程，用系统自带编码器解码、转换并退出，不加载额外运行时或第三方工具。

- 单文件输入最多 32 MiB、800 万像素、单边 8192；PNG/JPEG 结构段数量上限 4096。暂不支持动画 PNG、其他图片格式及部分特殊 BMP/JPEG 编码，会明确提示。
- 校验文件签名、实际尺寸和扩展名；伪装扩展名、损坏文件、超限尺寸会失败，不生成最终输出。
- PNG 保留透明度；JPEG、BMP 输出使用白色背景，界面明确提示透明度会丢失。JPEG 输出有损，不会因转成 PNG 而恢复原有细节。
- 一次转换一个文件；解码进程内存上限 256 MiB，超时 20 秒会停止。关闭窗口可取消，主壳退出会取消并等待清理。
- 成功编码后才以不覆盖方式发布目标。目标已存在、选择原路径或编码失败时不改原文件；失败/取消会清理临时输出。

转换、录音、轻文本默认离线，不上传文件。只有截图中主动使用可选 AI 才调用已配置的 API。后续候选包括轻整理（先预览再批量改名）；已有打码功能仍留在轻截图，不另建工具。

## 轻文本

只从托盘或 `--text` 按需打开，不自启、不自动读剪贴板、不读取剪贴板历史、不上传、不记录或自动保存输入。JSON 入口只粘贴纯文本，不接受 RTF/OLE 对象。支持打开 UTF-8 文件（可有 BOM），不猜测其他编码。

- JSON 格式化、压缩、校验和错误行列定位；左侧可折叠树，右侧等宽字体、逻辑行列/UTF-16 位置和键/字符串/数字/布尔/null 着色。长行软换行只影响显示，不改变文本。
- 每个树节点绑定解析时的 value span，点击直接选择并短暂高亮真实文本；不靠搜索同名键、不因点击重建编辑器或树。CRLF、中文、emoji、嵌套数组、重复键均有回归。编辑会立即禁用旧位置，异步重算；格式化/压缩后重新绑定实际显示文本。
- 格式化只改变 token 之间的空白，不把数字转成 `double` 或其他数值类型。`9007199254740993`、指数拼写、负零、字符串转义和重复键顺序都保留。
- “复制 JSON 路径”输出 RFC 6901 JSON Pointer（`~` → `~0`，`/` → `~1`）。重复键的路径不一定唯一，会明确提示；树点击仍按各节点 span 定位。
- 限制：最多 2 Mi 个 UTF-16 字符、50000 节点、128 层；文件最多 8 MiB，解码后的字符上限仍适用。树每页 200 项，按需展开；解析在后台，输入防抖 300 ms，着色只处理可见区域附近的小批 token。
- Base64 使用严格 UTF-8，明确区分编码/解码，不是加密。错误 Base64、无效 UTF-8、不完整 Unicode 或超限内容会提示；结果只显示成文本，不执行，不自动当作 JSON 导入。

已用 335,038 字符、6000 项、约 65 层的合成 JSON 实测；定位精度、数字保真、支持限制与本机性能记录见 [TEXT-VALIDATION.md](TEXT-VALIDATION.md)。

## 构建、检查与安装

```powershell
.\desktop\light-tools\build.ps1
.\desktop\light-tools\test.ps1
.\desktop\light-tools\install.ps1 -InstallDirectory "$env:LOCALAPPDATA\Programs\LightTools"
```

构建产物为 `bin/LightTools.exe`。同目录的 `LightCapture.exe`、`LightAudio.exe` 是兼容启动入口，转到同一个轻工具进程。不要把它们与旧版独立程序混用。

三份 EXE 使用方案 A 图标，录音中托盘圆点变红。只有重新生成图标时才需要 Python、Pillow 和 skia-python，命令为 `python .\desktop\light-tools\generate-icons.py`。普通构建直接使用仓库中的 ICO 文件。

升级时将 `-InstallDirectory` 指向当前安装目录。安装脚本先备份该目录中的旧程序和相关启动项，再请求旧程序正常退出。正在录音时会先保存，超时会停止安装。新登录启动项校验通过后才移除两个旧启动项。备份在 `%LOCALAPPDATA%\LightTools\Backups\时间戳`，需要时运行：

```powershell
.\desktop\light-tools\rollback.ps1 -BackupDirectory 'C:\Users\你的用户名\AppData\Local\LightTools\Backups\时间戳'
```

回滚恢复程序与启动项，保留新增的截图、录音和 API 设置。安装发生错误时先根据输出中的备份目录回滚，再重试。

## 数据与隐私

- 截图和原有截图偏好继续保存在 `%LOCALAPPDATA%\LightCapture`。
- 声音片段继续保存在 `%LOCALAPPDATA%\LightAudio\Recordings`，不自动清理。
- 共用 API 配置位于 `%LOCALAPPDATA%\LightTools\ai-settings.json`。
- 首次启动复制旧版截图的加密 API 配置；已有共用配置时不覆盖。旧文件保留作备份，后续设置只写共用配置。
- 密钥继续使用当前 Windows 用户的 DPAPI 加密，不写入源码或交付包。录音不申请麦克风；已经监听到扬声器中的麦克风声音仍属于系统播放混音。

## 扩展工具

`src/Program.cs` 中的 `ILightTool` 定义模块 ID、名称、快捷键说明、操作和设置编辑器。在 `Host` 的模块列表注册新模块，主页、托盘分组和设置页会据此生成。模块拥有业务窗口；Host 负责托盘、进程生命周期、共用配置和登录启动。快捷键与模块资源由模块注册和释放。

统一构建直接编译两个原模块的源文件，使用 `/main:LightTools.Program` 选择唯一入口，不复制业务实现。原模块目录的构建保留作开发回归用途。现有音频采样连续性修复、WAV 恢复和截图编辑行为保持在原实现中。

## 命令

`--startup` 仅截图静默待机；重复启动不弹窗口。无参数打开轻工具；`--capture`、`--history`、`--record`（或 `--toggle`）、`--audio`、`--convert`、`--text` 分别进入模块操作；`--settings` / `--ai-settings` 打开共享 API 页；`--quit` 等待录音保存及转换取消清理后退出。

`--enable-startup` / `--disable-startup` 控制 LightTools 登录项；`--diagnose` 将不含密钥的状态写入 `%LOCALAPPDATA%\LightTools\runtime.txt`。`--self-test 报告目录` 运行截图、录音与宿主回归。检查使用模拟 HTTP，不发送真实 API 请求。

本版回归包含原 83 项、14 项懒加载/转换检查及 14 项轻文本检查，共 111 项；原截图 57 项、录音 19 项保持通过。转换检查使用假的录音会话与合成图片，实际运行受限工作进程，覆盖九种来源/目标组合、透明度、扩展名欺骗、超限与损坏文件、取消/超时、不覆盖，以及启动/设置/诊断不加载录音和退出等待保存。轻文本检查使用合成 JSON 和 UTF-8 文本。统一自测会把三个模块的数据目录隔离到报告目录内，不读取真实 API 配置或改安装数据。硬件录音、实际登录自启动和真实 API 不在这次验证范围。

## 轻计时

使用 --timer 打开，--timer-quiet 打开但不主动抢焦点。点击数字开始或暂停，+ 和 - 按输入的步长调整秒数。齿轮可设置时长、风格、间隔、队列和 OCR 格式。Alt+T 首次框选并记住区域，后续读取相同位置。Alt+Shift+T 重新框选。游戏时间读取使用 Windows 本地 OCR，需安装相应语言包。首次读取后会短暂跟踪跳秒，避免计时窗口遮挡该区域。

在本目录构建后，分别运行 Windows PowerShell 测试。测试使用合成图像和独立配置，会短时打开测试窗口并可能播放提示音。

~~~powershell
powershell.exe -NoProfile -MTA -File test-clock.ps1
powershell.exe -NoProfile -STA -File test-clock-screen.ps1
powershell.exe -NoProfile -STA -File test-countdown.ps1
~~~
