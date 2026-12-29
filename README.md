# Navi 24 双盘引导助手

为 **Ryzen 5 5600XT + 技嘉 B550M X AORUS ELITE WIFI7 + 单张 RX 6500 XT 4 GB** 准备的 Windows 中文制盘工具。Windows 保留在 PM9A1，独立的 Samsung 870 EVO 1 TB SATA 是 macOS 候选盘。

**1.0.0 为硬件试验版，待目标机验证。** 已验证固定版本下载、完整镜像结构、驱动静态匹配与 UEFI 菜单。还没有该电脑成功安装、正常输出桌面、Metal 加速或稳定联网的记录。

[下载 Windows 启动器](https://github.com/qlys123/Navi24-TwinBoot/releases/download/v1.0.0/Navi24-Launcher.exe) · [发行文件与校验值](https://github.com/qlys123/Navi24-TwinBoot/releases/tag/v1.0.0) · [中文操作和回退说明](docs/Guide.txt) · [构建与复现实验](BUILD.md) · [适配与测试记录](docs/Validation.md)

![Navi 24 中文启动器](screens/launcher.png)

## 首次使用

1. 准备 Windows 10 或 11 x64、.NET Framework 4.8、独立的 NTFS 或 exFAT 工作目录和一只空白单分区 FAT32 U 盘。建议工作盘预留 36 GiB，U 盘选 32 GB。备份两盘与 BitLocker 恢复密钥。
2. 从 Release 下载启动器，核对 SHA256SUMS.txt。选择工作目录并确认授权。默认会下载固定版本工具、识别硬件、匹配驱动，从 Apple 获取完整包与恢复环境，生成并逐项回读镜像。跨机时取消自动制作，在主程序用固定目标或导入 Collect.exe 的本地报告。
3. 第 4 步扫描并亲自确认 U 盘。程序仅新建文件，已有 EFI 或其他用户文件会阻止复制。工作位置、安装介质、实际系统盘是三个独立选择。
4. 请先看 [使用指南](docs/Guide.txt)。首次安装建议断电隔离 PM9A1。技嘉 F12 选 UEFI U 盘。先试 B，黑屏再试 A。首次选择带 (dmg) 的恢复入口。完整模式从已授权的恢复终端运行 U 盘中的 START.command。磁盘准备、安装目标选择和重启由本人控制。
5. 安装后先运行 Verify.command 验收，再运行 Desktop.command。可添加桌面 **进入Windows.app**，按实测结果选择独立引导默认项。只有在用户明确确认且独立 SATA 的 EFI 空白时，才会新增并核对 EFI。请保留救援 U 盘。

![Windows 主程序硬件页](screens/wizard.png)

## 六个可独立回退的入口

| 显示路径 | 只用有线 | 增加蓝牙 | 增加 Wi-Fi |
| --- | --- | --- | --- |
| RX 6500 XT 实验驱动 | B | R | W |
| 基础显示，无加速 | A | T | F |

W 和 F 在启用且匹配蓝牙时同时加载蓝牙。若识别到未知模块，程序不会强套对应无线驱动。安装阶段建议有线网络和有线键鼠。

![隔离固件测试中实际显示的选择菜单](screens/menu.png)

- 目标系统为 Sequoia 15.8.5（24H350），引导恢复环境为 15.6.1（24G90）。两者同属 Darwin 24。完整模式也可能需要联网验证。恢复模式安装时必须联网。
- 实验路径使用 [HackbookRadeon 0.2.2](https://github.com/aalmamunsikder/hackbook-radeon/releases/tag/v0.2.2)，与 WhateverGreen 分开。上游明确在征集实卡测试。没有通过改名、假显卡 ID 或 VESA 画面宣称硬件加速。
- Windows 侧的 **进入macos.exe** 会复核当前 Windows 固件项与目标 SATA 盘，确认后仅设置一次 BootNext。macOS 侧应用请求正常重启，依赖 Windows Boot Manager 保持固件首位。若找不到唯一固件入口，请使用 F12。
- 仓库及 Release 不包含 macOS、预制个人 EFI、第三方驱动二进制包或真实硬件报告。工具从 [上游清单](dependencies.json) 指定来源拉取文件，并检查 [固定摘要](data/Pinned.tsv)。用户报告仅保存在本机。请勿在 Issue 中粘贴整份 EFI、机器身份或个人日志。

## 使用范围

请遵守 [macOS Sequoia 软件许可第 2J 节](https://www.apple.com/legal/sla/docs/macOSSequoia.pdf)。Apple 标准许可不允许在非 Apple 品牌电脑安装、使用、运行 macOS 或使他人这样做。本项目列出的 PC 不在这一标准授权范围。仅在具有相应授权时使用相关功能。项目与 Apple、AMD、技嘉及各上游维护者没有从属关系。

本仓库保留 [第三方通知](notices)。第三方项目遵循各自的许可。请勿将带有系统文件或机器标识的本地目录重新发布。
