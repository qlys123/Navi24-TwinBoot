#!/bin/bash
# Run under Git Bash in an empty test directory. Every operating-system command
# in the test copy is replaced before it can be started. No physical I/O.
set -eu
set -o pipefail
cd "$(dirname "$0")"
[ -d "$1" ] && [ ! -L "$1" ] && [ -z "$(ls -A "$1")" ] || exit 1
export HOME="$1"
export LC_ALL=C
d="$HOME/Desk Test";m="$HOME/Fake Source"
mkdir "$HOME/Desktop" "$d" "$m"
src=../mac/N24/Desk
cp "$src"/{Observe.awk,Report.awk} "$d/"
cp "$src"/{Audio,Observe.awk,Report.awk,Panel.command} "$m/"
cp "$src"/../{N24Probe,Player.command} "$m/"
# First verify both real manifests, then substitute the hash tool in our
# sandbox copy. The on-disk binary is never started.
sed -n '/^CHECK$/!p' "$src/Install.command" | grep -E '^[a-f0-9]{64}  (Panel.command|Audio|Observe.awk|Report.awk|N24Probe|Player.command)$' > "$HOME/entries"
[ "$(wc -l < "$HOME/entries")" -eq 12 ]
head -n 6 "$HOME/entries" > "$HOME/first"
tail -n 6 "$HOME/entries" > "$HOME/last"
cmp "$HOME/first" "$HOME/last"
(cd "$m"; sha256sum -c "$HOME/first")
# Git Bash on NTFS cannot mark a Mach-O file executable. Verify the exact
# chmod instruction statically, and read the actual bytes in this copy only.
grep -Fq '/bin/chmod 700 "$dest/Audio" "$dest/Panel.command"' "$src/Install.command"
sed -e 's@-x "$dest/Audio"@-s "$dest/Audio"@g' -e 's@-x "$dest/N24Probe"@-s "$dest/N24Probe"@g' -e 's@/usr/bin/id -u@echo 501@g' -e 's@/usr/bin/sw_vers -productVersion@echo 15.8.5@g' \
 -e 's@/usr/bin/uname -m@echo x86_64@g' -e 's@/usr/bin/shasum -a 256@/usr/bin/sha256sum@g' \
 "$src/Install.command" > "$m/Install.command"
entry="$HOME/Desktop/Navi24 设备助手 1.9.command"
finish="$HOME/Applications/Navi24-Desk-1.9.0"
mkdir "$HOME/Media" "$HOME/Media/Desk" "$HOME/MacUser" "$HOME/MacUser/Desktop"
cp "$m"/{Install.command,Panel.command,Audio,Report.awk,Observe.awk} "$HOME/Media/Desk/"
cp "$m"/{N24Probe,Player.command} "$HOME/Media/"
printf 'Y\n' | HOME="$HOME/MacUser" /bin/bash "$HOME/Media/Desk/Install.command" > "$HOME/embedded"
(cd "$HOME/MacUser/Applications/Navi24-Desk-1.9.0";sha256sum -c "$HOME/last" >/dev/null)
printf '\n' | /bin/bash "$m/Install.command" > "$HOME/skip"
[ ! -e "$entry" ] && [ ! -d "$HOME/Applications" ]
printf 'changed' >> "$m/Panel.command"
if printf 'Y\n' | /bin/bash "$m/Install.command" > "$HOME/block" 2>&1;then exit 2;fi
[ ! -e "$entry" ] && [ ! -d "$HOME/Applications" ]
cp "$src/Panel.command" "$m/"
printf 'Y\n' | /bin/bash "$m/Install.command" > "$HOME/install"
[ -f "$entry" ] && [ -s "$finish/Panel.command" ] && /bin/bash -n "$entry"
(cd "$finish";sha256sum -c "$HOME/last" >/dev/null)
cp "$entry" "$HOME/copy"
printf 'Y\n' | /bin/bash "$m/Install.command" > "$HOME/retry"
cmp "$entry" "$HOME/copy"
printf '\nexit 0\n' >> "$finish/Panel.command"
if /bin/bash "$entry" > "$HOME/badentry" 2>&1;then exit 3;fi
grep -q '校验未通过' "$HOME/badentry"
echo 'PASS pinned installer and desktop reader, skip, consent, no overwrite, changed input and installed file refused.'
cat > "$d/Audio" <<'SOUND'
#!/bin/bash
case "$1" in
  status)
    case "$SIM" in
     broken) echo 'out=PRIVATE_SOUND';echo 'in=usb';echo 'in=bluetooth';;
     *)echo 'out=bluetooth';echo 'in=bluetooth';echo 'Screens=2';;
    esac;;
  output|input) echo "$1" >> "$HOME/events";;
  *) exit 50;;
