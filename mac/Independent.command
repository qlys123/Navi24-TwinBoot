#!/bin/bash
# Opt-in only. Never copies to an existing EFI directory, never updates BootOrder.
set -eu
set -o pipefail
cd "$(dirname "$0")" || exit 1
media=$(pwd -P)
. "$media/N24/guard.sh"
[ "$(/usr/bin/id -u)" = 0 ] || fail "请先核对 U 盘来源。在目标系统终端运行 sudo /bin/bash 加本脚本的完整路径。"
[ "$(/usr/bin/uname -m)" = x86_64 ] && [ ! -e "/Install macOS Sequoia.app" ] || fail "请从安装完成后的桌面运行。"
case "$(/usr/bin/sw_vers -productVersion)" in 15.*) :;; *) fail "只处理 Sequoia 15 系统。";; esac
scratch=$(/usr/bin/mktemp -d /private/tmp/n24-efi.XXXXXXXX) || fail "无法分配临时目录。"
mounted=0
finish() {
    if [ "$mounted" = 1 ]; then
        /usr/sbin/diskutil unmount "$esp" >/dev/null || printf '请在磁盘工具手动卸载 %s。\n' "$esp"
    fi
    /bin/rm -f "$scratch/volume" "$scratch/apfs" "$scratch/store" "$scratch/physical" "$scratch/parts" "$scratch/esp" "$scratch/source"
    /bin/rmdir "$scratch/point" 2>/dev/null || :
    /bin/rmdir "$scratch" 2>/dev/null || :
}
trap finish EXIT
get_info "$media" source
[ "$(field "$scratch/source" BusProtocol)" = USB ] && [ "$(field "$scratch/source" MountPoint)" = "$media" ] || fail "请直接从已验证的原 U 盘根目录运行。"
[ -f "$media/EFI.SHA256" ] && [ ! -L "$media/EFI.SHA256" ] && [ -f "$media/EFI/BOOT/BOOTX64.EFI" ] || fail "未找到引导文件或清单。"
review_files() {
    local base="$1" path input digest count=0 n
    [ -d "$base/EFI" ] && [ ! -L "$base/EFI" ] || fail "EFI 不是普通目录。"
    [ -z "$(/usr/bin/find "$base/EFI" -type l -print)" ] || fail "EFI 中存在链接。"
    while IFS= read -r input; do
        digest=${input:0:64}
        path=${input:66}
        [[ "$digest" =~ ^[a-f0-9]{64}$ ]] && [[ "$path" =~ ^EFI/[a-zA-Z0-9_./+-]+$ ]] && [[ "$path" != *..* ]] || fail "引导清单路径异常。"
        [ -f "$base/$path" ] && [ "$(sha "$base/$path")" = "$digest" ] || fail "引导文件缺失或校验失败。"
        count=$((count+1))
    done < "$media/EFI.SHA256"
    n=$(/usr/bin/find "$base/EFI" -type f -print | /usr/bin/wc -l)
    [ "$count" -eq "$n" ] && [ "$count" -gt 20 ] || fail "EFI 文件数量有变化。"
}
check_esp() {
    local disk0 idx q content
    resolve_sata /
    /usr/sbin/diskutil list -plist "$physical" > "$scratch/parts" || fail "无法读取分区表。"
    disk0=$(field "$scratch/parts" AllDisksAndPartitions.0.DeviceIdentifier)
    [ "$disk0" = "$physical" ] || fail "枚举到其他磁盘。"
    idx=0;esp=
    while [ "$idx" -lt 128 ]; do
        q="AllDisksAndPartitions.0.Partitions.$idx"
        content=$(field "$scratch/parts" "$q.Content")
        [ -n "$content" ] || break
        if [ "$content" = EFI ]; then
            [ -z "$esp" ] || fail "EFI 分区不唯一。"
            esp=$(field "$scratch/parts" "$q.DeviceIdentifier")
        fi
        idx=$((idx+1))
    done
    is_slice "$esp" || fail "未发现独立的 EFI 分区。"
    get_info "$esp" esp
    [ "$(field "$scratch/esp" ParentWholeDisk)" = "$physical" ] && [ "$(field "$scratch/esp" Content)" = EFI ] || fail "EFI 所属磁盘或类型异常。"
    [ -z "$(field "$scratch/esp" MountPoint)" ] || fail "目标 EFI 已挂载。请先检查并手动卸载后重试。"
}
printf '此工具仅在本机当前系统所属 870 EVO 的空白 EFI 分区新建引导文件。不会更改固件启动顺序。\n'
printf '请先确认用本 U 盘启动的系统能进入桌面并正常重启。请保留安装 U 盘。\n'
review_files "$media"
check_esp
old="$target_key/$esp"
printf '将检查 EFI 分区 %s，只接受没有现有 EFI 目录的空卷。\n' "$esp"
printf '\n请选择默认配置，只选用已经在 U 盘上测试稳定的入口。\n'
printf 'A 基础显示    B 实验显卡'
[ ! -f "$media/EFI/N24R/OpenCore.efi" ] || printf '    R / T 蓝牙'
[ ! -f "$media/EFI/N24W/OpenCore.efi" ] || printf '    W / F 无线'
[ ! -f "$media/EFI/N24S/OpenCore.efi" ] || printf '\nS / M 精简配置'
[ ! -f "$media/EFI/N24C/OpenCore.efi" ] || printf '    C / L 备用音频'
[ ! -f "$media/EFI/N24K/OpenCore.efi" ] || printf '    K / H 蓝牙键鼠'
[ ! -f "$media/EFI/N24V/OpenCore.efi" ] || printf '\nV / G 请求 1080p 引导    E 原显卡表与旧有线    P 只读传感器测试'
[ ! -f "$media/EFI/N24D/OpenCore.efi" ] || printf '    D 声卡延迟'
[ ! -f "$media/EFI/N24N/OpenCore.efi" ] || printf '    N 无线单测'
[ ! -f "$media/EFI/N24J/OpenCore.efi" ] || printf '\nJ 蓝牙不请求空闲挂起'
[ ! -f "$media/EFI/N24Y/OpenCore.efi" ] || printf '    Y 保守无线协商'
[ ! -f "$media/EFI/N24I/OpenCore.efi" ] || printf '\nI 基础显示与 N24Air'
[ ! -f "$media/EFI/N24O/OpenCore.efi" ] || printf '    O 实验显卡与 N24Air'
[ ! -f "$media/EFI/N24Q/OpenCore.efi" ] || printf '    Q 关闭 AX'
[ ! -f "$media/EFI/N24U/OpenCore.efi" ] || printf '    U N24Air 与蓝牙'
[ ! -f "$media/EFI/N24X/OpenCore.efi" ] || printf '\nX 单卡版显卡驱动'
[ ! -f "$media/EFI/N24Z/OpenCore.efi" ] || printf '    Z 单卡版、N24Air 和匹配的蓝牙'
printf '\nA、T、F、S、M、C、K、V、I 为基础显示。输入大写字母，或直接回车沿用 U 盘默认项    '
IFS= read -r choice
case "$choice" in
  '') : ;;
  A) [ -f "$media/EFI/OC/OpenCore.efi" ] || fail "缺少基础入口。" ;;
  B|R|W|T|F|S|M|C|L|K|H|V|G|E|D|P|N|J|Y|I|O|Q|U|X|Z) [ -f "$media/EFI/N24$choice/OpenCore.efi" ] || fail "该入口未生成。" ;;
  *) fail "无效的菜单选择，未写入。" ;;
