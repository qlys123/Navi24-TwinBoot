#!/bin/bash
# Pure synthetic transcripts. No diskutil, hardware, network or GPU access.
set -eu
cd "$(dirname "$0")"
count=0
expect() {
    summary=$(printf '%s\n' "$1" | awk -f ../mac/N24/Summary.awk)
    printf '%s\n' "$summary" | grep -Fq "$2" || { echo "Missing $2";echo "$summary";exit 1; }
    count=$((count+1))
}
change(){ printf '%s\n' "$buf" | sed "$1"; }
buf='CheckMode=full
HypervisorIndicator=none_detected CPUID=0 sysctl=0
MetalDeviceCount=1
MetalGPU 0 Synthetic PCI=1002:743f SUBSYS=00000000 REV=00
Display=1920x1080 active_target_gpu=yes
MetalChecked=8388608 mismatches=0 checksum=0040009472239a00
MetalCompute=PASS_1002_743F_WITH_ACTIVE_DISPLAY
ProbeExit_metal=0
Codec=H264 advertisedHardwareDecode=1. A flag alone is insufficient.
H264 HW_REQUIRED result=PASS status=0 callback=1 callback_status=0 ycbcr7=1 VideoToolboxHardware=1
H264 SOFTWARE_REQUEST result=PASS status=0 callback=1 callback_status=0 ycbcr7=1 VideoToolboxHardware=0
VideoSummary=HW_CONFIRMED SW_CONFIRMED
ProbeExit_h264=0
Codec=HEVC advertisedHardwareDecode=0. A flag alone is insufficient.
HEVC HW_REQUIRED result=NO_PROOF status=-1 callback=0 callback_status=0 ycbcr7=0 VideoToolboxHardware=-1
HEVC SOFTWARE_REQUEST result=PASS status=0 callback=1 callback_status=0 ycbcr7=1 VideoToolboxHardware=0
VideoSummary=HW_UNCONFIRMED SW_CONFIRMED
ProbeExit_hevc=31'
expect "$buf" '8 轮计算通过'
expect "$buf" 'H.264    已验证合成样本硬解    /    已验证样本软解'
expect "$buf" 'HEVC     未证实硬解    /    已验证样本软解'
expect "$buf
HypervisorIndicator=present CPUID=1 sysctl=1" '虚拟化迹象'
for v in 's/0040009472239a00/0000000000000000/' 's/active_target_gpu=yes/active_target_gpu=no/' 's/1002:743f/1002:ffff/' 's/1920x1080/0x0/' '/^MetalGPU /d' 's/ProbeExit_metal=0/ProbeExit_metal=11/'; do
    expect "$(change "$v")" '缺少计算'
done
for l in 'ProbeExit_metal=1' 'MetalDeviceCount=2' 'MetalGPU 1 unknown' 'MetalChecked=0' 'MetalCompute=unexpected' 'HypervisorIndicator=unknown'; do
    expect "$buf
$l" '缺少计算'
done
for v in 's/ycbcr7=1/luma7=1/' 's/ycbcr7=1/ycbcr7=0/' 's/VideoToolboxHardware=1/VideoToolboxHardware=0/' '/^ProbeExit_h264/d' 's/ProbeExit_h264=0/ProbeExit_h264=31/' '/^VideoSummary=/d' 's/^H264 HW_REQUIRED/HEVC HW_REQUIRED/' 's/confirmed/unknown/;s/HW_CONFIRMED/HW_UNCONFIRMED/'; do
    expect "$(change "$v")" 'H.264    未证实硬解'