esac
SOUND
chmod +x "$d/Audio"
cat > "$d/N24Probe" <<'PROBE'
#!/bin/bash
case "$1" in
    devices) printf 'ActiveScreens=2\nMainScreen=2560x1440\nRefresh100=14398\nPRIVATE_DISPLAY\n';;
    metal)
        echo metal >> "$HOME/events"
        echo 'MetalCompute=PASS_1002_743F_WITH_ACTIVE_DISPLAY'
        echo 'MetalChecked=8388608 mismatches=0 checksum=0040009472239a00'
        [ "$SIM" != badcompute ] || exit 25;;
    draw)
        echo draw >> "$HOME/events"
        echo 'RenderChecked=921600 frames=4 pixels=640x360 rgba8=1 mismatches=0 checksum=af177b2b8e726400'
        [ "$SIM" != badpixels ] && echo 'RenderResult=PASS_1002_743F_WITH_ACTIVE_DISPLAY'
        [ "$SIM" != abortdraw ] || exit 142;;
    transfer)
        echo transfer >> "$HOME/events"
        echo 'TransferResult=PASS_1002_743F_WITH_ACTIVE_DISPLAY'
        [ "$SIM" != badcopy ] && echo 'TransferChecked=50331648 queues=2 rounds=6 private=1 guards=ok mismatches=0 checksum=005ffff854e00000'
        [ "$SIM" != abortcopy ] || exit 142;;
    present)
        echo present >> "$HOME/events"
        echo 'PresentResult=PASS_1002_743F_ONSCREEN'
        [ "$SIM" != badframe ] && echo 'PresentChecked=1179648 frames=8 pixels=512x288 bgra8=1 timestamps=8 skipped=0 checksum=6f4c1fde8a4d3968'
        [ "$SIM" != abortshow ] || exit 142;;
    power)
        case "$SIM" in
         aironly) echo 'N24Zen 32600 4050';;
         malformedpower) printf 'N24Zen 39000 4000\nPRIVATE_POWER\n';;
         outpower) echo 'N24Zen 350100 4000';;
         *) echo PRIVATE_POSITIVE;exit 2;;
        esac;;
    soft-h264|soft-hevc)
        echo "soft $1" >> "$HOME/events"
        codec=H264;[ "$1" != soft-hevc ] || codec=HEVC
        color=1;force=0;rounds=3;rc=0
        case "$SIM" in
           badcolors)color=0;; hardware)force=1;; missingframe)rounds=2;;
           softwareerror)rc=32;; extraresult)echo PRIVATE_VIDEO;;
        esac
        echo "$codec SOFTWARE_REQUEST result=PASS status=0 callback=1 callback_status=0 ycbcr7=$color VideoToolboxHardware=$force"
        echo "SoftwareOnly=$codec completed=$rounds target=3"
        exit "$rc";;
    stereo) if [ "$SIM" = shortaudio ];then echo fail;else head -c 384044 /dev/zero;fi;;
    *) echo UNEXPECTED >> "$HOME/events";exit 44;;
