# 轻工具便携版

适用于 Windows 10/11 x64。把整个压缩包解压到同一个文件夹，然后双击 `LightTools.exe`。运行后在任务栏右下角的托盘中双击图标打开主页，右键查看各项工具。

- **轻截图**用 Alt+A 框选、标注和保存。
- **轻录音**用 Alt+V 截取电脑播放的声音，再按一次保存为 WAV。
- **轻转换**在本机转换 PNG、JPEG、BMP 图片。
- **轻文本**处理 JSON 和 UTF-8 Base64。

`LightCapture.exe` 和 `LightAudio.exe` 是兼容入口，仍然使用同一个轻工具进程。启动前请退出旧版独立轻截图和轻录音，避免全局快捷键冲突。

默认离线。只有主动使用截图 AI 时才会请求已配置的服务。截图、录音和设置保存在当前 Windows 用户的数据目录。退出托盘程序后，可删除解压文件夹，用户数据会保留。

下载后可用 Windows PowerShell 的 `Get-FileHash -Algorithm SHA256` 检查压缩包，并将摘要与同一发布页的 `SHA256SUMS.txt` 比对。
