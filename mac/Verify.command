#!/bin/bash
# User-level diagnostic. Writes one new local report. No network transmissions.
set -u
PATH=/usr/bin:/bin:/usr/sbin:/sbin
export PATH LANG=en_US.UTF-8 LC_ALL=C
umask 077
cd "$(dirname "$0")" || exit 1
home=$(pwd -P)
mode=${1:-quick}
if [ "$mode" = devices ]; then
    [ ! -L "$home/N24" ] && [ ! -L "$home/N24/devices.sh" ] && [ -f "$home/N24/devices.sh" ] || exit 1
    exec /bin/bash "$home/N24/devices.sh"
fi
case "$mode" in quick|video|full|loop) :;; *) echo '仅接受 quick、video、loop、full 或 devices。'; exit 2;; esac
[ "$(/usr/bin/id -u)" != 0 ] || { echo '请从普通用户桌面运行，无需管理员权限。';exit 1; }
[ -f "$home/N24/Summary.awk" ] && [ ! -L "$home/N24/Summary.awk" ] || { echo '缺少体检摘要工具，请核对介质。';exit 1; }
[ ! -L "$HOME/Desktop" ] || exit 1
[ -d "$HOME/Desktop" ] || { echo '请在 macOS 用户桌面运行。';exit 1; }
folder=$(/usr/bin/mktemp -d "$HOME/Desktop/Navi24-Check-XXXXXXXX") || exit 1
report="$folder/Result.txt"
probe="$folder/N24Probe"
if [ "$mode" = quick ]; then
    probe=""
elif /bin/cp -X "$home/N24/N24Probe" "$probe" && /usr/bin/cmp "$home/N24/N24Probe" "$probe" && [ -f "$home/N24/Probe.sha" ]; then
    actual=$(/usr/bin/shasum -a 256 "$probe" | /usr/bin/awk '{print $1}')
    if [ -n "$actual" ] && [ "$actual" = "$(/bin/cat "$home/N24/Probe.sha")" ]; then
        /bin/chmod 700 "$probe" || probe=""
    else
        printf '诊断程序摘要不一致，跳过 GPU 和视频测试。\n'; probe=""
    fi
else
    probe=""
fi
case "$mode" in
 quick) printf '快速体检只读取设备状态，跳过原生解码和 GPU 计算。\n';;
 video) printf '本次将测试视频解码，跳过 Metal 计算。请先保存工作。\n';;
 loop) printf '每项最多重建 60 次解码会话，出现失败即结束该路径。固定色条样本，不测试帧率或实际影片。请先保存工作。\n';;
 full) printf '本次先检查硬件，再测解码、Metal 计算、离屏绘制、显存传输和屏幕呈现。请勿遮挡测试窗口。请先保存工作，实验显卡驱动可能黑屏或重启。\n';;