done
expect "$buf
ProbeExit_h264=0" 'H.264    未证实硬解'
expect "$(change 's/ProbeExit_hevc=31/ProbeExit_hevc=32/')" 'HEVC     未证实硬解    /    未证实软解'
expect 'MetalCompute=PASS_1002_743F_WITH_ACTIVE_DISPLAY' '缺少计算'
expect 'IO NVMe controllers=1' '存储警告'
expect '870_EVO_pattern=seen PM9A1_pattern=seen' '存储警告'
expect 'com.apple.iokit.IONVMeFamily (1)' '存储警告'
expect 'CheckMode=quick' '快速体检跳过解码'
expect 'CheckMode=video' '本次未运行计算'
expect 'MetalCompute=NO_DEVICE' '没有列出 Metal 设备'
expect 'MetalCompute=NO_UNIQUE_743F' '未能关联唯一'
expect 'MetalCompute=CORRECT_BUT_INSUFFICIENT_PHYSICAL_DISPLAY_EVIDENCE' '计算完成'
expect 'MetalError=GPU_fault_or_timeout' '初始化失败'
expect 'org.test.HackbookRadeon (1)' '未确认设备服务'
expect 'HBRService=present' '观察到实验驱动服务'
expect 'com.test.HackbookRadeon (1)
com.test.WhateverGreen (1)' '两套显卡扩展'
network='Wi-Fi en9
Ethernet en10
en10: inactive
en9: active'
expect "$network" '有线     有接口，链路未激活'
expect "$network" '无线     观察到活动链路'
expect "$network
en9: inactive" '状态不明确'
expect "$network
Ethernet en9" '无线     有接口，链路状态不明确'
expect 'PhoneUSB en8
en8: active' '手机USB  观察到活动链路'
expect 'PhoneUSB en8
en8: inactive' '手机USB  接口未激活'
expect 'PhoneUSB en8
Wi-Fi en8
en8: active' '手机USB  有接口，链路状态不明确'
expect 'org.test.AirportRTW (1)' '扩展已加载，未确认原生接口'
expect 'USB 0BDA:D922
BTState=on' '系统报告蓝牙已开启'
expect 'USB 13D3:3616
BTState=off' '系统报告蓝牙已关闭'
expect 'USB 0489:E130
BTState=on
BTState=off' '控制器状态未确认'
expect 'USB 0BDA:D922
USB 0BDA:D923' '多个候选设备'
expect 'USB 0BDA:9999
BTState=on' '未观察到匹配 USB ID'
expect 'AudioEngines=1' '检测到音频引擎'
expect 'ignored test NETWORK_LABEL_FAKE' '未确认音频引擎'
if printf '%s\n' "$summary" | grep -q 'NETWORK_LABEL_FAKE';then exit 3;fi
stages='HBRService=present
HBRTarget=743F
HBRLibrary=ready
HBRDisplay=ready
HBRGraphics=ready
HBRPolicy=unchanged'
expect "$stages" '743F 三个组件就绪'
expect "$stages
HBRGraphics=waiting" '记录有冲突'
expect "$buf
HBRTarget=other" '缺少计算'
expect "HBRService=present
HBRLibrary=waiting
HBRGraphics=other" '库 未载入    图形 异常或未知状态'
expect 'HBRService=multiple' '记录有冲突'
expect "$stages
HBRTarget=743F" '记录有冲突'
evidence='Draw.HypervisorIndicator=none_detected CPUID=0 sysctl=0
Draw.MetalDeviceCount=1
Draw.MetalGPU 0 Synthetic PCI=1002:743f SUBSYS=00000000 REV=00
Draw.Display=1920x1080 active_target_gpu=yes
Draw.RenderChecked=921600 frames=4 pixels=640x360 rgba8=1 mismatches=0 checksum=af177b2b8e726400
Draw.RenderResult=PASS_1002_743F_WITH_ACTIVE_DISPLAY
Draw.ProbeExit_draw=0'
expect "$buf
$evidence" "921600 个像素回读通过"
expect "$buf" "未取得完整绘制证明"
for v in 's/921600/921599/' 's/af177/af187/' 's/frames=4/frames=5/' 's/yes/no/' 's/743f/73df/' 's/none_detected/present/' 's/CPUID=0/CPUID=1/' 's/mismatches=0/mismatches=1/' 's/ProbeExit_draw=0/ProbeExit_draw=142/' 's/MetalDeviceCount=1/MetalDeviceCount=2/' 's/RenderResult=PASS/RenderResult=UNKNOWN/' '/MetalGPU/d' '/^Draw.Hypervisor/d' '/ProbeExit_draw/d' '/RenderChecked/d' '/RenderResult/d' ;do
    expect "$buf
