#!/bin/bash
# Run with Git Bash and a new empty directory. Every native macOS tool and
# report collector is replaced by synthetic transcript output in the copy.
set -eu
cd "$(dirname "$0")"
testroot="$1"
[ -d "$testroot" ] && [ ! -L "$testroot" ] && [ -z "$(ls -A "$testroot")" ] || exit 2
export HOME="$testroot"
media="$HOME/NAVI24 fixture"
mkdir "$HOME/Desktop" "$media" "$media/N24" "$media/N24/Desk"
cp ../mac/N24/Desk/Observe.awk "$media/N24/Desk/"
cp ../mac/N24/devices.sh ../mac/N24/Devices.awk ../mac/N24/Summary.awk ../mac/N24/Checklist.txt "$media/N24/"
cat > "$media/N24/N24Probe" <<'FAKEPROBE'
#!/bin/bash
echo "$1" >> "$HOME/order"
case "$1" in
  metal|draw|transfer|present)
        if [ ! -e "$HOME/draw-test" ];then echo "MetalCompute=NO_DEVICE";exit 11;fi
        echo 'HypervisorIndicator=none_detected CPUID=0 sysctl=0'
        echo 'MetalDeviceCount=1'
        echo 'MetalGPU 0 Fixture PCI=1002:743f SUBSYS=00000000 REV=00'
        echo 'Display=1920x1080 active_target_gpu=yes'
        if [ "$1" = metal ];then
            echo 'MetalChecked=8388608 mismatches=0 checksum=0040009472239a00'
            echo 'MetalCompute=PASS_1002_743F_WITH_ACTIVE_DISPLAY'
        elif [ "$1" = present ];then
            echo 'PresentChecked=1179648 frames=8 pixels=512x288 bgra8=1 timestamps=8 skipped=0 checksum=6f4c1fde8a4d3968'
            echo 'PresentResult=PASS_1002_743F_ONSCREEN'
        elif [ "$1" = transfer ];then
            echo 'TransferChecked=50331648 queues=2 rounds=6 private=1 guards=ok mismatches=0 checksum=005ffff854e00000'
            echo 'TransferResult=PASS_1002_743F_WITH_ACTIVE_DISPLAY'
        else
            echo 'RenderChecked=921600 frames=4 pixels=640x360 rgba8=1 mismatches=0 checksum=af177b2b8e726400'
            echo 'RenderResult=PASS_1002_743F_WITH_ACTIVE_DISPLAY'
            if [ -f "$HOME/timeout" ];then exit 142;fi
        fi
        exit 0;;
  h264) echo 'Codec=H264 advertisedHardwareDecode=0.'
        echo 'H264 HW_REQUIRED result=NO_PROOF status=-1 callback=0 callback_status=0 ycbcr7=0 VideoToolboxHardware=-1'
        echo 'H264 SOFTWARE_REQUEST result=PASS status=0 callback=1 callback_status=0 ycbcr7=1 VideoToolboxHardware=0'
        echo 'VideoSummary=HW_UNCONFIRMED SW_CONFIRMED'
        exit 31;;
  hevc) exit 32;;
  loop-h264|loop-hevc)
        c=H264;[ "$1" != loop-hevc ] || c=HEVC
        echo "Codec=$c advertisedHardwareDecode=1."
        echo "$c HW_REQUIRED result=PASS status=0 callback=1 callback_status=0 ycbcr7=1 VideoToolboxHardware=1"
        echo "$c SOFTWARE_REQUEST result=PASS status=0 callback=1 callback_status=0 ycbcr7=1 VideoToolboxHardware=0"
        echo "VideoRounds=$c HW=59 SW=60 target=60"
        echo 'VideoSummary=HW_UNCONFIRMED SW_CONFIRMED'
        exit 31;;
  *) exit 77;;
esac
FAKEPROBE
sha256sum "$media/N24/N24Probe" | awk '{print $1}' > "$media/N24/Probe.sha"
cat > "$media/stubs.sh" <<'END_STUBS'
fake_id(){ echo 501; }
fake_empty(){ :; }
fake_kmutil(){
    if [ -e "$HOME/n24combo" ];then
        printf '99 0 org.navi24lab.N24Radeon (1.2.0)\n98 0 org.navi24lab.N24Air (1.2.0)\n97 0 org.navi24lab.N24BT (1.2.0)\n96 0 org.navi24lab.N24Ether (1.0.0)\n'
        return 0
    fi
    printf '99 0 io.github.gethackbook.radeon (0.2.2) 0xdeadbeef\n98 0 com.insanelymac.RTL812xLucy (1.1.402) 0xdeadbeef\n97 0 as.vit9696.AppleALC PRIVATE_LABEL\n'; }