esac
printf '选择将随这块 SATA 盘保存，不改变主板默认启动顺序。\n'
confirm_sata COPY
check_esp
[ "$old" = "$target_key/$esp" ] || fail "磁盘或分区发生变化。"
point="$scratch/point"
/bin/mkdir "$point"
/usr/sbin/diskutil mount -mountPoint "$point" "$esp" || fail "无法挂载 EFI。"
mounted=1
get_info "$point" esp
[ "$(field "$scratch/esp" DeviceIdentifier)" = "$esp" ] && [ "$(field "$scratch/esp" MountPoint)" = "$point" ] && [ "$(field "$scratch/esp" ParentWholeDisk)" = "$physical" ] || fail "挂载位置不符合预期。"
for entry in "$point"/* "$point"/.[!.]* "$point"/..?*;do
    if [ ! -e "$entry" ] && [ ! -L "$entry" ]; then continue;fi
    case "$(/usr/bin/basename "$entry")" in .Spotlight-V100|.Trashes|.fseventsd|.metadata_never_index) :;; *) fail "有现存内容，拒绝覆盖或合并。";; esac
done
free=$(/bin/df -k "$point" | /usr/bin/awk 'END {print $4}')
need=$(/usr/bin/du -sk "$media/EFI" | /usr/bin/awk '{print $1}')
[[ "$free" =~ ^[0-9]+$ && "$need" =~ ^[0-9]+$ ]] && [ "$free" -gt "$((need+16384))" ] || fail "EFI 可用空间不足，请继续从 U 盘启动。" 
stage=$(/usr/bin/mktemp -d "$point/N24-XXXXXXXX") || fail "无法在空白分区新建暂存目录。"
/bin/mkdir "$stage/EFI"
COPYFILE_DISABLE=1 /bin/cp -R -X "$media/EFI/." "$stage/EFI/" || fail "复制失败，已保留未激活的暂存目录。"
review_files "$stage"
if [ -n "$choice" ]; then
    preset="$point/N24BOOT.$choice"
    [ ! -e "$preset" ] && [ ! -L "$preset" ] || fail "已有配置标志，停止。"
    (set -C; printf '%s\n' "$choice" > "$preset") || fail "无法新建默认配置标志。"
    [ "$(/bin/cat "$preset")" = "$choice" ] || fail "配置标志回读失败。"
fi
[ ! -e "$point/EFI" ] && [ ! -L "$point/EFI" ] || fail "检测到新的 EFI 目录。"
/bin/mv -n "$stage/EFI" "$point/EFI"
[ ! -e "$stage/EFI" ] || fail "EFI 目录冲突，已停止。"
/bin/rmdir "$stage"
review_files "$point"
/bin/sync
printf '\n已复制并逐项回读。关机后拔 U 盘，按 F12 选这块 SATA 盘的 UEFI 入口。\n'
printf '如果固件没有显示 SATA 入口，保留 U 盘启动。Windows 仍使用原 Windows Boot Manager。\n'