esac
PROBE
chmod +x "$d/N24Probe"
echo 'echo player >> "$HOME/events"' > "$d/Player.command"
cat > "$d/stubs" <<'STUBS'
desk_play(){ [ -s "$1" ] && [ "$(wc -c < "$1")" = 384044 ] && echo stereo >> "$HOME/events"; }
desk_slot(){ /usr/bin/mktemp -d "$HOME/n24-sound.XXXXXXXX"; }
desk_ports(){
    case "$1" in
      -listallhardwareports)
      printf 'Hardware Port: Ethernet\nDevice: en0\nEthernet Address: PRIVATE_MAC\n\nHardware Port: Wi-Fi\nDevice: en1\nEthernet Address: PRIVATE_MAC\nHardware Port: iPhone USB\nDevice: en7\n'
      if [ "$SIM" = broken ];then printf 'Hardware Port: Wi-Fi\nDevice: en1\n';fi;;
      -getairportpower)
        [ "$2" = en1 ] || return 1
        case "$SIM" in
           onwifi|cancelwifi|failedwifi|shiftwifi|noread)
             if [ -f "$HOME/$SIM.set" ] && [ "$SIM" != noread ];then echo 'Wi-Fi Power (en1): On'
             elif [ "$SIM" = shiftwifi ] && [ -f "$HOME/shift" ];then echo 'Wi-Fi Power (en1): On'
             else echo 'Wi-Fi Power (en1): Off'; [ "$SIM" != shiftwifi ] || echo 1 > "$HOME/shift";fi;;
           *)echo 'Wi-Fi Power (en1): On';;
        esac;;
      -setairportpower)
        [ "$#" = 3 ] && [ "$2" = en1 ] && [ "$3" = on ] || { echo UNEXPECTED >> "$HOME/events";return 1; }
        echo enable >> "$HOME/events"
        [ "$SIM" != failedwifi ] || return 1
        echo 1 > "$HOME/$SIM.set";;
      *) echo UNEXPECTED >> "$HOME/events";return 1;;
    esac
}
desk_link(){
    if [ "$SIM" = broken ]; then echo 'en0: flags';echo ' status: active';echo ' inet 169.254.5.1';echo ' inet 256.1.1.1';echo ' inet6 fe80::aa%en0';return 0;fi
    printf 'en0: flags\n\tmedia: autoselect (2500Base-T <full-duplex>)\n\tstatus: active\n\tinet 192.0.2.10\n'
    printf 'en1: flags\n\tstatus: active\n\tinet6 2001:db8::1\n\tinet 192.0.2.22\n\tencrypted: PRIVATE_WIFI\n'
    case "$SIM" in
        webphone)printf 'en7: flags\n\tinet 192.0.2.23\n\tstatus: active\n';;
        webdup)printf 'en7: flags\n\tinet 192.0.2.22\n\tstatus: active\n';;
        *)printf 'en7: flags\n\tinet 169.254.0.2\n\tstatus: inactive\n';;
    esac
}
desk_route(){
    if [ "$SIM" = broken ]; then echo 'interface: en0';echo 'interface: en1';return;fi
    case "$SIM" in
        webphone)echo 'interface: en7';return;;
        webwifi|webv6|webdup)echo 'interface: en1';return;;
        webmove)if [ -f "$HOME/moving" ];then echo 'interface: en0';else echo 'interface: en1';fi;return;;
    esac
    if [ "$3" = -inet ];then echo ' interface: en0';else echo ' interface: utun1';fi
}
desk_dns(){ printf 'nameserver[0] : 192.0.2.99\ndomain: PRIVATE_DNS\n'; }
desk_radio(){ printf 'PRIVATE_EARBUDS'; }
desk_json(){
    x=$(/bin/cat)
    [ "$x" = PRIVATE_EARBUDS ] || return 1
    case "$2" in
       SPBluetoothDataType) echo 1;;
       *controller_state) echo attrib_on;;
       *device_connected) echo 3;;
       *) return 1;;
    esac
}
desk_pm(){
    case "$2" in
      assertions) printf 'Assertion status system-wide:\n   PreventUserIdleSystemSleep 1\n   PreventSystemSleep 0\n   PreventUserIdleDisplaySleep 0\n   ExternalMedia 0\n   NetworkClientActive 1\nListed by owning process:\nPRIVATE_APP\n';;
      log) printf '2026-01-02 03:04:05 +0800 Sleep Entering Sleep state due to PRIVATE_REASON\n2026-01-02 03:04:07 +0800 DarkWake DarkWake from Normal Sleep\n'
      if [ "$SIM" != dark ];then echo '2026-01-02 03:04:09 +0800 Wake Wake from Normal Sleep';fi;;
    esac
}
desk_ios(){
    case "$*" in
    *N24ALC*)
        case "$SIM" in
          aironly|outpower|malformedpower)
            printf '<class N24ALC, model>\n "N24AudioState" = 4\n "N24AudioCodec" = 283906592\n "N24AudioLayout" = 3\n "PRIVATE_CODEC" = 4\n'
            if [ "$SIM" = outpower ];then echo '"N24AudioState" = 4';fi;;
        esac;;
    *N24AirController*)
        case "$SIM" in
            aironly|airmulti)
                printf '<class N24AirController, id 0x11>\n "N24API" = 1\n "N24State" = 6\n "N24Survey" = 7\n "N24TxDirect" = 4294967333\n "N24TxGather" = 0\n "N24SharePolicy" = 2\n "PRIVATE_NAME" = "PRIVATE_AIR"\n'
                printf '+-o en0  <class IOEthernetInterface, id 0x12>\n "BSD Name" = "en0"\n'
                if [ "$SIM" = airmulti ];then printf '<class N24AirController, registered>\n';fi;;
        esac;;
    *IONetworkInterface*)
        printf '+-o en1  <class IO80211Interface, id 0x123>\n "BSD Name" = "en1"\n "IOBuiltin" = No\n "Private field" = PRIVATE_UID\n'
        printf '+-o en0  <class IOEthernetInterface, id 0x124>\n "BSD Name" = "en0"\n'
        case "$SIM" in
           other) echo ' "IOBuiltin" = No';;
           broken) echo ' "IOBuiltin" = Yes';echo ' "IOBuiltin" = No';;
           missing) :;;
           offline) echo ' "IOBuiltin" = Yes';return 1;;
           duplicate) printf ' "IOBuiltin" = Yes\n+-o node <class IOEthernetInterface, id 0x123>\n "BSD Name" = "en0"\n "IOBuiltin" = Yes\n';;
           *)echo ' "IOBuiltin" = Yes';;
        esac
        printf '+-o en7  <class IOEthernetInterface, id 0x125>\n "IOBuiltin" = Yes\n "BSD Name" = "en7"\n';;
    *IOUSBHostDevice*)printf '<class IOUSBHostDevice\n "idVendor" = 3034\n "idProduct" = 35106\n "N24BTStage" = 13\n "N24BTHandoff" = 1\n "N24BTResult" = "resident"\n<class IOUSBHostDevice\n "idVendor" = 5\n "idProduct" = 4\n';;
    *)exit 99;;
    esac
}
desk_open(){
    case "$1" in x-apple.systempreferences:com.apple.*) echo "pane $1" >> "$HOME/events";;*)return 1;;esac
}
desk_wait(){ [ "$1" = 15 ] && echo settle >> "$HOME/events"; }
desk_keep(){ echo "keep $*" >> "$HOME/events"; }
desk_curl(){
    case "$*" in *--disable*--proto*https*--max-time*https://www.apple.com/library/test/success.html) :;;*)exit 66;;esac
    echo query >> "$HOME/events"
    case "$SIM" in
       webwifi|webunknown|webdup|webmove)printf 'Success\nN24=200 192.0.2.22\n';[ "$SIM" != webmove ] || echo 1 > "$HOME/moving";;
       webphone)printf 'Success\nN24=200 192.0.2.23\n';;
       webv6|webvpn)printf 'Success\nN24=200 2001:db8::1\n';;
       weblan)printf 'Success\nN24=200 192.0.2.10\n';;
       webbad)printf 'Success\nN24=200 PRIVATE_ADDR\n';;
       portal) printf 'PRIVATE_HTTPS\nN24=200\n';;
       tls) printf 'Success\nN24=200\n';return 60;;
       redirect) printf 'Success\nN24=302\n';;
       *)printf '<HTML><HEAD><TITLE>Success</TITLE></HEAD><BODY>Success</BODY></HTML>\nN24=200\n';;
    esac
}
desk_km(){
    [ "$#" -eq 1 ] && [ "$1" = showloaded ] || return 90
    [ "$SIM" != none ] || return 1
    if [ "$SIM" = aironly ] || [ "$SIM" = malformedpower ] || [ "$SIM" = outpower ];then
        echo '7 0 org.navi24lab.N24ALC (1.0.0) PRIVATE_EXT'
        echo '8 0 org.navi24lab.N24Zen (1.0.0) PRIVATE_EXT'
        echo '1 0 org.navi24lab.N24Air (1.2.0) PRIVATE_EXT'
        echo '2 0 org.navi24lab.N24BT (1.2.0) PRIVATE_EXT'
        echo '6 0 org.navi24lab.N24Ether (1.0.0) PRIVATE_EXT'
        echo '3 0 org.navi24lab.N24Radeon (1.2.0) PRIVATE_EXT'
        echo '4 0 com.realtek.RealtekBTPatcher (1.0.3) PRIVATE_EXT'
        echo '5 0 as.acidanthera.BlueToolFixup (2.7.2) PRIVATE_EXT'
        return 0
    fi
    echo '10 0 io.github.gethackbook.radeon (0.2.2) PRIVATE_EXT'
    echo '11 0 as.vit9696.Lilu (1.7.2) PRIVATE_EXT'
    echo '12 0 as.vit9696.VirtualSMC (1.3.8) PRIVATE_EXT'
    echo '13 0 com.insanelymac.RTL812xLucy (1.1.402) PRIVATE_EXT'
    echo '14 0 as.vit9696.AppleALC (1.9.8) PRIVATE_EXT'
    echo '15 0 com.senmiko.AirportRTW (2.3.3) PRIVATE_EXT'
    echo '16 0 com.realtek.RealtekBluetoothFirmware (1.0.3) PRIVATE_EXT'
    echo '17 0 com.realtek.RealtekBTPatcher (1.0.3) PRIVATE_EXT'
    echo '18 0 as.acidanthera.BlueToolFixup (2.7.2) PRIVATE_EXT'
    if [ "$SIM" = mix ];then
        echo '19 0 as.vit9696.WhateverGreen (1.7.1) PRIVATE_EXT'
        echo '20 0 com.insanelymac.LucyRTL8125Ethernet (1.2.500) PRIVATE_EXT'
        return 0
    fi
    echo '21 0 com.dinovn.AMDZenPM (0.0.4)'
    case "$SIM" in
        wrongversion) echo '22 0 com.dinovn.AMDZenSMC (0.0.3)';;
        missing) echo '22 0 unknown.AMDZenSMC (0.0.4)';;
        *) echo '22 0 com.dinovn.AMDZenSMC (0.0.4)';;
    esac
    [ "$SIM" != dup ] || echo '23 0 com.dinovn.AMDZenPM (0.0.4)'
    [ "$SIM" != partial ]
}
desk_sensor(){
    [ "$#" -eq 2 ] && [ "$1" = -n ] || { echo bad >> "$HOME/sensor";return 65; }
    echo "$2" >> "$HOME/sensor"
    case "$2" in
        kern.amdzen.block_reason)
            case "$SIM" in
                unlocked) echo none;;
                changed) if [ -e "$HOME/reading" ];then echo conflict;else echo readonly;fi;;
                *)echo readonly;;
            esac;;
        kern.amdzen.tdie_mc) : > "$HOME/reading";echo 53200;;
        kern.amdzen.freq_max_mhz) echo 4520;;
        kern.amdzen.pkg_power_mw) echo 26400;;
        kern.amdzen.busy_permille)
            case "$SIM" in badvalue) echo 1001;; malformed) printf '100\nPRIVATE_SENSOR\n';; absent) return 1;; *) echo 138;; esac;;
        *) echo bad >> "$HOME/sensor";return 65;;
    esac
}
STUBS
sed -e '/^set -u$/a . "$(dirname "$0")/stubs"' -e 's@/usr/bin/id -u@echo 501@g' -e 's@/usr/bin/uname -m@echo x86_64@g' \
    -e 's@/usr/bin/sw_vers -productVersion@echo 15.8.5@g' -e 's@\[ -t 0 \] \&\& \[ -t 1 \]@true@g' \
    -e 's@/usr/bin/kmutil@desk_km@g' -e 's@/usr/sbin/sysctl@desk_sensor@g' \
    -e 's@/usr/sbin/networksetup@desk_ports@g' -e 's@/sbin/ifconfig@desk_link@g' -e 's@/sbin/route@desk_route@g' \
    -e 's@/usr/sbin/scutil@desk_dns@g' -e 's@/usr/sbin/system_profiler@desk_radio@g' -e 's@/usr/bin/plutil@desk_json@g' \
    -e 's@/usr/sbin/ioreg@desk_ios@g' -e 's@/usr/bin/pmset@desk_pm@g' -e 's@/usr/bin/open@desk_open@g' \
    -e 's@/usr/bin/afplay@desk_play@g' -e 's@/usr/bin/mktemp -d /tmp/n24-sound.XXXXXXXX@desk_slot@g' \
    -e 's@/usr/bin/curl@desk_curl@g' -e 's@/usr/bin/caffeinate@desk_keep@g' -e 's@/bin/sleep@desk_wait@g' \
    -e 's@/bin/date .*%z.*)@echo 20260102030400+0800)@g' "$src/Panel.command" > "$d/Panel.command"
