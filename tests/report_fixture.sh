#!/bin/bash
# Deliberately synthetic. No PowerShell, diskutil, GPU, installer or network access.
set -eu
cd "$(dirname "$0")"
verify() { awk -f ../mac/N24/Summary.awk; }
buf='HypervisorIndicator=none_detected CPUID=0 sysctl=0
MetalDeviceCount=1
MetalGPU 0 Synthetic PCI=1002:743f SUBSYS=00000000 REV=00
Display=1920x1080 active_target_gpu=yes
MetalChecked=8388608 mismatches=0 checksum=0040009472239a00
MetalCompute=PASS_1002_743F_WITH_ACTIVE_DISPLAY
ProbeExit_metal=0
H264 HW_REQUIRED result=PASS status=0 callback=1 callback_status=0 luma7=1 VideoToolboxHardware=1
ProbeExit_h264=0'
echo "$buf" | verify | grep -q '8 轮计算通过'
echo "$buf" | verify | grep -q 'H.264    已验证'
bad="HypervisorIndicator=present CPUID=1 sysctl=1"
printf '%s\n%s\n' "$buf" "$bad" | verify | grep -q '虚拟化迹象'
echo "$buf" | sed s/0040009472239a00/0000000000000000/ | verify | grep -q '缺少计算'
echo "$buf" | sed s/active_target_gpu=yes/active_target_gpu=no/ | verify | grep -q '缺少计算'
echo "$buf" | sed s/1002:743f/1002:ffff/ | verify | grep -q '缺少计算'
echo "$buf" | sed s/luma7=1/luma7=0/ | verify | grep -q 'H.264    未证实硬解'
echo 'MetalCompute=PASS_1002_743F_WITH_ACTIVE_DISPLAY' | verify | grep -q '缺少计算'
echo 'IO NVMe controllers=1' | verify | grep -q '存储警告'
echo 'PASS 9 synthetic report parser cases. No real hardware result.'
