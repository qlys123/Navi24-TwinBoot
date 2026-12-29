# Navi 24 双盘引导助手

**1.1.0 硬件试验版** 支持从 Windows 直接选择空白的三星 870 EVO 1 TB SATA，准备独立 EFI、安装资料和 macOS 系统分区。Windows 仍从 PM9A1 启动。保留独立 U 盘和跨机镜像模式。

[下载 Windows 启动器](https://github.com/qlys123/Navi24-TwinBoot/releases/download/v1.1.0/Navi24-Launcher.exe) · [下载校验值](https://github.com/qlys123/Navi24-TwinBoot/releases/download/v1.1.0/SHA256SUMS.txt) · [发行页](https://github.com/qlys123/Navi24-TwinBoot/releases/tag/v1.1.0) · [中文指南与回退](docs/Guide.txt) · [构建](BUILD.md) · [测试记录](docs/Validation.md)

![中文启动器首页](screens/launcher.png)

**适用硬件**为 Ryzen 5 5600XT 六核十二线程、技嘉 B550M X AORUS ELITE WIFI7 和单张 RX 6500 XT 4 GB。Windows 10/11 x64 需 .NET Framework 4.8。请核对主板修订、实物铭牌与设备 ID。系统盘与 Windows EFI 必须同在 PM9A1，目标为一块独立 870 EVO。请先备份两块盘和 BitLocker 恢复密钥。

**验证范围**包括下载与回读、独立分区策略、全尺寸虚拟 SATA 的 GPT 和 FAT32、UEFI 菜单、驱动文件匹配。没有这台电脑的真实分区、安装成功、Metal、无线连接或双向重启记录。软件未作商业代码签名。Apple 标准许可不涵盖这台 PC，详见文末。

## 在目标机上直接准备 SATA

1. 核对下载摘要，双击启动器，点 **选择 SATA 空盘或继续**。新盘未分配盘符，直接按物理盘号选。仅接受确认的空白 RAW 或无数据分区的 GPT 盘，允许合规 MSR。不会缩容、删除旧分区或覆盖现有 EFI。若旧文件还需找回，请停止。
2. 核对受保护的 PM9A1 和目标 870 EVO，按界面输入当次盘号确认。程序自动建分区，按实测硬件选取驱动，从 GitHub 和 Apple 获取并校验文件。完整准备约下载 16.6 GB。需要时可从同一入口继续。已完整分区并核验本地标记后，重试不再执行格式化。
3. 校验完成后批准把新建的 512 MiB 引导区标记为 EFI。保存工作，重启按 F12 选 870 EVO 的 UEFI 项。先试 B，黑屏回 A。OpenCore 中选 **NAVI24 (dmg)**，未显示时按空格。
4. 从有权使用的恢复环境“实用工具 → 终端”执行下方第一条命令。按提示核对专用分区，再确认 APFS。Apple 安装器中亲自选 **MacLab**。每次重启用 F12 回到 870 EVO，优先选 macOS Installer，完成后选 MacLab。
5. 到达 macOS 桌面后，在终端执行下方第二条命令，按 Y 添加 **进入Windows.app**。以后可以再次运行，保存本机测试稳定的默认字母。第三条用于本机验收，请先保存工作。

```bash
# 恢复环境，首次安装
bash /Volumes/NAVI24/GO
# 已装系统的普通用户桌面
bash /Volumes/NAVI24/POST
# 可选，保存工作后测试图形与视频
bash /Volumes/NAVI24/Verify.command
```

| 新建区域 | 用途 |
| --- | --- |
| 512 MiB FAT32 | 写入并回读后成为独立 EFI |
| 24 GiB FAT32，卷名 NAVI24 | 安装器、恢复环境、工具、日志、进入macos.exe，安装后保留 |
| 约 906 GiB 系统预留 | Windows 不格式化此区域，Apple 恢复环境在确认后创建 APFS 和 MacLab |

![选盘窗口的模拟示例，盘号以自己的电脑为准](screens/sata.png)

**切勿照抄截图盘号。** Windows 无法用这里的程序直接完成 Apple 的 APFS 建卷、安装选择和首次设置。SATA 直装不需要手动抹整盘。USB 模式的分区步骤不同，请按[指南](docs/Guide.txt)对应分支操作。

## 下载与离线准备

仅下载启动器即可联网准备。启动器固定运行包版本、大小、SHA-256 和 GitHub 资产 ID。驱动从[固定上游](dependencies.json)获取，核对[存档及文件摘要](data/Pinned.tsv)。完整 Apple 包分成四段直接写到安装区。

已有配套的本地资料时，可把同版运行 ZIP 和 `N24Offline` 放在启动器旁。资料目录下包括 `Apple-24H350` 和 `Components`，详见[中文指南](docs/Guide.txt)。可在 Windows 端离线准备介质，Apple 安装器可能联网。仓库及 Release 不含 Apple 系统文件、驱动发行包或个人 EFI。

跨机制作、导入报告、使用 U 盘或自定义 USB 端口时，展开首页“其他方式”。这时才需要额外 NTFS 或 exFAT 工作空间，建议预留 36 GiB。

## 六个可独立回退的入口

| 显示路径 | 只用有线 | 增加蓝牙 | 增加 Wi-Fi |
| --- | --- | --- | --- |
| RX 6500 XT 实验驱动 | B | R | W |
| 基础显示，无加速 | A | T | F |

W 和 F 在启用且匹配蓝牙时同时加载蓝牙。若识别到未知模块，程序不会强套对应无线驱动。安装阶段建议有线网络和有线键鼠。

![隔离固件测试中实际显示的选择菜单](screens/menu.png)

- 目标系统为 Sequoia 15.8.5（24H350），引导恢复环境为 15.6.1（24G90）。两者同属 Darwin 24。完整模式也可能需要联网验证。恢复模式安装时必须联网。
- 实验路径使用 [HackbookRadeon 0.2.2](https://github.com/aalmamunsikder/hackbook-radeon/releases/tag/v0.2.2)，与 WhateverGreen 分开。上游明确在征集实卡测试。没有通过改名、假显卡 ID 或 VESA 画面宣称硬件加速。
- Windows 侧的 **进入macos.exe** 位于 NAVI24 根目录或镜像工作目录，会复核当前 Windows 固件项与目标 SATA 盘，确认后仅设置一次 BootNext。macOS 侧应用请求正常重启，依赖 Windows Boot Manager 保持固件首位。若找不到唯一固件入口，请使用 F12。
- 仓库及 Release 不包含 macOS、预制个人 EFI、第三方驱动二进制包或真实硬件报告。工具从 [上游清单](dependencies.json) 指定来源拉取文件，并检查 [固定摘要](data/Pinned.tsv)。用户报告仅保存在本机。请勿在 Issue 中粘贴整份 EFI、机器身份或个人日志。

## 使用范围

请遵守 [macOS Sequoia 软件许可第 2J 节](https://www.apple.com/legal/sla/docs/macOSSequoia.pdf)。Apple 标准许可不允许在非 Apple 品牌电脑安装、使用、运行 macOS 或使他人这样做。本项目列出的 PC 不在这一标准授权范围。仅在具有相应授权时使用相关功能。项目与 Apple、AMD、技嘉及各上游维护者没有从属关系。

本仓库保留 [第三方通知](notices)。第三方项目遵循各自的许可。请勿将带有系统文件或机器标识的本地目录重新发布。