if grep -Eq '/(s?bin)/(sysctl|kmutil|mktemp|afplay|caffeinate|curl|pmset|sleep|id|date|open|sw_vers|plutil|ioreg|system_profiler|scutil|route|ifconfig|networksetup)' "$d/Panel.command";then exit 65;fi
: > "$HOME/events"
run(){
    export SIM="$1"
    printf '%b' "$2" | /bin/bash "$d/Panel.command" > "$HOME/$1.txt"
    if grep -Eq 'PRIVATE_|192[.]0[.]2|2001:db8|169[.]254|en[017]|utun1' "$HOME/$1.txt";then exit 47; fi
}
for bad in none dup missing partial wrongversion mix;do
    run "$bad" 'Z\nQ\n'
    [ ! -e "$HOME/sensor" ] || exit 73
done
grep -q '两套显卡' "$HOME/mix.txt"
grep -q '两代网卡' "$HOME/mix.txt"
run unlocked 'Z\nQ\n'
grep -q '未确认传感器处于只读模式' "$HOME/unlocked.txt"
[ "$(cat "$HOME/sensor")" = kern.amdzen.block_reason ]
run changed 'Z\nQ\n'
grep -q '本次结果已丢弃' "$HOME/changed.txt"
for bad in badvalue malformed absent;do
    run "$bad" 'Z\nQ\n'
    grep -q '读数不全或越界' "$HOME/$bad.txt"
