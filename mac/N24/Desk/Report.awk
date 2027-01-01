# Input is already filtered. Do not render arbitrary values even when a row is malformed.
BEGIN {
    FS="=";phase=1
    split("按默认策略分配天线|等待蓝牙状态|蓝牙状态持续为零，保留共享天线|跟随硬件上报的蓝牙状态|蓝牙状态读取异常|检测到独立天线",sharing,"[|]")
    split("USB 设备无法打开|USB 配置未就绪|未找到可用的 HCI 接口|USB 中断端点未就绪|未收到稳定的版本响应|控制器型号或版本不匹配|已运行的控制器未通过版本或双模能力复核|ROM 信息读取失败|固件资源校验或准备失败|固件分片传输未完成|固件启动后未取得一致的版本|固件上传后连续两次回读一致|控制器原已运行，版本、缓冲区和双模能力检查通过，未重传固件",btSteps,"[|]")
    split("lan wifi phone",wire," ")
    title["lan"]="有线网";title["wifi"]="Wi-Fi";title["phone"]="手机 USB"
    n=split("usb usbBt bt paired out in display",hardware," ")
    split("USB节点 板载蓝牙候选 蓝牙开关 已连接蓝牙 音频输出 麦克风 活动屏幕",names," ")
    for(i=1;i<=n;i++)title[hardware[i]]=names[i]
    split("on off none bluetooth ble usb hdmi displayport builtin pci virtual aggregate airplay other unknown address link down tunnel lan wifi phone listed ambiguous missing noaddress",k," ")
    split("开 关 无 蓝牙 低功耗蓝牙 USB HDMI DP 内置 PCI 虚拟 聚合 AirPlay 其他 未知 已有地址 链路已起但未见可用地址 链路未连接 隧道或VPN 有线网 Wi-Fi 手机USB 已列出 多条 未读到 未见可用地址",z," ")
    for(i in k)words[k[i]]=z[i]
    words["yes"]="是";words["no"]="否"
    split("idle system screen external client",powers," ")
    split("阻止闲置睡眠 阻止系统睡眠 阻止屏幕休眠 外接介质 网络客户活动",pn," ")
}
/^#second$/ {phase=2;next}
/^#settled$/ {phase=3;next}
$1=="airDirect" || $1=="airGather" {
    if(++seen[phase,$1]==1 && NF==2 && $2~/^(0|[1-9][0-9]*)$/ && length($2)<=19)v[phase,$1]=$2
    else v[phase,$1]="?"
    next
}
NF==2 && $1~/^[A-Za-z0-9]+$/ && (($2 in words)||$2~/^[0-9][0-9]?[0-9]?[0-9]?[0-9]?$|^[?]$/) {
    if(++seen[phase,$1]==1)v[phase,$1]=$2;else v[phase,$1]="?"
}
function raw(p,k){return length(v[p,k])?v[p,k]:"?"}
function fmt(p,k,   x){
    x=raw(p,k);if(x=="?")return "未知"
    if(x in words)return words[x]
    if(x~/^[0-9]+$/)return sprintf("%d",x)
    return "未知"
}
function isbt(s){return s=="bluetooth"||s=="ble"}
function wireless(p,    a,labels,code) {
    a=raw(p,"wifi")
    if(raw(p,"airState")!="?"){
        split("等待连接|服务未启用|寻找指定网络|正在认证|正在关联|建立安全连接|认证通过|睡眠|连接超时|设备启动失败|恢复连接|选网中",labels,"[|]")
        code=raw(p,"airState")
        print "  N24Air    " (code+0<=11?labels[code+1]:"状态未知") "。按 W 打开助手，按 N 检查以太网服务的 DHCP。"
        if(raw(p,"airShare")~/^[0-5]$/)print "  无线与蓝牙    " sharing[1+raw(p,"airShare")] "。"
        if(raw(p,"airDirect")!="?" && raw(p,"airGather")!="?")
            print "  累计提交    直发 " raw(p,"airDirect") " 帧，拼接 " raw(p,"airGather") " 帧。实际通路请用无线助手测试。"
        if(code==6 && a!="address")print "  未确认无线地址，请检查 DHCP。"
        if(a=="address" && raw(p,"default4")!="wifi" && raw(p,"default6")!="wifi")print "  当前默认出口未确认是无线。可在 N24Air 中单独测试无线通路。"
        return
    }
    if(raw(p,"radio")=="off")print "  Wi-Fi 已关闭。可按 U 确认打开，或按 W 查看系统设置。"
    else if(a=="?")print "  未确认 Wi-Fi 接口。先用网线。W / F 引导须匹配 RTL8922AE，系统仍可能拒绝驱动。"
    else if(a=="down")print "  Wi-Fi 尚未连通。按 W 在系统设置中选网络，密码只输入系统窗口。"
    else if(a=="link")print "  Wi-Fi 有链路但未确认地址。先等几秒或按 N 查看 TCP/IP 与 DHCP 设置。"
    else if(a=="address"&&raw(p,"default4")!="wifi"&&raw(p,"default6")!="wifi")print "  Wi-Fi 有地址，但没有看到它承担默认路由。不能用当前联网结果证明无线通畅。"
}
function network(p,    i,k,rate){
    print "\n  网络    本地状态"
    for(i=1;i<=3;i++){
        k=wire[i];printf "  %s    %s",title[k],fmt(p,k)
        if(raw(p,k)!="?")printf "    IPv4 × %s    IPv6 × %s",fmt(p,k "4"),fmt(p,k "6")
        rate=raw(p,"mb");if(k=="lan"&&rate~/^[0-9]+$/)printf "    %d Mb/s",rate
        print ""
    }
    printf "  首个接口    %s    系统标为内置    %s\n",fmt(p,"primaryKind"),fmt(p,"internal")
    if(raw(p,"internal")=="no" || (raw(p,"primaryKind")!="?" && raw(p,"primaryKind")!="lan"))print "  未确认首个接口为内置有线网。可核对引导配置。无需重置网络或删除系统文件。"
    printf "  默认出口    IPv4 %s    IPv6 %s    DNS %s\n",fmt(p,"default4"),fmt(p,"default6"),fmt(p,"dns")
    print "  数字为有地址的活动接口数，IPv6 仅计可识别的全局单播。协商速率不代表网速。"
    if(raw(p,"path4")=="down" || raw(p,"path6")=="down")print "  某条默认路由仍指向断开的接口。请先排查服务顺序和断开的转接器。"
    if(raw(p,"lan")=="link")print "  有线网已连但未确认地址。请在网络设置里核对路由器与 DHCP 租约。"
    if(raw(p,"default4")=="phone"||raw(p,"default6")=="phone")print "  当前可能正在使用手机流量，请留意资费。"
    if(raw(p,"default4")=="tunnel"||raw(p,"default6")=="tunnel")print "  当前有隧道路由。单个测试不能归因于某张实体网卡。"
    if(raw(p,"dns")!="listed")print "  没有读到 DNS 服务器记录，请在系统网络设置里核对。"
    wireless(p)
}
function devices(p){
    printf "\n  活动屏幕 %s    USB 节点 %s    蓝牙 USB 候选 %s\n",fmt(p,"display"),fmt(p,"usb"),fmt(p,"usbBt")
    printf "  蓝牙 %s    已连接 %s    默认输出 %s    默认输入 %s\n",fmt(p,"bt"),fmt(p,"paired"),fmt(p,"out"),fmt(p,"in")
    if(raw(p,"btStep")~/^1[23]$/ && raw(p,"usbBt")=="1")
        print "  蓝牙交接    " (raw(p,"btHandoff")=="1"?"已回读控制器就绪标记。请实测配对。":raw(p,"btHandoff")=="0"?"控制器就绪标记未确认，请完全断电重试。":"尚无有效交接记录。")
    if(raw(p,"btStep")~/^([1-9]|1[0-3])$/)print "  N24BT    " btSteps[raw(p,"btStep")+0] "。"
    if(raw(p,"bt")=="off")print "  蓝牙开关关闭。按 B 打开蓝牙设置。"
    else if(raw(p,"bt")=="?" && raw(p,"usbBt")+0>0)print "  USB 看到了蓝牙候选，系统控制器状态未确认。可先用 R / T 引导单测。"
    else if(raw(p,"usbBt")=="0" && raw(p,"bt")=="?")print "  这次没读到匹配的板载蓝牙。请检查 USB 内部端口和启动入口。"
    if(raw(p,"bt")=="on"&&raw(p,"paired")=="0")print "  蓝牙已开，尚未看到连接的设备。按 B 连接并实际试用。"
    if(isbt(raw(p,"out"))&&isbt(raw(p,"in")))print "  蓝牙同时用于麦克风和耳机。通话音质受限时，按 I 将输入改成板载或 USB 麦克风。"
    if(raw(p,"out")=="none")print "  当前没有默认声音输出。按 O 选择，或按 A 打开声音设置。"
}
function assertions(p,    i,k){
    print "\n  电源    当前系统请求"
    for(i=1;i<=5;i++){
        k=raw(p,powers[i]);printf "  %s    %s\n",pn[i],(k=="1"?"有":k=="0"?"无":"未知")
    }
    if(raw(p,"idle")=="1"||raw(p,"system")=="1")print "  播放、备份或下载可能延后自动睡眠。结束这些任务后再查，不必强制退出系统服务。"
    print "  这里只显示当前请求，不能据此判定唤醒故障原因。"
}
function lost(k,     old,now,mid){
    old=raw(1,k);mid=raw(2,k);now=raw(3,k)
    if(old=="?"||now=="?"||old=="unknown"||now=="unknown")return "证据不足"
    if(old==now)return (mid!="?"&&mid!="unknown"&&old!=mid?"已回到原观察值":"观察值相同")
    if(old=="address"&&(now=="link"||now=="down"))return "地址未恢复"
    if(old~/^[0-9]+$/&&now~/^[0-9]+$/&&old+0>now+0)return "数量减少"
    if((k=="out"||k=="in")&&now=="none")return "接口消失"
    return "已变化"
}
function row(k){printf "  %s    %s  →  %s  →  %s    %s\n",title[k],fmt(1,k),fmt(2,k),fmt(3,k),lost(k)}
END {
    if(mode=="summary"){devices(1);network(1);assertions(1)}
    else if(mode=="compare"){
        if(phase!=3){print "  采样不完整。";exit 1}
        print "\n  复查    起点  →  第一次复查  →  等待后复查"
        for(i=1;i<=3;i++)row(wire[i])
        for(i=1;i<=n;i++)row(hardware[i])
        title["default4"]="IPv4 出口";title["default6"]="IPv6 出口";row("default4");row("default6")
        if(lost("out")=="接口消失" || (isbt(raw(1,"out")) && lost("out")=="已变化" && !isbt(raw(3,"out"))))print "  耳机未回到原输出。请先按 B 连接它，再按 O 选回输出。"
        if(lost("in")=="接口消失")print "  默认输入消失。按 I 确认麦克风，录音应用可能另有自己的设备选择。"
        if(lost("paired")=="数量减少")print "  蓝牙连接变少。键鼠可试 K / H 引导，普通配对先用 T / R。"
        if(lost("usbBt")=="数量减少")print "  蓝牙 USB 节点数量减少。先核对内部端口映射，再判断无线驱动。"
        if(lost("usb")=="数量减少")print "  部分 USB 节点未归位。先拿掉扩展坞，改接后置直连端口复测。"
        if(lost("display")=="数量减少")print "  屏幕数量减少。先试单屏直连与常规刷新率，再按 D 核对。"
        if(lost("lan")=="地址未恢复" || lost("wifi")=="地址未恢复")print "  网络地址未恢复。按 N 核对 TCP/IP 和服务顺序。"
        print "  数量相同不能证明是原设备。请分别测试键鼠、声音与实际上网。"
    }
}
