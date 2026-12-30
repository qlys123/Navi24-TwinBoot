# Navi 24 双盘引导助手

**1.6.0 硬件试验版** 可在 Windows 上选中一块空白的三星 870 EVO 1 TB SATA，自动准备独立 EFI、安装资料和 macOS 预留分区。Windows 仍从 PM9A1 启动。首次下载只需下方一个小型 EXE。

[下载 Windows 启动器](https://github.com/qlys123/Navi24-TwinBoot/releases/download/v1.6.0/Navi24-Launcher.exe) · [下载校验值](https://github.com/qlys123/Navi24-TwinBoot/releases/download/v1.6.0/SHA256SUMS.txt) · [发行页](https://github.com/qlys123/Navi24-TwinBoot/releases/tag/v1.6.0) · [中文指南与回退](docs/Guide.txt) · [构建](BUILD.md) · [测试记录](docs/Validation.md) · [双盘共存测试](docs/DualDisk.md) · [RX 6500 XT 验收与加载顺序](docs/Radeon-Loading.md)

已有可用的 macOS 桌面，可以直接[下载独立设备助手](https://github.com/qlys123/Navi24-TwinBoot/releases/download/v1.6.0/Navi24-Desk-1.6.0.zip)。支持 x86_64 Sequoia 15。解压后运行 `Install.command`，保留已有 EFI 和系统分区。[查看桌面说明](docs/Desk.txt)

**1.6 驱动更新**　直装按实测硬件收窄 RX 6500 XT、无线和蓝牙的匹配范围。启动器在选盘前显示实际驱动组合。常用入口更新有线驱动，保留 A、E 等回退选项。设备助手新增 Z 核对扩展与 CPU 传感器。[查看验证结果和实机边界](docs/Validation.md)。

**已装用户**　只更新桌面助手不会更改当前 EFI，旧版启动器不会自动获得新的启动选项。1.5 的桌面工具可与 1.6 共存。已有系统请勿按新盘流程重装。未完成的安装继续使用原版。

![中文启动器首页](screens/launcher.png)

**适用硬件**为 Ryzen 5 5600XT 六核十二线程、技嘉 B550M X AORUS ELITE WIFI7 和单张 RX 6500 XT 4 GB。Windows 10/11 x64 需 .NET Framework 4.8。请核对主板修订、实物铭牌与设备 ID。系统盘与 Windows EFI 必须同在 PM9A1，目标为一块独立 870 EVO。请先备份两块盘和 BitLocker 恢复密钥。

**验证范围**包括下载与回读、独立分区策略、全尺寸虚拟 SATA 的 GPT 和 FAT32、UEFI 菜单、驱动文件匹配。没有这台电脑的真实分区、安装成功、Metal、无线连接或双向重启记录。软件未作商业代码签名。Apple 标准许可不涵盖这台 PC，详见文末。

| 现在要做什么 | 首页入口 | 需要的空间 |
| --- | --- | --- |
| 在目标 PC 上用全新 SATA 准备完整系统 | 安装前体检并选择 SATA | 直接使用选中的 1 TB 空盘，无需第三块工作盘 |
| 在另一台 Windows 电脑下载，或只查来源 | 制作或检查离线包 | 首次约 16.6 GB，准备 17 GiB 空间较稳妥。只检查来源通常约 65 MB |
| 已经完成独立 EFI，需设置首选项或复查资料 | 启动管理与资料复核 | 保留原 NAVI24 分区，使用普通用户 |
| 要生成 U 盘镜像或自定义 USB 映射 | 展开其他方式 | NTFS 或 exFAT 工作盘，建议 36 GiB 可用 |

## 在目标机上直接准备 SATA

1. 核对下载摘要，双击启动器，点 **安装前体检并选择 SATA**。新盘未分配盘符，直接按物理盘号选。仅接受确认的空白 RAW 或无数据分区的 GPT 盘，允许合规 MSR。不会缩容、删除旧分区或覆盖现有 EFI。若旧文件还需找回，请停止。
2. 先看体检中标为“阻止”的项目。展开 **主板与驱动选项** 复核声卡布局、内部 USB、内置有线标记、蓝牙、无线和 ReBAR。条件通过后，程序在普通用户进程核验运行包、驱动与 Apple 来源，离线模式会读完整包。再到管理员窗口核对 PM9A1 和 870 EVO，按界面输入当次盘号确认。程序自动建分区，按实测硬件选取驱动，从 GitHub 和 Apple 获取并校验文件。完整准备约下载 16.6 GB。需要时可从同一入口继续。已完整分区并核验本地标记后，重试不再执行格式化。
3. 校验完成后批准把新建的 512 MiB 引导区标记为 EFI。保存工作，重启按 F12 选 870 EVO 的 UEFI 项。先试 B，黑屏回 A，仍卡住再试 S 和 M。OpenCore 中选 **NAVI24 (dmg)**，未显示时按空格。
4. 从有权使用的恢复环境“实用工具 → 终端”执行下方第一条命令。按提示核对专用分区，再确认 APFS。Apple 安装器中亲自选 **MacLab**。每次重启用 F12 回到 870 EVO，优先选 macOS Installer，完成后选 MacLab。
5. 到达 macOS 桌面后，在终端执行下方第二条命令，按 Y 添加 **进入Windows.app**。按后续提示可分别创建 **Navi24 体检.command**、**Navi24 兼容播放.command** 和 **Navi24 设备助手 1.6.command**。体检默认快速检查，运行视频或 Metal 测试前先保存工作。

```bash
# 恢复环境，首次安装
bash /Volumes/NAVI24/GO
# 已装系统的普通用户桌面
bash /Volumes/NAVI24/POST
# 可选，快速体检。把 quick 改成 video 或 full 可分别加测解码和 Metal
bash /Volumes/NAVI24/Verify.command quick
```

先核验而不安装时，在配套恢复环境运行 `bash /Volumes/NAVI24/GO CHECK`。检查会读取完整分段，在目标卷上不创建文件。正式运行 GO 时会重新核验。若上次在合并前后中断，只在身份一致、卷内仅有本次暂存数据时允许 `RESUME`。已完成的 4、8、12 GB 进度按从长到短逐份核对。若已进入系统安装阶段，优先选 macOS Installer 继续。

| 新建区域 | 用途 |
| --- | --- |
| 512 MiB FAT32 | 写入并回读后成为独立 EFI |
| 24 GiB FAT32，卷名 NAVI24 | 安装器、恢复环境、工具、日志、进入macos.exe，安装后保留 |
| 约 906 GiB 系统预留 | Windows 不格式化此区域，Apple 恢复环境在确认后创建 APFS 和 MacLab |

[安装前体检示例](screens/check.png) · [主板与驱动选项](screens/board.png) · [查看完成页](screens/complete.png)

![选盘窗口的模拟示例，盘号以自己的电脑为准](screens/sata.png)

**切勿照抄截图盘号。** Windows 无法用这里的程序直接完成 Apple 的 APFS 建卷、安装选择和首次设置。SATA 直装不需要手动抹整盘。USB 模式的分区步骤不同，请按[指南](docs/Guide.txt)对应分支操作。

## 下载与离线准备

仅下载启动器即可联网准备。启动器固定运行包版本、大小、SHA-256 和 GitHub 资产 ID。驱动从[固定上游](dependencies.json)获取，核对[存档及文件摘要](data/Pinned.tsv)。完整 Apple 包分成四段直接写到安装区。

在另一台电脑点击 **制作或检查离线包**，选择独立的 NTFS 或 exFAT 工作盘。程序新建 `Navi24-1.6.0-Offline`，支持在原位置继续。带走整个文件夹，在目标机双击里面的启动器。也可只点 **仅检查来源**，无需选择硬盘。 [查看离线包窗口](screens/portable.png)。

安装前预检会实际读取两个 Apple 文件的样本。若只收到开头而后续一直为空，程序分阶段延长等待，支持取消。遇到限流、拒绝访问、签名不匹配、目标变化或错误区间会停止。网络不稳定时可优先在另一台电脑准备好整包。

已有配套的本地资料时，可把同版运行 ZIP 和 `N24Offline` 放在启动器旁。资料目录下包括 `Apple-24H350` 和 `Components`，详见[中文指南](docs/Guide.txt)。独立 SATA 与 U 盘向导都可复用整套资料，在 Windows 本地核验并制作。Apple 安装器仍可能联网。仓库及 Release 不含 Apple 系统文件、驱动发行包或个人 EFI。

## 黑屏排查和安装资料复核

从 Windows 双击启动器，点 **启动管理与资料复核**。可将下次首层菜单改为 A、B 或本盘已生成的其他入口。无需挂载隐藏 EFI，既不更改固件默认顺序也不触发重启。校验可复核本项目的 1.1.0、1.2.0、1.3.0、1.4.0、1.5.0 和 1.6.0 发行版安装资料、恢复镜像、切换工具、四段完整包与脚本。已安装的 macOS、隐藏 EFI 和 APFS 内文件不在此次检查范围。未完成的老版本请使用原版续传。旧盘管理只显示已有入口，不会替换 EFI 或重建机器身份。

管理页的 **只读检查切换条件** 单独请求管理员权限，复查现有 UEFI 记录和两盘关系。**定位进入macos.exe** 只选中文件。两项都不执行重启。切换仍须双击安装资料区根目录下的工具并确认。

[查看管理窗口](screens/manage.png) · [隔离固件中已保存的默认 S](screens/default-s.png)

第一次亮屏只说明显卡有基本输出。首次进入桌面建议先做快速体检，将网络、蓝牙、声卡和存储结果保存在本机。完整测试会在视频、Metal 计算和绘制之前分别保留摘要。绘制使用[离屏渲染通道](https://developer.apple.com/documentation/metal/customizing-render-pass-setup)生成 4 张 640 × 360 纹理，回读全部 921,600 个像素。仍需目测屏幕和长时间实测。H.264 和 HEVC 分开检查硬解和软解，不能靠驱动名称或状态标签宣布通过。

## 按故障选择入口

按空格可暂停第一层菜单。首次准备好网线和有线键鼠，直连一台显示器。先确认稳定开机，再一次加一项功能。菜单会省略未匹配或关闭的选项，最多 20 个。一个制作任务的各入口共用一套平台身份。

| 需要排查的功能 | 基础显示 | 试验显卡 | 与日常入口的区别 |
| --- | --- | --- | --- |
| 首次启动 | A | B | 不加载无线和蓝牙。A 保留系统 USB 枚举 |
| 蓝牙 | T | R | 试板载 Realtek 蓝牙和耳机重连 |
| 无线 | F | W | 试 Wi-Fi，蓝牙匹配且启用时一并加载 |
| 板载声卡 | C | L | 换一套布局，ALC1220 默认从 3 换到 69 |
| 蓝牙键鼠 | K | H | T 或 R 出现 BLE 连接异常时试用，不加载 Wi-Fi |
| 精简排查 | S | — | 只保留 Lilu、VirtualSMC、WhateverGreen 三个扩展 |
| UEFI 内存映射 | M | — | 在 S 的基础上切换 SetupVirtualMap |
| 高分辨率引导黑屏 | V | G | 请求 1920×1080 引导，系统桌面另行选择 |
| 显卡或新版网卡异常 | — | E | 使用上游原始显卡匹配表及旧有线驱动 |
| 冷启动没声音 | — | D | 保留主布局，延迟板载音频控制器初始化 500 毫秒 |
| CPU 监测 | — | P | 只请求传感器读取。进入桌面后用设备助手 Z 核对 |
| 排查蓝牙共存 | — | N | 无线、蓝牙均可用时单独试 Wi-Fi |
| 蓝牙空闲掉线 | — | J | 只试蓝牙，取消蓝牙扩展自身的 USB 空闲请求，可能增加功耗 |
| 能扫描但协商不稳 | — | Y | 只试无线，请求关闭 VHT 和 2.4 GHz HT40，可能降速 |

![QEMU 中实际显示的引导菜单](screens/menu.png)

## 桌面设备助手

| 操作 | 按键 | 结果 |
| --- | --- | --- |
| 快速检查和重连 | 1、2 | 分开显示蓝牙 USB、开关、连接数、首个网卡的内置标记、双栈默认路由、屏幕和电源请求。可以比较睡眠或重连前、操作后和再等 15 秒时的状态 |
| 设置声音 | O、I、C | 列出实体输出和麦克风，选择后重新核对设备，单独确认更改并回读。可试听先左后右的轻音，不录音 |
| 兼容播放 | 3、P | 先用系统只请求 H.264 和 HEVC 软解，各做三次独立测试。P 尝试用 VLC 软件解码本地影片 |
| 系统设置 | B、A、W、N、D、F | 蓝牙、声音、Wi-Fi、网络、显示器和辅助功能。不会自动改显示模式 |
| 临时保持唤醒 | T | 选择 15、30、60 分钟，窗口内运行，不改长期设置 |
| 打开 Wi-Fi | U | 仅在唯一识别且关闭时提供，确认后重新核实，开启并回读。可能自动加入已知网络 |
| 联网与出口 | V | 经确认访问一次 Apple 测试页。在本机比对请求所用地址、活动接口和前后默认路由。不指定出口，无法唯一匹配时留作未知 |
| 驱动版本和监测 | Z | 区分两代网卡、显卡和蓝牙驱动。采样前后均确认只读才显示 Tdie、封装功耗、最高有效频率和平均 C0 占比 |
| 显卡 | G | 保存工作，按 Y 后做 8 轮 Metal 计算。通过后另起进程画 4 帧并逐像素比对。实验驱动可能黑屏或重启 |

助手在本地运行，不需要常驻或访问安装盘。用户名下的默认音频选择会保留，在 O 或 I 选回原设备即可。蓝牙通话音质下降时可尝试[切换麦克风](https://support.apple.com/zh-cn/102217)。播放器下载也需另行确认。

## 主板与功能验证

- **有线**　上游已[停止维护旧驱动](https://github.com/Mieze/LucyRTL8125Ethernet/blob/v1.2.5/README.md)。已匹配的常规入口采用 [RTL812xLucy 1.1.4](https://github.com/Mieze/RTL812xLucy/releases/tag/v.1.1.4)。A、C、V、E 用 LucyRTL8125Ethernet 1.2.5。S、M 省略附加网卡。两个版本分开加载。
- **设备匹配**　先验证原包和选定文件。仅生成三个未签名扩展的 IOKit 匹配表，核验全部派生摘要。RX 6500 XT 保留 743F 的 4 组 PCI 规则和服务项。直装保留唯一板载 Wi-Fi PCI ID 及蓝牙 USB ID。跨机参考模式保留主板家族 2 组 Wi-Fi、6 组蓝牙候选。驱动二进制、固件、依赖和签名文件保持上游原值。Z 检查扩展版本，不替代硬件测试。
- **CPU**　P 入口单独使用 [AMDZen 0.0.4](https://github.com/Dino-VN/AMDZen/releases/tag/v0.0.4) 的 PM 与 SMC 组件，并传入 `-amdzenro amdzen.gov=none amdzen.idle=0`。不安装其管理软件或虚拟化模块。传感器未验证时回到 B 或 A，勿据此调整硬件。
- 直装在网卡 ID、技嘉子系统、设备类别和本机 PCI 位置都能唯一核实时，才提供 RTL8125 内置选项。只向相应网卡写入引导属性。A、C、S、M、V 都保留原有属性。系统是否把首个网络接口识别为内置要到桌面实测，不自动重排接口或保证 Apple 服务登录。
- [板载设备规格](https://www.gigabyte.com/Motherboard/B550M-X-AORUS-ELITE-WIFI7/sp)给出的无线模块为 RTL8922AE。蓝牙固件更新到 [1.0.3](https://github.com/Nguyen12345tt/RealtekBluetoothFirmware/releases/tag/1.0.3)。W / F、N、Y 使用 [AirportRTW](https://github.com/souissiak1-maker/AirportRTW) 的 Sequoia 试验版。这里保留系统保护设置，上游所列前提并不全部满足，驱动可能无法加载。无法保证 Wi-Fi 7、AirDrop、接力和蓝牙配对。安装优先使用 2.5GbE 有线网，桌面另可试 [iPhone USB 个人热点](https://support.apple.com/zh-cn/119837)，注意流量费用。
- 主板声卡按 [AppleALC 布局表](https://github.com/acidanthera/AppleALC/blob/1.9.8/Resources/ALC1220/Info.plist)区分 ALC1220 与 S1220A。B 和蓝牙、无线等入口引入 [RestrictEvents](https://github.com/acidanthera/RestrictEvents)，用于处理 Ryzen 名称、MacPro7,1 插槽与内存警告。A、C、S、M、V 保留更少的附加组件。
- 双击体检工具，回车做快速检查，2 测视频，3 加测 Metal，4 查看显示、声道、麦克风通道、内部 USB、蓝牙开关与已连接数量、以太网速率、Wi-Fi 和 870 EVO 的 TRIM。可自行选择左右声道试听、复查设备或对比手动睡眠前后状态。5 用同一 720p 合成帧逐项重建最多 60 次解码会话，检查七组亮度和色度。体检不主动联网，不录音。
- 兼容播放尝试用 CPU 解码本地视频。优先检查已有的 VideoLAN 签名版 VLC，缺少适用版本时经单独确认才获取 [Intel 3.0.24](https://download.videolan.org/pub/videolan/vlc/3.0.24/macosx/)，会核验摘要、应用签名和系统准入。按 Command + O 选文件，先试 720p 或 1080p。不修改默认播放器，无法补齐硬件解码、Metal 或 DRM。

## 实际限制与系统切换

- 目标系统为 Sequoia 15.8.5（24H350），引导恢复环境为 15.6.1（24G90）。两者同属 Darwin 24。完整模式也可能需要联网验证。恢复模式安装时必须联网。
- 实验路径使用 [HackbookRadeon 0.2.2](https://github.com/aalmamunsikder/hackbook-radeon/releases/tag/v0.2.2)，与 WhateverGreen 分开。上游明确在征集实卡测试。没有通过改名、假显卡 ID 或 VESA 画面宣称硬件加速。
- Windows 侧的 **进入macos.exe** 位于 NAVI24 根目录或镜像工作目录，会复核当前 Windows 固件项与目标 SATA 盘，确认后仅设置一次 BootNext。macOS 侧应用请求正常重启，依赖 Windows Boot Manager 保持固件首位。若找不到唯一固件入口，请使用 F12。
- 仓库及 Release 不包含 macOS、预制个人 EFI、第三方驱动二进制包或真实硬件报告。工具从 [上游清单](dependencies.json) 指定来源拉取文件，并检查 [固定摘要](data/Pinned.tsv)。用户报告仅保存在本机。请勿在 Issue 中粘贴整份 EFI、机器身份或个人日志。

## 使用范围

请遵守 [macOS Sequoia 软件许可第 2J 节](https://www.apple.com/legal/sla/docs/macOSSequoia.pdf)。Apple 标准许可不允许在非 Apple 品牌电脑安装、使用、运行 macOS 或使他人这样做。本项目列出的 PC 不在这一标准授权范围。仅在具有相应授权时使用相关功能。项目与 Apple、AMD、技嘉及各上游维护者没有从属关系。

本仓库保留 [第三方通知](notices)。第三方项目遵循各自的许可。请勿将带有系统文件或机器标识的本地目录重新发布。
