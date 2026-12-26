# 轻工具 1.3.0 · Windows x64

轻截图、轻录音、轻转换、轻文本和轻计时共用一个托盘程序。首次安装请下载 **LightSetup.exe**，或在普通 PowerShell 窗口运行下面这一行。

```powershell
irm https://liangwendev.com/lt | iex
```

短命令会直接运行 liangwendev.com 提供的[安装脚本](https://liangwendev.com/lt)，仅在信任该来源时使用。脚本会核对安装器的 SHA-256。

[官网下载安装器](https://liangwendev.com/LightSetup.exe) · [免安装版 1.3.0](https://liangwendev.com/LightTools-1.3.0.exe)

安装器仍通过 GitHub 获取主程序和更新。免安装版可直接运行，不自动更新。

<details>
<summary>查看固定哈希的安装命令</summary>


```powershell
$p=Join-Path $env:TEMP ((New-Guid).Guid+'.exe'); curl.exe -q -fsSL https://github.com/gpalw/LightTools/releases/download/light-1.3.0/LightSetup.exe -o $p; if ($LASTEXITCODE -or (Get-FileHash $p).Hash -ne 'E09871B8C2A7E71B4D68AE12C156A8A48CC5BC712AFAD8C3FD3369BDB338FCFD') {throw 'Download or checksum failed'}; Start-Process $p -Wait
```

</details>

适用于带有系统 curl.exe 和 Windows PowerShell 5.1 的 Windows 10/11 x64。需要访问 GitHub。安装在当前用户的 `%LOCALAPPDATA%\Programs\LightTools`，请勿以管理员身份运行。若已有便携版，请先退出，并检查旧的开机启动项。

### 更新与隐私

- 安装后，Rust 更新器会在登录时启动，每 6 小时向 GitHub 检查一次，失败后 30 分钟重试。保持当前会话运行，退出托盘程序并从新快捷方式启动后使用新版。
- 开始菜单的「轻工具」文件夹提供检查更新、暂停、恢复和回退功能。回退需要已安装过上一版。便携版单独下载 LightTools.exe，不带自动更新。
- 更新器校验 Ed25519 签名清单和程序 SHA-256。安装器和程序尚无 Windows Authenticode 发布者签名，系统可能提示未知发布者。请核对来源和校验值。
- 更新检查不上传录音、截图或设置。轻计时按 Alt+T 框选或读取，Alt+Shift+T 重选，使用 Windows 本地 OCR，可能需要相应语言包。

### 移除

在开始菜单暂停自动更新，若已在轻工具内启用登录启动，请先关闭该选项。退出托盘程序，等约 15 秒后移除上述安装目录和相关快捷方式即可。设置与历史数据位于独立的用户目录。

此版本号用于分发渠道。应用采用含轻计时的五合一本机构建，内部版本号仍为 1.2.0。GitHub 自动生成的源码压缩包对应主线快照，未包含这次本机构建的全部改动。
