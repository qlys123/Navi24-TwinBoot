#!/bin/bash
# Git Bash. Replace every host command in a synthetic copy. No actual playback,
# sleep, network inspection or user desktop writes. Refuse a nonempty test path.
set -eu
cd "$(dirname "$0")"
[ -d "$1" ] && [ ! -L "$1" ] && [ -z "$(ls -A "$1")" ] || exit 1
export HOME="$1"
m="$HOME/Mock Medium"
mkdir "$HOME/Desktop" "$m" "$m/N24"
cp ../mac/N24/Devices.awk "$m/N24/"
cat > "$m/N24/N24Probe" <<'PROBE'
#!/bin/bash
if [ "$1" = stereo ]; then head -c 384044 /dev/zero;exit 0; fi
[ "$1" = devices ] || exit 1
echo probe >> "$HOME/runs"
echo 'ActiveScreens=1'
echo 'Input=active'
echo 'InputTransport=usb'
echo 'InputChannels=1'
echo 'InputHz=44100'
echo 'Output=active'
echo 'OutputChannels=2'
echo 'OutputHz=48000'
echo 'OutputName=PRIVATE_NAME'
echo 'InputTransport=PRIVATE_NAME'
if [ "$(wc -l < "$HOME/runs")" = 1 ]; then
    echo 'OutputTransport=hdmi'
    echo 'MainScreen=2560x1440'
    echo 'Refresh100=5994'
else
    echo 'OutputTransport=builtin'
    echo 'MainScreen=1920x1080'
fi
PROBE
sha256sum "$m/N24/N24Probe" | awk '{print $1}' > "$m/N24/Probe.sha"
cat > "$m/N24/stubs" <<'STUB'
fake_id(){ echo 501; }
fake_date(){ echo '20260214210500+0800'; }
fake_pm(){
  echo '2026-02-13 19:02:00 +0800 Sleep Entering Sleep state PRIVATE_NAME'
  echo '2026-02-13 19:05:02 +0800 Wake Wake from Deep Idle PRIVATE_NAME'
  echo '2026-02-14 21:05:08 +0800 Sleep Entering Sleep state PRIVATE_NAME'
  echo '2026-02-14 21:05:13 +0800 DarkWake DarkWake from Deep Idle PRIVATE_NAME'
  case "$EVENT" in
    paired) echo '2026-02-14 21:08:15 +0800 Wake Wake from Deep Idle PRIVATE_NAME';;
    partial) echo '2026-02-14 21:08:15 +0800 Wake Wake from Deep Idle PRIVATE_NAME'
        echo '2026-02-14 21:09:05 +0800 Sleep Entering Sleep state PRIVATE_NAME';;
    zone) echo '2026-02-14 21:08:15 +0900 Wake Wake from Deep Idle PRIVATE_NAME';;
    *) :;;
  esac
}
fake_plutil(){
    [ "$1" = -extract ] && [ "$3" = raw ] && [ "$4" = -expect ] && [ "$6" = -o ] && [ "$7" = - ] && [ "$8" = - ] || return 1
    [ "$(cat)" = 'PRIVATE_NAME JSON' ] || return 1
    case "$2:$5" in
    SPBluetoothDataType:array) if [ "$EVENT" = partial ];then echo 2;else echo 1;fi;;
    SPBluetoothDataType.0.controller_properties.controller_state:string)
        if [ "$EVENT" = dark ];then echo attrib_off;else echo attrib_on;fi;;
    SPBluetoothDataType.0.device_connected:array)
        case "$EVENT" in
            paired) if [ "$(wc -l < "$HOME/runs")" = 1 ];then echo 2;else echo 1;fi;;
            zone) echo PRIVATE_NAME;;
            *) echo 0;;
        esac;;
    *) return 1;;
    esac
}
fake_profiler(){
    case "$*" in
    *-json*SPBluetoothDataType*) printf 'PRIVATE_NAME JSON';;
    *SPBluetoothDataType*) printf '    Bluetooth Controller:\n        Address: PRIVATE_NAME\n        State: On\n    Connected:\n        State: Off\n';;
    *SPSerialATADataType*) printf 'Model: Samsung SSD 870 EVO 1TB\nTRIM Support: Yes\nSerial Number: PRIVATE_NAME\nModel: Other\nTRIM Support: No\n';;
    esac
}
fake_io(){ printf '<class IOUSBHostDevice, registered>\n "idVendor" = 3034\n "idProduct" = 55587\n "USB Product Name" = "PRIVATE_NAME"\n'; }
fake_network(){ printf 'Hardware Port: Wi-Fi\nDevice: en7\nEthernet Address: PRIVATE_NAME\nHardware Port: Ethernet\nDevice: en1\nHardware Port: iPhone USB\nDevice: en8\n'; }
fake_if(){
    printf 'en7: flags\n inet 169.254.1.6 netmask PRIVATE_NAME\n status: active\nen1: flags\n inet 10.2.14.32 netmask PRIVATE_NAME\n media: autoselect (2500baseT <full-duplex>)\n status: active\n'
    printf 'en8: flags\n inet 239.1.1.1 netmask PRIVATE_NAME\n inet 0.0.0.0 netmask PRIVATE_NAME\n'
    if [ "$EVENT" = paired ]; then printf ' inet 172.20.10.2 netmask PRIVATE_NAME\n';fi
    printf ' status: active\n'
    printf 'bridge0: flags\n inet 10.2.14.32\n status: active\n'
}
fake_play(){ echo "silence-stub" >> "$HOME/plays"; }
STUB
sed -e 's@/usr/bin/id -u@fake_id@g' -e 's@/bin/cp -X@/bin/cp@g' -e 's@/usr/bin/shasum -a 256@/usr/bin/sha256sum@g' \
    -e '/^here=/a . "$here/stubs"' -e 's@/usr/bin/pmset@fake_pm@g' -e 's@/bin/date@fake_date@g' \
    -e 's@/usr/sbin/system_profiler@fake_profiler@g' -e 's@/usr/bin/plutil@fake_plutil@g' -e 's@/usr/sbin/ioreg@fake_io@g' \
    -e 's@/usr/sbin/networksetup@fake_network@g' -e 's@/sbin/ifconfig@fake_if@g' -e 's@/usr/bin/afplay@fake_play@g' \
    ../mac/N24/devices.sh > "$m/N24/devices.sh"
