# TailDesk 3

一个 Windows 右上角的 [Taildrop](https://tailscale.com/docs/features/taildrop?tab=windows) 收发面板。启动后在后台运行，**按 Ctrl + 2 显示或隐藏**。新收件留在面板里，等你打开时再看。

**[下载单文件 TailDesk.exe](https://github.com/judy167/TailDesk/releases/latest/download/TailDesk.exe)** · [发布记录与校验值](https://github.com/judy167/TailDesk/releases) · [本机 AI 接口](docs/AI.md)

| 选设备、写消息 | 文字独占一行，文件错落排列 |
| --- | --- |
| ![设备和输入框](docs/images/compose.png) | ![文字和链接、PDF 与图片](docs/images/inbox.png) |

截图来自 200% 缩放的 Windows 测试窗口，设备、文档和消息均为演示数据。面板会按当前主屏的缩放比例重新绘制，切换显示器或远程桌面分辨率时自动对齐右上角。

## 开始使用

1. 在两端安装并连接 [Tailscale](https://tailscale.com/download)，启用 Taildrop。在 Windows 10 或 11 上运行 TailDesk.exe，需要 .NET Framework 4.8 和默认安装位置的 Tailscale。TailDesk 是独立的第三方工具。
2. 按 **Ctrl + 2** 唤出面板。首次点右上角的文件夹图标选择收件目录。之后左键打开目录，右键更换。另两个图标用于查看记录和隐藏面板。
3. 选中一台在线设备。绿点代表在线，红点代表离线。输入正文，拖入或粘贴文件和文件夹，按 **Enter** 一起发送。**Shift + Enter** 换行。正文从首个非空白字符开始，保留后续换行和缩进。只有空白时只发送附件。成功提示五秒后消失。

点回形针或按 **Ctrl + O** 打开 Windows 原生文件选择窗口。双击文件夹进入，按 Ctrl 可混选文件和文件夹。文件夹在发送时打包为 ZIP，保留空目录和中文文件名。

<img src="docs/images/picker-buttons.png" width="625" alt="原生附件窗口下方依次为发送给设备、确认和取消">

- **发送给设备名** 立即发送本次选择、已有附件和正文。选中附件后按 Enter 也会执行此操作。
- **确认** 只把所选项目加入输入框，保留原来的草稿和附件。可以继续添加、编辑或移除，准备好后再发送。未选设备时，窗口只显示「确认」和「取消」。
- **取消** 关闭窗口，保持输入框原样。

## 在输入框中粘贴和多选

<img src="docs/images/selection.png" width="394" alt="四个附件和一条链接一起待发，选中的两项可以复制或移除">

- 在资源管理器中复制一组文件和文件夹，按 **Ctrl + V**、**Shift + Insert** 或右键「粘贴」即可一起添加。普通文件不限扩展名，包括无扩展名的文件。程序会跳过重复路径、重解析点和无法读取的文件。
- 截图和剪贴板位图会作为 PNG 附件，图片显示缩略图，其他文件按类型显示图标、名称和大小。悬停查看完整名称。纯文字和链接可直接编辑，**Ctrl + Shift + V** 只粘贴文字。应用提供标准虚拟附件内容时可以直接添加，否则需先另存为文件。
- **按 Enter 或点击发送会发出输入框中的全部附件和正文**。需要排除某个附件时，先点它旁边的 ×。
- 选中附件只影响复制和移除。按住 **Ctrl** 加选，**Shift** 连选，**Ctrl + C** 复制，**Delete** 移除。移除不会删除原文件。

## Windows 文字直传

两台 Windows 电脑都要运行 **TailDesk 3**，连接同一账号下在线且支持 Taildrop 的设备。文字和链接直接显示为可选中的段落，选中后可用 Ctrl + C 复制。没有文件操作按钮，也不会生成 TXT。链接不会自动打开。发往手机等非 Windows 设备的文字仍通过 UTF-8 TXT 发送。

文字通过 Tailscale IPv4 地址上的 TCP 49372 传输，每条最多 64 KiB。收件端核对设备归属并保存记录后回执。若连接失败，请检查对方版本、在线状态、两端访问策略和接收端防火墙是否允许这条连接。程序不会自动修改防火墙规则。Windows 直传失败时保留草稿，文件仍可单独送达。遇到回执超时请先核实收件记录。

## 收件与转发

- 普通附件使用 Taildrop。仅接收文件时，对方可单独使用官方客户端。Windows 上助手监听 `tailscale debug watch-ipn` 的完成事件，在下载目录核对文件名、大小和到达时间，再将文件移至收件目录。只处理监听期间到达的文件，未找到时请检查下载目录。
- 首次选择目录前默认用「下载」下的 TailDesk 文件夹。升级保留原目录。新文件直接放在目录根部，重名自动编号，旧文件不迁移。ZIP 不会自动解压。
- 「收到」移除文件卡片并保留文件。「打开」使用默认应用，程序和脚本仅在目录中定位。「复制」可复制文件或纯文本文档内容。卡片可直接拖回输入框。图片、PDF 首页和部分 Office 文档支持预览。
- 按 Esc 从历史返回，或隐藏面板。重复运行 EXE 不弹出窗口。升级时先结束旧版 TailDesk 进程，再替换 EXE 并运行。

## 本机数据与自动化

本地记录包含收件正文、文件名、路径、时间等，默认位置为 `%LOCALAPPDATA%\TailDesk\TailDesk.local.json`。旧版 EXE 旁已有同名配置时沿用该文件。保留最近 200 条普通记录和待确认文件。清空记录会移除已保存的文字，磁盘上的收件文件仍保留。只分享 EXE，勿分享个人配置。

同一 EXE 提供 `--mcp` 和 `--api`。**同一 Windows 用户会话内的本地程序能够读取收件、直接发送文字和本地文件，无需在面板确认。** 只接入可信客户端。请先阅读 [AI 接口与权限](docs/AI.md)。

## 从源码构建

使用 64 位 Windows、PowerShell 5.1 或 7、.NET Framework 4.8 和系统 WinRT 元数据。在登录后的 Windows 桌面会话中运行以下命令。

```powershell
.\build.ps1 -Test
```

生成文件位于 `build\TailDesk.exe`。去掉 `-Test` 可仅编译。集成测试使用两个独立 Windows 进程和本机回环连接，模拟 Tailscale 设备及文件事件，覆盖文字回执、隐藏收件、混合发送、ZIP、预览、同名处理、附件选择和本机 API。不会向实际设备发送测试内容。

## 自动发布

推送与 EXE 产品版本一致的正式标签（如 `v3.1.0`）会触发 [Windows release](https://github.com/judy167/TailDesk/actions/workflows/release.yml)。GitHub Actions 在 Windows 上编译并运行集成测试，核对版本号和 SHA-256 后发布 EXE、AI 文档、MCP 示例和校验文件。版本说明可写在 `docs/releases/v版本号.md`。普通提交不会发布，手动运行工作流仅验证构建。
