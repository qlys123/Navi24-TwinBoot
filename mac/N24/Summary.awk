# Input is local, unauthenticated evidence. Output contains only fixed labels.
# Do not print arbitrary lines, adapter names, PCI subsystem codes or addresses.
BEGIN { print "双盘引导助手    本次验收摘要"; print "" }
/^CheckMode=/ { modes++; quick=($0=="CheckMode=quick"); video=($0=="CheckMode=video"); full=($0=="CheckMode=full"); repeatmode=($0=="CheckMode=loop") }
/^ProbeUnavailable=/ { missing=1 }
# A fresh process re-identifies the physical display for the render pass.
/^Draw[.]/ {
    sub(/^Draw[.]/,"")
    if($0~/^HypervisorIndicator=/){dhv++;if($0!~/^HypervisorIndicator=none_detected CPUID=0 sysctl=(0|-1)$/)dfail=1}
    else if($0~/^MetalDeviceCount=/){dcount++;if($0!="MetalDeviceCount=1")dfail=1}
    else if($0~/^MetalGPU /){dgpu++;if($0!~/^MetalGPU 0 .*PCI=1002:743[fF] SUBSYS=[0-9A-Fa-f]+ REV=[0-9A-Fa-f]+$/)dfail=1}
    else if($0~/^Display=[1-9][0-9]*x[1-9][0-9]* active_target_gpu=yes$/)dscreen=1
    else if($0=="RenderChecked=921600 frames=4 pixels=640x360 rgba8=1 mismatches=0 checksum=af177b2b8e726400")dchecked++
    else if($0=="RenderResult=PASS_1002_743F_WITH_ACTIVE_DISPLAY")dpass++
    else if($0=="ProbeExit_draw=0")dexit++
    else if($0~/^(Render|Metal|ProbeExit_|APIUnavailable|FrameworkUnavailable)/)dfail=1
    next
}
/^Transfer[.]/ {
    sub(/^Transfer[.]/,"")
    if($0~/^HypervisorIndicator=/){txhv++;if($0!~/^HypervisorIndicator=none_detected CPUID=0 sysctl=(0|-1)$/)txfail=1}
    else if($0~/^MetalDeviceCount=/){txcount++;if($0!="MetalDeviceCount=1")txfail=1}
    else if($0~/^MetalGPU /){txgpu++;if($0!~/^MetalGPU 0 .*PCI=1002:743[fF] SUBSYS=[0-9A-Fa-f]+ REV=[0-9A-Fa-f]+$/)txfail=1}
    else if($0~/^Display=[1-9][0-9]*x[1-9][0-9]* active_target_gpu=yes$/)txscreen=1
    else if($0=="TransferChecked=50331648 queues=2 rounds=6 private=1 guards=ok mismatches=0 checksum=005ffff854e00000")txchecked++
    else if($0=="TransferResult=PASS_1002_743F_WITH_ACTIVE_DISPLAY")txpass++
    else if($0=="ProbeExit_transfer=0")txexit++
    else if($0~/^(Transfer|Render|Metal|ProbeExit_|APIUnavailable|FrameworkUnavailable)/)txfail=1
    next
}
/^Present[.]/ {
    sub(/^Present[.]/,"")
    if($0=="" || $0=="--- present ---")next
    if($0~/^HypervisorIndicator=/){prhv++;if($0!~/^HypervisorIndicator=none_detected CPUID=0 sysctl=(0|-1)$/)prfail=1}
    else if($0~/^MetalDeviceCount=/){prcount++;if($0!="MetalDeviceCount=1")prfail=1}
    else if($0~/^MetalGPU /){prgpu++;if($0!~/^MetalGPU 0 .*PCI=1002:743[fF] SUBSYS=[0-9A-Fa-f]+ REV=[0-9A-Fa-f]+$/)prfail=1}
    else if($0~/^Display=[1-9][0-9]*x[1-9][0-9]* active_target_gpu=yes$/)prscreen=1
    else if($0=="PresentChecked=1179648 frames=8 pixels=512x288 bgra8=1 timestamps=8 skipped=0 checksum=6f4c1fde8a4d3968")prchecked++
    else if($0=="PresentResult=PASS_1002_743F_ONSCREEN")prpass++
    else if($0=="ProbeExit_present=0")prexit++
    else if($0!~/^Display=[1-9][0-9]*x[1-9][0-9]* active_target_gpu=no$/)prfail=1
    next
}
/^HypervisorIndicator=/ { nh++ }
/^HypervisorIndicator=none_detected CPUID=0 sysctl=(0|-1)$/ { hv=1 }
/^HypervisorIndicator=present / { vm=1 }
/^MetalDeviceCount=/ { counts++; if($0=="MetalDeviceCount=1") only=1 }
/^MetalGPU / { gpus++ }
/^MetalGPU 0 .*PCI=1002:743[fF] SUBSYS=[0-9A-Fa-f]+ REV=[0-9A-Fa-f]+$/ { pci=1 }
/^Display=[1-9][0-9]*x[1-9][0-9]* active_target_gpu=yes$/ { display=1 }
/^MetalChecked=/ { checks++ }
/^MetalChecked=8388608 mismatches=0 checksum=0040009472239a00$/ { check=1 }
/^MetalCompute=/ { results++ }
/^MetalCompute=PASS_1002_743F_WITH_ACTIVE_DISPLAY$/ { proof=1 }
/^MetalCompute=NO_DEVICE$/ { no_device=1 }
/^MetalCompute=NO_UNIQUE_743F$/ { no_target=1 }
/^MetalCompute=CORRECT_BUT_INSUFFICIENT_PHYSICAL_DISPLAY_EVIDENCE$/ { detached=1 }
/^ProbeExit_metal=/ { exits++; if($0=="ProbeExit_metal=0") rc=1 }
/^Metal(Error|Mismatch)=/ { fault=1 }
/^Codec=/ {
 codec=($1=="Codec=H264"?"H264":($1=="Codec=HEVC"?"HEVC":"?"))
 codecs[codec]++
}
/^(H264|HEVC) (HW_REQUIRED|SOFTWARE_REQUEST) / {
 if($1!=codec) bad[$1]=1
 if($2=="HW_REQUIRED") hardlines[$1]++
 else softlines[$1]++
}
/^(H264|HEVC) HW_REQUIRED result=PASS status=0 callback=1 callback_status=0 ycbcr7=1 VideoToolboxHardware=1$/ { hw[$1]=1 }
/^(H264|HEVC) SOFTWARE_REQUEST result=PASS status=0 callback=1 callback_status=0 ycbcr7=1 VideoToolboxHardware=0$/ { sw[$1]=1 }
/^VideoRounds=/ {
 rounds[codec]++
 if($0 !~ /^VideoRounds=(H264|HEVC) HW=(0|[1-9][0-9]?) SW=(0|[1-9][0-9]?) target=60$/ || $1!="VideoRounds=" codec || summaries[codec] || hardlines[codec]!=1 || softlines[codec]!=1)bad[codec]=1
 hn[codec]=substr($2,4)+0;sn[codec]=substr($3,4)+0
 if(hn[codec]>60 || sn[codec]>60)bad[codec]=1
}
/^VideoSummary=/ {
 summaries[codec]++
 if($1=="VideoSummary=HW_CONFIRMED") hconfirm[codec]=1
 if($2=="SW_CONFIRMED") sconfirm[codec]=1
 if($0 !~ /^VideoSummary=HW_(UN)?CONFIRMED SW_(UN)?CONFIRMED$/) bad[codec]=1
}
/^ProbeExit_(h264|hevc)=/ {
 split($0,v,"="); c=(v[1]=="ProbeExit_h264"?"H264":"HEVC")
 returns[c]++
 if(c!=codec || $0 !~ /^ProbeExit_(h264|hevc)=(0|31|32)$/) bad[c]=1
 ret[c]=v[2]+0; codec=""
}
/PM9A1_pattern=seen/ { protected_disk=1 }
/^IO NVMe controllers=[1-9]/ { active_nvme=1 }
/^com.apple.iokit.IONVMeFamily / { driver_nvme=1 }
/[.]HackbookRadeon / || $1=="io.github.gethackbook.radeon" { hbr=1 }
/[.]WhateverGreen / { weg=1 }
/[.]AirportRTW / { rtw=1 }
/^org[.]navi24lab[.]N24Air [(]1[.]2[.]0[)]$/ { air++ }
/^org[.]navi24lab[.]N24BT [(]1[.]2[.]0[)]$/ { newbt++ }
/^org[.]navi24lab[.]N24Radeon [(]1[.]2[.]0[)]$/ { card++ }
/^AirState=([0-9]|10|11)$/ { nair++; airphase=substr($0,10)+0 }
/^N24Verified=/ { nv++; if($0=="N24Verified=7") nvalid=1 }
/^N24FirmwareCopies=/ { nFC++; if($0~/^N24FirmwareCopies=([0-9]|1[0-5])$/) fwMask=substr($0,19) }
/^N24Ready=/ { nrd++; if($0=="N24Ready=7" || $0=="N24Ready=15") nready=1 }
/^N24Regions=/ { ng++; if($0~/^N24Regions=[1-9][0-9]?[0-9]?[0-9]?$/) regions=substr($0,12)+0 }
/^N24DisplayBuild=/ { nb++; if($0=="N24DisplayBuild=3") nsystem=1 }
/^N24Selection=[1-5]$/ { selectN++; cardChoice=substr($0,14)+0 }
/^N24BTResult=/ { countbt++; btVerified=($0=="N24BTResult=verified"); btResident=($0=="N24BTResult=resident"); btUnconfirmed=($0=="N24BTResult=unconfirmed") }
/^N24BTHandoff=/ { nHandoff++; if($0~/^N24BTHandoff=[01]$/) handoff=substr($0,14) }
/^N24BTStage=/ { steps++; if($0~/^N24BTStage=([1-9]|1[0-3])$/) stepBT=substr($0,12)+0 }
/^BTConnected=[0-9][0-9]?$/ { connectedN++;connected=substr($0,13)+0 }
/^AirDirect=/ { nDirect++;if($0~/^AirDirect=(0|[1-9][0-9]*)$/ && length($0)<=29) txDirect=substr($0,11) }
/^AirGather=/ { nGather++;if($0~/^AirGather=(0|[1-9][0-9]*)$/ && length($0)<=29) txGather=substr($0,11) }
/^AirShare=[0-5]$/ { sharedN++;shareValue=substr($0,10)+0 }
/^AirSurvey=[0-9]+$/ && length($0)<=13 {surveyN++;scan=substr($0,11)+0}
/[.]LucyRTL8125Ethernet / { lucy=1; legacyLan=1 }
/[.]RTL812xLucy / { lucy=1; newLan=1 }
/^org[.]navi24lab[.]N24Ether [(]1[.]0[.]0[)]$/ { lucy=1; ether++ }
/^org[.]navi24lab[.]N24ALC [(]1[.]0[.]0[)]$/ { n24alc++ }
/^org[.]navi24lab[.]N24Zen [(]1[.]0[.]0[)]$/ { n24zen++ }
/[.]AMDZenPM / { zenPM=1 }
/[.]AMDZenSMC / { zenSMC=1 }
/[.]RealtekBluetoothFirmware / { rbt=1 }
/^HBRService=present$/ { service++; }
/^HBRService=multiple$/ { hbrConflict=1 }
/^HBRTarget=/ { target++; if($0!="HBRTarget=743F")hbrConflict=1 }
/^HBR(Library|Graphics|Display|Policy)=/ {
    split($0,part,"=")
    if(++hbrkeys[part[1]]!=1)hbrConflict=1
    if(part[2]~/^(ready|waiting|unchanged|skipped|other)$/)hbrstatus[part[1]]=part[2]
}
/^(Wi-Fi|Ethernet|PhoneUSB|N24Air) en[0-9]+$/ { if($2 in port && port[$2]!=$1) conflict[$2]=1;port[$2]=$1;has[$2,$1]=1 }
/^en[0-9]+: (active|inactive)$/ { n=substr($1,1,length($1)-1);if(n in state && state[n]!=$2) unstable[n]=1; state[n]=$2 }
/^USB (0BDA:(8922|D922|D923)|13D3:(3616|3617)|0489:E130)$/ { bt++ }
/^BTState=on$/ { on++ }
/^PhoneUSB en[0-9]+$/ { phone=1 }
/^BTState=off$/ { off++ }
/^AudioEngines=[1-9][0-9]*$/ { audio=1 }
function phase(kind,    v) {
 v=hbrstatus[kind]
 if(v=="ready")return "就绪"
 if(v=="waiting")return "未载入"
 if(v=="skipped")return "无需处理"
 if(v=="unchanged")return "无需变更"
 if(v=="other")return "异常或未知状态"
 return "未知"
}
function dec(c,    ok,h,s,hard,soft) {
 if(quick) return "快速体检跳过解码。"
 ok=(!bad[c] && !missing && !vm && modes==1 && (full||video||repeatmode) && codecs[c]==1 && hardlines[c]==1 && softlines[c]==1 && summaries[c]==1 && returns[c]==1)
 if(repeatmode){
    ok=ok && rounds[c]==1 && (hn[c]>0)==(hw[c]+0==1) && (sn[c]>0)==(sw[c]+0==1)
    hard=(hn[c]==60);soft=(sn[c]==60)
 }else{
    ok=ok && !rounds[c];hard=hw[c]+0;soft=sw[c]+0
 }
 ok=ok && (hard==hconfirm[c]+0 && soft==sconfirm[c]+0) && ret[c]==(hard?0:(soft?31:32))
 h=(ok && hard); s=(ok && soft)
 if(repeatmode){
    if(!ok)return "循环记录不完整或相互矛盾，未确认。"
    return "硬解 " hn[c] "/60" (h?" 通过":" 未通过") "    /    软解 " sn[c] "/60" (s?" 通过":" 未通过")
 }
 return (h ? "已验证合成样本硬解" : "未证实硬解") "    /    " (s ? "已验证样本软解" : "未证实软解")
}
function link(kind,    dev,num,up,down) {
 for(dev in port) if((dev,kind) in has) {
   num++
   if(!conflict[dev] && !unstable[dev]){
     if(state[dev]=="active") up++
     if(state[dev]=="inactive") down++
   }
 }
 if(kind=="N24Air")return (num==1 && up==1?"接口活动。请用助手测试地址和无线通路。":(num?"接口尚未确认活动，核对服务与 DHCP。":"未找到唯一的 N24Air 以太网服务。"))
 if(!num) return (kind=="Wi-Fi"?(rtw?"扩展已加载，未确认原生接口。请回到有线网络。":"未确认原生接口。可在已生成的 F、W 或 N 中复测，当前策略下驱动可能无法加载。"):(lucy?"有驱动记录，未发现网口。请复查设备和驱动。":"未确认以太网接口。"))
 if(up) return "观察到活动链路。还需实测地址分配、联网和重连。"
 if(down==num && kind=="PhoneUSB") return "接口未激活。检查数据线、个人热点和信任提示。"
 if(down==num) return (kind=="Wi-Fi"?"有接口，链路未激活。检查无线开关和连接状态。":"有接口，链路未激活。检查网线和交换机端口。")
 return "有接口，链路状态不明确或发生变化。请复测。"
}
END {
 if(protected_disk || active_nvme) print "存储警告    观察到 PM9A1 型号或 NVMe 控制器。不要写入该盘，关机检查隔离。"
 else if(driver_nvme) print "存储警告    NVMe 驱动已列出，请复查引导配置。"
 else print "存储    未发现 NVMe 控制器或型号记录。仍须核对磁盘，不能据此认定物理隔离。"
 if(service>1 || target>1 || card>1 || (card&&hbr) || selectN>1 || (selectN==1 && cardChoice!=1))hbrConflict=1
 if(card) {
    hbr=1
    if(nv || ng || nb) {
        if(nv==1 && ng==1 && nb==1 && nrd==1 && nvalid && nsystem && nready && regions==48 && selectN==1 && cardChoice==1 && target==1 && !hbrConflict && !weg && service==1 && hbrstatus["HBRLibrary"]=="ready" && hbrstatus["HBRDisplay"]=="ready" && hbrstatus["HBRGraphics"]=="ready") {
            print "驱动回读    24H350 三个组件共 " regions " 处写入回读一致。请继续核对实际输出。"
            if(nFC==1 && length(fwMask)) {
                copied=0
                for(j=fwMask+0;j>0;j=int(j/2))copied+=j%2
                print "固件交接    已按系统请求复制 " copied "/4 份显卡固件。" (copied==4?"还需通过下方 Metal 测试。":"请稍后复测，启动阶段可能还没有发出全部请求。")
            } else print "固件交接    记录缺失或冲突，请核对当前引导版本。"
        }
        else print "驱动回读    未取得 24H350 三组件的完整回读记录。"
    }
    print "N24Radeon    " (selectN==1 && cardChoice==1 && target==1 && !hbrConflict?"驱动确认单张目标卡，仍需运行 Metal。":"未确认单张目标卡，核对 X、U 或 Z 入口。")
 }
 if(hbrConflict) print "显卡警告    驱动报告的设备并非唯一 743F，或记录有冲突。请检查单卡和实物。"
 else if(hbr && weg) print "显卡警告    检测到两套显卡扩展同时加载。请恢复本项目的单一配置。"
 else if(service) print "显卡    观察到实验驱动服务。显示和实际计算结果见下。"
 else if(hbr) print "显卡    实验扩展已加载，未确认设备服务已绑定。"
 else if(weg) print "显卡    观察到基础显示扩展。A、T、F、S、M、C、K、V 预期不启用加速。"
 else print "显卡    未确认实验扩展或基础显示扩展。"
 if(service==1 && !hbrConflict){
    print "驱动阶段    库 " phase("HBRLibrary") "    图形 " phase("HBRGraphics") "    显示 " phase("HBRDisplay") "    机型策略 " phase("HBRPolicy")
    if(target==1 && hbrstatus["HBRLibrary"]=="ready" && hbrstatus["HBRDisplay"]=="ready" && hbrstatus["HBRGraphics"]=="ready")
      print "驱动报告 743F 三个组件就绪。仍需实际显示与 Metal 运算，Navi 24 视频引擎不在当前驱动支持范围。"
    else print "未确认三个组件同时就绪。可在桌面稳定后再测，黑屏请先试 A 或 S。"
 }
 if(quick || video || repeatmode) print "Metal    本次未运行计算。保存工作后可执行完整体检。"
 else if(vm) print "Metal    有虚拟化迹象，不能作为物理显卡的验收依据。"
 else if(missing) print "Metal    原生工具未通过检查，已跳过。请在 Windows 复核安装资料。"
 else if(fault) print "Metal    计算或初始化失败。请回到 A 检查，保留本次记录。"
 else if(no_device) print "Metal    系统没有列出 Metal 设备。若当前为 B，请先用 A 排除显示问题。"
 else if(no_target) print "Metal    未能关联唯一 1002:743F 设备，请复核卡、驱动和 PCI 身份。"
 else if(detached) print "Metal    计算完成，缺少单卡与活动显示的关联证据。请直连显卡输出。"
 else if(modes==1 && full && nh==1 && hv && counts==1 && only && gpus==1 && pci && display && checks==1 && check && results==1 && proof && exits==1 && rc && !hbrConflict && !(hbr && weg))
  { computeok=1;print "Metal    本次单卡显示关联和 8 轮计算通过。仍须核实 6500 XT 实卡、冷启动和桌面稳定性。" }
 else print "Metal    缺少计算与显示关联证明，或记录不完整。基础画面不算通过。"
 if(full && computeok && dhv==1 && dcount==1 && dgpu==1 && dscreen && dchecked==1 && dpass==1 && dexit==1 && !dfail)
   { drawok=1;print "绘制     4 帧离屏绘制和 921600 个像素回读通过。仍须目视检查屏幕、实际应用及唤醒。" }
 else if(full && computeok) print "绘制     未取得完整绘制证明。请检查 Before-Draw 和本次记录。"
 else if(full) print "绘制     未确认计算与显示关联，跳过绘制验收。"
 if(full && drawok && txhv==1 && txcount==1 && txgpu==1 && txscreen && txchecked==1 && txpass==1 && txexit==1 && !txfail)
   { txok=1;print "显存传输    双队列 6 轮、48 MiB 回读和边界检查通过。该项不区分底层复制引擎。" }
 else if(full && drawok) print "显存传输    未取得完整显存传输证明。请检查 Before-Transfer 和本次记录。"
 if(full && txok && prhv==1 && prcount==1 && prgpu==1 && prscreen && prchecked==1 && prpass==1 && prexit==1 && !prfail)
   print "屏幕呈现    8 帧屏幕呈现时间及像素回读通过。需目视确认 8 根色条，另测冷启动及睡眠唤醒。"
 else if(full && txok) print "屏幕呈现    未取得完整呈现证明。请查 Before-Present 和本次记录，用单屏保持窗口可见重试。"
 print "H.264    " dec("H264")
 print "HEVC     " dec("HEVC")
 if(repeatmode)print "轮数为连续通过的独立解码会话数。使用同一 720p 合成样本，不能代表连播、吞吐量或编解码器全部规格。"
 if(newLan && legacyLan)print "网卡警告  两代扩展同时出现，请核实 EFI。"
 else if(ether>1 || (ether && (newLan||legacyLan)))print "网卡警告  检测到多套有线驱动，请先用 A 回退。"
 else if(ether==1)print "网卡扩展  N24Ether 已加载。需验证实际协商速率、网线重连和唤醒。"
 else if(newLan)print "网卡扩展  发现 RTL812xLucy 记录。网络异常可用 V 测 N24Ether，或用 A 对照。"
 else if(legacyLan)print "网卡扩展  发现旧版 LucyRTL8125Ethernet 记录。"
 if(n24alc==1)print "音频分支  N24ALC 已加载。设备助手按 Z 查看布局，再检查前后插孔。"
 if(n24zen==1)print "传感器    N24Zen 已加载。设备助手按 Z 可发起一次只读功耗采样。"
 if(zenPM || zenSMC)print "传感器    " (zenPM && zenSMC?"观察到两个 AMDZen 扩展。请在设备助手按 Z 核实只读状态。":"扩展不完整，回 B 或 A 检查。")
 print "有线     " link("Ethernet")
 if(air>1 || nair>1 || ((air||nair)&&rtw))print "无线警告    多个驱动或状态记录，请使用单独的 I 或 O 入口。"
 else if(air||nair){
    split("等待连接|服务关闭|查找网络|认证中|关联中|建立安全连接|认证通过|睡眠|连接超时|设备异常|恢复连接|选网中",phases,"[|]")
    print "无线     N24Air " (nair==1?phases[airphase+1]:"未确认服务状态") "。" link("N24Air")
    if(air==1 && nair==1 && nDirect==1 && nGather==1 && length(txDirect) && length(txGather))
        print "无线提交    直发 " txDirect " 帧，拼接 " txGather " 帧。累计值仅代表驱动提交，按 W 测实际通路。"
    if(nair==1 && sharedN==1){
        split("按默认策略分配天线|等待蓝牙状态|蓝牙状态持续为零，保留共享天线|跟随硬件上报的蓝牙状态|蓝牙状态读取异常|检测到独立天线",sharing,"[|]")
        print "天线策略    " sharing[shareValue+1] "。"
    }
    if(nair==1 && surveyN==1 && scan>0 && scan<128){
        if(int(scan/32)%2) print "搜索状态    射频扫描启动或切换异常。可关机断电重试，并用 Q 对照。"
        else if(int(scan/16)%2) print "搜索状态    已在连接准备失败后恢复扫描。"
        else if(int(scan/4)%2) print "搜索状态    收到热点广播或响应，仍需核对目标网络、认证和地址。"
        else if(int(scan/2)%2) print "搜索状态    已切换信道，尚未看到热点响应。请检查天线并靠近热点。"
        else if(int(scan/8)%2) print "搜索状态    跳过了不可用信道。"
    }
    if(nair==1 && airphase==8)print "无线提示    先核对无线名称和安全模式。可试个人级 WPA2 AES、手机热点或 Q 入口。"
 } else print "无线     " link("Wi-Fi")
 if(newbt||countbt){
    split("USB 设备无法打开|USB 配置未就绪|未找到可用的 HCI 接口|USB 中断端点未就绪|未收到稳定的版本响应|控制器型号或版本不匹配|已运行的控制器未通过版本或双模能力复核|ROM 信息读取失败|固件资源校验或准备失败|固件分片传输未完成|固件启动后未取得一致的版本|固件上传后连续两次回读一致|控制器原已运行，版本、缓冲区和双模能力检查通过，未重传固件",btSteps,"[|]")
    if(newbt>1 || rbt || countbt>1 || steps>1 || bt>1)print "蓝牙警告    固件驱动或设备记录不唯一。"
    else if(bt==1 && countbt==1 && steps==1 && btVerified && stepBT==12)print "N24BT    固件加载器已回读确认。请另测配对、音频和唤醒。"
    else if(bt==1 && countbt==1 && steps==1 && btResident && stepBT==13)print "N24BT    " btSteps[13] "。"
    else if(bt==1 && countbt==1 && steps==1 && btUnconfirmed && stepBT>0 && stepBT<12)print "N24BT    " btSteps[stepBT] "。可完全关机断电后复测。"
    else print "N24BT    未确认固件结果。检查内部 USB，必要时关机再上电。"
    if(newbt==1 && !rbt && bt==1 && countbt==1 && steps==1 && ((stepBT==12 && btVerified)||(stepBT==13 && btResident)))
        print "蓝牙交接    " (nHandoff==1 && handoff=="1"?"已回读控制器就绪标记。仍需测试实际配对。":nHandoff==1 && handoff=="0"?"控制器就绪标记未确认。请完全断电后重试。":"记录缺失或冲突，请复查启动入口。")
 }
 if(bt==1 && on==1 && !off && connectedN==1) print "蓝牙连接    系统报告当前连接 " connected " 个设备。"
 if(phone)print "手机USB  " link("PhoneUSB") " 使用个人热点可能消耗移动流量。"
 if(bt!=1) print "蓝牙     " (bt?"多个候选设备，无法确认板载控制器。":"未观察到匹配 USB ID。检查内部 USB 端口和映射。")
 else if(on==1 && !off) print "蓝牙     匹配 USB ID，系统报告蓝牙已开启。请实测配对和唤醒，低功耗键鼠异常可试 K 或 H，闲置后断开可试 J。"
 else if(off==1 && !on) print "蓝牙     匹配 USB ID，系统报告蓝牙已关闭。请打开再试。"
 else print "蓝牙     匹配 USB ID，控制器状态未确认。" (rbt?"固件扩展已加载，仍须测试配对。":"可在 R 或 T 入口复测。")
 print "音频     " (audio?"检测到音频引擎。请分开实测耳机、麦克风和显示器音频。":"未确认音频引擎。检查默认输出，并试 C 或 L 的备用布局，冷启动无声可试 D。")
 print ""
 print "本摘要只解释这次本地记录。语言、权限或中途退出均可能造成信息不全。"
 print "请用 Checklist.txt 记录启动、安装、实际播放、USB、音频和唤醒，保留 Result.txt。"
}
