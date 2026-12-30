#!/bin/bash
# Ordinary user only. Nothing here changes the power plan, audio level, Wi-Fi
# state or startup disk. The only optional audio output needs explicit consent.
set -u
PATH=/usr/bin:/bin:/usr/sbin:/sbin
export PATH LANG=en_US.UTF-8 LC_ALL=C
umask 077
cd "$(dirname "$0")" || exit 1
here=$(pwd -P)
[ "$(/usr/bin/id -u)" != 0 ] && [ -d "$HOME/Desktop" ] && [ ! -L "$HOME/Desktop" ] || { echo '请从普通用户桌面运行。'; exit 1; }
for f in Devices.awk N24Probe Probe.sha; do
    [ -f "$here/$f" ] && [ ! -L "$here/$f" ] || { echo '设备检查文件不完整。'; exit 1; }
done
dir=$(/usr/bin/mktemp -d "$HOME/Desktop/Navi24-Devices-XXXXXXXX") || exit 1
before="$dir/Before.txt"
after="$dir/After.txt"
probe="$dir/N24Probe"
ready=0
if /bin/cp -X "$here/N24Probe" "$probe" && /usr/bin/cmp "$here/N24Probe" "$probe"; then
    got=$(/usr/bin/shasum -a 256 "$probe" | /usr/bin/awk '{print $1}')
    if [ -n "$got" ] && [ "$got" = "$(/bin/cat "$here/Probe.sha")" ] && /bin/chmod 700 "$probe"; then ready=1; fi
fi
echo '本次只读取显示、声音、USB、蓝牙、网口与 SATA 状态。不会录音、调音量或让电脑自动睡眠。'
echo '报告保存在桌面。不会保存设备名、序列号、蓝牙配对表、实际网络地址或睡眠日志。'
[ "$ready" = 1 ] || echo '原生工具核对失败，跳过屏幕、音频和试听。'
# This function suppresses unrecognized records even if a system utility prints
# unexpected text. System language and permissions may prevent observations.
# Use numeric array counts only. JSON remains in shell memory and is never
# expanded as a program argument or written to the report. A missing key is
# not proof that no devices are connected.
bt_fields(){
    local data controllers state n
    data=$(/usr/sbin/system_profiler -timeout 12 -json SPBluetoothDataType 2>/dev/null) || data=""
    if [ -n "$data" ]; then
        controllers=$(printf '%s' "$data" | /usr/bin/plutil -extract SPBluetoothDataType raw -expect array -o - - 2>/dev/null) || controllers=""
        if [ "$controllers" = 1 ]; then
            state=$(printf '%s' "$data" | /usr/bin/plutil -extract SPBluetoothDataType.0.controller_properties.controller_state raw -expect string -o - - 2>/dev/null) || state=""
            n=$(printf '%s' "$data" | /usr/bin/plutil -extract SPBluetoothDataType.0.device_connected raw -expect array -o - - 2>/dev/null) || n=""
            case "$state" in
                attrib_on) echo 'BT=on'
                    if [[ "$n" =~ ^(0|[1-9][0-9]?)$ ]]; then printf 'BTConnected=%s\n' "$n"; fi
                    return 0;;
                attrib_off) echo 'BT=off';return 0;;
            esac
        elif [[ "$controllers" =~ ^[0-9]+$ ]]; then
            return 0
        fi
    fi
    /usr/sbin/system_profiler -timeout 12 SPBluetoothDataType | /usr/bin/awk '
        /^[[:space:]]*Bluetooth Controller:/ {ctrl=1;next}
        /^[[:space:]]*(Connected|Not Connected|Devices|Services):/ {ctrl=0}
        ctrl && /^[[:space:]]*State:[[:space:]]*On[[:space:]]*$/ {on++;ctrl=0}
        ctrl && /^[[:space:]]*State:[[:space:]]*Off[[:space:]]*$/ {off++;ctrl=0}
        END{if(on+off==1)print "BT=" (on?"on":"off")}'
}
capture() {
    if [ "$ready" = 1 ]; then
        "$probe" devices | /usr/bin/awk '
            /^(Output|Input)=(active|none|unknown)$/ ||
            /^(Output|Input)Transport=(builtin|hdmi|displayport|bluetooth|ble|usb|pci|virtual|airplay|aggregate|other)$/ ||
            /^((Output|Input)(Channels|Hz)|Refresh100|ActiveScreens)=[0-9]+$/ ||
            /^MainScreen=[0-9]+x[0-9]+$/ {print}'
    fi
    /usr/sbin/ioreg -r -c IOUSBHostDevice -l -d 1 | /usr/bin/awk '
        function emit(){if((v==3034&&(p==35106||p==55586||p==55587))||(v==5075&&(p==13846||p==13847))||(v==1161&&p==57648))n++}
        /<class IOUSBHostDevice/{emit();v=0;p=0;nodes++}
        /"idVendor" =/{v=$NF+0}
        /"idProduct" =/{p=$NF+0}
        END{emit();if(nodes)print "USB=" nodes "\nRadio=" (n+0)}'
    bt_fields
    /usr/sbin/system_profiler -timeout 12 SPSerialATADataType | /usr/bin/awk '
        /^[[:space:]]*Model:/ {matched=($0~/Samsung SSD 870 EVO 1TB|MZ-77E1T0/);if(matched) seen++}
        matched && /^[[:space:]]*TRIM Support:[[:space:]]*(Yes|No)[[:space:]]*$/ {trim=$3;n++}
        END{if(seen==1 && n==1) print "Trim=" trim}'
    {
        /usr/sbin/networksetup -listallhardwareports
        printf "\n--N24LINK--\n"
        /sbin/ifconfig -a
    } | /usr/bin/awk '
        /^--N24LINK--$/ {section=1;next}
        !section && /^Hardware Port:/ {
            kind=($0~/Wi-Fi/?"WiFi":($0~/Ethernet/?"LAN":""))
            if($0~/^Hardware Port: (iPhone|iPad) USB[[:space:]]*$/)kind="Phone"
        }
        !section && /^Device: en[0-9]+[[:space:]]*$/ && kind!="" {if($2 in port)dup[$2]=1;port[$2]=kind;next}
        section && /^[^[:space:]]/ {dev="";if($1~/^en[0-9]+:$/)dev=substr($1,1,length($1)-1);next}
        section && dev!="" {
            if($1=="status:" && $2~/^(active|inactive)$/){if(dev in state)dup[dev]=1;state[dev]=$2}
            if($1=="inet" && $2!~/^(127[.]|0[.]|169[.]254[.])/ && split($2,oct,/[.]/)==4){
                ok=1;for(i=1;i<=4;i++)if(oct[i]!~/^[0-9]+$/||oct[i]+0>255)ok=0
                if(ok && oct[1]+0>0 && oct[1]+0!=127 && oct[1]+0<224 && !(oct[1]+0==169&&oct[2]+0==254))addr[dev]=1
            }
            if($1=="media:" && $0~/[( ]2500base[Tt]/)speed[dev]=2500
            else if($1=="media:" && $0~/[( ]1000base[Tt]/)speed[dev]=1000
            else if($1=="media:" && $0~/[( ]100base[Tt]/)speed[dev]=100
            else if($1=="media:" && $0~/[( ]10base[Tt]/)speed[dev]=10
        }
        END{
            for(d in port){
                k=port[d];total[k]++
                if(dup[d]||!(d in state)){unknown[k]=1;continue}
                if(state[d]=="active"){up[k]++;if(addr[d])ipv4[k]++;if(k=="LAN")rate=speed[d]}
            }
            for(k in total){
                print k "Ports=" total[k]
                if(!unknown[k]){
                    print k "Link=" (up[k]+0) "\n" k "IPv4=" (ipv4[k]+0)
                    if(k=="LAN" && up[k]==1 && rate)print "LANMbps=" rate
                }
            }
        }'
}
summary() { /usr/bin/awk -v wake="$1" -f "$here/Devices.awk" "$before" "$2"; }
echo '正在读取第一次状态…'
capture 2>/dev/null > "$before" || exit 1
summary skip /dev/null | /usr/bin/tee "$dir/First.txt"
if [ "$ready" = 1 ] && /usr/bin/grep -qx 'Output=active' "$before" && /usr/bin/grep -Eq '^OutputChannels=([2-9]|[1-9][0-9]+)$' "$before"; then
    printf '\n可选左右声道试听。请先把音量调低，暂时摘下耳机。输入 Y 播放两秒测试音，先左后右，直接回车跳过    '
    IFS= read -r a || a=""
    case "$a" in
        y|Y)
        if "$probe" stereo > "$dir/Stereo.wav" && [ "$(/usr/bin/wc -c < "$dir/Stereo.wav")" -eq 384044 ] && /usr/bin/afplay "$dir/Stereo.wav"; then
            printf '已经尝试播放。实际左右声道是否正确，请以听到的声音为准。\n'
        else echo '无法完成试听，请检查声音设置。'; fi;;
    esac
fi
printf '\n可选睡眠前后对比。实验驱动可能无法唤醒。先保存所有工作，准备好有线键鼠。\n'
printf '输入 S 记录起点，之后自行从苹果菜单选睡眠。输入 R 只重复采集。直接回车结束    '
IFS= read -r action || action=""
case "$action" in
    s|S) kind=sleep;;
    r|R) kind=recheck;;
    *) echo '第一次记录已保留。';exit 0;;
