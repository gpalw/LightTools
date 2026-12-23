# 轻工具 Windows 分发

已发布 [light-1.3.0](https://github.com/gpalw/LightTools/releases/tag/light-1.3.0)。短安装命令见 短安装命令.txt 。每次发布须保留 i.txt 附件，分发脚本会从首版复制并校验。固定入口验证首版安装器的 SHA-256，安装器从 GitHub 最新正式版下载 channel.bin，并按签名指定的版本获取 LightTools.exe。无需单独部署服务器。

## 下次发布

在当前 Windows 账户和此目录中使用 PowerShell 7.4 或更新版。准备经测试的五合一 LightTools.exe 和本次版本说明。下列命令以 1.3.1 为例，先只在本地打包、签名和验签。

~~~powershell
.\next-release.ps1 -Version 1.3.1 -App 'D:\path\LightTools.exe' -Notes 'D:\path\notes.md'
~~~

加上 -Draft 创建 GitHub 草稿并核对五个附件的哈希。审核后在 GitHub 发布并设为最新正式版。保持 light-X.Y.Z 标签、channel.bin、LightTools.exe 和初版引导程序的下载地址不变。不要将不含签名清单的其他版本标为 latest。引导程序不会自动替换自身。新功能通过升级五合一程序分发。

## 密钥与恢复

私钥保存在 %LOCALAPPDATA%\LightReleaseKeys\lighttools-stable.dpapi，用当前 Windows 用户的 DPAPI 保护。请保留账户及密钥的安全备份。仅复制密文到另一台电脑通常无法用于签名。丢失签名能力后须重新分发含新公钥的引导程序。不要上传私钥。public.key 是可公开的验证密钥。

应用安装目录为 %LOCALAPPDATA%\Programs\LightTools。versions 记录当前、上一版和最高版本，versions.d 保存版本文件。后台更新器随登录启动，立即检查并在成功后每 6 小时检查，失败 30 分钟重试。开始菜单支持暂停、恢复和回退。回退后跳过出问题的版本，直到更高版本发布。通过引导程序启动时，校验失败或进程在最初 2 秒内异常退出会尝试恢复已验证的上一版。完整运行期间的故障需手动回退。旧目录不会自动清理。

## 构建与验证

~~~powershell
. .\env.ps1
cargo test --release --locked --bin light-setup
cargo build --release --locked
~~~

需要 Windows x64、Rust stable 和 Cargo。普通构建与测试无需发布私钥。env.ps1 可复用已安装在 %LOCALAPPDATA%\LightBuild 的便携工具链，其他机器会使用 PATH 中的 Cargo。Rust 安装器、更新器和签名工具分别见 src/main.rs、src/bin/sign.rs。初次发布前，next-release.ps1 自动恢复并校验历史引导程序。首发版用户通过固定哈希引导程序获取最新应用，不能直接替换引导程序。

## 交接

- 本目录的签名分发通道使用 light-X.Y.Z，和仓库原有的 v* ZIP 草稿工作流分开。启动安装器后，检查更新和回退在开始菜单中操作。普通开发时不要运行签名或发布脚本。
- GitHub 和 VPS 的安装脚本分别保留在 dist/1.3.0/i.txt 与 vps/lt。check-short.ps1、check-vps.ps1 只比较远端内容和解析语法。发布前在本目录运行。VPS 上的 /lighttoolsdown 直接返回 /LightSetup.exe，HTTP 文件名为 LightSetup.exe。
- 1.3.0 是独立打包的本机版，应用内部版本为 1.2.0。主线继续使用 desktop/light-tools/VERSION 和当前 Git 短哈希。发布新版本前先检查两套版本号。不要覆盖既有标签。
