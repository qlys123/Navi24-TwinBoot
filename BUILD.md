# 构建和复现

建议在非系统盘的短路径检出源码。以下示例用 PowerShell 7、Windows 10/11 x64、.NET Framework 4.8。按需替换路径。项目不需要安装 Python 才能制作镜像。请不要把本地生成的 EFI、完整安装包、测试 KC、机器标识或日志推回仓库。

## Windows 程序

在仓库根目录执行。输出目录与仓库并列。

```powershell
$work = [IO.Path]::GetFullPath((Join-Path $PWD '..\lab'))
$bin = Join-Path $work 'release'
$env:TEMP = Join-Path $work 'tmp'
$env:TMP = $env:TEMP
New-Item -ItemType Directory -Path $env:TEMP -Force | Out-Null
.\build.ps1 -Out $bin -PublicBuild -Dev
& "$bin\Tests.exe" $work safety
& "$bin\Tests.exe" (Join-Path $work 'views') render
& "$bin\Tests.exe" $work drivers
```

- 构建使用系统自带的 Framework64 v4 csc，C# 5 语法。输出 TwinBoot.exe、Collect.exe 和 进入macos.exe。-Dev 额外编译测试程序。-TestOnly 跳过主窗口 EXE。
- 公开版从官方源下载依赖。发布前必须用 -PublicBuild。缺少 data/AMD.plist 时构建脚本自动走公开版。离线工作副本有本地依赖，省略该开关可在本机打包，不得直接公开这份构建。
- drivers 从锁定 URL 获取 16 组依赖，验证存档、选定文件和依赖关系，使用同版 ocvalidate 校验配置。生成的临时配置有新身份字段，禁止分享。
- 程序资源中包括自制菜单、解包与验收工具、公开验证参数及固定分段校验值。ApplePublicModulus.txt 是检验公开签名所需的公开参数，不含私钥。数据清单和主程序包都固定 SHA-256。

## 复编驱动

公开版本在 data 目录内保留六个组件和清单。要重建这些组件或复测每个入口的内核依赖，请阅读[构建驱动与测试链接](docs/Drivers.md)。安装准备和源码编译分别使用独立的清单。脚本不会自动更新摘要。Windows 端原生回归可直接运行 `python -B .\tests\native_drivers.py $zigExe 新目录`，不要求连接任何设备。Zig 使用 0.13.0。

## 原生部分

仓库带有可直接构建主程序的自制原生组件。要从源码重新生成它们，使用 Zig 0.13.0，执行以下命令后再运行 build.ps1。macOS 工具为 x86_64，运行时解析系统框架。它不需要在目标机安装 Xcode。

```powershell
$env:ZIG_GLOBAL_CACHE_DIR = Join-Path $work 'zig-global'
$env:ZIG_LOCAL_CACHE_DIR = Join-Path $work 'zig-local'
.\build-menu.ps1 -Zig zig
.\build-assistant.ps1 -Zig zig
.\build-probe.ps1 -Zig zig
.\build-desk.ps1 -Zig zig
.\build-seals.ps1
.\build-seals.ps1 -Verify
& "$bin\Tests.exe" .\resources\app.ico icon
```

更改音频工具、桌面脚本、Player.command 或 N24Probe 后，依次重新生成设备助手和 GO / POST 清单。build.ps1 先验证 GO 和 POST。mac 目录中的脚本须用 LF 和无 BOM 的 UTF-8。桌面版把 mac/N24/N24Air.app 和 mac/N24/N24Input.app 原样放入根目录，分别将包名改为 N24Air 无线助手 1.9.app 和 N24Input 键鼠助手.app，保留可执行位。另在同一目录放入 mac/N24/Desk 中的五个文件、mac/N24/N24Probe、mac/N24/Player.command 和 docs/Desk.txt。原始介质使用父目录下相同的两个共用工具，安装前后各读一次六份摘要。

