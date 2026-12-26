# 轻工具 · LightTools

一套 Windows 托盘工具，默认离线，按需打开。五个工具共用一个入口和设置窗口。

[下载 Windows 安装器](https://liangwendev.com/lighttoolsdown) · [GitHub 发布页](https://github.com/gpalw/LightTools/releases/latest) · [Rust 安装器和自动更新交接](distribution/README.md)

安装版通过 GitHub 检查更新。便携版不带更新器。

| 工具 | 用法 |
| --- | --- |
| 轻截图 | Alt+A 框选、标注和保存。可选文字提取、翻译和图片原位翻译。 |
| 轻录音 | Alt+V 开始截取电脑播放的声音，再按一次停止并保存为 WAV。 |
| 轻转换 | 拖入一张图片，在 PNG、JPEG 和 BMP 之间转换并另存。 |
| 轻文本 | 打开或粘贴 JSON，格式化、压缩、校验，或点击树节点跳到对应原文。也支持 UTF-8 Base64 编码和解码。 |
| 轻计时 | 置顶计时、循环队列、番茄钟。Alt+T 框选或重读游戏时间，Alt+Shift+T 重选。 |

在 Windows 10/11 x64 上，从仓库根目录运行 PowerShell 命令。构建使用 Windows 自带的 .NET Framework 编译器。

```powershell
.\desktop\light-tools\build.ps1
.\desktop\light-tools\test.ps1
```

构建完成后运行 `desktop\light-tools\bin\LightTools.exe`，从系统托盘打开各项工具。截图 AI 在设置的「共享 API」页按需启用，密钥由当前 Windows 用户在本机保存。

界面样式集中在 [`desktop/shared/ui`](desktop/shared/ui/README.md)：改配色、字体看 `Theme.cs`，改某个窗口的排布看对应的 `*.Layout.cs`，功能代码不受影响。

[使用、安装与回滚](desktop/light-tools/README.md) · [轻文本验证记录](desktop/light-tools/TEXT-VALIDATION.md) · [迁移来源](desktop/light-tools/BASELINE.md)

## 许可证

本项目采用 MIT 许可证。版权归 gpalw（2026）。[LICENSE](LICENSE)