done
run readonly 'Z\nQ\n'
grep -q 'Tdie 53.2 °C    封装 26.4 W    最高有效频率 4520 MHz    平均 C0 13.8%' "$HOME/readonly.txt"
grep -q '三个扩展已加载' "$HOME/readonly.txt"
grep -q 'RTL812xLucy 已加载' "$HOME/readonly.txt"
grep -q 'HackbookRadeon 已加载' "$HOME/readonly.txt"
[ "$(wc -l < "$HOME/sensor")" -eq 31 ] && ! grep -q bad "$HOME/sensor" || exit 76
echo 'PASS driver versions, missing, partial and conflicting lists, read-only CPU guard, drift, invalid units, no raw values.'
run aironly '1\nZ\nW\nQ\n'
grep -q 'N24Air    认证通过' "$HOME/aironly.txt"
grep -q 'IPv4 Wi-Fi' "$HOME/aironly.txt"
grep -q 'N24Radeon 已加载' "$HOME/aironly.txt"
grep -q '蓝牙状态持续为零，保留共享天线' "$HOME/aironly.txt"
grep -q '直发 4294967333 帧，拼接 0 帧' "$HOME/aironly.txt"
grep -q '蓝牙交接    已回读控制器就绪标记' "$HOME/aironly.txt"
grep -q '控制器原已运行，版本、缓冲区和双模能力检查通过，未重传固件' "$HOME/aironly.txt"
grep -q 'N24BT 已加载' "$HOME/aironly.txt"
grep -q 'N24Ether 已加载' "$HOME/aironly.txt"
grep -q 'N24ALC 已加载' "$HOME/aironly.txt"
grep -q '近 4.05 秒封装平均功耗 32.6 W' "$HOME/aironly.txt"
grep -q 'ALC1220    3    最近一次唤醒配置已恢复' "$HOME/aironly.txt"
for bad in malformedpower outpower;do
    run "$bad" 'Z\nQ\n'
    grep -q '本次没有有效功耗样本' "$HOME/$bad.txt"
    ! grep -q '封装平均功耗' "$HOME/$bad.txt" || exit 86