! grep -E ' /(usr/)?s?bin/(afplay|plutil|system_profiler|ioreg|pmset|ifconfig|date|networksetup|sw_vers|id) ' "$m/N24/devices.sh" || exit 3
sed -n '1,/^case .* in quick[|]/p' ../mac/Verify.command | sed '$d' > "$m/Verify.command"
grep -q 'devices.sh' "$m/Verify.command"
export EVENT=paired
printf '\nS\n\n' | /bin/bash "$m/Verify.command" devices > "$HOME/pair"
[ ! -e "$HOME/plays" ]
for str in '本次睡眠与正常唤醒' '59.94 Hz  →  未知' 'HDMI  →  内置' '2560x1440  →  1920x1080' '蓝牙开关    开' '蓝牙候选    1' 'TRIM    开' '2500 Mb/s' '无线IPv4    0' '有线IPv4    1' '有线链路    1' '无线链路    1' '蓝牙已连接    2  →  1' '手机USB的IPv4    1' '观察到活动的 USB 网络';do
    grep -q "$str" "$HOME/pair" || { echo "missing $str";cat "$HOME/pair";exit 4; }
done
for EVENT in partial zone dark;do
    printf '\nS\n\n' | /bin/bash "$m/Verify.command" devices > "$HOME/$EVENT"
    grep -q '未确认本次睡眠' "$HOME/$EVENT"
done
grep -q '蓝牙已连接    未知' "$HOME/zone"
grep -q '手机USB的IPv4    0' "$HOME/zone"
grep -q '蓝牙开关    未知' "$HOME/partial"
grep -q '蓝牙开关    关' "$HOME/dark"
grep -q '蓝牙已连接    未知' "$HOME/dark"
echo 'PASS paired changes, ambiguous Bluetooth, closed controller, malformed counts, cellular USB and multicast filtering'
[ ! -e "$HOME/plays" ]
printf 'Y\nR\n\n' | /bin/bash "$m/Verify.command" devices > "$HOME/repeat"
grep -q '未要求验证睡眠' "$HOME/repeat"
[ "$(cat "$HOME/plays")" = silence-stub ]
[ "$(find "$HOME/Desktop" -name First.txt | wc -l)" = 5 ]
[ "$(find "$HOME/Desktop" -name Compare.txt | wc -l)" = 5 ]
if grep -Erq --include='*.txt' 'PRIVATE_NAME|169[.]254[.]|10[.]2[.]14[.]32|172[.]20[.]10[.]2|239[.]1[.]1[.]1|2026-02-' "$HOME/Desktop";then exit 5;fi
echo 'PASS synthetic display, channel metadata, Bluetooth, 870 TRIM, 2.5GbE, Wi-Fi and privacy'
echo 'PASS sleep pair, historical/dark wake, partial pair, time zone, manual recheck, consent. No playback.'
echo bad > "$m/N24/Probe.sha"
printf '\n' | /bin/bash "$m/Verify.command" devices > "$HOME/rejected"
grep -q '原生工具核对失败' "$HOME/rejected"
[ "$(wc -l < "$HOME/runs")" = 10 ]
[ "$(cat "$HOME/plays")" = silence-stub ]
echo 'PASS modified probe skipped, other observations retained'
