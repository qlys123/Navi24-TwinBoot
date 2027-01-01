# 双盘共存测试

在 Windows 上用 QEMU 同时接入两块虚拟盘，检查第一层菜单、OpenCore 的设备筛选，以及两块盘的读写。测试用的是 [1.9.0 的引导助手](https://github.com/qlys123/Navi24-TwinBoot/releases/tag/v1.9.0) 和文件样本。用户无需运行这些开发测试。

## 如果你在真机上看到了 Windows

安装时请用技嘉 F12 选择 **870 EVO 的 UEFI 入口**，再选择 OpenCore 中的 **NAVI24 (dmg)**。看不到安装入口可按空格。若只看到 Windows 或来源不明的盘，请先停下并核对物理接口、启动顺序和已接的其他盘。不要从恢复环境整盘抹除、修改 PM9A1 或清除启动项。

- 保持 **PM9A1 上的 Windows Boot Manager** 在固件首位。默认从 Windows 开机，macOS 侧的切换工具依赖这个顺序。
- 保持 PM9A1 直连 NVMe。不要把它通过 USB 盒、转接器或虚拟控制器当安装盘。硬盘型号、分区、启动记录、控制器报告的接口都要与实物相符。
- Windows 的 **启动管理与资料复核 → 只读检查切换条件** 可检查现有固件项。实机能否设置一次性入口、进入桌面和正常重启仍需单独验证。

## 比较结果

| 测试 | 看到的结果 |
| --- | --- |
| NVMe 优先 | 到达[测试程序的提示画面](../screens/dual-marker.png)。这块盘上没有 Windows 系统 |
| SATA 优先，另有模拟 Windows 路径的 NVMe | 按 B 后[只看到 NAVI24 (dmg)](../screens/dual-picker.png)，与单 SATA 时的选择界面逐像素相同 |
| 第一层按空格暂停，再敲无效键 1 | 超过原本 9 秒倒计时仍停留在同一画面。之后按 A 到达同一选择界面 |
| 手选 W | 仍能进相同菜单。这一步不测试 Wi-Fi 是否加载 |
| 第一层不按键 | 按默认 B 进入 OpenCore。另用六份文件样本验证 A、W、S、G、O、Z 偏好 |
| 仅将同一份对照盘改接为第二块 SATA | OpenCore [出现 Windows 项](../screens/dual-other-sata.png)。说明菜单识别该模拟启动路径，接口会影响筛选 |
| 保留 NVMe，进入 OpenCore 后按空格 | 检查显示辅助项后的画面。没有新增 Windows 启动项 |
| 关闭 PS/2，USB 集线器下接键鼠 | 左、下、右、上依次选 A、T、R、B。Home 到 A，End 到 Z，Esc 回到默认 B 并重新计时，再左移到 A 并回车 |
| 同样的 USB 集线器和鼠标 | 右键从 B 切到 T，左键确认，进入恢复选择界面 |
| 同样的集线器和鼠标滚轮 | 向上滚动从 B 切到 A，左键确认，进入恢复选择界面 |

共十组。测试将方向键、鼠标、滚轮、暂停及随后的 OpenCore 界面与人工确认过的截图逐项比对。每次以两个全新临时覆盖层运行。QEMU 的块设备统计显示两盘均被读取，两个虚拟磁盘上的写请求与写入字节均为零。本次为节省空间，测试用 SATA 映像只读复用了早期样本中已逐块核实的完整包区间。其余数据由本次样本生成，重新读取虚拟扇区和全部 690 份文件。批次前后，SATA 的父文件、覆盖文件和 NVMe 对照文件 SHA-256 均完全相同。下方公开脚本从零生成独立的 SATA 映像，使用相同的文件检查、输入和画面对照逻辑。固件使用单独的临时变量文件。这个结果覆盖引导菜单阶段，不能证明真实 Windows、APFS、macOS 安装、系统切换、休眠或显卡加速可用，也不能证明安装过程中没有物理盘访问。

对照盘只含合成 GPT、一个 100 MiB 的 FAT32 EFI 分区、预留区和空数据区。在两个标准发现路径放入同一个只显示提示的[测试入口](../tests/DualMarker.c)，不带微软程序、用户引导配置或系统身份。SATA 与 NVMe 的逻辑容量分别为 1,000,204,886,016 和 1,024,209,543,168 字节。不使用真实设备路径和宿主机固件接口。

## 开发复测

按 [BUILD.md](../BUILD.md) 准备 Windows x64、PowerShell 7.4 或以上版本、Python 3.11 或以上版本、Zig 0.13.0、QEMU 11.2.0、离线资料及测试程序。建议先准备约 36 GiB 额外空间，使用短路径的项目测试目录。使用同版本 `tests/dual_disk.py`。这里的命令都针对新建的普通文件目录。

1. 完成公开构建。准备好 `$work`、`$bin`、匹配的正式运行包 `$archive` 和完整 `$offline`。从环境中找到 zig 和 qemu-system-x86_64 的实际位置。不要混用不同版本的核心工具与入口文件。
2. 在仓库根目录先生成新样本。下列代码只用模拟硬件。保留默认 B，检查通过后才创建虚拟盘。

```powershell
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$zigExe = (Get-Command zig.exe -CommandType Application).Source
$qemu = Split-Path -Parent (Get-Command qemu-system-x86_64.exe -CommandType Application).Source
$dual = (New-Item -ItemType Directory -Path (Join-Path $work ('two-' + [guid]::NewGuid().ToString('N').Substring(0,8)))).FullName
& "$bin\Tests.exe" satamapped $dual $offline
$found = @(Get-ChildItem -LiteralPath $dual -Directory -Filter 'Twin-*')
if ($found.Count -ne 1) { throw 'A single test folder is required.' }
$pair = $found[0].FullName
Expand-Archive -LiteralPath $archive -DestinationPath "$dual\tools"
[IO.File]::Copy("$dual\tools\进入macos.exe", "$pair\Installer\进入macos.exe", $false)
$mode = Join-Path $pair 'Installer\N24MODE.TXT'
if (Test-Path -LiteralPath $mode) { throw 'Expected a new test folder.' }
& "$bin\LauncherTests.exe" "$pair\Installer" checkstage
& "$bin\Tests.exe" satapins $pair
& "$bin\Tests.exe" satamap $pair
python -B .\tests\sata_vm.py $pair $qemu build
```

3. 确认单盘截图正常，双盘测试时使用同一份测试样本。已有相同样本时可从这里开始。

```powershell
python -B .\tests\dual_disk.py $pair $qemu $zigExe
```

脚本仅启动 Q35、TCG、无网卡、隐藏窗口的虚拟机。每次都创建新的 `dual-*` 测试目录，保留每一轮截图、两次读写计数、错误日志和最终 `counts.json`。取样目标是 OpenCore 选单，避免放任它继续执行系统安装。截图用本项目的 PNG 编码器逐份与人工看过的参考文件比对。若固件、分辨率、首选项或速度不同，请检查实际截图。第一层和第二层分别倒计时，第二层倒计时过期会改变画面。不要将超时或空白画面视为通过。

本轮使用的文件摘要可用于识别复测环境。

| 文件 | SHA-256 |
| --- | --- |
| qemu-system-x86_64.exe | `c685be563d0e139596a8aa9ddb6be7236e205ab104b89a69a7798d1b319d11bc` |
| share/edk2-x86_64-code.fd | `3c50ff1f61152d1d859c091714b2eb491fcaba53aefdb6449714de12cc31dfae` |
| share/edk2-i386-vars.fd | `5d2ac383371b408398accee7ec27c8c09ea5b74a0de0ceea6513388b15be5d1e` |

请勿上传模拟盘、身份字段、安装文件、变量存储或未经脱敏的报告。测试中的两次启动选择通过虚拟机引导优先级模拟。Windows 端的真实 BootNext、主板 F12 行为和 macOS 重启均不在此验证范围。