done
! grep -q '最近一次唤醒配置已恢复' "$HOME/outpower.txt" || exit 87
echo 'PASS demand-driven power, duplicate and malformed readouts, board audio state and no private fields'
grep -q 'POST 安装无线助手' "$HOME/aironly.txt"
run airmulti '1\nQ\n'
! grep -q 'N24Air    认证通过' "$HOME/airmulti.txt" || exit 113
for x in 0 1 2 3 4 5 6 7 8 9 10 11;do
    printf '<class N24AirController, id 0x01>\n "N24API" = 1\n "N24State" = %s\n<class IOEthernetInterface, registered>\n "BSD Name" = "en12"\n' "$x" |
      awk -v mode=air -f "$d/Observe.awk" > "$HOME/air-state"
    grep -Fxq "AirState=$x" "$HOME/air-state"
    grep -Fxq "AirIf=en12" "$HOME/air-state"
done
printf '#N24:via 192.0.2.22\n#N24:ports\nHardware Port: Ethernet\nDevice: en2\n#N24:links\nen2: flags\n inet 192.0.2.22\n status: active\n#N24:route4\n interface: en2\n#N24:air\nAirState=6\nAirIf=en2\n' | awk -v mode=web -f "$d/Observe.awk" |grep -Fxq 'wifi/en2'
echo 'PASS desktop N24Air helper, 12 states, interface match, duplicate refused, path correlation, N24Radeon and N24BT'
run quick '1\n3\nn\nC\nn\nV\nn\nT\n5\nT\n30\nn\nQ\n'
[ ! -s "$HOME/events" ]
for note in '首个接口    有线网    系统标为内置    是' '2500 Mb/s' '手机 USB    链路未连接' '蓝牙 USB 候选 1' '已连接 3' '同时用于麦克风' 'IPv4 有线网' 'IPv6 隧道' 'Wi-Fi 有地址' 'DNS 已列出' '阻止闲置睡眠    有' 'IPv6 × 1' '活动屏幕 2';do
    grep -Fq "$note" "$HOME/quick.txt" || { echo "Expected $note";exit 6; }
