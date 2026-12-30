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
# The only interface passed to networksetup is an observed, unique en-number.
# This action reads the radio power. No service order or DHCP lease is changed.
radio_power(){
    local radio
    radio=$(printf '%s\n' "$1" | /usr/bin/awk '
        /^Hardware Port:/ {ok=($0~/^Hardware Port: (Wi-Fi|AirPort)[[:space:]]*$/)}
        /^Device:/ {
            if(ok && $2~/^en[0-9]+$/ && length($2)<=6 && NF==2){name=$2;count++}
            ok=0
        } END{if(count==1) print name}')
    if [[ "$radio" =~ ^en[0-9]+$ ]];then /usr/sbin/networksetup -getairportpower "$radio";fi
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
    /usr/sbin/ioreg -r -c IOUSBHostDevice -l -d 1 | /usr/bin/awk '
        function finish(){if((v==3034&&(p==35106||p==55586||p==55587))||(v==5075&&(p==13846||p==13847))||(v==1161&&p==57648))matched++}
        /<class IOUSBHostDevice/{finish();v=p=0;n++}
        /"idVendor" =/{v=$NF+0}
        /"idProduct" =/{p=$NF+0}
        END{finish();if(n>0)print "USB=" n "\nRadio=" (matched+0)}'
}
snapshot(){
    local ports sound builtin
    {
        ports=$(/usr/sbin/networksetup -listallhardwareports) || ports=""
        printf '#N24:ports\n%s\n' "$ports"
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
check_web(){
    local answer
    echo '  此项单独访问 https://www.apple.com/library/test/success.html。'
    echo '  Apple 可看到来源地址。可能使用手机流量。测试不发送设备报告或标识。'
    printf '  输入 Y 检查一次 HTTPS，其他键取消    '
    IFS= read -r answer || return 0
    case "$answer" in y|Y) :;; *) echo '  未发出请求。';return 0;;esac
    if ( set -o pipefail
         /usr/bin/curl --disable --silent --proto '=https' --max-time 12 --connect-timeout 6 --max-filesize 4096 --fail \
             --write-out '\nN24=%{http_code}\n' 'https://www.apple.com/library/test/success.html' 2>/dev/null |
             /usr/bin/awk '
                {if(NR>1)body=body prev;prev=$0}
                END{gsub(/[[:space:]]/,"",body);body=tolower(body);
                    exit !(prev=="N24=200" && (body=="success"||body=="<html><head><title>success</title></head><body>success</body></html>"))}'
       );then
       echo '  已通过系统网络访问 Apple 测试页。结果只代表当前路径，不能单独证明无线可用。'
    else echo '  未确认 Apple 测试页。请核对路由、时间、DNS 或网络登录页。本助手不会忽略证书错误。';fi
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
printf '\n  NAVI 24    /    设备助手    1.4.0\n'
echo '  本地检查不联网，不写入报告。联网测试及下载播放器另行确认。'
while :; do
    printf '\n  1    设备与网络状态             2    唤醒和重连对照\n'
    printf '  3    只测视频软件解码           P    兼容播放本地视频\n'
    printf '  C    左右声道试听               A    声音设置\n'
    printf '  O    选择声音输出               I    选择默认麦克风\n'
    printf '  B    蓝牙设置                   T    临时保持唤醒\n'
    printf '  W    无线设置                   N    网络与手机热点\n'
    printf '  D    显示器                     F    减少动画与透明效果\n'
    printf '  V    测试 Apple 连接\n'
    printf '  Q    退出                       回车查看状态\n\n  输入选项    '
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
       w|W) pane w;;
       n|N) echo '  手机热点可在 iPhone 打开个人热点，用数据线连接并在手机上确认信任。注意流量。'
            echo '  在网络设置中核对 iPhone USB、服务顺序或网卡的 TCP/IP。';pane n;;
       d|D) display_info;;
       f|F) echo '  在辅助功能的显示中可手动开启减弱动态效果和降低透明度。可随时改回。';pane f;;
       v|V) check_web;;
       t|T) hold;;
       q|Q) exit 0;;
       *) echo '  没有执行操作，请选择菜单中的项目。';;
    esac
done