fake_ioreg(){
    if [ -e "$HOME/n24combo" ];then
        case "$*" in
            *N24AirController*) printf '<class N24AirController, registered>\n "N24API" = 1\n "N24State" = 6\n "N24SharePolicy" = 2\n "N24Survey" = 7\n "N24TxDirect" = 4294967333\n "N24TxGather" = 0\n "N24Epoch" = 98764510\n <class IOEthernetInterface, registered>\n "BSD Name" = "en2"\n "Key" = "PRIVATE_LABEL"\n';return;;
            *HackbookRadeon*)return 0;;
            *N24Radeon*) printf '<class N24Radeon, registered>\n "Card number" = 29759\n "Library" = "ready"\n "Graphics" = "ready"\n "Display" = "ready"\n "N24Selection" = 1\n "N24Ready" = 7\n "N24Callbacks" = 15\n "N24Repeated" = 2\n "N24Regions" = 48\n "N24FirmwareCopies" = 15\n "N24Verified" = 7\n "N24DisplayBuild" = 3\n "N24Revision" = 0\n';return;;
            *IOUSBHostDevice*) printf '<class IOUSBHostDevice, registered>\n "idVendor" = 3034\n "idProduct" = 55586\n "N24BTResult" = "verified"\n "N24BTStage" = 12\n "N24BTHandoff" = 1\n';return;;
        esac
    fi
    case "$*" in
        *HackbookRadeon*) printf '<class HackbookRadeon, registered>\n "Card number" = 29759\n "Library" = "ready"\n "Graphics" = "ready"\n "Display" = "ready"\n "Board check" = "nothing to do"\n "Serial Number" = "PRIVATE_LABEL"\n';;
        *IOAudioEngine*) echo '<class IOAudioEngine, registered>';;
        *IOUSBHostDevice*) printf '<class IOUSBHostDevice, registered>\n "idVendor" = 3034\n "idProduct" = 55586\n "USB Serial Number" = "PRIVATE_LABEL"\n';;
    esac
}
fake_network(){ printf 'Hardware Port: Wi-Fi\nDevice: en7\nEthernet Address: PRIVATE_LABEL\nHardware Port: Ethernet\nDevice: en2\nHardware Port: iPad USB\nDevice: en12\n'; }
fake_ifconfig(){ printf 'en2: flags\n inet PRIVATE_LABEL\n status: active\nen7: flags\n status: inactive\nen12: flags\n status: active\n'; }
fake_extract(){
    raw=$(/bin/cat)
    [ "$raw" = PRIVATE_JSON ] || return 1
    case "$2" in
      SPBluetoothDataType)echo 1;;
      SPBluetoothDataType.0.controller_properties.controller_state)echo attrib_on;;
      SPBluetoothDataType.0.device_connected)echo 2;;
      *)return 1;;
    esac
}
fake_profiler(){
    if [ "$1" = -timeout ];then shift 2;fi
    case "$1" in
       -json) if [ -f "$HOME/n24combo" ];then echo PRIVATE_JSON;fi;;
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
    -e 's@/usr/bin/plutil@fake_extract@g' \
    -e 's@/usr/sbin/system_profiler@fake_profiler@g' \
    -e 's@/usr/sbin/networksetup@fake_network@g' -e 's@/sbin/ifconfig@fake_ifconfig@g' \
    ../mac/Verify.command > "$media/Verify.command"