esac
# Compare the calendar timestamp in pmset with the check start on this Mac.
# Skip dark wakes and historical pairs. Never retain a raw sleep event.
start=$(/bin/date '+%Y%m%d%H%M%S%z')
if [ "$kind" = sleep ]; then
    echo '现在可手动选择睡眠，唤醒并重新登录后等待网络恢复，再回到这里按回车。'
else echo '可自行切换耳机或网线。准备好重新检测后按回车。'; fi
IFS= read -r again || exit 0
wake=repeat
if [ "$kind" = sleep ]; then
    wake=$(/usr/bin/pmset -g log 2>/dev/null | /usr/bin/awk -v start="$start" '
        $1~/^[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]$/ && $2~/^[0-9][0-9]:[0-9][0-9]:[0-9][0-9]$/ {
          t=$1 $2;gsub(/[-:]/,"",t)
          if(length(start)!=19 || $3!=substr(start,15) || (t+0)<=(substr(start,1,14)+0))next
          if($4=="Sleep" && /Entering Sleep state/){s=t;found=0}
          if(s && (t+0)>(s+0) && $4=="Wake" && /Wake from /){found=1;s=0}
        }
        END{print found?"paired":"unconfirmed"}')
fi
echo '正在读取第二次状态…'
capture 2>/dev/null > "$after" || exit 1
summary "$wake" "$after" | /usr/bin/tee "$dir/Compare.txt"
printf '\n已保留两次结果。请实测键鼠、播放、网络、蓝牙重连与屏幕输出。\n'