编译器时间戳和程序集 ID 可能变化。核对已发行文件应使用 Release 中配套的摘要，不能用另一轮本地构建的二进制摘要替代。

### 本地原生测试

下列程序用 Windows 的内存模拟接口或文件，不启动 EFI、macOS 或声卡。输出目录要全新。解码控制流、帧平面内容和设备选择使用可控输入。FFmpeg 测试在内存中解码项目自带的两帧静音色条，校对七组 Y/Cb/Cr。

```powershell
$native = (New-Item -ItemType Directory -Path (Join-Path $work 'checks-native')).FullName
zig cc -target x86_64-windows-gnu -std=c11 -O2 -fshort-wchar -Wall -Werror .\tests\SelectorCases.c -o "$native\SelectorCases.exe"
& "$native\SelectorCases.exe"
zig cc -std=c11 -O1 -Wall -Wextra -Werror .\tests\DeviceCases.c -o "$native\DeviceCases.exe"
& "$native\DeviceCases.exe" "$native\test.wav"
python -B .\tests\stereo_test.py "$native\test.wav"
zig cc -std=c11 -O1 -Wall -Wextra -Werror .\tests\LoopCases.c -o "$native\LoopCases.exe"
& "$native\LoopCases.exe"
zig cc -std=c11 -O1 -Wall -Wextra -Werror .\tests\BarCases.c -o "$native\BarCases.exe"
& "$native\BarCases.exe"
zig cc -std=c11 -O1 -Wall -Wextra -Werror .\tests\DeskAudioCases.c -o "$native\DeskAudioCases.exe"
& "$native\DeskAudioCases.exe"
python -B .\tests\video_reference.py ffmpeg
```

可选运行 `python -B .\tests\verify_player.py 7z.exe 完整的原版Intel镜像路径`。该脚本通过 7-Zip 的标准输出检查签名版 VLC 3.0.24 的固定镜像摘要、格式与选项，未运行播放器。签名信任与系统准入仍须在目标 macOS 判断。

## 启动器

```powershell
.\build-launcher.ps1 -Out $bin -Pack
```

- 首次打包在空输出位置生成 Navi24-Runtime-1.9.0.zip，只收录三份公开 EXE 和 docs/Guide.txt。为防覆盖，目标压缩包必须尚不存在。
- 为现有 Release 重建启动器时，请把正式运行包原件放进 $bin，或传入 -Runtime 加绝对路径。下面从公开 Release 读取该包的数值资产 ID，并与 GitHub 返回的大小和 SHA-256 核对。

```powershell
$release = Invoke-RestMethod 'https://api.github.com/repos/qlys123/Navi24-TwinBoot/releases/tags/v1.9.0'
$asset = $release.assets | Where-Object name -eq 'Navi24-Runtime-1.9.0.zip'
$archive = Join-Path $bin $asset.name
if ((Get-Item -LiteralPath $archive).Length -ne $asset.size) { throw 'size' }
if (('sha256:' + (Get-FileHash -LiteralPath $archive).Hash.ToLowerInvariant()) -ne $asset.digest) { throw 'digest' }
.\build-launcher.ps1 -Out $bin -Runtime $archive -AssetId $asset.id -Test
& "$bin\LauncherTests.exe" (Join-Path $work 'check') install
& "$bin\LauncherTests.exe" $work negative
```

本地重新打包的版本若与正式原件不同，仅用于本地测试。在单独的目录内使用自己的包和 -Test 测试程序，勿声称与正式包一致。准备新 Release 时，先固定新版本并上传公开运行包草稿，再把草稿中实际分配的资产 ID 交给 build-launcher.ps1。不要向程序传递 GitHub 令牌。将 LauncherTests.exe 单独放在无同名 ZIP 的空目录，在全新工作目录执行 install，能测试匿名联网下载、解包和回读。该测试不会执行解包得到的程序。

## 独立的绘制验证和网络诊断

