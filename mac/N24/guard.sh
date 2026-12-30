#!/bin/bash
# Shared macOS disk checks. Sourced by START and Independent only.
# No formatting, guessing disk numbers, or writes through physical device nodes.
PATH=/usr/bin:/bin:/usr/sbin:/sbin
export PATH
export LANG=en_US.UTF-8
umask 077
fail() { printf '\n已停止。%s\n' "$*" >&2; exit 1; }
field() {
    # Some plutil versions print a diagnostic on stdout for a missing optional key.
    local value
    if value=$(/usr/bin/plutil -extract "$2" raw -o - "$1" 2>/dev/null); then
        printf '%s\n' "$value"
    fi
}
get_info() {
    /usr/sbin/diskutil info -plist "$1" > "$scratch/$2" || fail "无法读取 $1 的磁盘信息。"
}
sha() {
    if [ -x /sbin/sha256 ]; then /sbin/sha256 -q "$1"
    elif [ -x /usr/bin/shasum ]; then /usr/bin/shasum -a 256 "$1" | /usr/bin/awk '{print $1}'
    else fail "当前环境缺少 SHA-256 检查工具。"; fi
}
list_apfs() { /usr/sbin/diskutil apfs list -plist > "$scratch/apfs" || fail "无法列出 APFS 容器。"; }
is_disk() { [[ "$1" =~ ^disk[0-9]+$ ]]; }
is_slice() { [[ "$1" =~ ^disk[0-9]+s[0-9]+$ ]]; }
is_true() { [ "$1" = true ] || [ "$1" = YES ] || [ "$1" = 1 ]; }
check_sata_physical() {
    local protocol busy
    is_disk "$physical" || fail "需要唯一物理盘。"
    get_info "$physical" physical
    [ "$(field "$scratch/physical" DeviceIdentifier)" = "$physical" ] || fail "磁盘识别号不一致。"
    is_true "$(field "$scratch/physical" Whole)" || fail "不是物理整盘。"
    is_true "$(field "$scratch/physical" Internal)" || fail "仅接受内置 SATA 硬盘。"
    protocol=$(field "$scratch/physical" BusProtocol)
    case "$protocol" in SATA|"Serial ATA"|"Serial-ATA") : ;; *) fail "不接受 $protocol 总线，要求直连 SATA。";; esac
    model=$(field "$scratch/physical" MediaName)
    [ -n "$model" ] || model=$(field "$scratch/physical" DeviceModel)
    printf '%s\n' "$model" | /usr/bin/grep -Eiq '(^|[^0-9])870[- _]*EVO([^A-Z0-9]|$)|MZ[-_ ]?77E1T0' || fail "型号不是目标 870 EVO。"
    if printf '%s\n' "$model" | /usr/bin/grep -Eiq 'PM9A1|MZVL|970|980|990|NVME|USB|QVO|EVO[ _-]*PLUS'; then fail "遇到受保护的硬盘型号。";fi
    capacity=$(field "$scratch/physical" TotalSize)
    [ -n "$capacity" ] || capacity=$(field "$scratch/physical" DiskSize)
    [[ "$capacity" =~ ^[0-9]+$ ]] && [ "$capacity" -ge 990000000000 ] && [ "$capacity" -le 1010000000000 ] || fail "容量不是标称 1 TB。"
    busy=$(field "$scratch/physical" MediaReadOnly)
    if is_true "$busy"; then fail "目标为只读盘。"; fi
}
# A single physical store is required. Synthesized APFS numbers are never used as SATA disk IDs.
resolve_sata() {
    local target="$1" container multi idx part p protocol busy
    get_info "$target" volume
    volume_id=$(field "$scratch/volume" DeviceIdentifier)
    [[ "$volume_id" =~ ^disk[0-9]+s[0-9]+(s[0-9]+)?$ ]] || fail "卷标识异常。"
    container=$(field "$scratch/volume" APFSContainerReference)
    if ! is_disk "$container"; then container=$(field "$scratch/volume" ParentWholeDisk); fi
    is_disk "$container" || fail "未找到 APFS 容器。"
    list_apfs
    # Export the verified physical slice to prepare_direct for its post-format check.
    store=; multi=; idx=0
    while [ "$idx" -lt 128 ]; do
        p="Containers.$idx"
        part=$(field "$scratch/apfs" "$p.ContainerReference")
        [ -n "$part" ] || break
        if [ "$part" = "$container" ]; then
            store=$(field "$scratch/apfs" "$p.PhysicalStores.0.DeviceIdentifier")
            multi=$(field "$scratch/apfs" "$p.PhysicalStores.1.DeviceIdentifier")
            break
        fi
        idx=$((idx+1))
    done
    is_slice "$store" && [ -z "$multi" ] || fail "需要一个只使用单块 SATA 盘的 APFS 容器。"
    get_info "$store" store
    physical=$(field "$scratch/store" ParentWholeDisk)
    is_disk "$physical" && [ "$physical" != "$container" ] || fail "无法核对物理盘。"
    check_sata_physical
    # Compare an in-memory identifier without printing or writing it to the report.
    target_key="$physical/$store/$container/$volume_id/$capacity/$model/$(field "$scratch/store" DiskUUID)/$(field "$scratch/volume" VolumeUUID)"
}
check_empty() {
    local f name
    for f in "$1"/* "$1"/.[!.]* "$1"/..?*; do
        if [ ! -e "$f" ] && [ ! -L "$f" ]; then continue; fi
        if [ -n "${2:-}" ] && [ "$f" = "$2" ] && [ -d "$f" ] && [ ! -L "$f" ]; then continue; fi
        name=$(/usr/bin/basename "$f")
        case "$name" in .Spotlight-V100|.Trashes|.fseventsd|.TemporaryItems|.DocumentRevisions-V100|.metadata_never_index|.DS_Store) [ ! -L "$f" ] || fail "发现异常链接。";;
        *) fail "MacLab 中已有内容。请先核实并备份，助手不会清除它。";; esac
    done
}
check_blank() {
    local name f free
    [ "$1" = /Volumes/MacLab ] && [ -d "$1" ] && [ ! -L "$1" ] || fail "请先在已核对的 SATA 盘上准备并挂载独立的 MacLab 卷。"
    resolve_sata "$1"
    [ "$(field "$scratch/volume" MountPoint)" = "$1" ] && [ "$(field "$scratch/volume" VolumeName)" = MacLab ] || fail "挂载点或卷名不符。"
    [ "$(field "$scratch/volume" FilesystemType)" = apfs ] || fail "要求 APFS 格式。"
    check_empty "$1" "${2:-}"
    free=$(/bin/df -k "$1" | /usr/bin/awk 'END {print $4}')
    [[ "$free" =~ ^[0-9]+$ ]] && [ "$free" -ge 104857600 ] || fail "MacLab 至少需要 100 GiB 空间。"
}
confirm_sata() {
    local response
    printf '\n已核对物理盘 %s   %s   %s 字节\n' "$physical" "$model" "$capacity"
    printf '仅在已备份、型号与盘号无误时输入  %s %s  后按回车，直接回车退出\n' "$1" "$physical"
    IFS= read -r response || fail "用户取消。"
    [ "$response" = "$1 $physical" ] || fail "确认内容不符，没有写入。"
}