$(printf '%s\n' "$evidence" | sed "$v")" "未取得完整绘制证明"
done
for v in "$evidence" 'Draw.RenderMismatch=frame1' 'Draw.RenderError=allocation' 'Draw.ProbeExit_draw=1' 'Draw.RenderChecked=0' 'Draw.MetalGPU 0 PCI=1111:2222';do
    expect "$buf
$evidence
$v" "未取得完整绘制证明"
done
expect "$(change 's/MetalCompute=PASS/MetalCompute=FAIL/')
$evidence" '跳过绘制验收'
transfer='Transfer.HypervisorIndicator=none_detected CPUID=0 sysctl=0
Transfer.MetalDeviceCount=1
Transfer.MetalGPU 0 Synthetic PCI=1002:743f SUBSYS=00000000 REV=00
Transfer.Display=1920x1080 active_target_gpu=yes
Transfer.TransferChecked=50331648 queues=2 rounds=6 private=1 guards=ok mismatches=0 checksum=005ffff854e00000
Transfer.TransferResult=PASS_1002_743F_WITH_ACTIVE_DISPLAY
Transfer.ProbeExit_transfer=0'
base="$buf
$evidence"
expect "$base
$transfer" '48 MiB 回读和边界检查通过'
for v in 's/50331648/50331647/' 's/54e0/55e0/' 's/queues=2/queues=1/' 's/rounds=6/rounds=1/' 's/private=1/private=0/' 's/guards=ok/guards=bad/' 's/yes/no/' 's/743f/73df/' 's/none_detected/present/' 's/CPUID=0/CPUID=1/' 's/mismatches=0/mismatches=1/' 's/transfer=0/transfer=142/' 's/MetalDeviceCount=1/MetalDeviceCount=2/' 's/Result=PASS/Result=UNKNOWN/' '/MetalGPU/d' '/^Transfer.Hypervisor/d' '/ProbeExit_transfer/d' '/TransferChecked/d' '/TransferResult/d'; do
    expect "$base
$(printf '%s\n' "$transfer" | sed "$v")" "未取得完整显存传输证明"
done
for v in "$transfer" 'Transfer.TransferMismatch=phase1' 'Transfer.TransferError=allocation' 'Transfer.ProbeExit_transfer=1' 'Transfer.TransferChecked=0' 'Transfer.MetalGPU 0 PCI=1111:2222';do
    expect "$base
$transfer
$v" "未取得完整显存传输证明"
done
present='Present.
Present.--- present ---
Present.HypervisorIndicator=none_detected CPUID=0 sysctl=0
Present.MetalDeviceCount=1
Present.MetalGPU 0 Synthetic PCI=1002:743f SUBSYS=00000000 REV=00
Present.Display=1920x1080 active_target_gpu=yes
Present.PresentChecked=1179648 frames=8 pixels=512x288 bgra8=1 timestamps=8 skipped=0 checksum=6f4c1fde8a4d3968
Present.PresentResult=PASS_1002_743F_ONSCREEN
Present.ProbeExit_present=0'
staged="$base
$transfer"
expect "$staged
$present" '8 帧屏幕呈现时间及像素回读通过'
for v in 's/1179648/1179647/' 's/6f4c/6f4d/' 's/frames=8/frames=7/' 's/timestamps=8/timestamps=0/' 's/skipped=0/skipped=1/' 's/bgra8=1/bgra8=0/' 's/yes/no/' 's/743f/73df/' 's/none_detected/present/' 's/CPUID=0/CPUID=1/' 's/present=0/present=142/' 's/MetalDeviceCount=1/MetalDeviceCount=2/' 's/Result=PASS/Result=UNKNOWN/' '/MetalGPU/d' '/^Present.Hypervisor/d' '/ProbeExit_present/d' '/PresentChecked/d' '/PresentResult/d';do
    expect "$staged
$(printf '%s\n' "$present" | sed "$v")" '未取得完整呈现证明'
done
for v in "$present" 'Present.--- transfer ---' 'Present.extra' 'Present.PresentError=lost' 'Present.ProbeExit_present=1' 'Present.PresentChecked=0' 'Present.MetalGPU 0 PCI=1234:5678';do
    expect "$staged
