# 适配依据与实测范围

2026 年 12 月 30 日，1.3.0。下列通过项均针对明示的测试环境。没有目标机冷启动、安装完成、显示器实拍或真实 Metal 运行记录。虚拟机只做了菜单级验证。

## 1.3.0 验证记录

本节记录构建期间已跑过的测试。文件、Windows 虚拟设备、内存接口和 QEMU 的结果都不能替代目标机验收。下面保留旧版记录以便追溯，入口与组件数以本节为准。

| 测试范围 | 可复核的结果 |
| --- | --- |
| 制作和恢复 | 18 项下载范围检查，包括 172 组分段、超过 4 GiB 的尾部和重试。82 项启动器条件检查、84 项硬件配置检查、85 项文件与设备保护检查、72 项内存分区检查。未写真实盘或固件 |
| 配置 | 140 份生成的 OpenCore 1.0.8 配置通过 ocvalidate，共用同一测试身份。覆盖 47 份有端口表、45 份蓝牙、13 份无线，子集可以重叠。16 个错误模板被拒绝。测试含两类声卡、无网卡、无声卡、蓝牙冲突及丢失等情形 |
| USB | Windows 开发机能只读查询 xHCI 根集线器、端口、同一插座的伴随端口和连接状态。该机并非目标 B550M，采集到的表不会发布或注入目标机。跨机模式仍需在目标机采集 |
| SATA | 完整离线包走真实文件处理路径，读取全部 1,493 段。无自定义映射的十二入口样本共 267 个 EFI 文件。255 项固定摘要逐个修改均被拒绝。测试中断与恢复保持同一份身份。带端口表的样本有 275 个 EFI 文件。未调用真实格式化或 UEFI 变量写入 |
| 虚拟机 | Q35 SATA、TCG、断网、快照模式。1,000,204,886,016 字节虚拟容量，主备 GPT、FAT32 和 301 个文件逐项回读。选择器的 [S 首选项](../screens/default-s.png)来自同一块虚拟盘。主菜单 [B 默认项](../screens/menu.png)来自 USB 恢复镜像。两者均进入 OpenCore 恢复项选择界面 |
| USB 镜像 | 完整、仅恢复、仅引导的文件数分别为 295、287、285。独立 Python 检查主备表、FAT 链、内容、共用身份、显卡和无线互斥、精简项与备用布局。离线测试进程用 WebRequest 拦截七个允许的来源前缀。只用普通文件，无物理 U 盘 |
| UEFI | 82 个内存协议模拟案例。对照十二个按键与实际加载路径，验证大小写、超时、暂停、偏好、同盘路径与两处 GPT 分区 GUID、重复卷和文件异常。不执行加载到的 OpenCore 二进制 |
| 驱动 | 14 组上游固定资料。对照两套 Apple 内核集合及依赖，不含保留 ABI 槽位的外部符号未发现缺项。部分保留槽位未匹配，不能推导实际链接结果。实验显卡共 17 次模拟运行，包含逆序加载和 256 种修订字节 |
| 旧盘复核 | 1.1.0 和 1.2.0 的脚本、各自发行的切换工具、完整安装分段和恢复文件分别通过复核。篡改旧盘菜单、写入旧版不支持的 H 或更改检测摘要时会拒绝。未向旧版 EFI 增加功能 |
| 脚本 | 18 份 Bash 脚本通过语法检查。恢复、默认入口、桌面、播放、连接、睡眠和诊断流程用替代的系统命令检查。71 项摘要解析通过。旧记录、仅有暗唤醒、时区改变和不完整睡眠对不会误报完整唤醒 |
| 声音与视频 | 16 个异常音频属性案例，合成输出为 48 kHz 双声道、2 秒、384,044 字节，核对了左右隔离与静音区间。18 项解码控制流测试。未真正播放、录音或在 Apple 环境执行解码。读取了 [VLC 3.0.24 Intel](https://download.videolan.org/pub/videolan/vlc/3.0.24/macosx/) 原版文件的元数据、参数和摘要，未在 Windows 执行该应用 |

### 兼容策略

- 对照 [AppleALC 1.9.8](https://github.com/acidanthera/AppleALC/tree/1.9.8/Resources/ALC1220) 中的实际布线说明，ALC1220 三孔默认 3，C / L 试 69。S1220A 不复用 69。音频通道和采样率不代表插孔实际有声音。
- [RestrictEvents 1.1.6](https://github.com/acidanthera/RestrictEvents/tree/1.1.6) 仅在实验显卡或带蓝牙、无线的配置中启用。适配 CPU 显示和 MacPro7,1 插槽提示，不能提供原生 AMD 电源管理。ReBAR 由 [Windows 报告的 PCI 资源](https://learn.microsoft.com/en-us/windows-hardware/drivers/display/resizable-bar-support)给出建议，固件状态仍须本人核对。
- [AirportRTW 上游说明](https://github.com/souissiak1-maker/AirportRTW)列出的全部前提在本项目中没有启用。无线、接力、隔空投送与蓝牙耳机不能列为已支持。可用有线网络，已进入桌面时另可验证 [手机 USB 个人热点](https://support.apple.com/zh-cn/119837)。系统显示链路活动不等于互联网可达。

## 1.2.0 回归记录

| 项目 | 实际检查 |
| --- | --- |
| 启动器 | 68 项内存及文件检查通过。覆盖显存和硬件不符、用户授权的网络模式变化、缺依赖、空白安装区首次建立 N24Kit、盘符变化、损坏文件、错误菜单和并发改动。另跑普通用户程序通信、工作盘排除、损坏的 ZIP、只读存储关联和界面渲染 |
| 完整来源 | 匿名获取 13 组上游组件，存档合计 44,386,867 字节。Apple 恢复首段与完整包尾段共 19,059,650 字节，另校验来源清单。完整性测试复用了已下载原件，核验 85 段恢复数据、1,493 段完整包、XAR 与整体摘要。跨三个文件边界及包尾注入错误，恰好重读四个坏块。分段测试共 11 项 |
| 本地离线包 | 在普通文件目录生成 23 个文件，再运行一次复用现有资料并完整回读。检测到离线目录却没有对应 ZIP 或发现来源切换时停止。已使用两版独立生成的文件验证 1.1.0 和 1.2.0 资料区，包含相应 Windows 切换程序 |
| 专用 SATA | 72 个内存布局检查加 85 个切换、文件与设备保护案例。模拟安装区成功生成六个入口，143 项 EFI 记录与 137 个固定摘要的逐项异常检查通过。模拟最后提交前中断，保留下载和配置身份 |
| UEFI | 1,000,204,886,016 字节的独立 QCOW2，未连接主机磁盘、USB 和网络。复核主备 GPT、两块 FAT32、174 个介质文件和对应扇区。写入模拟 Windows 设置流程生成的 [A 默认项](../screens/default-a.png)，首层显示 Default A。单独按 A、B、R、T、W、F 及回车均进入 NAVI24 (dmg) 选择界面 |
| 恢复与诊断 | 模拟 APFS 标识变化、续用原工作目录、拒绝已有用户目录、拒绝二次格式化与覆盖已有转换记录。50 项合成记录验证显示与计算证据、错误状态、解码返回值和接口关联。用替代输出运行桌面体检入口的快速、视频与完整流程。保留前序摘要，介质改变后停止 |

虚拟启动验证到 OpenCore 选择界面为止。没有在该环境启动 Apple 内核或读取实体显卡。上述 Windows 检查未执行物理分区、格式化、真实 EFI 标记、固件变量写入或重启。模拟界面中的磁盘编号来自固定测试数据。

## 1.1.0 空盘直装的证据

| 测试 | 结果与边界 |
| --- | --- |
| Windows 存储策略 | 72 个内存案例通过。涵盖 RAW、GPT 保留区、重复标识、歧义盘、替换设备、失败步骤与不允许的布局。开发机上只读复核 MSFT_Disk、PartitionToVolume、盘符与方法元数据，未在实盘调用初始化、格式化或标记 EFI |
| 发行下载和分段 | 空缓存下载并核验 13 组组件。使用已校验的 Apple 原件测试 4,000,000,000 字节的分界、暂停、错误块修复和完整包回读。另用 16 份本地资料运行配套离线读取流程 |
| EFI 完整性 | 匹配模拟主板的六套配置都通过 ocvalidate。共 143 个 EFI 文件，逐项改动 137 个非动态摘要都被拒绝。六份 config.plist 根据本机生成，通过配置检查和本次清单回读。模拟清单就位而 EFI 目录未发布时可继续，不重复下载或改变身份 |
| 虚拟介质 | 1,000,204,886,016 字节逻辑容量，虚拟 Q35 AHCI，未接虚拟 USB 和网络。检查主备 GPT、分区 UUID、首尾范围、引导扇区、两块 FAT32 与 172 个介质文件。系统预留区为空。六个按键和回车均进入 NAVI24 (dmg) 选择界面，未启动 Apple 内核 |
| 桌面与恢复脚本 | 模拟 APFS、不同物理盘、替换卷、错误确认、已安装内容、断点恢复和设置文件。实际保存 W 后，独立小型测试镜像显示 Default W。没有用 diskutil 格式化任何真实存储，不代表 Wi-Fi 已连接 |
| Windows 回归 | 83 个合成设备和文件测试通过，包括 APFS 创建前的准备凭据门槛、固件记录与 GPT 的关联、保护已有 BootNext。没有实际写固件、改 BIOS、改 Windows BCD 或触发重启 |

磁盘布局由 [Windows Storage 接口](https://learn.microsoft.com/en-us/windows-hardware/drivers/storage/createpartition-msft-disk)在用户确认后创建，只有两个本次新建的小卷会调用 [Format](https://learn.microsoft.com/en-us/windows-hardware/drivers/storage/format-msft-volume)。主程序负责文件准备。分区操作仅由启动器的管理员确认窗口执行。系统区在恢复环境经二次检查后用 [diskutil 的 APFS 子命令](https://keith.github.io/xcode-man-pages/diskutil.8.html)创建。安装器选择、macOS 账户设置仍由使用者完成。

[完成页模拟示例](../screens/complete.png) · [隔离固件实测默认 W](../screens/default-w.png)

## 为什么选择 Sequoia

当前目标是裸机 AMD 六核和 Navi 24 独显。所选显卡试验驱动只在 Darwin 24 范围启用。选用 Apple 完整包 15.8.5（24H350）与可核对的 Intel 恢复环境 15.6.1（24G90）。这一组合的恢复环境和完整系统都已做相应文件匹配实验。恢复环境版本不决定 Apple 联网重装实际下发的系统版本。不要把这套配置直接用在其他大版本上。

- [AMD Ryzen 5 5600XT](https://www.amd.com/en/products/processors/desktops/ryzen/5000-series/amd-ryzen-5-5600xt.html) 是这里的处理器。对照 [Dortania Zen 指南](https://dortania.github.io/OpenCore-Install-Guide/AMD/zen.html) 与 [AMD Vanilla](https://github.com/AMD-OSX/AMD_Vanilla/tree/eaf52ef292abf4ebec899df6d48626569ba50cc6)，固定四处核心数替换为 06。模板使用 MacPro7,1、SSDT-CPUR 与 SSDT-EC-USBX-DESKTOP。禁用 AppleIntelMCEReporter。平台身份在目标工作目录生成，不随程序预发。
- [技嘉规格](https://www.gigabyte.com/Motherboard/B550M-X-AORUS-ELITE-WIFI7/sp) 与 [蓝牙驱动 INF 存档](https://download.gigabyte.cn/FileList/Driver/mb_driver_3702_realtek8922_18.4032.2510.0901.zip) 用于筛选候选芯片。不同 REV、替换的 M.2 模块、主板同名变种及接口类型均须复核。
- [三星 870 EVO 1 TB](https://www.samsung.com/ie/memory-storage/sata-ssd/870-evo-1tb-sata-3-2-5-ssd-mz-77e1t0b-eu/) 与 PM9A1 分盘。OpenCore 限制扫描设备类型，启动菜单自身用 .contentVisibility 排除，避免恢复入口前出现自循环选项。依据 [OpenCore 1.0.8 配置说明](https://github.com/acidanthera/OpenCorePkg/blob/1.0.8/Docs/Configuration.pdf)，Darwin 24 请求停用 com.apple.iokit.IONVMeFamily 的启动例程。不会修改 Apple 原文件，不能代替物理隔离。
- [UEFI BootNext 语义](https://uefi.org/specs/UEFI/2.10_A/03_Boot_Manager.html) 用于一次性启动。Windows 端只接受固件中已经存在的匹配入口。UEFI 实现、固件策略与磁盘连接方式都可能影响切换。

## RX 6500 XT

[Dortania 显卡兼容参考](https://dortania.github.io/GPU-Buyers-Guide/modern-gpus/amd-gpu.html)、[NootRX 关于 Navi 24 的讨论](https://github.com/ChefKissInc/NootRX/issues/45) 与[维护仓库](https://git.chefkiss.dev/AppleHax/NootRX)不能证明 743F 原生可用。检视的 NootRX 版本没有提供可据此验收的 743F 路径。[同型号用户报告](https://forum.amd-osx.com/threads/i-cant-access-the-setting-screen.5642/)也提示进安装器前后可能出现显示问题。未找到能证明这台 6500 XT 在此组合下完成裸机 Metal 测试的可核验记录。

实际使用 [HackbookRadeon 0.2.2](https://github.com/aalmamunsikder/hackbook-radeon/releases/tag/v0.2.2) 与 [固定提交](https://github.com/aalmamunsikder/hackbook-radeon/tree/2e3ee15a991ca1a829f873405604401ff1d8591a)。上游明确征集实卡测试。该路径针对 Navi 24 的 GC 10.3.5、单 SDMA、DCN 3.0.3 和显示管线做处理。视频 VCN 路径停用。本版没有再伪造显卡 ID，没有在实验显卡入口混入 WhateverGreen。基础显示入口使用 WhateverGreen 与 -radvesa。

只读实验读取两份 Apple 内核集合，使用已发布 kext 中的固件内容、对应版本源码和模拟 I/O 服务，在内存副本中执行匹配检查。正式系统中 HWLibs、图形与显示分别匹配 27、3、12 处，恢复环境的显示路径匹配 12 处。另检查了未知、缺少、其他厂商、混合设备及符号不符。不存在“补丁命中即硬件可用”的推论。没有在硬件上测试固件上传、显存初始化、硬件队列、显示信号、ABI 或睡眠唤醒。AMD 6400 系列名称可能由上游标注同一 743F 家族，不能凭名称判断具体产品。

## 功能验收表

| 功能 | 已完成的程序或离线验证 | 实机通过条件与状态 |
| --- | --- | --- |
| 冷启动与安装 | GPT、FAT32、恢复路径、最多十二套配置、引导选择器 | 待实机验证。三次冷启动，安装、重启，不依赖 U 盘启动 |
| 显示 | 分开的实验与基础显示入口 | 待实机验证。HDMI 和 DP 分别直连，桌面操作至少 30 分钟 |
| Metal | 原生 x86_64 程序匹配 1002:743F、唯一 GPU、活动显示和虚拟化提示，计算并逐个比对 | 待实机验证。8 轮共 8,388,608 个结果，零差异，参考和 0040009472239a00，另核对实卡 |
| 视频 | 合成 1280×720 色条，H.264 和 HEVC 分别请求硬解与软解，检查回调、7 处亮度及硬件解码属性 | 待实机验证。预期以软解为主，不承诺硬解或编码，另测连续播放及拖动 |
| 有线 | LucyRTL8125Ethernet，筛选 10EC:8125 | 待实机验证。网线插拔、DHCP、访问与大文件传输 |
| 无线 | [AirportRTW 2.3.3](https://github.com/souissiak1-maker/AirportRTW/releases/tag/V2.3.3) 的 Sequoia 版本，核对 10EC:8922 与 892B 及固件内容 | 待实机验证。系统可能拒绝加载。按扫描、关联、传输、唤醒重连分别验收，不承诺 Wi-Fi 7 或 AirDrop |
| 蓝牙 | [RealtekBluetoothFirmware 1.0.3](https://github.com/Nguyen12345tt/RealtekBluetoothFirmware/releases/tag/1.0.3)、BlueToolFixup、RealtekBTPatcher | 待实机验证。冷启动可开关，鼠标键盘配对，耳机连续播放及唤醒重连 |
| 音频 | AppleALC，ALC1220 系列布局候选 1、2、3、5、7、11、20、69 | 待实机验证。前后面板、麦克风录放、HDMI 与 DP 分测 |
| USB | 直装尝试根集线器识别，U 盘向导可逐插座采集和合并，按控制器筛选至多 15 个逻辑口，内部蓝牙保留 255 | 待实机验证。前后 USB 2 与 3 分别测试，重复控制器 ID 停止自动套用 |
| 存储 | 两个系统的 Boot KC 都有独立 GenericAHCI 路径。四份 KC 的预链接表没有声明依赖 IONVMeFamily 的其他驱动 | 待实机验证。只在 SATA 安装，PM9A1 由 Windows 管理，macOS 不挂载该盘 |
| 睡眠与回切 | 比较两次采集结果并查当次睡眠与唤醒记录，合成测试检查 BootNext、启动顺序、分区 GUID 和盘号 | 待实机验证。三轮唤醒后复查显示、键鼠、声音与网络，两个方向都实际切换 |

蓝牙比对使用技嘉 INF 和上游 USB 表的交集。候选为 0BDA:8922、0BDA:D922、0BDA:D923、13D3:3616、13D3:3617、0489:E130。核对了 71,360 字节蓝牙固件、6 字节配置与 1,849,226 字节 WLAN 固件。若主板实际模块不是这一系列，检测版会省略不匹配的入口。系统完整性保护保留，不为 Wi-Fi 注入 AMFIPass，未开启全局端口数补丁。

## 既有镜像模式与驱动验证基线（1.0.0）

- Windows 自带 .NET 编译器编译了 GUI、启动器、采集器、单次启动程序和测试程序。检查了五页中文界面、窄窗口与启动器渲染。启动器验证运行包、按白名单提取文件、保护同名文件，并拒绝系统卷与损坏 ZIP。
- 上游 13 组组件从空缓存获取并校验。PNG 中的引导画面来自 QEMU 11.2 / TCG 断网快照，UEFI 菜单的六个按键均到达 OpenCore 的外置 (dmg) 入口。此测试没有安装或进入 macOS。QEMU 使用随包的 x64 代码和来自 QEMU v10.2.0 的空白变量模板副本。
- 恢复镜像通过 CNKL 签名、85 段数据和整件摘要。完整包通过 XAR 目录签名、证书指纹、1,493 段摘要及整包 SHA-256。整包字节数 15,653,327,810，SHA-256 为 545eaf52ee93ba09f5a6be082736d8f92ee6cd65062fd7a471e1e4434125e4ad。
- Windows 解包工具与独立 Python 参考实现提取的安装器归档均为 58,429,952 字节，SHA-256 为 2ba4b9e0b649bc2791c726006fd694753dfa5d528ba924df46d1671bb5595f40。安装阶段没有在真实恢复环境中执行。
- 自制 FAT32 写入器和独立审计脚本检查主备 GPT、CRC、目录、长文件名、分配链、双 FAT、各文件数据及四段重组。六入口完整镜像共 164 个文件，另有 158 个文件的恢复镜像测试。使用普通文件夹模拟 USB 文件复制与回读。未格式化、重分区或实际写 U 盘。
- 早期版本有 79 个 Windows 文件与合成设备保护案例、17 个 SATA 策略夹具检查和 9 个诊断摘要夹具检查。没有在开发机调用写固件、改启动项或重启操作。
- Metal 的确定性整数参考值和 FFmpeg 软件参考帧已独立核验。以符号表对照系统集合时，HackbookRadeon 的 342 个引用与 AirportRTW 的 961 个引用均找到对应名字。若干其他扩展有保留 ABI 槽位未匹配。名字存在不能证明可见性、加载成功或实际行为。

所有实机结果都应按 [随盘记录表](../mac/N24/Checklist.txt) 逐项填写。请向维护者只提供已复核的必要信息。
