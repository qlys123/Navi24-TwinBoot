# 六个驱动和两款桌面工具

1.9.0 面向 x86_64 Sequoia 15.8.5 和配套的 15.6.1 恢复环境。只在有适用授权的设备上使用。[上游下载清单](../dependencies.json)用于安装准备。[源码清单](../driver-sources.json)用于开发复现。修改和原作者许可见各组件源码和[通知](../notices)。发布页提供对应版本的 [驱动源码包](https://github.com/qlys123/Navi24-TwinBoot/releases/download/v1.9.0/Navi24-Driver-Sources-1.9.0.zip)。

**实测边界**　已交叉编译、在内存模拟故障、校验完整安装文件并测试 OpenCore 链接。尚未在这台 PC 上执行 macOS 内核，也没有真实无线关联、蓝牙配对、音频引脚、电源读数、USB 设备或 Metal 运行结果。请用[验收表](../mac/N24/Checklist.txt)分阶段记录。保留能启动的 A 或 B 入口和外部救援介质。

## 启动时怎样选择

| 组件与代码 | 入口 | 改动与使用边界 |
| --- | --- | --- |
| [N24Air](../wireless) | I、O、Q、U、Z | 从 [AirportRTW V2.3.3](https://github.com/souissiak1-maker/AirportRTW/tree/V2.3.3) 选出 RTL8922AE 的站点模式、收发与认证部分。通过 IONetworkingFamily 暴露以太网接口，另用 AppKit 助手连接。Q 禁用 802.11ax 协商。 |
| [N24BT](../bluetooth) | J、U、Z | 基于 [RealtekBluetoothFirmware 1.0.3](https://github.com/Nguyen12345tt/RealtekBluetoothFirmware/tree/1.0.3)。仅处理受支持的 HCI 接口，核实 USB ID、ROM、回复长度与分片应答。允许有限次等待枚举，避免对同一指令盲目重发。J 关闭扩展自己的空闲请求。 |
| [N24Ether](../ethernet) | V、Z | 基于 [RTL812xLucy 1.1.4](https://github.com/Mieze/RTL812xLucy/tree/v.1.1.4)。限定 RTL8125，处理 PCI 开启失败、速率协商回退、漏中断和唤醒状态。连续两次链路采样判断漏中断。没有安装上游控制工具。 |
| [N24Radeon](../radeon) | X、U、Z | 基于 [HackbookRadeon 0.2.2](https://github.com/aalmamunsikder/hackbook-radeon/tree/v0.2.2)。仅接受唯一物理 1002:743F 目标，拒绝模拟设备和混合显卡。改为异步发布状态、合并重复回调并管理生命周期。匹配 GC 10.3.5、SDMA 5.2.5，按两路显示时钟和独立 DP 源构造 DCN 3.0.3。没有启用 VCN。 |
| [N24ALC](../audio) | D、Z | 基于 [AppleALC 1.9.8](https://github.com/acidanthera/AppleALC/tree/1.9.8)。针对 AMD 板载 HDA 控制器和 10EC:1220 或 1168 共 15 种布局组合。启动处理引脚，唤醒后尝试恢复。D 在目标控制器请求 500 毫秒延时。HDMI、DP 和 USB 声音需分别测试。 |
| [N24Zen](../processor) | Z | 为六核 Ryzen 5 5600XT 编写的按需功耗采集。检查 AMD 厂商、处理器家族、型号、品牌和虚拟化状态。使用 [XNU 的受保护读取](https://github.com/apple-oss-distributions/xnu/blob/xnu-11417.140.69/osfmk/i386/proc_reg.h)读固定的能量单位及封装能量寄存器。拒绝过期、重叠、跨睡眠或异常读数。没有寄存器写入和后台轮询。 |

各入口按硬件和选择生成。X 只替换显卡路径，其他常规组件仍可存在。U 同时启用 N24Radeon、N24Air、N24BT。Z 需要无线入口可用，蓝牙、有线和板载音频按条件加入。不要在同一入口混合不同来源的同类驱动。P 与 Z 的处理器监测路径独立，P 保留上游只读参数。首次建议 B，黑屏时退 A，再试 S 和 M。先确认桌面，之后分别测试 I 或 O、J、D、V 和 X，再用 U、Z 做共存验证。

### 无线数据流

1. Windows 通过 PCI、USB 和实测拓扑选择对应规则。参考主板为[技嘉 B550M X AORUS ELITE WIFI7](https://www.gigabyte.com/tw/Motherboard/B550M-X-AORUS-ELITE-WIFI7/sp)。无线候选为 10EC:8922 和 10EC:892B，蓝牙另行核对，不能用无线 ID 推断 USB ID。
2. 驱动检查调用者是否为本地活动控制台用户。手动刷新需先由桌面应用申请定位许可。驱动按任务标识限定读取，拒绝无效长度、混用调用者和过期结果。无线名称列表只临时显示。应用允许手填名称，个人网络可试 WPA2 AES 和 WPA3 SAE。钥匙串保存需要单独勾选且认证成功。
3. 初始化、接口启动、传输完成、休眠、唤醒及停用共用工作循环与命令门。按 [IONetworkController 启动顺序](https://github.com/apple-oss-distributions/IONetworkingFamily/blob/main/IONetworkController.cpp)处理早期能力查询，依照 [IONetworkInterface 的拉取队列接口](https://github.com/apple-oss-distributions/IONetworkingFamily/blob/main/IONetworkInterface.h)在发送资源可用时唤醒队列。对失联、超时和停止分别处理。
4. 将已认证、取得地址、无线接口绑定成功、访问指定站点和实际大文件传输分开验收。桌面助手只在手动测试时发起指定接口的 TCP 连接，DNS 使用系统解析器。原生菜单 W / F、N、Y 仍使用上游版本，项目保留系统保护策略。部分上游前提无法满足，不能保证原生菜单可用。没有实现 Wi-Fi 7、隔空投送和接力。

### 1.9 的驱动改动和限制

- **N24Radeon 1.2.0** 在固定的两套系统样本上检查组件边界、修改前后的字节和写入范围。识别错误、状态过期、区域重叠或写入读回不一致时停止，读回失败会尝试恢复本批修改。保留原显卡表中的其他型号。详见[加载顺序与验收](Radeon-Loading.md)。
- **N24Air 1.2.0** 对 10EC:8922 和 10EC:892B 做设备匹配。优先匹配唯一的物理设备。按信道能力、被动限制和雷达条件控制探测。首次没有收到有效响应时，以被动方式补扫，修正频道访问失败后的取消与重试状态。用同一名称合并个人网络，按信号质量保留 24 项，强度不进入结果包。按实际 802.11 帧头长度检查短管理帧、四地址与 QoS。使用 [XNU 的 mbuf 接口](https://github.com/apple-oss-distributions/xnu/blob/main/bsd/sys/kpi_mbuf.h) 补齐跨段头部。连续帧直接送给会复制数据的 RTW89 桥，分段才使用临时缓冲区。只统计提交，不推断送达率。不改地区、发射功率或认证方案。详见[收发源代码](../wireless/driver)。
- **蓝牙与无线共存** 仅在 N24Air 和 N24BT 同时启用时加 `-n24btshare`。参考[上游共同天线问题记录](https://github.com/FranciumOS-org/AirPort_RTW89/pull/26)。系统还没收到可信的蓝牙状态、硬件为共享天线且状态持续为零时，保留共用策略。若之后明确关闭蓝牙，尊重实际状态。独立天线及异常读取另行处理。这条规则不会替代实际连接。
- **N24BT 1.2.0** 只在固定 USB 设备、唯一 HCI 中断接口与特定 ROM 同时匹配时进入上传路径。按 [HCI USB 传输规范](https://www.bluetooth.com/wp-content/uploads/Files/Specification/HTML/Core-54/out/en/host-controller-interface/usb-transport-layer.html)区分请求接收端。一个命令只有一份等待期限，管道停滞时仅可恢复一次读取，命令不重发。比较版本、厂商和分片回应。热启动时复查稳定版本、厂商、缓冲区及 [BR/EDR 与 LE 双模能力](https://github.com/torvalds/linux/blob/master/include/net/bluetooth/hci.h)。阶段 12 和 13 都会设置并回读 [RealtekBTPatcher 1.0.3 所需的控制器标记](https://github.com/Nguyen12345tt/RealtekBluetoothFirmware/blob/1.0.3/RealtekBTPatcher/RealtekBTPatcher.cpp)，只在此次上传成功时标记新装载的固件。回读不代表已经配对。参见 [Realtek 设备资料](https://github.com/torvalds/linux/blob/master/drivers/bluetooth/btrtl.c)。
- **N24Air 无线助手 1.9** 用本机注册表 ID 区分同名接口。通过 [SystemConfiguration](https://developer.apple.com/documentation/systemconfiguration/scnetworkserviceestablishdefaultconfiguration(_:)) 检查新网口。仅在用户再次确认后，向当前位置添加缺少的自动 DHCP 服务。核对控制器、接口、配置版本及已有网络服务，不更改已有配置，不在报告中保存注册表标识。通路测试按照解析顺序交替尝试两种可用的地址族，最多发起四次连接。每次先读回绑定的接口，成功后核对网卡、子接口、会话和对应的地址类型。详见[操作和撤销](Desk.txt)。

### 键盘与鼠标

- [Windows 端](../src/InputPorts.cs)沿着 USB 接收器或集线器的父设备核对根端口。不会从键盘采集按键。无法确认、控制器重号或者端口超过限制时，先用默认系统枚举。
- [UEFI 菜单](../native/selector.c)支持字母、方向、Home、End、Esc、回车和空格。先查询 Simple Pointer。对于固件没有接管且报告格式明确的 USB 鼠标，可走[受限的标准报告读取](../native/BootMouse.h)。不会重新设置 USB 协议、占用键盘或向其发送输出报告。部分复合接收器和游戏鼠标只适合使用键盘操作。
- [桌面工具](../input)参考 [Apple TN2450](https://developer.apple.com/library/archive/technotes/tn2450/_index.html)。按服务注册标识再次确认所选设备，读写 UserKeyMapping，保留其他工具的设置。鼠标按需使用辅助功能权限，只订阅滚轮和额外鼠标按钮，侧键可发送 Command 加方括号快捷键。两项都默认关闭。实际使用和恢复方法见[桌面指南](Desk.txt)。

## 复现六个组件

环境为 Windows x64、Python 3.11 以上、Zig 0.13.0。使用短路径的独立工作目录。以下命令从仓库根目录运行。只有 fetch 会请求网络，它按指定地址取源码并核对 SHA-256。完全离线时，按清单在本地备齐原始 ZIP，跳过 fetch。check 仅检查缓存，reference 核对仓库中的四份模板和两份驱动。

```powershell
$work = (New-Item -ItemType Directory -Path (Join-Path (Get-Location) ('rebuild-' + [guid]::NewGuid().ToString('N').Substring(0,8)))).FullName
$zig = (Get-Command zig.exe -CommandType Application).Source
$env:ZIG_GLOBAL_CACHE_DIR = Join-Path $work 'global'
$env:ZIG_LOCAL_CACHE_DIR = Join-Path $work 'local'
$archives = Join-Path $work 'archives'
$out = Join-Path $work 'objects'
python -B .\build-drivers.py fetch $archives
python -B .\build-drivers.py check $archives
python -B .\build-drivers.py reference .\data
python -B .\build-drivers.py objects $out --inputs $archives --zig $zig
python -B .\tests\native_drivers.py $zig "$work\simulations"
```

每个模块都可用 `--module` 单独构建。六个目录分别生成 98、6、10、4、5、2 个 Mach-O 目标文件，保留 objects.json 中的完整顺序和 ld-flags.json 参数。无线、蓝牙和以太网使用 10.15 作为最低链接目标，另外三项使用 11.0。实际 OpenCore 注入范围为 Darwin 24。这些编译目标不代表支持旧版系统。

链接需要支持 x86_64 和 `-kext` 的 ld64。可将完整 objects 目录与项目脚本复制到具有兼容链接器的离线机器。发行构建使用 [Darwin Tools for Linux 2.4.0](https://github.com/kabiroberai/darwin-tools-linux/releases/tag/v2.4.0) 的 darwin-tools-ubuntu20.04.tar.gz，归档 SHA-256 为 `1a7044de3442ed0853c3b90e85d4034ea99fafe941b118e78b6a9ec5b336865a`。将本地可执行文件路径和构建目录传入下方命令。若工具不同导致字节不一致，verify 会停止。请勿修改固定校验值来掩盖差异。

```sh
python3 -B build-drivers.py link "$OBJECTS" --ld64 "$LD64"
python3 -B build-drivers.py verify "$OBJECTS"
```

源码包中 adapted 目录是对应的构建输入快照，保留原有开源通知。工具链、内核 SDK、Apple 系统文件、厂商固件、配置身份和个人日志不在快照内。按 [driver-sources.json](../driver-sources.json) 取匹配的 SDK 和上游输入，编译脚本会重新生成适配后的源文件。固件槽位在编译时保留占位内容。制作介质时由 [Drivers.cs](../src/Drivers.cs) 从核验后的上游发行包复制原始数据，验证最终摘要和设备表。不可把模板直接交给 OpenCore。

## 验证实际引导清单

准备同版本合法持有的本地 Apple 文件。按 [BUILD.md](../BUILD.md) 提取内核集合，并从 satamapped 生成完整 26 入口测试文件夹。下方 `$pair` 为该测试目录，`$kc` 包含 OS-Boot.kc 与 BootKernelExtensions.kc，`$fixture` 为 prepare_hbr.py 生成的只读样本。不要上传任何样本或生成的 EFI。

```powershell
python -B .\tests\kclink\build.py $archives $zig "$work\kc-check"
python -B .\tests\kclink\profiles.py "$work\kc-check\KcCheck.exe" "$pair\Loader\EFI" $kc "$work\kc-results"
python -B .\tests\native_drivers.py $zig "$work\matrix" --radeon "$out\radeon\src\kext" --fixtures $fixture
```

链接测试在用户态内存中调用 OpenCore 1.0.8 的扩展注入逻辑，验证依赖关系、顺序和完成后的长度，在读取前后核对内核集合摘要。它不启动内核。显卡工具把待测版本复制到新目录再加入模拟服务，核对回调、加载顺序、引用计数和状态发布。真实显示、Metal 和视频需在相应的设备上分开确认。