$present
$v" '未取得完整呈现证明'
done
expect "$base
$present" '未取得完整显存传输证明'
radio='USB 0BDA:D922
BTState=on
org.navi24lab.N24BT (1.2.0)'
warm="$radio
N24BTStage=13
N24BTResult=resident"
expect "$warm" '未重传固件'
expect "$warm
N24BTHandoff=1" '已回读控制器就绪标记'
expect "$warm
N24BTHandoff=0" '控制器就绪标记未确认'
expect "$warm
N24BTHandoff=1
N24BTHandoff=1" '记录缺失或冲突'
expect "$warm
N24BTHandoff=PRIVATE" '记录缺失或冲突'
air='org.navi24lab.N24Air (1.2.0)
AirState=6
AirDirect=4294967350
AirGather=0'
expect "$air" '直发 4294967350 帧，拼接 0 帧'
summary=$(printf '%s\n' "$air" AirGather=PRIVATE | awk -f ../mac/N24/Summary.awk)
case "$summary" in *无线提交*|*PRIVATE*)exit 31;;esac
expect "$radio
N24BTStage=12
N24BTResult=verified" '固件加载器已回读确认'
for stage in 1 2 3 4 5 6 7 8 9 10 11;do
    expect "$radio
N24BTStage=$stage
N24BTResult=unconfirmed" '可完全关机断电后复测'
done
for wrong in 'N24BTStage=12' 'N24BTStage=1' 'N24BTStage=99' 'N24BTStage=PRIVATE';do
    expect "$radio
$wrong
N24BTResult=resident" '未确认固件结果'
done
expect "$radio
N24BTStage=12
N24BTResult=verified
USB 13D3:3616" '固件驱动或设备记录不唯一'
expect 'AirState=8
AirSurvey=3
AirShare=3' '尚未看到热点响应'
expect 'AirState=8
AirSurvey=19
AirShare=2' '已在连接准备失败后恢复扫描'
expect 'AirState=8
AirSurvey=33
AirShare=4' '射频扫描启动或切换异常'
long=$(printf '%s\n' "$buf" | sed -e 's/CheckMode=full/CheckMode=loop/' -e '/^VideoSummary=HW_CONFIRMED/i VideoRounds=H264 HW=60 SW=60 target=60' -e '/^VideoSummary=HW_UNCONFIRMED/i VideoRounds=HEVC HW=0 SW=60 target=60')
expect "$long" 'H.264    硬解 60/60 通过    /    软解 60/60 通过'
expect "$long" 'HEVC     硬解 0/60 未通过    /    软解 60/60 通过'
buf="$long"
for v in 's/HW=60/HW=59/' 's/SW=60/SW=61/' 's/SW=60/SW=9/' '/VideoRounds=H264/d' 's/VideoRounds=H264/VideoRounds=HEVC/' 's/target=60/target=1/' 's/ProbeExit_h264=0/ProbeExit_h264=142/' 's/HW=60/HW=060/' 's/HW=60/PRIVATE_LABEL/' ; do
    expect "$(change "$v")" 'H.264    循环记录不完整'
done
expect "$(change 's/CheckMode=loop/CheckMode=video/')" 'H.264    未证实硬解'
expect 'io.github.gethackbook.radeon (0.2.2)' '实验扩展已加载，未确认设备服务已绑定'
expect 'com.insanelymac.RTL812xLucy (1.1.402)' '发现 RTL812xLucy 记录'
expect 'com.insanelymac.LucyRTL8125Ethernet (1.2.500)' '发现旧版 LucyRTL8125Ethernet'
expect 'com.insanelymac.LucyRTL8125Ethernet (1.2.500)
com.insanelymac.RTL812xLucy (1.1.402)' '两代扩展同时出现'
expect 'com.dinovn.AMDZenPM (0.0.4)
com.dinovn.AMDZenSMC (0.0.4)' '观察到两个 AMDZen 扩展'
echo "PASS $count synthetic report parser cases. No real hardware result."
