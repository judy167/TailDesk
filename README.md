# TailDesk

一个常驻 Windows 桌面右上角的 [Taildrop](https://tailscale.com/docs/features/taildrop?tab=windows) 文件助手。在同一块面板里选设备、发文件、读消息和转发收件。

**[下载 TailDesk.exe](https://github.com/judy167/TailDesk/releases/latest/download/TailDesk.exe)** · [版本与校验文件](https://github.com/judy167/TailDesk/releases) · [本机 AI 接口](docs/AI.md)

| 选择设备，输入或拖入文件 | 预览收件，再拖回输入框 |
| --- | --- |
| ![发送面板，绿点表示在线，深色表示选中](docs/images/compose.png) | ![两列收件卡片，包含文本和 PDF 首页预览](docs/images/inbox.png) |

截图中的设备、消息和文档均为演示数据。

## 开始使用

1. 在两台设备上安装并连接 [Tailscale](https://tailscale.com/download)，确认已启用 Taildrop。传输范围受 Taildrop 的设备及账号规则限制。
2. 在 Windows 10 / 11 上运行单文件 `TailDesk.exe`。运行环境需要 .NET Framework 4.8 和默认安装位置的 Tailscale 客户端。TailDesk 是独立的第三方工具。
3. 选择在线设备，输入消息或点击回形针添加文件和文件夹，按 **Ctrl + Enter** 发送。文件夹会打包为 ZIP，保留空目录和中文文件名。消息使用 UTF-8 TXT 传输，接收端运行 TailDesk 时会直接显示正文。

只使用官方客户端的设备也能接收文件。要在另一台 Windows 电脑上获得相同的预览和归档功能，请在那台电脑上也运行 TailDesk。

## 收件与转发

- 新收件会让面板置顶。点「收到」收起卡片并保留文件，点「打开」调用默认应用，点「复制」复制消息正文或文件。程序、脚本和未识别的格式仅在文件夹中定位。
- 直接把卡片拖到输入框即可转发。支持图片、PDF 首页、纯文本和部分 Office 内容预览。点时钟图标可查看记录。
- Windows 上的 Tailscale 先把文件保存到下载目录。助手在收到完成事件后，核对文件名、大小和到达时间，再把文件移入 **下载文件夹下的 TailDesk 分类目录**。同名文件自动编号。ZIP 不会自动解压。
- 仅在助手运行并监听时处理新收件。若未能归档，请检查原下载目录。监听使用 `tailscale debug watch-ipn`，客户端更新可能改变该接口。

| 快捷键 | 操作 |
| --- | --- |
| Ctrl + 2 | 全局切换置顶，或重新唤出面板 |
| Ctrl + O | 添加文件 |
| Ctrl + Shift + O | 添加文件夹 |
| Ctrl + V | 粘贴文字或文件 |
| Enter / Ctrl + Enter | 换行 / 发送 |
| Esc | 收起选择项、返回发送页，或在未置顶时隐藏面板 |

## 本地数据与 AI

收发记录保存在 `%LOCALAPPDATA%\TailDesk\TailDesk.local.json`，包含文件名、路径、时间等元数据。新消息可能在屏幕共享期间浮现。分享程序时仅需提供 EXE。

同一个 EXE 支持 `--mcp` 和 `--api`。可访问该用户会话的本地客户端能够列出设备和收件并读取归档内容。读取不逐次询问，发送需在桌面面板确认。请仅连接可信客户端，详见 [AI 接口与权限](docs/AI.md)。

## 从源码构建

使用 64 位 Windows、Windows PowerShell 5.1 或 PowerShell 7、.NET Framework 4.8 和系统 WinRT 元数据。在仓库根目录执行以下命令。

```powershell
.\build.ps1
```

生成文件位于 `build\TailDesk.exe`。如需先运行集成测试，请在登录后的 Windows 桌面会话中执行以下命令。

```powershell
.\build.ps1 -Test
```

测试在 `build\test-*` 下生成临时目录，使用模拟 Tailscale 客户端和两个独立 Windows 进程，覆盖收发、重名归档、ZIP、预览、拖放数据、AI 读取和发送确认。不会向实际设备发送测试文件。
