# Only fixed labels, sanitized enumerations and bounded numbers are shown.
BEGIN {
    FS="="
    fields="ActiveScreens MainScreen Refresh100 Output OutputTransport OutputChannels OutputHz Input InputTransport InputChannels InputHz USB Radio BT BTConnected LANPorts LANLink LANIPv4 LANMbps WiFiPorts WiFiLink WiFiIPv4 PhonePorts PhoneLink PhoneIPv4 Trim"
    n=split(fields,f," ")
    split("活动显示器 主屏像素 刷新频率 默认输出 输出类型 输出声道 输出采样率 默认输入 输入类型 输入声道 输入采样率 USB节点 蓝牙候选 蓝牙开关 蓝牙已连接 以太网口 有线链路 有线IPv4 协商速率 无线接口 无线链路 无线IPv4 手机USB接口 手机USB链路 手机USB的IPv4 870EVO的TRIM",label," ")
    for(i=1;i<=n;i++)allow[f[i]]=1
    split("active none unknown on off Yes No builtin hdmi displayport bluetooth ble usb pci virtual airplay aggregate other",keys," ")
    split("可用 未就绪 未知 开 关 开 关 内置 HDMI DP 蓝牙 低功耗蓝牙 USB PCI 虚拟 AirPlay 聚合 其他",words," ")
    for(i in keys)dict[keys[i]]=words[i]
}
NF==2 && ($1 in allow){
    side=(FILENAME==ARGV[1]?1:2);k=$1;v=$2
    if(++seen[side,k]>1){val[side,k]="";next}
    if(k=="MainScreen"){
        if(v~/^[1-9][0-9]*x[1-9][0-9]*$/&&length(v)<=11)val[side,k]=v
    } else if(k~/^(Input|Output)(Transport)?$/ || k=="BT" || k=="Trim"){
        if(v in dict)val[side,k]=dict[v]
    } else if(v~/^[0-9]+$/ && length(v)<=6){
        if(k=="Refresh100")val[side,k]=sprintf("%.2f Hz",v/100)
        else if(k~/Hz$/)val[side,k]=sprintf("%d Hz",v)
        else if(k=="LANMbps")val[side,k]=sprintf("%d Mb/s",v)
        else val[side,k]=sprintf("%d",v)
    }
}
function show(side,k){return length(val[side,k])?val[side,k]:"未知"}
END {
    compare=(wake!="skip")
    if(wake=="paired")print "系统日志出现本次睡眠与正常唤醒。仍需验证外设和桌面是否恢复。"
    else if(wake=="repeat")print "两次采集对比，未要求验证睡眠。"
    else if(compare)print "未确认本次睡眠与唤醒配对。只比较两次观察，不判断唤醒成功。"
    else print "硬件状态    第一次观察"
    print ""
    for(i=1;i<=n;i++){
        k=f[i];a=show(1,k);b=show(2,k)
        if(!compare){print "    " label[i] "    " a;continue}
        changed=(a!=b)
        if(changed)changes++
        if(a=="未知"||b=="未知")unknown++
        print (changed?"  * ":"    ") label[i] "    " a "  →  " b
    }
    print ""
    if(compare)print "变化项目    " (changes+0) "    至少一次未知    " (unknown+0)
    last=compare?2:1
    if(show(last,"Output")!="可用")print "声音    在系统设置中检查默认输出。可换 USB 声卡验证，板载声卡需核对布局。"
    if(show(last,"Radio")!="1"||show(last,"BT")!="开")print "蓝牙    先查内置 USB 端口，再用 T 或 R 复测。开启状态不代表已配对。"
    if(show(last,"BT")=="开"&&show(last,"BTConnected")!="未知")print "连接    数量来自系统的已连接列表，不能确定设备归属。请操作键鼠或播放声音验证。"
    if(show(last,"LANLink")=="0")print "有线    检查网线、交换机和以太网设置。"
    if(show(last,"WiFiLink")=="0")print "无线    接口未连上。优先使用有线，已匹配模块可用 F 或 W 复测。"
    if(show(last,"PhonePorts")!="未知"){
        if(show(last,"PhoneLink")=="0")print "手机    系统列出 USB 网络服务但链路未激活。检查数据线、个人热点和信任提示，留意流量费用。"
        else if(show(last,"PhoneIPv4")=="0")print "手机    未确认可用 IPv4。检查网络设置中的 iPhone USB 或 iPad USB。"
        else if(show(last,"PhoneIPv4")!="未知")print "手机    观察到活动的 USB 网络和非自分配 IPv4。实际路由、流量和上网能力需另查。"
    }else if((show(last,"WiFiIPv4")=="0"||show(last,"WiFiIPv4")=="未知")&&(show(last,"LANIPv4")=="0"||show(last,"LANIPv4")=="未知"))print "联网    优先接网线。桌面也可测试 iPhone USB 个人热点，注意流量费用。"
    if(show(last,"Trim")=="关")print "SATA    系统报告 TRIM 关闭。本工具不会更改磁盘或电源策略。"
    print "链路和 IPv4 为接口数量，不含地址。忽略 169.254 等自分配地址，未探测外网。"
    print "相同的数量无法证明是同一设备。刷新率未知时，请查看显示器设置。"
}
