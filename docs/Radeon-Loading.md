# RX 6500 XT 的加载顺序与实机判断

**1.9.0 实卡验收**　X、U、Z 使用 N24Radeon 1.2.0。B 使用 [HackbookRadeon 0.2.2](https://github.com/aalmamunsikder/hackbook-radeon/releases/tag/v0.2.2)。两条路径独立，对照时用相同接口、显示器和 BIOS 设置。硬件是否正常工作仍须实机验证。

| 环节 | 本版处理 | 判断方法 |
| --- | --- | --- |
| AMD 图形库 | 检查 GC 10.3.5、SDMA 5.2.5 和一套着色器资源，独立保存 Navi 24 初始值。 | 完整系统检查图形库、图形加速器与帧缓冲。恢复环境可能仅提供帧缓冲。 |
| 显示 | 对照 [Linux DCN 3.0.3](https://github.com/torvalds/linux/blob/master/drivers/gpu/drm/amd/display/dc/resource/dcn303/dcn303_resource.c) 保留两路 PLL 和独立 DP 源，停用另外三路构造。调整 DPP、OTG、DSC 数量。 | 先单屏直连 HDMI，再分别冷启动试 DP。记录进入桌面、分辨率切换及唤醒情况。 |
| 时序 | 参照 [DCN 3.0.3 的带宽模型](https://github.com/torvalds/linux/blob/master/drivers/gpu/drm/amd/display/dc/dml/dcn303/dcn303_fpu.c) 调整自刷新退出和进入退出的默认值为 35.5 与 40 微秒。保留板卡数据覆盖路径。 | 各做一次长时间空闲、显示器休眠和系统睡眠测试。 |
| 桌面检查 | 按 G 或在完整体检中检查计算、离屏绘制、显存往返和可见窗口。 | 每一步都在独立进程中重新确认唯一的 743F GPU、有效输出和虚拟化提示。前一项不通过就不进入下一项。 |

`N24Verified` 是本版已核对的组件位标记，完整系统期望 7，只有显示组件的恢复样本为 4。`N24Regions` 是本批次记录的范围计数。在 24H350 样本中，图形库 26 处、加速器 3 处、显示 19 处，合计 48 处。`N24FirmwareCopies` 是同一轮加载中已响应的四类固件请求的位图，摘要显示其中置位的数量。复制成功不会被算作固件执行成功。它们和驱动是否加载都不能代替 Metal 实测。VCN 视频硬解、持续帧率及多屏稳定性须另行判断。

三个组件的变更记录使用相互独立的固定空间，分别容纳 32、4、24 项。同一组件重入时保留先到的请求。刷新图形库时同时清除旧交接记录，迟到的回调不计入新一轮。显示组件的六个位置在一次遍历中识别，每个位置仍需全模式匹配且只能出现一次。主机夹具另跑六次独立查找逐址对照。

本版在两份本机样本副本上完成 192 + 16 组加载顺序模拟，核对最终字节与 15 项状态。另有 58 组修改过的输入或错误状态被拒绝。仅验证了离线路径。后文保留 [v1.6.0 上游驱动的测试](https://github.com/qlys123/Navi24-TwinBoot/releases/tag/v1.6.0)，两套计数独立。

## 实机怎样判断

[HackbookRadeon 0.2.2 上游说明](https://github.com/aalmamunsikder/hackbook-radeon/releases/tag/v0.2.2)列出 6500 XT 及 Sequoia 15.8.5，也明确提醒当时尚未收到真卡运行反馈。PCI 编号 `1002:743F` 还可见于其他型号。日志中的 `RX 6400 family` 是芯片家族名称。判断实际卡型时核对显卡实物、Windows 报告和 4 GB 显存。

| 观察 | 可以确认 | 还需要检查 |
| --- | --- | --- |
| 第一层菜单、OpenCore 有画面 | 固件可以显示引导画面 | 恢复环境能否亮屏、能否识别键鼠和目标盘 |
| 在恢复环境看到 Apple 安装器 | 安装环境可以显示 | 是否安装完成并进入 MacLab 桌面 |
| 设备助手按 Z 显示扩展已加载 | 系统报告扩展和版本 | 设备服务是否匹配 743F、三个图形组件状态、显示器是否直接连到独显 |
| 桌面体检的快速报告显示三个组件就绪 | 设备服务报告库、图形和显示组件都已准备 | 本次是否有真实的 Metal 计算与绘制回读 |
| 完整体检通过 8 轮计算、4 帧离屏绘制、双队列显存回读和 8 帧呈现 | 本次计算结果、921,600 个离屏像素、48 MiB 数据、1,179,648 个窗口像素和呈现时间均经核对 | 冷启动、日常应用、长时间输出、重启、待机与唤醒。需要另测音频和视频 |

双队列显存测试使用 [私有显存](https://developer.apple.com/documentation/metal/copying-data-to-a-private-resource) 和[受管资源同步](https://developer.apple.com/documentation/metal/synchronizing-a-managed-resource-in-macos)，苹果的接口没有保证具体使用哪一个物理引擎。窗口测试仅回读自身的绘制目标。每一帧同时检查可见性、非镜像活动显示、GPU 归属、递增的 drawableID 和非零[呈现时间](https://developer.apple.com/documentation/metal/mtldrawable/presentedtime)。没有截图。请目视确认八根色条逐根亮起。窗口被遮挡也可能导致检测失败。

**操作顺序**　先备份系统和恢复密钥，单屏、网线、有线键鼠。用 B 进入试验驱动。黑屏时关机后以 F12 回到固件，A 可作为基础显示对照，G 或 V 请求 1080p 引导。A 能进桌面时也要单独核对 B。E 同时切换回上游显卡匹配表和旧版有线扩展，因此单凭 E 无法判断哪项改变起作用。异常时仍可用 F12 直接回到原 Windows。详见[中文指南](Guide.txt)。

进入 macOS 桌面后，可用桌面“体检”回车快速检查。先保存工作，再选 3 做包含 Metal 的完整检查。若先后测试 HDMI 和 DP，每次仅接一台显示器，记录单次的直连接口。记录保存在本机，分享前检查敏感内容。不要上传 EFI、机器身份、完整系统报告或 Apple 文件。

## 离线验证覆盖了什么

测试工具把通过摘要核验的系统内核集合当作普通数据，执行上游源码的模拟回调。没有运行 Apple 内核代码，没有对真实驱动、显卡固件、启动项或物理盘写入。驱动的服务注册、PCI 描述和路由请求由测试替身提供。只比较串行回调，不覆盖并发竞争、真实电源状态或输出时序。

| 数据样本 | 此次覆盖的组件 | 顺序 | 组合数 |
| --- | --- | ---: | ---: |
| Sequoia 15.8.5，24H350 | 图形库、图形驱动、显示驱动、机型策略 | 24 | 192 |
| 恢复环境 15.6.1，24G90 | 显示驱动、机型策略 | 2 | 16 |

每个顺序分别测试模拟修订字节 00、C1、C7、FF 和两种设备服务出现时机。修订字节是输入样本，不表示实际流通的板卡版本。每轮恢复同一个缓冲区和模拟状态，在同一地址比较结果，防止把地址变化误判为内容变化。比较使用同一环境和修订号的首轮为基准，只能说明一致性。原有 17 项回归继续独立检查正反顺序、缺项、混合显卡、无设备、厂商不符及全部 256 个修订字节的匹配。

**两类状态要分开看。** 本次完整系统样本的库、图形和显示都报告就绪，机型策略无需变更。恢复样本的库与图形显示未载入，显示驱动报告就绪，机型策略无需变更。恢复阶段不能按完整桌面的标准推断加速。

测试脚本对 208 条结果逐条核对环境、修订号、顺序和服务时机，再把两组去重后的属性及异常样本送入发行版的两个 AWK 解析器。缺项、重复值、错误编号、多设备、未知状态和未观测到服务时不能据此得出三个组件就绪。所有样本均为快速检查，不能形成 Metal 测试通过记录。

## 在 Windows 复现

请使用含本页的代码版本。发行标签保留原始测试集。按 [BUILD.md 的驱动离线复现](../BUILD.md#驱动离线复现) 准备私有资料和两个测试集合，确保使用更新后的 `tests/HbrReadOnly.cpp`。使用具备相应授权的原始文件。在仓库根目录的同一 PowerShell 窗口执行以下命令。使用 64 位 Zig 0.13.0、Python 3.9 或更新版本与 Git for Windows 的 awk。模拟过程会使用约 2 GiB 内存，日志只留在本地工作目录。

```powershell
$fixture = Join-Path $work 'hbr-fixture'
$awk = Join-Path $env:ProgramFiles 'Git\usr\bin\awk.exe'
$results = Join-Path $work 'order-results'
New-Item -ItemType Directory -Path $results -ErrorAction Stop | Out-Null
Push-Location -LiteralPath $fixture
try {
    zig c++ -target x86_64-windows-gnu -std=c++17 -O1 -Itest -I. HbrReadOnly.cpp -o HbrOrders.exe
    if ($LASTEXITCODE) { throw 'HBR build' }
    foreach ($id in 'system','recovery') {
        $rows = & '.\HbrOrders.exe' $id orders
        if ($LASTEXITCODE) { throw "HBR $id" }
        [IO.File]::WriteAllLines((Join-Path $results "Matrix-$id-orders.txt"), [string[]]$rows, [Text.Encoding]::UTF8)
    }
} finally { Pop-Location }
python -B .\tests\hbr_reports.py $results $awk
if ($LASTEXITCODE) { throw 'HBR report validation' }
```

正常结果为系统 192 组、恢复环境 16 组、报告解析 15 项。包摘要、测试退出状态、回调组合或报告字段不符时应停止核对，保留原版启动配置。输入集和固件不随测试代码上传。