! grep -E ' /(usr/)?s?bin/(system_profiler|ioreg|pmset|ifconfig|sysctl|networksetup|sw_vers|kmutil|diskutil|id) ' "$media/Verify.command" || exit 4
sed -n '/^diagnostic=/,/^# The optional launcher/p' ../mac/Desktop.command | sed '$d;s@/usr/bin/shasum -a 256@/usr/bin/sha256sum@g' > "$media/mock_post"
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
grep -q '743F 三个组件就绪' "$HOME/quick.txt"
grep -q '机型策略 无需变更' "$HOME/quick.txt"
grep -q '观察到实验驱动服务' "$HOME/quick.txt"
grep -q '发现 RTL812xLucy 记录' "$HOME/quick.txt"
grep -Fxq 'io.github.gethackbook.radeon (0.2.2)' "$HOME"/Desktop/Navi24-Check-*/Result.txt
if grep -q 'PRIVATE_LABEL' "$HOME"/Desktop/Navi24-Check-*/Result.txt;then exit 66;fi
if grep -q 'PRIVATE_LABEL' "$HOME/quick.txt";then exit 6;fi
grep -q '手机USB  观察到活动链路' "$HOME"/Desktop/Navi24-Check-*/Summary.txt
(cd "$media" && /bin/bash ./Verify.command > "$HOME/default.txt")
grep -q '快速体检只读取设备状态' "$HOME/default.txt"
[ ! -s "$HOME/order" ] || exit 64
echo 'PASS unqualified invocation defaults to quick, no decoder or GPU work'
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
[ "$(find "$HOME/Desktop" -name Summary.txt | wc -l)" = 4 ]
echo 'PASS full test preserves diagnostics before Metal'
/bin/bash "$entry" <<< 5 > "$HOME/loop.txt"
grep -q 'H.264    硬解 59/60 未通过    /    软解 60/60 通过' "$HOME/loop.txt"
grep -q 'HEVC     硬解 59/60 未通过' "$HOME/loop.txt"
[ "$(tr '\n' ' ' < "$HOME/order")" = 'h264 hevc h264 hevc metal loop-h264 loop-hevc ' ]
echo 'PASS repeated decoder test refuses 59/60 successes without discarding the software result'
touch "$HOME/draw-test"
/bin/bash "$entry" <<< 3 > "$HOME/graphics.txt"
grep -q '8 轮计算通过' "$HOME"/Desktop/Navi24-Check-*/Before-Draw.txt
grep -q '921600 个像素回读通过' "$HOME/graphics.txt"
touch "$HOME/timeout"
/bin/bash "$entry" <<< 3 > "$HOME/timeout.txt"
grep -q '未取得完整绘制证明' "$HOME/timeout.txt"
[ "$(find "$HOME/Desktop" -name Before-Draw.txt | wc -l)" = 2 ]
[ "$(tail -n 10 "$HOME/order" | tr '\n' ' ')" = 'h264 hevc metal draw transfer present h264 hevc metal draw ' ]
grep -q '48 MiB 回读和边界检查通过' "$HOME/graphics.txt"
[ "$(find "$HOME/Desktop" -name Before-Transfer.txt | wc -l)" = 1 ]
grep -q '921600 个像素回读通过' "$HOME"/Desktop/Navi24-Check-*/Before-Transfer.txt
[ "$(find "$HOME/Desktop" -name Before-Present.txt | wc -l)" = 1 ]
grep -q '48 MiB 回读和边界检查通过' "$HOME"/Desktop/Navi24-Check-*/Before-Present.txt
grep -q '8 帧屏幕呈现时间及像素回读通过' "$HOME/graphics.txt"
echo 'PASS conditional raster, transfers and presentation, earlier snapshots and refusal after timeout'
printf 'changed\n' >> "$media/N24/Probe.sha"
if /bin/bash "$entry" <<< 3 > "$HOME/rejected.txt" 2>&1;then exit 7;fi
grep -q '请接好原始' "$HOME/rejected.txt"
[ "$(find "$HOME/Desktop" -name Summary.txt | wc -l)" = 7 ]
echo 'PASS previous entry preserved, changed media refused. Synthetic fixtures only.'
touch "$HOME/n24combo"
(cd "$media" && /bin/bash ./Verify.command > "$HOME/combo.txt")
grep -q '24H350 三个组件共 48 处写入回读一致' "$HOME/combo.txt"
grep -q 'N24Radeon    驱动确认单张目标卡' "$HOME/combo.txt"
grep -q 'N24Air 认证通过。接口活动' "$HOME/combo.txt"
grep -q 'N24Ether 已加载' "$HOME/combo.txt"
grep -q '天线策略    蓝牙状态持续为零，保留共享天线' "$HOME/combo.txt"
grep -q '搜索状态    收到热点广播或响应' "$HOME/combo.txt"
grep -q '蓝牙连接    系统报告当前连接 2 个设备' "$HOME/combo.txt"
grep -q '复制 4/4 份显卡固件' "$HOME/combo.txt"
grep -q '直发 4294967333 帧，拼接 0 帧' "$HOME/combo.txt"
grep -q '蓝牙交接    已回读控制器就绪标记' "$HOME/combo.txt"
grep -q 'N24BT    固件加载器已回读确认' "$HOME/combo.txt"
if grep -q '有线     观察到活动链路' "$HOME/combo.txt";then exit 68;fi
grep -Fxq 'N24Revision=0' "$HOME"/Desktop/Navi24-Check-*/Result.txt
if grep -Eq 'PRIVATE_LABEL|PRIVATE_JSON|98764510' "$HOME"/Desktop/Navi24-Check-*/Result.txt;then exit 69;fi
echo 'PASS four compiled drivers, active N24Air, no false LAN, status without private values'