done
run broken '1\nQ\n'
for note in 'Wi-Fi    未知' '默认输出 未知' '默认输入 未知' 'IPv4 多条' '有线网    链路已起但未见可用地址';do grep -Fq "$note" "$HOME/broken.txt" || exit 7;done
echo 'PASS local terminal checks, phone, dual-stack default route, VPN, 2.5G, active Bluetooth, invalid or duplicate readings and privacy.'
run other '1\nQ\n'
grep -Fq '系统标为内置    否' "$HOME/other.txt"
for x in duplicate missing offline;do run "$x" '1\nQ\n';done
for x in broken duplicate missing offline;do grep -Fq '系统标为内置    未知' "$HOME/$x.txt";done
for addr in 2001:db8::1 2400:db8:: 3001:1:2:3:4:5:6:7 2001:1:2:3:4:5:6:: 2001::;do
    printf '#N24:ports\nHardware Port: Ethernet\nDevice: en0\n#N24:links\nen0: flags\n\tinet6 %s\n\tstatus: active\n' "$addr" | awk -f "$d/Observe.awk" > "$HOME/v6"
    grep -qx 'lan6=1' "$HOME/v6"
done
for addr in 2001:db8::1: 2001::1::2 2001:db8::: 2001::1:2:3:4:5:6:7 2001:db8 2001:db8:0:0:0:0:0: 2001:abbbb::2 2001:x::1 2001:1:2:3:4:5:6:7:: fe80::1 fd00::1;do
    printf '#N24:ports\nHardware Port: Ethernet\nDevice: en0\n#N24:links\nen0: flags\n\tinet6 %s\n\tstatus: active\n' "$addr" | awk -f "$d/Observe.awk" > "$HOME/v6"
    grep -qx 'lan6=0' "$HOME/v6"
done
for state in active inactive;do
    printf '#N24:ports\nHardware Port: Ethernet\nDevice: en0\n#N24:links\nen0: flags\n\tinet 198.51.100.2\n\tstatus: %s\n#N24:route4\n interface: en0\n' "$state" | awk -f "$d/Observe.awk" > "$HOME/route"
    if [ "$state" = active ];then grep -qx 'path4=address' "$HOME/route";else grep -qx 'path4=down' "$HOME/route";fi
done
printf 'out=bluetooth\nin=usb\nlan=address\nwifi=address\nusb=4\nusbBt=1\npaired=3\ndisplay=2\n#second\nout=none\nwifi=down\n#settled\nout=none\nin=none\nwifi=address\nlan=down\nusb=3\nusbBt=0\npaired=2\ndisplay=1\n' | awk -v mode=compare -f "$d/Report.awk" > "$HOME/loss"
for note in '耳机未回到' '默认输入消失' '蓝牙连接变少' '蓝牙 USB 节点数量减少' '部分 USB 节点未归位' '屏幕数量减少' '网络地址未恢复' '已回到原观察值';do grep -Fq "$note" "$HOME/loss";done
printf 'out=bluetooth\n#second\nout=none\n#settled\nout=?\n' | awk -v mode=compare -f "$d/Report.awk" > "$HOME/loss"
if grep -q '耳机未回到' "$HOME/loss";then exit 55;fi
echo 'PASS primary NIC flags, missing/duplicate interfaces, incomplete registry, IPv6 parsing, transient and persistent wake failures.'
run all 'O\nI\nB\nN\nW\nD\nF\nA\nV\nY\nT\n30\ny\n2\nS\n\nQ\n'
grep -q '已通过系统网络' "$HOME/all.txt" && grep -q '日志中有本次' "$HOME/all.txt" && grep -q '观察值相同' "$HOME/all.txt" || exit 8
[ "$(grep -c '^pane ' "$HOME/events")" -eq 6 ]
for item in output input 'keep -i -t 1800' settle query;do [ "$(grep -xc "$item" "$HOME/events")" = 1 ]; done
[ "$(wc -l < "$HOME/events")" = 11 ]
grep -Fq '主屏报告尺寸 2560x1440' "$HOME/all.txt"
grep -Fq '143.98 Hz' "$HOME/all.txt"
run video '3\nY\nC\nY\nP\nQ\n'
[ "$(grep -c '3 / 3 通过' "$HOME/video.txt")" = 2 ]
for x in badcolors hardware missingframe softwareerror extraresult;do
    run "$x" '3\nY\nQ\n'
    [ "$(grep -c '未确认系统软解' "$HOME/$x.txt")" = 2 ]
    if grep -q '3 / 3 通过' "$HOME/$x.txt";then exit 11;fi