esac
printf '报告仅写到本机桌面，不收集设备序列号、Wi-Fi 名称、配对设备名或 MAC 地址。\n'
runprobe() {
    printf '\n--- %s ---\n' "$1"
    if [ ! -x "$probe" ]; then printf '未能执行原生工具。请检查介质完整性和文件系统的执行权限。\n';return;fi
    task="$1"
    if [ "$mode" = loop ]; then task="loop-$1";fi
    "$probe" "$task"
    code=$?
    printf 'ProbeExit_%s=%s\n' "$1" "$code"
    if [ "$code" = 142 ]; then echo '原生测试用时过长，中止该项。'; fi
}
{
    printf 'Navi24 Lab   /   macOS 检查   /   无自动上传\n'
    printf 'CheckMode=%s\n' "$mode"
    if [ "$mode" != quick ] && [ ! -x "$probe" ]; then echo 'ProbeUnavailable=1'; fi
    /bin/date -u '+%Y-%m-%d %H:%M:%S UTC'
    /usr/bin/sw_vers
    printf 'Machine arch     '; /usr/bin/uname -m
    for k in hw.physicalcpu hw.logicalcpu kern.osrelease; do /usr/sbin/sysctl "$k" 2>/dev/null; done
    printf '\n已加载的相关扩展（不显示内存地址）\n'
    /usr/bin/kmutil showloaded 2>/dev/null | /usr/bin/awk '{
      for(i=1;i<NF;i++) if(($i=="io.github.gethackbook.radeon"||$i~/[.](Lilu|VirtualSMC|RestrictEvents|WhateverGreen|AppleALC|LucyRTL8125Ethernet|RTL812xLucy|AMDZenPM|AMDZenSMC|HackbookRadeon|N24Radeon|N24Ether|N24ALC|N24Zen|N24Air|N24BT|AirportRTW|RealtekBTPatcher|RealtekBluetoothFirmware|BlueToolFixup|AMDRadeonX6000[A-Za-z0-9]*|B550Ports|AppleHDA|AppleAHCIPort|IONVMeFamily)$/) && $(i+1)~/^[(][0-9.]+[)]$/ && length($(i+1))<=24)print $i,$(i+1)
    }'
    printf '\nRX 6500 XT 设备服务\n'
    { /usr/sbin/ioreg -r -c HackbookRadeon -l -w0 -d 1 2>/dev/null
      /usr/sbin/ioreg -r -c N24Radeon -l -w0 -d 1 2>/dev/null
    } | /usr/bin/awk '
        function status(s){
            sub(/^.*= "/,"",s);sub(/"[[:space:]]*$/,"",s)
            return (s=="ready"?"ready":(s=="not loaded"?"waiting":(s=="nothing to do"?"unchanged":(s=="not needed"?"skipped":"other"))))
        }
        /<class (HackbookRadeon|N24Radeon)[, >]/{found++}
        /"N24Verified" = ([0-9]|1[0-5])[[:space:]]*$/ {nx++;verified=$NF}
        /"N24FirmwareCopies"[[:space:]]*=/ {nfwr++;if($0~/"N24FirmwareCopies" = ([0-9]|1[0-5])[[:space:]]*$/)copies=$NF}
        /"N24Regions" = [0-9]+[[:space:]]*$/ {ny++;if(length($NF)<=4)regions=$NF}
        /"N24DisplayBuild" = [0-4][[:space:]]*$/ {nz++;displayBuild=$NF}
        /"N24Selection" = [1-5][[:space:]]*$/ {ns++;selection=$NF}
        /"N24Ready" = ([0-9]|1[0-5])[[:space:]]*$/ {nr++;ready=$NF}
        /"N24Callbacks" = ([0-9]|1[0-5])[[:space:]]*$/ {nc++;calls=$NF}
        /"N24Repeated" = [0-9]+[[:space:]]*$/ {nd++;if(length($NF)<=8)repeats=$NF}
        /"N24Revision" = [0-9]+[[:space:]]*$/ {nv++;if($NF+0<=255)revision=$NF+0}
        /"Card number" =/ {count++;target=($NF=="29759"||tolower($NF)=="0x743f")}
        /"Library" = "/ {libs++;lib=status($0)}
        /"Graphics" = "/ {graphs++;gfx=status($0)}
        /"Display" = "/ {displays++;display=status($0)}
        /"Board check" = "/ {boards++;policy=status($0)}
        END{
            print "HBRService=" (found==1?"present":(found?"multiple":"unconfirmed"))
            if(found!=1)exit
            if(nx==1)print "N24Verified=" verified
            if(nfwr==1 && length(copies))print "N24FirmwareCopies=" copies
            if(ny==1 && length(regions))print "N24Regions=" regions
            if(nz==1)print "N24DisplayBuild=" displayBuild
            if(ns==1)print "N24Selection=" selection
            if(nr==1)print "N24Ready=" ready
            if(nc==1)print "N24Callbacks=" calls
            if(nd==1 && length(repeats))print "N24Repeated=" repeats
            if(nv==1 && length(revision))print "N24Revision=" revision
            if(count==1)print "HBRTarget=" (target?"743F":"other")
            if(libs==1)print "HBRLibrary=" lib
            if(graphs==1)print "HBRGraphics=" gfx
            if(displays==1)print "HBRDisplay=" display
            if(boards==1)print "HBRPolicy=" policy
        }'
    printf '\n显示与音频（设备名不含在外设清单中）\n'
    LC_ALL=C /usr/sbin/system_profiler SPDisplaysDataType 2>/dev/null | /usr/bin/grep -Ei 'Chipset Model:|Metal (Family|Support):|VRAM|Resolution:|Main Display:|Device ID:|Revision ID:|Vendor:' | /usr/bin/cut -c1-130
    printf 'AudioEngines='; /usr/sbin/ioreg -r -c IOAudioEngine -d 1 | /usr/bin/grep -c 'class '
    printf 'USB 设备节点数    '; /usr/sbin/ioreg -p IOUSB -w0 | /usr/bin/grep -c '<class IOUSBHostDevice'
    printf '内置蓝牙或无线控制器    \n'
    /usr/sbin/ioreg -r -c IOUSBHostDevice -l -d 1 2>/dev/null |
        /usr/bin/awk -v mode=btcheck -f "$home/N24/Desk/Observe.awk"
    btstate(){
    local data total state count
    data=$(/usr/sbin/system_profiler -timeout 8 -json SPBluetoothDataType 2>/dev/null) || return 0
    # Do not pass raw JSON via the process argument list or a disk file.
    total=$(printf '%s' "$data" | /usr/bin/plutil -extract SPBluetoothDataType raw -expect array -o - -) || return 0
    [ "$total" = 1 ] || return 0
    state=$(printf '%s' "$data" | /usr/bin/plutil -extract SPBluetoothDataType.0.controller_properties.controller_state raw -expect string -o - -) || return 0
    case "$state" in
        attrib_on)
            echo 'BTState=on'
            count=$(printf '%s' "$data" | /usr/bin/plutil -extract SPBluetoothDataType.0.device_connected raw -expect array -o - -) || return 0
            [[ "$count" =~ ^(0|[1-9][0-9]?)$ ]] && printf 'BTConnected=%s\n' "$count";;
        attrib_off) echo 'BTState=off';;
    esac
}
    state=$(btstate 2>/dev/null) || state=""
    if [ -n "$state" ];then printf '%s\n' "$state"
    else
    /usr/sbin/system_profiler -timeout 12 SPBluetoothDataType 2>/dev/null | /usr/bin/awk '
      /^[[:space:]]*Bluetooth Controller:/ {ctrl=1;next}
      /^[[:space:]]*(Connected|Not Connected|Devices|Services):/ {ctrl=0}
      ctrl && /^[[:space:]]*State:[[:space:]]*On[[:space:]]*$/ {print "BTState=on";ctrl=0}
      ctrl && /^[[:space:]]*State:[[:space:]]*Off[[:space:]]*$/ {print "BTState=off";ctrl=0}'
    fi
    printf '\n网络接口与链路（不主动联网）\n'
    air=""
    if [ -f "$home/N24/Desk/Observe.awk" ] && [ ! -L "$home/N24/Desk/Observe.awk" ];then
        air=$(set -o pipefail; /usr/sbin/ioreg -r -c N24AirController -l -d 2 -w 0 2>/dev/null |
            /usr/bin/awk -v mode=air -f "$home/N24/Desk/Observe.awk") || air=""
    fi
    printf '%s\n' "$air" | /usr/bin/awk '/^AirState=([0-9]|10|11)$/ || /^AirShare=[0-5]$/ || /^AirSurvey=[0-9]+$/ || /^Air(Direct|Gather)=[0-9]+$/{print}'
    airname=$(printf '%s\n' "$air" | /usr/bin/awk -F= '/^AirIf=en[0-9]+$/&&length($0)<=12{print $2}')
    /usr/sbin/networksetup -listallhardwareports 2>/dev/null | /usr/bin/awk -v air="$airname" '
      /^Hardware Port:/ {kind=($0~/Wi-Fi/?"Wi-Fi":($0~/Ethernet/?"Ethernet":"other"))
        if($0~/^Hardware Port: (iPhone|iPad) USB[[:space:]]*$/)kind="PhoneUSB"}
      /^Device: en[0-9]+[[:space:]]*$/ {
        if($2==air)print "N24Air",$2
        else if(kind!="other" && kind!="")print kind,$2
        kind=""
      }'
    /sbin/ifconfig -a 2>/dev/null | /usr/bin/awk '/^[a-zA-Z0-9]+: / {n=$1} /^[[:space:]]+status: / && n~/^en[0-9]+:$/ && $2~/^(active|inactive)$/ {print n,$2}'
    printf 'IO NVMe controllers='
    /usr/sbin/ioreg -r -c IONVMeController -d 1 2>/dev/null | /usr/bin/awk '/<class / {n++} END{print n+0}'
    printf '\n存储与睡眠（不记录卷名或序列号）\n'
    LC_ALL=C /usr/sbin/system_profiler SPSerialATADataType SPNVMeDataType 2>/dev/null | /usr/bin/awk '
      /870 EVO|MZ-77E1T0/ {s=1}
      /PM9A1|MZVL2/ {n=1}
      END{print "870_EVO_pattern=" (s?"seen":"unknown"), "PM9A1_pattern=" (n?"seen":"not_observed")}'
    /usr/bin/pmset -g custom | /usr/bin/awk '$1~/^(hibernatemode|sleep|displaysleep|powernap|womp)$/ {print $1,$2}'
    /usr/bin/pmset -g log 2>/dev/null | /usr/bin/awk '/Entering Sleep state/ {s++} /Wake from/ {w++} END{print "历史事件数 sleep=" s+0, "wake=" w+0}'
    printf '\n下列测试只证明本次调用，不替代冷启动、鼠标键盘实测及目视检查。\n'
} 2>/dev/null | /usr/bin/tee "$report" || exit 1
/bin/cp "$home/N24/Checklist.txt" "$folder/Checklist.txt" 2>/dev/null || :
summary() { /usr/bin/awk -f "$home/N24/Summary.awk" "$report"; }
unique() { [ "$(/usr/bin/grep -Fxc "$1" "$report")" = 1 ]; }
# Separate pipelines preserve the preceding observations even if a later
# experimental graphics driver operation stalls. Do not log shell or device IDs.
if [ "$mode" != quick ] && [ -x "$probe" ]; then
    summary > "$folder/Before-Video.txt"
    for test in h264 hevc; do
        runprobe "$test" 2>/dev/null | /usr/bin/tee -a "$report" || exit 1
    done
    if [ "$mode" = full ]; then
        summary > "$folder/Before-Metal.txt"
        runprobe metal 2>/dev/null | /usr/bin/tee -a "$report" || exit 1
        if unique 'ProbeExit_metal=0' && unique 'MetalCompute=PASS_1002_743F_WITH_ACTIVE_DISPLAY' &&
            unique 'MetalChecked=8388608 mismatches=0 checksum=0040009472239a00';then
            summary > "$folder/Before-Draw.txt"
            runprobe draw 2>/dev/null | /usr/bin/awk '{print "Draw." $0}' | /usr/bin/tee -a "$report" || exit 1
            if unique 'Draw.ProbeExit_draw=0' && unique 'Draw.RenderResult=PASS_1002_743F_WITH_ACTIVE_DISPLAY' &&
                unique 'Draw.RenderChecked=921600 frames=4 pixels=640x360 rgba8=1 mismatches=0 checksum=af177b2b8e726400';then
                summary > "$folder/Before-Transfer.txt"
                runprobe transfer 2>/dev/null | /usr/bin/awk '{print "Transfer." $0}' | /usr/bin/tee -a "$report" || exit 1
                if unique 'Transfer.ProbeExit_transfer=0' && unique 'Transfer.TransferResult=PASS_1002_743F_WITH_ACTIVE_DISPLAY' &&
                    unique 'Transfer.TransferChecked=50331648 queues=2 rounds=6 private=1 guards=ok mismatches=0 checksum=005ffff854e00000';then
                    summary > "$folder/Before-Present.txt"
                    runprobe present 2>/dev/null | /usr/bin/awk '{print "Present." $0}' | /usr/bin/tee -a "$report" || exit 1
                fi
            fi
        fi
    fi
fi
printf '\n采集结束。PCI 743F 由多种卡共享，请比对 Windows 报告、显存及实物。\n' | /usr/bin/tee -a "$report"
summary | /usr/bin/tee "$folder/Summary.txt"
printf '\n报告写到桌面上的 %s。请按 Checklist.txt 补记本次启动方式、实际输出和功能表现。\n' "$(/usr/bin/basename "$folder")"
