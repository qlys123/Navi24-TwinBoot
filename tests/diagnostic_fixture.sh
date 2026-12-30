#!/bin/bash
# Run with Git Bash and a new empty directory. Every native macOS tool and
# report collector is replaced by synthetic transcript output in the copy.
set -eu
cd "$(dirname "$0")"
testroot="$1"
[ -d "$testroot" ] && [ ! -L "$testroot" ] && [ -z "$(ls -A "$testroot")" ] || exit 2
export HOME="$testroot"
media="$HOME/NAVI24 fixture"
mkdir "$HOME/Desktop" "$media" "$media/N24"
cp ../mac/N24/Summary.awk ../mac/N24/Checklist.txt "$media/N24/"
cat > "$media/N24/N24Probe" <<'FAKEPROBE'
#!/bin/bash
echo "$1" >> "$HOME/order"
case "$1" in
  metal) echo "MetalCompute=NO_DEVICE";exit 11;;
  h264) echo 'Codec=H264 advertisedHardwareDecode=0.'
        echo 'H264 HW_REQUIRED result=NO_PROOF status=-1 callback=0 callback_status=0 luma7=0 VideoToolboxHardware=-1'
        echo 'H264 SOFTWARE_REQUEST result=PASS status=0 callback=1 callback_status=0 luma7=1 VideoToolboxHardware=0'
        echo 'VideoSummary=HW_UNCONFIRMED SW_CONFIRMED'
        exit 31;;
  hevc) exit 32;;
  *) exit 77;;
esac
FAKEPROBE
sha256sum "$media/N24/N24Probe" | awk '{print $1}' > "$media/N24/Probe.sha"
cat > "$media/stubs.sh" <<'END_STUBS'
fake_id(){ echo 501; }
fake_empty(){ :; }
fake_kmutil(){ printf '99 0 org.sample.HackbookRadeon (0.2.2) 0xdeadbeef\n'; }
fake_ioreg(){
    case "$*" in
        *HackbookRadeon*) echo '<class HackbookRadeon, registered>';;
        *IOAudioEngine*) echo '<class IOAudioEngine, registered>';;
        *IOUSBHostDevice*) printf '<class IOUSBHostDevice, registered>\n "idVendor" = 3034\n "idProduct" = 55586\n "USB Serial Number" = "PRIVATE_LABEL"\n';;
    esac
}
fake_network(){ printf 'Hardware Port: Wi-Fi\nDevice: en7\nEthernet Address: PRIVATE_LABEL\nHardware Port: Ethernet\nDevice: en2\n'; }
fake_ifconfig(){ printf 'en2: flags\n inet PRIVATE_LABEL\n status: active\nen7: flags\n status: inactive\n'; }
fake_profiler(){
    case "$1" in
       SPBluetoothDataType) printf 'Bluetooth:
    Bluetooth Controller:\n       Address: PRIVATE_LABEL\n       State: On\n    Connected:\n       PRIVATE_LABEL:\n         State: Off\n';;
       SPDisplaysDataType) printf '        VRAM: 4 GB\n        Serial Number: PRIVATE_LABEL\n';;
       SPSerialATADataType) printf '870 EVO\nSerial Number: PRIVATE_LABEL\n';;
    esac
}
END_STUBS
sed -e '/^set -u$/a . "$(dirname "$0")/stubs.sh"' \
    -e 's@/usr/bin/id -u@fake_id@g' -e 's@/bin/cp -X@/bin/cp@g' \
    -e 's@/usr/bin/shasum -a 256@/usr/bin/sha256sum@g' \
    -e 's@/usr/bin/sw_vers@fake_empty@g' -e 's@/usr/bin/uname@fake_empty@g' \
    -e 's@/usr/sbin/sysctl@fake_empty@g' -e 's@/usr/bin/pmset@fake_empty@g' \
    -e 's@/usr/bin/kmutil@fake_kmutil@g' -e 's@/usr/sbin/ioreg@fake_ioreg@g' \
    -e 's@/usr/sbin/system_profiler@fake_profiler@g' \
    -e 's@/usr/sbin/networksetup@fake_network@g' -e 's@/sbin/ifconfig@fake_ifconfig@g' \
    ../mac/Verify.command > "$media/Verify.command"
! grep -E ' /(usr/)?s?bin/(system_profiler|ioreg|pmset|ifconfig|sysctl|networksetup|sw_vers|kmutil|diskutil|id) ' "$media/Verify.command" || exit 4
sed -n '/^diagnostic=/,/^if .*N24DISK[.]TXT/p' ../mac/Desktop.command | sed '$d;s@/usr/bin/shasum -a 256@/usr/bin/sha256sum@g' > "$media/mock_post"
[ -s "$media/mock_post" ] && ! grep -E '(sudo|diskutil|reboot|shutdown|profile[.]sh)' "$media/mock_post" || exit 5
cd "$media"
. ./mock_post <<< Y
entry="$HOME/Desktop/Navi24 体检.command"
[ -f "$entry" ]
snapshot=$(sha256sum "$entry")
. ./mock_post <<< Y
[ "$snapshot" = "$(sha256sum "$entry")" ]
/bin/bash -n "$entry"
/bin/bash "$entry" <<< '' > "$HOME/quick.txt"
[ ! -e "$HOME/order" ]
grep -q '检测到音频引擎' "$HOME/quick.txt"
grep -q '无线     有接口，链路未激活' "$HOME/quick.txt"
grep -q '有线     观察到活动链路' "$HOME/quick.txt"
grep -q '系统报告蓝牙已开启' "$HOME/quick.txt"
grep -q '快速体检跳过解码' "$HOME/quick.txt"
grep -q '观察到实验驱动服务' "$HOME/quick.txt"
if grep -q 'PRIVATE_LABEL' "$HOME/quick.txt";then exit 6;fi
echo 'PASS mock quick report, link correlation, Bluetooth scope, display filtering and no native probes'
/bin/bash "$entry" <<< 2 > "$HOME/video.txt"
[ "$(tr '\n' ' ' < "$HOME/order")" = 'h264 hevc ' ]
grep -q 'H.264    未证实硬解    /    已验证样本软解' "$HOME/video.txt"
grep -q '本次未运行计算' "$HOME/video.txt"
echo 'PASS video-only, soft-only success with exit 31'
/bin/bash "$entry" <<< 3 > "$HOME/full.txt"
[ "$(tr '\n' ' ' < "$HOME/order")" = 'h264 hevc h264 hevc metal ' ]
grep -q '没有列出 Metal 设备' "$HOME/full.txt"
grep -q '已验证样本软解' "$HOME"/Desktop/Navi24-Check-*/Before-Metal.txt
[ "$(find "$HOME/Desktop" -name Summary.txt | wc -l)" = 3 ]
echo 'PASS full test preserves diagnostics before Metal'
printf 'changed\n' >> "$media/N24/Probe.sha"
if /bin/bash "$entry" <<< 3 > "$HOME/rejected.txt" 2>&1;then exit 7;fi
grep -q '请接好原始' "$HOME/rejected.txt"
[ "$(find "$HOME/Desktop" -name Summary.txt | wc -l)" = 3 ]
echo 'PASS previous entry preserved, changed media refused. Synthetic fixtures only.'