done
run shortaudio 'C\nY\nQ\n'
grep -Fq '试听未完成' "$HOME/shortaudio.txt"
[ "$(grep -xc 'stereo' "$HOME/events")" = 1 ] && [ "$(grep -xc 'player' "$HOME/events")" = 1 ] || exit 12
[ "$(grep -xc 'soft soft-h264' "$HOME/events")" = 6 ] && [ "$(grep -xc 'soft soft-hevc' "$HOME/events")" = 6 ] || exit 13
[ -z "$(find "$HOME" -name 'n24-sound.*' -print)" ]
if grep -q UNEXPECTED "$HOME/events";then exit 14;fi
echo 'PASS companion integrity in media and portable modes, software-only video evidence, display query, stereo consent/cleanup and player choice.'
run dark '2\ns\n\nQ\n'
grep -q '未能核实本次' "$HOME/dark.txt"
for x in portal redirect tls; do run "$x" 'V\nY\nQ\n';grep -q '未确认 Apple' "$HOME/$x.txt";done
run change '2\nR\n\nQ\n'
grep -q '数量相同' "$HOME/change.txt"
if grep -Eq '日志中有本次|未能核实本次' "$HOME/change.txt";then exit 9;fi
echo 'PASS six panel targets, input and output menu, timer confirmation, HTTPS success, portal, redirect, TLS error, wake, dark wake and device-only mode.'
run noconsent 'G\nN\nQ\n'
run badcompute 'G\nY\nQ\n'
grep -Fq '跳过绘制' "$HOME/badcompute.txt"
if grep -q draw "$HOME/events";then exit 40;fi
run passed 'G\nY\nQ\n'
grep -Fq '4 帧离屏绘制像素全部吻合' "$HOME/passed.txt"
for i in badpixels abortdraw;do run "$i" 'G\nY\nQ\n';grep -Fq '未能确认绘制' "$HOME/$i.txt";done
[ "$(grep -cx metal "$HOME/events")" = 4 ] && [ "$(grep -cx draw "$HOME/events")" = 3 ] || exit 62
[ "$(grep -cx transfer "$HOME/events")" = 1 ] || exit 63
grep -Fq '48 MiB 回读和边界检查通过' "$HOME/passed.txt"
for i in badcopy abortcopy;do run "$i" 'G\nY\nQ\n';grep -Fq '未能确认显存传输' "$HOME/$i.txt";done
[ "$(grep -cx transfer "$HOME/events")" = 3 ] || exit 64
[ "$(grep -cx present "$HOME/events")" = 1 ] || exit 112
grep -Fq '8 帧屏幕呈现时间及像素回读通过' "$HOME/passed.txt"
for i in badframe abortshow;do run "$i" 'G\nY\nQ\n';grep -Fq '未能确认屏幕呈现' "$HOME/$i.txt";done
[ "$(grep -cx present "$HOME/events")" = 3 ] || exit 114
run already 'U\nQ\n'
run broken 'U\nQ\n'
run cancelwifi 'U\nn\nQ\n'
run shiftwifi 'U\nY\nQ\n'
grep -Fq '开关已经打开' "$HOME/already.txt"
grep -Fq '无法确认唯一' "$HOME/broken.txt"
grep -Fq '已取消' "$HOME/cancelwifi.txt"
grep -Fq '接口或开关已改变' "$HOME/shiftwifi.txt"
if grep -q enable "$HOME/events";then exit 41;fi
run onwifi 'U\nY\nQ\n'
grep -Fq 'Wi-Fi 已打开并回读' "$HOME/onwifi.txt"
for i in failedwifi noread;do run "$i" 'U\nY\nQ\n';grep -Fq '未能回读开启状态' "$HOME/$i.txt";done
[ "$(grep -cx enable "$HOME/events")" = 3 ] || exit 72
for i in weblan webwifi webv6 webphone webvpn webdup webunknown webmove webbad;do
    run "$i" 'V\nY\nQ\n'
    case "$i" in
        weblan)note='均对应有线网';;
        webwifi|webv6)note='均对应 Wi-Fi';;
        webphone)note='均对应手机 USB';;
        webbad)note='未确认 Apple';;
        *)note='未能确定实际接口';;
    esac
    grep -Fq "$note" "$HOME/$i.txt" || { echo "failure $i";exit 73; }
done
if grep -q UNEXPECTED "$HOME/events";then exit 14;fi
echo 'PASS conditional raster runs, incomplete readback, GPU timeout, Wi-Fi consent and repeat identity, path evidence for Ethernet, WLAN, USB and IPv6, VPN and changed routes.'
echo 'Stubbed commands only, no host settings or media accessed.'