Windows 下可以在没有显卡的主机上重跑数据与故障对照。请令 `$zig` 指向 Zig 0.13.0，`$test` 指向一个新的测试目录。以下程序只使用主机内存和模拟设备。驱动源码与内核副本的附加测试见 [Drivers.md](docs/Drivers.md)。

```powershell
python -B .\tests\native_drivers.py $zig (Join-Path $test 'native')
python -B .\tests\actions\run.py $zig (Join-Path $test 'actions')
python -B .\tests\metal_reference.py
python -B .\tests\transfer_reference.py
python -B .\tests\present_reference.py
```

显存和呈现参考值分别为 `005ffff854e00000` 与 `6f4c1fde8a4d3968`。实机使用 `N24Probe transfer` 与 `N24Probe present` 需要 GUI 会话与唯一的 743F 实卡，建议运行完整体检并保留分阶段结果。请勿用 CPU 生成的数据代替硬件记录。

```powershell
python -B .\tests\draw_reference.py "$work\pixels.bin"
zig cc -std=c11 -Wall -Wextra -Werror -O2 .\tests\DrawCases.c -o "$work\DrawCases.exe"
& "$work\DrawCases.exe" "$work\pixels.bin"
```

请在空目录运行。Python 独立生成四帧 RGBA8 像素，C 读取原件并对边角、行末、首尾像素做 1,280 次单比特错误测试。这部分只验证比较器。Metal 着色器由目标机在运行时编译。实机检查须使用普通用户在 x86_64 Sequoia 桌面运行，保存工作后选设备助手 G 或体检 3。不要把 CPU 参考值写成 GPU 实测。

`LauncherTests.exe 新目录 ranges` 包含长断线、重取会话的并发和取消测试，无联网。另行选择 `getrecovery` 会从 Apple 获取一份约 889 MB 的固定恢复镜像，按签名清单与整文件摘要验证。若要复核新旧安装资料的只读支持，向 `checkstage` 提供 1.1 至 1.9 相应版本的测试安装区根目录，保持原版脚本及匹配的切换程序。

历史版本测试使用独立的文件夹。每个 s11x11 到 s19x19 子目录分别放同版脚本及其待测切换程序，左边的数字代表脚本版本，右边代表切换工具版本。放入对应的 N24MENU.TXT、N24MODE.TXT、Probe.sha 和 App.sha。将根目录作为第一个参数，`versions` 作为第二个参数传给 LauncherTests.exe。测试只验证内容，不启动切换程序。

## 1.9.0 启动器复测

启动器内只放版本锁、Apple 文件公开校验信息、脚本索引、菜单和界面。制作时从运行包读取切换程序的摘要，直接从 mac 目录生成当前脚本索引。旧版脚本摘要来自 data/Stage11.tsv 至 data/Stage16.tsv。发布程序内没有制作机的硬件报告或生成的机器身份。

以下示例假定本地运行包就在 LauncherTests.exe 旁边。使用较短的非系统盘路径，每次选一个新的测试目录。gates 使用普通文件与合成设备，localstatus 仅输出本机检查项计数。sources 会匿名获取并验证组件，probeapple 接收两个 Apple 来源的片段。checkpack 接受完整 N24Offline 目录，stagesample 接受包含原版运行包和 N24Offline 的上一级目录。

```powershell
$case = (New-Item -ItemType Directory -Path (Join-Path $work 'case14')).FullName
& "$bin\LauncherTests.exe" $case gates
& "$bin\LauncherTests.exe" $case hardware
& "$bin\LauncherTests.exe" $case contract
& "$bin\LauncherTests.exe" $case classinfo
& "$bin\LauncherTests.exe" $case ranges
& "$bin\LauncherTests.exe" $case localstatus
& "$bin\LauncherTests.exe" $case sources
& "$bin\LauncherTests.exe" $case probeapple
$offline = Join-Path $work 'N24Offline'
& "$bin\LauncherTests.exe" $offline checkpack
& "$bin\Tests.exe" $offline usbpack
& "$bin\Tests.exe" boardmatrix $case (Join-Path $offline 'Components')
& "$bin\Tests.exe" sataoffline $case $offline
$fixture = (Get-ChildItem -LiteralPath $case -Directory -Filter 'Twin-*').FullName
Expand-Archive -LiteralPath $archive -DestinationPath "$case\release-tools"
Copy-Item -LiteralPath "$case\release-tools\进入macos.exe" -Destination "$fixture\Installer"
& "$bin\LauncherTests.exe" "$fixture\Installer" checkstage
```

