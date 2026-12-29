# Summarise only explicit local test results. Device name alone is never a pass.
BEGIN { print "双盘引导助手    本次验收摘要"; print "" }
/^HypervisorIndicator=none_detected / { hv=1 }
/^HypervisorIndicator=present / { vm=1 }
/^MetalDeviceCount=1$/ { only=1 }
/^MetalGPU [0-9]+ .*PCI=1002:743[fF] / { pci=1 }
/^Display=[0-9]+x[0-9]+ active_target_gpu=yes$/ { display=1 }
/^MetalChecked=8388608 mismatches=0 checksum=0040009472239a00$/ { check=1 }
/^MetalCompute=PASS_1002_743F_WITH_ACTIVE_DISPLAY$/ { proof=1 }
/^ProbeExit_metal=0$/ { rc=1 }
/^Metal(Error|Mismatch)=/ { fault=1 }
/^H264 HW_REQUIRED result=PASS status=0 callback=1 callback_status=0 luma7=1 VideoToolboxHardware=1$/ { hhw=1 }
/^HEVC HW_REQUIRED result=PASS status=0 callback=1 callback_status=0 luma7=1 VideoToolboxHardware=1$/ { ehw=1 }
/^H264 SOFTWARE_REQUEST result=PASS status=0 callback=1 callback_status=0 luma7=1 VideoToolboxHardware=0$/ { hsw=1 }
/^HEVC SOFTWARE_REQUEST result=PASS status=0 callback=1 callback_status=0 luma7=1 VideoToolboxHardware=0$/ { esw=1 }
/^ProbeExit_h264=0$/ { hrc=1 }
/^ProbeExit_hevc=0$/ { erc=1 }
/PM9A1_pattern=seen/ { protected_disk=1 }
/^IO NVMe controllers=[1-9]/ { active_nvme=1 }
/^com.apple.iokit.IONVMeFamily / { driver_nvme=1 }
/^Wi-Fi en[0-9]/ { wifi=1 }
/^Ethernet en[0-9]/ { lan=1 }
/^USB (0BDA:(8922|D922|D923)|13D3:(3616|3617)|0489:E130)$/ { bt=1 }
function dec(hw,sw) {
 return (hw ? "已验证合成样本硬解" : "未证实硬解") "    /    " (sw ? "已验证样本软解" : "未证实软解")
}
END {
 if(protected_disk || active_nvme) print "存储警告    系统观察到 PM9A1 型号或 NVMe 控制器。不要写入该盘，关机检查隔离。"
 else if(driver_nvme) print "存储警告    NVMe 驱动已列出，请复查引导配置。"
 else print "存储    未发现 NVMe 挂载证据。仍须核对实际磁盘，不能据此认定物理隔离。"
 if(hv && !vm && only && pci && display && check && proof && rc && !fault)
  print "Metal    本次单卡显示关联和 8 轮计算通过。仍须核实 6500 XT 实卡、冷启动和桌面稳定性。"
 else if(vm) print "Metal    有虚拟化迹象，不能作为物理显卡的验收依据。"
 else if(fault) print "Metal    计算或初始化失败。请回到 A 检查，保留本次记录。"
 else print "Metal    缺少计算与显示关联证明。基础画面不算通过。"
 print "H.264    " dec(hhw && hrc,hsw)
 print "HEVC     " dec(ehw && erc,esw)
 print "有线     " (lan ? "观察到接口，请实测 DHCP 与传输。" : "未确认接口。")
 print "无线     " (wifi ? "观察到接口，请实测扫描、连接和重连。" : "未确认原生接口，安装阶段优先接网线。")
 print "蓝牙     " (bt ? "板载 USB ID 匹配，请实测配对和唤醒。" : "未观察到匹配 ID，请复查内部 USB 端口。")
 print ""
 print "这份摘要仅解释工具当次输出。缺少信息、系统语言不匹配或无权限都会导致结果不全。"
 print "请用 Checklist.txt 记录启动、安装、实际播放、USB、音频和唤醒，保留 Result.txt。"
}
