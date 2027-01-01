#!/bin/bash
# Runs in the user's visible Terminal. No privileged work, daemon, logging or
# credentials. No startup disk operations. Player has a separate download prompt.
set -u
export PATH=/usr/bin:/bin:/usr/sbin:/sbin LANG=en_US.UTF-8 LC_ALL=C
umask 077
cd "$(dirname "$0")" || exit 1
dir=$(pwd -P)
[ "$(/usr/bin/id -u)" != 0 ] && [ "$(/usr/bin/uname -m)" = x86_64 ] || { echo '请从 Intel 架构的普通用户桌面运行。';exit 1; }
case "$(/usr/bin/sw_vers -productVersion)" in 15.*) :;; *) echo '此版只面向 macOS Sequoia 15。';exit 1;; esac
[ -t 0 ] && [ -t 1 ] || { echo '请打开终端窗口。';exit 1; }
for tool in Audio Observe.awk Report.awk N24Probe Player.command;do
    [ -f "$dir/$tool" ] && [ ! -L "$dir/$tool" ] || { echo '助手目录不完整。';exit 1; }
done
pane(){
    local link hint
    case "$1" in
        a) link=com.apple.Sound;hint=声音;;
        b) link=com.apple.BluetoothSettings;hint=蓝牙;;
        w) link=com.apple.Wi-Fi-Settings.extension;hint=Wi-Fi;;
        n) link=com.apple.Network;hint=网络;;
        d) link=com.apple.Displays-Settings.extension;hint=显示器;;
        f) link='com.apple.Accessibility?Display';hint='辅助功能 → 显示';;
        *) return 1;;
    esac
    printf '  请在系统设置中查看 %s。若未自动定位，请用左侧搜索框。\n' "$hint"
    /usr/bin/open "x-apple.systempreferences:$link" 2>/dev/null ||
        /usr/bin/open '/System/Applications/System Settings.app' 2>/dev/null ||
        echo '  请从苹果菜单手动打开系统设置。'
}
controller(){
    local data total state count
    data=$(/usr/sbin/system_profiler -timeout 8 -json SPBluetoothDataType 2>/dev/null) || return 0
    # Do not pass raw JSON via the process argument list or a disk file.
    total=$(printf '%s' "$data" | /usr/bin/plutil -extract SPBluetoothDataType raw -expect array -o - -) || return 0
    [ "$total" = 1 ] || return 0
    state=$(printf '%s' "$data" | /usr/bin/plutil -extract SPBluetoothDataType.0.controller_properties.controller_state raw -expect string -o - -) || return 0
    case "$state" in
        attrib_on)
            echo 'BT=on'
            count=$(printf '%s' "$data" | /usr/bin/plutil -extract SPBluetoothDataType.0.device_connected raw -expect array -o - -) || return 0
            [[ "$count" =~ ^(0|[1-9][0-9]?)$ ]] && printf 'BTCount=%s\n' "$count";;
        attrib_off) echo 'BT=off';;
    esac
}
# Ask only for the one interface that the hardware list names as Wi-Fi.
radio_name(){
    printf '%s\n' "$1" | /usr/bin/awk '
        /^Hardware Port:/ {ok=($0~/^Hardware Port: (Wi-Fi|AirPort)[[:space:]]*$/);if(ok)heads++;next}
        /^Device:/ {
            if($2~/^en[0-9]+$/ && length($2)<=6 && NF==2){
                used[$2]++
                if(ok){name=$2;count++}
            }
            ok=0
        } END{if(heads==1 && count==1 && used[name]==1) print name}'
}
radio_power(){
    local radio
    radio=$(radio_name "$1") || return 1
    if [[ "$radio" =~ ^en[0-9]+$ ]];then /usr/sbin/networksetup -getairportpower "$radio";fi
}
get_radio(){
    local list name state
    list=$(/usr/sbin/networksetup -listallhardwareports 2>/dev/null) || return 1
    name=$(radio_name "$list") || return 1
    [[ "$name" =~ ^en[0-9]+$ ]] || return 1
    state=$(/usr/sbin/networksetup -getairportpower "$name" 2>/dev/null) || return 1
    case "$state" in
        "Wi-Fi Power ($name): Off")echo "$name off";;
        "Wi-Fi Power ($name): On")echo "$name on";;
        *)return 1;;
    esac
}
enable_radio(){
    local first answer name
    first=$(get_radio) || { echo '  无法确认唯一 Wi-Fi 接口和开关。可按 W 打开系统设置。';return 0; }
    case "$first" in *" on")echo '  Wi-Fi 开关已经打开。按 W 选择网络。';return 0;;esac
    name=$(printf '%s\n' "$first" | /usr/bin/awk '{print $1}')
    [[ "$name" =~ ^en[0-9]+$ ]] && [ "$first" = "$name off" ] || return 1
    echo '  当前 Wi-Fi 关闭。打开后系统可能自动加入已知网络。可在系统设置中再次关闭。'
    printf '  输入 Y 打开 Wi-Fi，其他键取消    '
    IFS= read -r answer || return 0
    case "$answer" in y|Y) :;; *) echo '  已取消。';return 0;;esac
    [ "$(get_radio)" = "$first" ] || { echo '  接口或开关已改变，已取消。';return 0; }
    if /usr/sbin/networksetup -setairportpower "$name" on >/dev/null 2>&1 && [ "$(get_radio)" = "$name on" ];then
        echo '  Wi-Fi 已打开并回读。按 W 选网络，再用 V 测试。'
    else echo '  未能回读开启状态。按 W 在系统设置中确认。';fi
}
# Read the built-in flag on the actual en0 interface. Device names and other
# IORegistry properties stay in this pipeline. Never join across two records.
primary_flag(){
    (
        set -o pipefail
        /usr/sbin/ioreg -r -c IONetworkInterface -l -d 1 -w 0 | /usr/bin/awk '
         function finish(){
            if(target){
                hits++
                if(names==1 && flags==1 && result!="")value=result
            }
            target=names=flags=0;result=""
         }
         /<class [^,> ]+[,> ]/{finish();active=1;next}
         active && /"BSD Name" *=/ {names++;if(/"BSD Name" *= *"en0"[[:space:]]*$/)target=1;next}
         active && /"IOBuiltin" *=/ {
            flags++
            if(/"IOBuiltin" *= *Yes[[:space:]]*$/)result="yes"
            if(/"IOBuiltin" *= *No[[:space:]]*$/)result="no"
         }
         END{finish();if(hits==1 && value!="")print "Builtin=" value}'
    )
}
usb_count(){
    /usr/sbin/ioreg -r -c IOUSBHostDevice -l -d 1 | /usr/bin/awk -v mode=btpanel -f "$dir/Observe.awk"
}
air_listing()(
    set -o pipefail
    /usr/sbin/ioreg -r -c N24AirController -l -d 2 -w 0 2>/dev/null |
        /usr/bin/awk -v mode=air -f "$dir/Observe.awk"
)
input_window(){
    local app
    app="$HOME/Desktop/N24Input 键鼠助手.app"
    if [ -d "$app" ] && [ ! -L "$HOME/Desktop" ] && [ ! -L "$app" ] &&
       [ ! -L "$app/Contents" ] && [ ! -L "$app/Contents/MacOS" ] &&
       [ -f "$app/Contents/Info.plist" ] && [ ! -L "$app/Contents/Info.plist" ] &&
       [ -x "$app/Contents/MacOS/InputDesk" ] && [ ! -L "$app/Contents/MacOS/InputDesk" ] && (
            cd "$app/Contents" || exit 1
            /usr/bin/shasum -a 256 -c - >/dev/null <<'N24_INPUT_CHECK'
3c39628ab73c107d29ab355c5fe8723c6630a8820198f9710317d3da3badfc86  Info.plist
af63e3d6afd5ea4d9b03d01b39c1ab9d481d7e8577bfded3a3453e1f0d202c36  MacOS/InputDesk
N24_INPUT_CHECK
        );then
        /usr/bin/open "$app" || echo '  请从桌面打开 N24Input 键鼠助手。'
    else
        echo '  未找到本版键鼠助手。请用同版介质上的 POST 安装键鼠助手，或手动打开已验证的副本。'
    fi
}
air_window(){
    local kind app
    kind=$(air_listing) || kind=""
    if [ -z "$kind" ];then
        if [ "$1" = w ];then pane w;else enable_radio;fi
        return
    fi
    app="$HOME/Desktop/N24Air 无线助手 1.9.app"
    if [ -d "$app" ] && [ ! -L "$HOME/Desktop" ] && [ ! -L "$app" ] &&
       [ ! -L "$app/Contents" ] && [ ! -L "$app/Contents/MacOS" ] &&
       [ -f "$app/Contents/Info.plist" ] && [ ! -L "$app/Contents/Info.plist" ] &&
       [ -x "$app/Contents/MacOS/AirDesk" ] && [ ! -L "$app/Contents/MacOS/AirDesk" ] && (
            cd "$app/Contents" || exit 1
            /usr/bin/shasum -a 256 -c - >/dev/null <<'N24_AIR_CHECK'
106079a922457d4ace90777ae43a024eb5ce4b4af372b345f9e782d17c7065f7  Info.plist
b463eae0dadbc53b857945b860730c994729b2600fb8ea15796bc27f898ef770  MacOS/AirDesk
N24_AIR_CHECK
        );then
        /usr/bin/open "$app" || echo '  请从桌面打开 N24Air 无线助手。'
    else
        echo '  已识别 N24Air。请用同版介质上的 POST 安装无线助手，或手动打开已验证的副本。'
    fi
    echo '  助手里先点“检查网口”核对 DHCP，再点“刷新列表”选网。手填名称无需位置许可。'
}
snapshot(){
    local ports sound builtin
    {
        ports=$(/usr/sbin/networksetup -listallhardwareports) || ports=""
        printf '#N24:ports\n%s\n' "$ports"
        echo '#N24:air'; air_listing || :
        echo '#N24:links'; /sbin/ifconfig -a
        echo '#N24:route4'; /sbin/route -n get -inet default
        echo '#N24:route6'; /sbin/route -n get -inet6 default
        echo '#N24:dns'; /usr/sbin/scutil --dns
        echo '#N24:power'; radio_power "$ports"
        builtin=$(primary_flag) || builtin=""
        printf '#N24:ethernet\n%s\n' "$builtin"
        echo '#N24:usb'; usb_count
        sound=$("$dir/Audio" status) || sound=""
        printf '#N24:audio\n%s\n#N24:display\n%s\n' "$sound" "$sound"
        echo '#N24:assert'; /usr/bin/pmset -g assertions
        echo '#N24:radio'; controller
    } 2>/dev/null | /usr/bin/awk -f "$dir/Observe.awk"
}
wake_check(){
    /usr/bin/pmset -g log 2>/dev/null | /usr/bin/awk -v start="$1" '
        $1~/^[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]$/ && $2~/^[0-9][0-9]:[0-9][0-9]:[0-9][0-9]$/ {
            now=$1 $2;gsub(/[-:]/,"",now)
            if(length(start)!=19 || $3!=substr(start,15) || now+0<=substr(start,1,14)+0)next
            if($4=="Sleep" && /Entering Sleep state/){sleepStart=now;normal=0}
            if(sleepStart && now+0>sleepStart+0 && $4=="Wake" && /Wake from /){normal=1;sleepStart=0}
        }
        END{print normal ? "paired" : "unknown"}'
}
compare(){
    local before second settled kind start wake answer
    echo '  先保存工作。睡眠后可能黑屏，准备好直连的有线键鼠。'
    printf '  S 手动睡眠对照    R 重新连接设备前后对照    回车返回    '
    IFS= read -r kind || return 0
    case "$kind" in s|S|r|R) :;; *)return 0;;esac
    echo '  正在读取起点…'
    before=$(snapshot) || return 1
    start=$(/bin/date '+%Y%m%d%H%M%S%z')
    case "$kind" in
        s|S) echo '  从苹果菜单自行选睡眠。唤醒解锁后，在这里按回车。';;
        *) echo '  可重连蓝牙、重新插拔测试耳机或网线。请勿拔下系统盘。操作后按回车。';;
    esac
    IFS= read -r answer || return 0
    echo '  第一次复查…'
    second=$(snapshot) || return 1
    echo '  再等 15 秒，让网卡和耳机有机会重新连接。'
    /bin/sleep 15 || return 1
    settled=$(snapshot) || return 1
    case "$kind" in
        s|S)
          wake=$(wake_check "$start")
          if [ "$wake" = paired ];then echo '  日志中有本次睡眠与正常唤醒记录。'
          else echo '  未能核实本次正常唤醒，只对比三次观察。';fi;;
    esac
    printf '%s\n#second\n%s\n#settled\n%s\n' "$before" "$second" "$settled" | /usr/bin/awk -v mode=compare -f "$dir/Report.awk"
}
software(){
    local answer codec name result
    echo '  保存工作后再试。H.264 和 HEVC 各用一帧 720p 色条，只请求软件解码。'
    echo '  每种格式独立测试 3 次。成功不代表长片流畅、硬解可用或受保护视频可播放。'
    printf '  输入 Y 测试，其他键取消    '
    IFS= read -r answer || return 0
    case "$answer" in y|Y) :;; *)return 0;;esac
    for codec in h264 hevc;do
        if [ "$codec" = h264 ];then name=H264;else name=HEVC;fi
        printf '  正在检查 %s…\n' "$name"
        if result=$("$dir/N24Probe" "soft-$codec" 2>/dev/null) &&
           printf '%s\n' "$result" | /usr/bin/awk -v code="$name" '
            NR==1 && $0==code " SOFTWARE_REQUEST result=PASS status=0 callback=1 callback_status=0 ycbcr7=1 VideoToolboxHardware=0"{good=1}
            NR==2 && $0=="SoftwareOnly=" code " completed=3 target=3"{done=1}
            END{exit !(NR==2 && good && done)}';then
            printf '  %s    3 / 3 通过，确认系统软件解码及七组色条值。\n' "$name"
        else
            printf '  %s    本次未确认系统软解。可按 P 用 VLC 试播本地视频。\n' "$name"
        fi
    done
}
stereo(){
    local answer
    echo '  先暂停播放，调低音量并摘下耳机。声音经当前默认输出播放，设备重连可能改变输出。'
    printf '  输入 Y 试听 2 秒轻音，先左后右，其他键取消    '
    IFS= read -r answer || return 0
    case "$answer" in y|Y) :;; *)return 0;;esac
    (
        local slot
        slot=$(/usr/bin/mktemp -d /tmp/n24-sound.XXXXXXXX) || exit 1
        trap '/bin/rm -f "$slot/LR.wav"; /bin/rmdir "$slot" 2>/dev/null || :' EXIT
        set -C
        "$dir/N24Probe" stereo > "$slot/LR.wav" &&
            [ "$(/usr/bin/wc -c < "$slot/LR.wav")" -eq 384044 ] &&
            /usr/bin/afplay "$slot/LR.wav"
    ) && echo '  播放命令结束。请自行确认左右声道，按 O 切换输出。' ||
        echo '  试听未完成。按 A 核对输出和声道。'
}
display_info(){
    local facts
    if facts=$("$dir/N24Probe" devices 2>/dev/null);then
        printf '%s\n' "$facts" | /usr/bin/awk -F= '
          $1=="MainScreen" && $2~/^[1-9][0-9]*x[1-9][0-9]*$/ && length($2)<=11 && NF==2 {
              split($2,p,"x");if(p[1]+0<=65536&&p[2]+0<=65536){main=$2;mn++}
          }
          $1=="Refresh100" && $2~/^[0-9]+$/ && $2+0>0 && $2+0<=200000 && NF==2 {hz=$2/100;hn++}
          $1=="ActiveScreens" && $2~/^[0-9]+$/ && $2+0<=32 && NF==2 {n=$2+0;nn++}
          END{
            printf "  活动屏幕 %s    主屏报告尺寸 %s    刷新率 %s\n",(nn==1?n:"未知"),(mn==1?main:"未知"),(hn==1?sprintf("%.2f Hz",hz):"未知")
            if(nn==1&&n>1)print "  先用单屏排查黑屏或唤醒，再逐个接回其他显示器。"
            if(hn==1&&hz>75)print "  高刷新率不稳定时，可在系统列出的选项中尝试固定 60 Hz。"
          }'
    fi
    echo '  先试直连和显示器支持的标准模式。不会自动修改分辨率或刷新率。'
    pane d
}
net_view(){
    local ports links route4 route6
    ports=$(/usr/sbin/networksetup -listallhardwareports 2>/dev/null) || return 1
    links=$(/sbin/ifconfig -a 2>/dev/null) || return 1
    route4=$(/sbin/route -n get -inet default 2>/dev/null) || route4=""
    route6=$(/sbin/route -n get -inet6 default 2>/dev/null) || route6=""
    printf '#N24:ports\n%s\n#N24:links\n%s\n#N24:route4\n%s\n#N24:route6\n%s\n' "$ports" "$links" "$route4" "$route6"
    echo '#N24:air'; air_listing || :
}
web_path(){
    printf '#N24:via %s\n%s\n' "$1" "$2" | /usr/bin/awk -v mode=web -f "$dir/Observe.awk"
}
check_web(){
    local answer result before after start finish
    echo '  此项单独访问 https://www.apple.com/library/test/success.html。'
    echo '  Apple 可看到来源地址。可能使用手机流量。测试不发送设备报告或标识。'
    printf '  输入 Y 检查一次 HTTPS，其他键取消    '
    IFS= read -r answer || return 0
    case "$answer" in y|Y) :;; *) echo '  未发出请求。';return 0;;esac
    before=$(net_view) || before=""
    if result=$( set -o pipefail
         /usr/bin/curl --disable --silent --proto '=https' --max-time 12 --connect-timeout 6 --max-filesize 4096 --fail \
             --write-out '\nN24=%{http_code} %{local_ip}\n' 'https://www.apple.com/library/test/success.html' 2>/dev/null |
             /usr/bin/awk '
                {if(NR>1)body=body prev;prev=$0}
                END{gsub(/[[:space:]]/,"",body);body=tolower(body);
                    if(prev!~/^N24=200( [a-fA-F0-9.:]+)?$/||!(body=="success"||body=="<html><head><title>success</title></head><body>success</body></html>"))exit 1
                    split(prev,a," ");if(length(a[2])<=39)print a[2]}'
       );then
       after=$(net_view) || after=""
       start=$(web_path "$result" "$before") || start=""
       finish=$(web_path "$result" "$after") || finish=""
       echo '  已通过系统网络访问 Apple 测试页。'
       [ "$start" = "$finish" ] || start=""
       case "$start" in
           wifi/en*)echo '  此次请求的本机地址和前后默认路由均对应 Wi-Fi。';;
           phone/en*)echo '  此次请求的本机地址和前后默认路由均对应手机 USB。';;
           lan/en*)echo '  此次请求的本机地址和前后默认路由均对应有线网。';;
           *)echo '  未能确定实际接口。可能存在隧道、代理、地址重复或路由切换。';;
       esac
    else echo '  未确认 Apple 测试页。请核对路由、时间、DNS 或网络登录页。本助手不会忽略证书错误。';fi
}
graphics(){
    local answer result
    echo '  将在独立进程中依次检查 Metal 计算、离屏绘制、显存传输和屏幕呈现。请勿遮挡测试窗口。实验显卡可能黑屏或重启，请先保存工作。'
    printf '  输入 Y 运行，其他键取消    '
    IFS= read -r answer || return 0
    case "$answer" in y|Y) :;; *)return 0;;esac
    echo '  正在检查单卡与活动显示的关联，计算 8 轮…'
    if result=$("$dir/N24Probe" metal 2>/dev/null) &&
       [ "$(printf '%s\n' "$result" | /usr/bin/grep -Fxc 'MetalCompute=PASS_1002_743F_WITH_ACTIVE_DISPLAY')" = 1 ] &&
       [ "$(printf '%s\n' "$result" | /usr/bin/grep -Fxc 'MetalChecked=8388608 mismatches=0 checksum=0040009472239a00')" = 1 ];then
        echo '  当前 743F 设备关联活动显示，8 轮计算已通过。正在绘制…'
    else
        echo '  计算或显示关联尚未通过，跳过绘制。请在体检中查看详细结果。'
        return 0
    fi
    if result=$("$dir/N24Probe" draw 2>/dev/null) &&
       [ "$(printf '%s\n' "$result" | /usr/bin/grep -Fxc 'RenderResult=PASS_1002_743F_WITH_ACTIVE_DISPLAY')" = 1 ] &&
       [ "$(printf '%s\n' "$result" | /usr/bin/grep -Fxc 'RenderChecked=921600 frames=4 pixels=640x360 rgba8=1 mismatches=0 checksum=af177b2b8e726400')" = 1 ];then
        echo '  4 帧离屏绘制像素全部吻合。正在检查双队列显存传输…'
        if result=$("$dir/N24Probe" transfer 2>/dev/null) &&
           [ "$(printf '%s\n' "$result" | /usr/bin/grep -Fxc 'TransferResult=PASS_1002_743F_WITH_ACTIVE_DISPLAY')" = 1 ] &&
           [ "$(printf '%s\n' "$result" | /usr/bin/grep -Fxc 'TransferChecked=50331648 queues=2 rounds=6 private=1 guards=ok mismatches=0 checksum=005ffff854e00000')" = 1 ];then
            echo '  双队列 48 MiB 回读和边界检查通过。请观察小窗口，八根色条会逐一亮起。'
            if result=$("$dir/N24Probe" present 2>/dev/null) &&
               [ "$(printf '%s\n' "$result" | /usr/bin/grep -Fxc 'PresentResult=PASS_1002_743F_ONSCREEN')" = 1 ] &&
               [ "$(printf '%s\n' "$result" | /usr/bin/grep -Fxc 'PresentChecked=1179648 frames=8 pixels=512x288 bgra8=1 timestamps=8 skipped=0 checksum=6f4c1fde8a4d3968')" = 1 ];then
                echo '  8 帧屏幕呈现时间及像素回读通过。仍需目视核对色条、日常应用、冷启动和唤醒。'
            else echo '  未能确认屏幕呈现。请保持测试窗口可见，用直连单屏重试，并保留完整体检报告。';fi
        else echo '  未能确认显存传输。请用完整体检保留分阶段的结果。';fi
    else echo '  未能确认绘制，不能据此认定桌面加速稳定。';fi
}
# Only fixed bundle IDs and versions; never echo a kmutil line or a sysctl value.
driver_state()(
    set -o pipefail
    /usr/bin/kmutil showloaded 2>/dev/null | /usr/bin/awk '
        BEGIN {
            ids["org.navi24lab.N24Radeon"]="card"; want["card"]="(1.2.0)"
            ids["org.navi24lab.N24BT"]="n24bt"; want["n24bt"]="(1.2.0)"
            ids["io.github.gethackbook.radeon"]="hbr"; want["hbr"]="(0.2.2)"
            ids["as.vit9696.WhateverGreen"]="weg"; want["weg"]="(1.7.1)"
            ids["org.navi24lab.N24Ether"]="ether"; want["ether"]="(1.0.0)"
            ids["com.insanelymac.RTL812xLucy"]="lan"; want["lan"]="(1.1.402)"
            ids["com.insanelymac.LucyRTL8125Ethernet"]="old"; want["old"]="(1.2.500)"
            ids["org.navi24lab.N24ALC"]="codec"; want["codec"]="(1.0.0)"
            ids["org.navi24lab.N24Zen"]="meter"; want["meter"]="(1.0.0)"
            ids["as.vit9696.AppleALC"]="alc"; want["alc"]="(1.9.8)"
            ids["org.navi24lab.N24Air"]="air"; want["air"]="(1.2.0)"
            ids["com.senmiko.AirportRTW"]="wlan"; want["wlan"]="(2.3.3)"
            ids["com.realtek.RealtekBluetoothFirmware"]="bt"; want["bt"]="(1.0.3)"
            ids["com.realtek.RealtekBTPatcher"]="patch"; want["patch"]="(1.0.3)"
            ids["as.acidanthera.BlueToolFixup"]="blue"; want["blue"]="(2.7.2)"
            ids["com.dinovn.AMDZenPM"]="pm"; want["pm"]="(0.0.4)"
            ids["com.dinovn.AMDZenSMC"]="smc"; want["smc"]="(0.0.4)"
            ids["as.vit9696.VirtualSMC"]="vsmc"; want["vsmc"]="(1.3.8)"
            ids["as.vit9696.Lilu"]="lilu"; want["lilu"]="(1.7.2)"
            ids["as.vit9696.RestrictEvents"]="rev"; want["rev"]="(1.1.6)"
        }
        {
            for(i=1;i<=NF;i++)if($i in ids){
                k=ids[$i]
                seen[k]++
                if(i<NF && $(i+1)==want[k])valid[k]++
            }
        }
        function present(k){return (seen[k]==1 && valid[k]==1)}
        function state(k){return present(k)?"已加载":(seen[k]?"版本或数量异常":"未确认")}
        END{
            if(!length_seen()){
                print "  系统没有返回可识别的扩展列表，无法判断驱动加载状态。"
                exit 1
            }
            print "  驱动记录    按系统加载列表和版本核对，仍需测试实物。"
            print "  核心        Lilu " state("lilu") "    VirtualSMC " state("vsmc") "    RestrictEvents " state("rev")
            if((seen["weg"] && (seen["hbr"]||seen["card"])) || (seen["card"]&&seen["hbr"]))print "  显卡        两套显卡扩展同时出现。先用 S 回退并检查 EFI。"
            else if(seen["weg"])print "  显卡        WhateverGreen " state("weg") "，基础显示配置不验证 Metal。"
            else if(seen["card"])print "  显卡        N24Radeon " state("card") "。用 G 测计算、绘制和传输，扩展加载不能证明加速。"
            else print "  显卡        HackbookRadeon " state("hbr") "，用 G 测计算、绘制和传输。"
            if(seen["ether"] && (seen["lan"]||seen["old"]))print "  有线        N24Ether 与上游扩展同时出现。请用 A 回退并核对配置。"
            else if(seen["ether"])print "  有线        N24Ether " state("ether") "，按 1 确认速率，按 2 对比拔插网线前后。"
            else if(seen["old"] && seen["lan"])print "  有线        发现两代网卡扩展，先用 S 检查引导配置。"
            else if(seen["old"])print "  有线        LucyRTL8125Ethernet " state("old") "，旧版回退。"
            else print "  有线        RTL812xLucy " state("lan") "，异常时可试 V 的 N24Ether，或用 A 对照。"
            if(seen["codec"] && seen["alc"])print "  板载音频    出现重复的音频扩展，请回到 B 并检查配置。"
            else if(seen["codec"])print "  板载音频    N24ALC " state("codec") "。请实测前后面板、输入与唤醒。"
            else print "  板载音频    AppleALC " state("alc") "，冷启动无声可在下次启动试 D。"
            if(seen["air"]&&seen["wlan"])print "  无线        两个驱动同时出现，请改用独立入口并检查 EFI。"
            else if(seen["air"])print "  无线        N24Air " state("air") "。用桌面无线助手连接，设备在系统中显示为以太网。"
            else print "  无线        AirportRTW " state("wlan") "，按 1 核对网口和路由，协商不稳可试 Y。"
            if(seen["n24bt"]&&seen["bt"])print "  蓝牙        同时发现两套固件扩展，请用 A 回退并检查 EFI。"
            else if(seen["n24bt"])print "  蓝牙        N24BT " state("n24bt") "    BlueToolFixup " state("blue") "    补丁 " state("patch") "。需实测配对和唤醒。"
            else if(present("bt")&&present("blue")&&present("patch"))print "  蓝牙        三个扩展已加载，仍需配对和唤醒测试，空闲后断开可试 J。"
            else if(seen["bt"]||seen["blue"]||seen["patch"])print "  蓝牙        固件 " state("bt") "    BlueToolFixup " state("blue") "    补丁 " state("patch")
            else print "  蓝牙        未确认加载。可在启动菜单单独试 R 或 T。"
            if(seen["meter"]){
                if(present("meter")&&!seen["pm"]&&!seen["smc"])exit 57
                print "  CPU         功耗扩展版本不符或重复，跳过采样。"
                exit 1
            }
            if(!seen["pm"]&&!seen["smc"]){
                print "  CPU         本次没有传感器扩展记录，可在 P 或 Z 中检查。"
                exit 1
            }
            if(!present("pm")||!present("smc")||!present("vsmc")||!present("lilu")){
                print "  CPU         传感器依赖或版本不完整，跳过采样。"
                exit 1
            }
        }
        function length_seen(   x){for(x in seen)return 1;return 0}'
)
zen_read(){
    local reason final heat power peak busy
    reason=$(/usr/sbin/sysctl -n kern.amdzen.block_reason 2>/dev/null) || reason=""
    if [ "$reason" != readonly ];then
        echo '  CPU         未确认传感器处于只读模式。跳过读取，请回 B 或 A。'
        return 0
    fi
    heat=$(/usr/sbin/sysctl -n kern.amdzen.tdie_mc 2>/dev/null) || heat=""
    power=$(/usr/sbin/sysctl -n kern.amdzen.pkg_power_mw 2>/dev/null) || power=""
    peak=$(/usr/sbin/sysctl -n kern.amdzen.freq_max_mhz 2>/dev/null) || peak=""
    busy=$(/usr/sbin/sysctl -n kern.amdzen.busy_permille 2>/dev/null) || busy=""
    final=$(/usr/sbin/sysctl -n kern.amdzen.block_reason 2>/dev/null) || final=""
    if [ "$final" != readonly ];then
        echo '  CPU         采样后的只读状态不一致，本次结果已丢弃。'
        return 0
    fi
    printf '%s\n' "$heat" "$power" "$peak" "$busy" | /usr/bin/awk '
        {if($0!~/^[0-9]+$/ || length($0)>6)bad=1; n[NR]=$0+0}
        END{
            if(bad||NR!=4||n[1]<=0||n[1]>125000||n[2]<=0||n[2]>500000||n[3]<=0||n[3]>8000||n[4]>1000){
                print "  CPU         读数不全或越界，本次不显示。";exit
            }
            printf "  CPU 只读    Tdie %.1f °C    封装 %.1f W    最高有效频率 %d MHz    平均 C0 %.1f%%\n",n[1]/1000,n[2]/1000,n[3],n[4]/10
            print "  以上为驱动最近一次采样值，可能存在偏差。未调整电压、频率或风扇。"
        }'
}
board_audio(){
    /usr/sbin/ioreg -r -c N24ALC -d 1 -l -w 0 2>/dev/null | /usr/bin/awk '
        /<class N24ALC[, >]/{n++}
        $1=="\"N24AudioState\"" && $2=="=" && $3~/^[1-7]$/{s=$3;sn++}
        $1=="\"N24AudioCodec\"" && $2=="=" && $3~/^(283906592|283906408)$/{c=$3;cn++}
        $1=="\"N24AudioLayout\"" && $2=="=" && $3~/^(1|2|3|5|7|11|20|69)$/{l=$3;ln++}
        END{
            if(n!=1 || sn!=1 || cn!=1 || ln!=1 || (l==69 && c!=283906592))exit
            print "  音频布局    " (c==283906592?"ALC1220":"S1220A") "    " l "    " \
              (s==1?"已匹配，等待插孔配置":s==2?"已写入启动配置":s==3?"已配置启动与唤醒":s==4?"最近一次唤醒配置已恢复":s==5?"配置失败，回 B 检查":s==6?"唤醒恢复失败，回 B 检查":"本次不使用插孔配置")
        }' || :
}
package_read(){
    local data
    echo '  CPU         N24Zen 只读采样约 4 秒。不会修改功耗、频率或电压。'
    if data=$("$dir/N24Probe" power 2>/dev/null) &&
       printf '%s\n' "$data" | /usr/bin/awk '
          NR==1 && NF==3 && $1=="N24Zen" && $2~/^[1-9][0-9]*$/ && length($2)<=6 &&
          $2>=100 && $2<=350000 && $2%100==0 && $3~/^[3-8][0-9][0-9][0-9]$/ && $3<=8000 {p=$2;t=$3}
          END{if(NR!=1 || !p || !t)exit 1
              printf "  CPU 只读    近 %.2f 秒封装平均功耗 %.1f W。仅供比较，不能替代温度读数。\n",t/1000,p/1000}';then
        return 0
    fi
    echo '  CPU         本次没有有效功耗样本。请确认型号与本机登录状态，唤醒或重复读取后请等 10 秒。'
}
drivers(){
    local result=0
    driver_state || result=$?
    board_audio
    case "$result" in 0)zen_read;; 57)package_read;; esac
}
hold(){
    local t answer
    printf '  仅在本窗口临时防止系统闲置睡眠。屏幕可正常关闭，不更改电源计划。\n'
    printf '  输入 15、30 或 60 选择分钟数，回车返回    '
    IFS= read -r t || return 0
    case "$t" in 15|30|60) :;; *) return 0;; esac
    printf '  输入 Y 开始。运行中按 Control + C 可提前结束    '
    IFS= read -r answer || return 0
    case "$answer" in Y|y)
        echo "  暂时保持唤醒 $t 分钟。关闭本次任务或到时后自动解除。"
        /usr/bin/caffeinate -i -t "$((60*t))" && echo '  本次保持唤醒已结束。' || echo '  未完成定时任务。';;
    esac
}
printf '\n  NAVI 24    /    设备助手    1.9.0\n'
echo '  本地检查不联网，不写入报告。联网测试及下载播放器另行确认。'
while :; do
    printf '\n  1    设备与网络状态             2    唤醒和重连对照\n'
    printf '  3    只测视频软件解码           P    兼容播放本地视频\n'
    printf '  C    左右声道试听               A    声音设置\n'
    printf '  O    选择声音输出               I    选择默认麦克风\n'
    printf '  B    蓝牙设置                   T    临时保持唤醒\n'
    printf '  W    无线助手或设置                   N    网络与手机热点\n'
    printf '  D    显示器                     F    减少动画与透明效果\n'
    printf '  V    测试 Apple 连接和出口      U    启用或连接无线\n'
    printf '  G    Metal 计算、绘制和传输       Z    驱动与 CPU 传感器\n'
    printf '  K    键盘映射与鼠标侧键         Q    退出    回车查看状态\n\n  输入选项    '
    IFS= read -r option || exit 0
    case "$option" in
       1|"") echo '  正在读取当前状态…';snapshot | /usr/bin/awk -v mode=summary -f "$dir/Report.awk";;
       2) compare || echo '  采样失败，可稍后再试。';;
       3) software;;
       p|P) /bin/bash "$dir/Player.command" || echo '  可在系统中直接检查 VLC。';;
       c|C) stereo;;
       o|O) "$dir/Audio" output || echo '  按 A 用系统声音设置核对。';;
       i|I) "$dir/Audio" input || echo '  按 A 用系统声音设置核对。';;
       b|B) echo '  先连接蓝牙设备，再用 O 选择声音输出。';pane b;;
       a|A) pane a;;
       k|K) input_window;;
       w|W) air_window w;;
       n|N) echo '  手机热点可在 iPhone 打开个人热点，用数据线连接并在手机上确认信任。注意流量。'
            echo '  在网络设置中核对 iPhone USB、服务顺序或网卡的 TCP/IP。';pane n;;
       d|D) display_info;;
       f|F) echo '  在辅助功能的显示中可手动开启减弱动态效果和降低透明度。可随时改回。';pane f;;
       v|V) check_web;;
       u|U) air_window u;;
       g|G) graphics;;
       z|Z) drivers;;
       t|T) hold;;
       q|Q) exit 0;;
       *) echo '  没有执行操作，请选择菜单中的项目。';;
    esac
done