- checkstage 只核对普通文件模拟的已完成安装区。切换工具须取自本次运行包。工具本身不会启动。真实部署由启动器把它放在 NAVI24 根目录。
- 测试封装和续传时，使用新目录，提供 input/N24Offline 及 input/Navi24-Runtime-1.9.0.zip，运行 `LauncherTests.exe 测试目录 makepack`。output 下的文件可用于 stagesample。autokit 以测试程序所在位置为来源，可能下载整个安装器。
- 用 Git Bash 执行 `bash tests/diagnostic_fixture.sh 全新空目录`，用 POSIX 绝对路径。夹具只在自己的副本内替换系统命令，生成模拟桌面入口和五份本地报告，最后确认改动摘要会阻止启动。此测试不会运行原生程序。实机报告需要另行保存，不应提交到仓库。
- 另给 devices_fixture.sh、player_fixture.sh、profile_fixture.sh 各一个新空目录。构造模拟的显示、声道、睡眠与唤醒、蓝牙开关和连接数、iPhone USB、下载、校验和播放结果，不调用真实播放器或网络。
- `hardware` 使用模拟 USB 根集线器。单独可选的 `usbhost` 查询本机控制器和端口，日志只输出计数。板载蓝牙位置、前置面板接线和 USB-C 转向能力仍须实测。`boardmatrix` 用临时生成的一套身份和本地组件目录，调用 ocvalidate 校验 164 份组合，检查 22 个篡改样本。
- `contract` 使用 124 个模拟类定义和参数案例。`classinfo` 只检查本机存储类的元数据，不枚举磁盘实例或执行存储方法。切换条件的测试在 `safety` 中使用模拟 UEFI 数据。不要对真实设备运行分区入口或切换程序来做回归。
- Git Bash 运行 `bash tests/desk_fixture.sh 全新空目录`。目录名使用绝对 POSIX 路径。检查两个安装布局，全程用替身模拟配对、核心音频、显示器、软解、联网、系统设置和唤醒。不会使用系统声卡。
- `bash tests/recovery_fixture.sh 全新空目录` 检查 GO 参数转发、只读模式及中断顺序，仅使用临时目录和模拟命令。此测试中重建的清单仅用于模拟，正式入口的依赖摘要由下一项另行检查。
- `bash tests/assemble_fixture.sh 全新空目录` 使用小文件检查 3 个进度边界、损坏回退、完整文件复用、目录冲突、改动 GO 和 POST 的依赖。第二个可选参数为配套测试资料的 N24FULL 普通目录，用于验证真实四段与 8 GB 续合并，需要另约 24 GB 空间。Git Bash 的普通副本不验证 APFS 写时复制。
- 只有在正式运行包对应同一份源码时才组合使用启动器和核心工具。对于已发行版本，checkstage 示例中的切换文件应从该 ZIP 中提取。

## 直装模式的文件测试

运行下面的测试不需要管理员权限。分区提供程序只进入启动器及对应的测试构建，主程序和两个辅助 EXE 不包含 SataStorage。测试中的分区动作由 SataCases.Memory 模拟，真实磁盘的测试名 inventory 只读类定义、系统卷与设备关联。请勿用真实设备路径替代测试目录。

```powershell
& "$bin\LauncherTests.exe" (Join-Path $work 'launcher.png') render
& "$bin\LauncherTests.exe" (Join-Path $work 'communication') probe
& "$bin\LauncherTests.exe" $work inventory
& "$bin\Tests.exe" satacases
$apple = Join-Path $work 'Apple-24H350'
& "$bin\Tests.exe" pieces $work $apple
& "$bin\Tests.exe" satamedia $work $apple (Join-Path $work 'Components')
$pair = (Get-ChildItem -LiteralPath $work -Directory -Filter 'Twin-*' | Sort-Object LastWriteTime | Select-Object -Last 1).FullName
& "$bin\Tests.exe" satapins $pair
& "$bin\Tests.exe" satamap $pair
```

- satamedia 使用上一步 drivers 的本地缓存和三份 Apple 原件，模拟硬件扫描和供给数据块。sataoffline 接受工作目录及配套 N24Offline 目录，使用正式离线读取路径。两者都只创建普通文件。清单意外中断测试只会在新生成的模拟目录内更名。 将 sataoffline 换为 satamapped 并使用新目录，可生成带一组完整模拟端口的样本。两种入口都会用进程内 WebRequest 拦截器拒绝驱动和 Apple 下载请求。
- satapins 回读引导目录，在内存里逐项改动非动态摘要，验证发行版内置限制。satamap 生成包含虚拟分区布局和文件偏移的 SataTest.map。镜像测试消耗额外约 16 GiB。多项完整测试同时保留时请分别计算空间。
- 在具有配套空白固件变量模板的 QEMU Windows x64 上，执行 `python -B .\tests\sata_vm.py $pair QEMU目录 build`。脚本构建约 1 TB 逻辑容量的独立 QCOW2、回读所有介质数据、使用断网的 Q35 SATA 快照启动。省略制作缓存和临时资料。media_seals.py 从镜像内的文件复核 GO、POST、设备助手、Mach-O 架构、分段与内置网卡路径。最后一个参数替换成 a、b、r、t、w、f、s、m、c、l、k、h、v、g、e、d、p、n、j、y、i、o、q、u、x、z、ret，可复核不同菜单路径。没有在虚拟机里安装系统。
- 用 Bash 运行 `tests/sata_fixture.sh`，参数为上述测试目录内 Installer 的 POSIX 绝对路径和一个全新的空测试目录。脚本替换所有 diskutil 调用，只把重试凭据和模拟用户目录写进第二个目录。另用一个空目录作为 `tests/profile_fixture.sh` 的参数，验证26 个偏好与旧版菜单。二者均不将路径传递给物理设备。
- 固件菜单仅允许读同一设备路径上位置、长度、分区标识和本地凭据匹配的安装资料分区。要复现 S 偏好，在一份未建图的模拟 Installer 里以纯 ASCII 创建 N24MODE.TXT，内容为 N24MODE=S 加一个 LF。重新生成 satamap 和隔离镜像。截图应显示 Default S。使用新的独立目录，不修改已有设备。

## 仅使用文件的镜像测试

使用有权使用的原始 Apple 文件，放在 $apple 所指定的普通本地目录中。需要 Python 3.11 以上运行独立审计。测试不需要物理 U 盘，不调用启动切换器。

```powershell
$apple = Join-Path $work 'Apple-24H350'
& "$bin\Tests.exe" $work safety $apple
& "$bin\Tests.exe" $work image $apple 2
$image = Get-ChildItem -LiteralPath $work -Recurse -File -Filter 'Navi24-Sequoia-24H350.img' | Sort-Object LastWriteTime | Select-Object -Last 1
python -B .\tests\verify_image.py $image.FullName
$index = (Get-FileHash -LiteralPath (Join-Path $image.DirectoryName 'Media.tsv')).Hash.ToLowerInvariant()
& "$bin\Tests.exe" $work media $image.DirectoryName $index
```

- 模式 2 使用 BaseSystem.dmg、BaseSystem.chunklist 和 InstallAssistant.pkg。模式 1 只需前两个文件。模式 0 只建引导。正式程序含本地解包助手，tests/prepare_cpio.py 是独立参考实现。 将 $apple 指向配套 N24Offline 下的 Apple-24H350，可同时复用相邻 Components 并阻止下载。
- media 在测试工作目录新建普通子目录并复制、回读全部文件，需要额外约 16 GiB 空间。它不会查找物理写入目标。发行程序只信任编译时固定的本地成品清单，不接收命令行外部清单覆盖。
- 隔离引导测试需要 QEMU Windows x64、share/edk2-x86_64-code.fd 和 share/edk2-i386-vars.fd。测试会复制变量模板到独立目录。使用版本匹配的固件，勿使用真实硬盘路径。调用 python -B .\tests\qemu_menu.py QEMU目录 镜像路径 新输出目录 b，分别把 b 换为 a、r、w、t、f、s、m、c、l、k、h、v、g、e、d、p、n、j、y、i、o、q、u、x、z、ret。检查 menu.png 和 picker.png。该测试只到固件菜单与 OpenCore 选择器，不尝试安装。不同宿主机速度可能需要调整截图时机。

## 驱动离线复现

本节完成后可继续[显卡加载顺序与报告测试](docs/Radeon-Loading.md#在-windows-复现)。该测试只使用本节的两个已核实样本和模拟数据。

对照实验采用测试夹具。所有临时文件均必须私下保存。HBR 测试仅验证选定驱动源码与固定系统集合的匹配情况，系统服务被模拟，不运行 Apple 内核代码。

```powershell
$env:N24_LAB = Join-Path $work 'private-inputs'
& "$bin\Tests.exe" $work kit $env:N24_LAB
python -B .\tests\fetch_test_sources.py
python -B .\tests\verify_radio.py
python -B .\tests\metal_reference.py
$kc = Join-Path $work 'collections'
python -B .\tests\extractkc.py (Join-Path $apple 'InstallAssistant.pkg') $kc
7z e -aos "-o$kc" (Join-Path $apple 'BaseSystem.dmg') 'macOS Base System\System\Library\KernelCollections\BaseSystemKernelExtensions.kc' 'macOS Base System\System\Library\KernelCollections\BootKernelExtensions.kc'
python -B .\tests\inspect_storage.py $kc
python -B .\tests\driver_contract.py
python -B .\tests\check_kc_symbols.py $kc --recovery
$fixture = Join-Path $work 'hbr-fixture'
python -B .\tests\prepare_hbr.py $fixture "$kc\BaseSystemKernelExtensions.kc" "$kc\OS-SystemKernelExtensions.kc"
Push-Location $fixture
try {
    zig c++ -target x86_64-windows-gnu -std=c++17 -O1 -Itest -I. HbrReadOnly.cpp -o HbrTest.exe
    foreach ($platform in @('system','recovery')) {
        foreach ($caseName in @('positive','reverse','missing','unknown','mixed','absent','different-vendor','revisions')) {
            .\HbrTest.exe $platform $caseName
            if ($LASTEXITCODE) {throw "HBR $platform $caseName"}
        }
    }
    .\HbrTest.exe system route
} finally { Pop-Location }
```

使用空白目录。kit 导出已验证的 kext 供测试，其目录不能已有同名文件。fetch_test_sources.py 只在本机保存指定源码存档，校验版本与摘要。测试脚本需要启用 Python 的常规断言，不使用 -O。7z 仅用于离线研究，不是制盘依赖。示例命令逐项运行，失败请停下检查，不要跳过摘要错误。 为适配 Windows 测试环境中的 size_t，prepare_hbr.py 只替换模拟日志的一处格式占位符，不改发行版的扩展文件。

用 Bash 运行 tests/report_fixture.sh 可检查摘要判定。调用 bash tests/guard_fixture.sh 空白目录 非空目录 检查模拟 SATA 属性。两个路径均应传入 POSIX 绝对路径。检查不会运行 diskutil。tests/video_sample.py 接受 FFmpeg 可执行文件路径，生成本项目的合成色条测试头文件。
