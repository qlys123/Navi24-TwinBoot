#!/bin/bash
# Sourced only by the verified Recovery workflow. This file never accepts a device
# argument. The sole writable slice is resolved afresh by UUID from the local GPT.
normid() { /usr/bin/tr '[:upper:]' '[:lower:]'; }
uuid_ok() { [[ "$1" =~ ^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$ ]] && [ "$1" != 00000000-0000-0000-0000-000000000000 ]; }
disk_guid() { field "$1" DiskUUID | normid; }
read_plan() {
    local r="$media/N24DISK.TXT" u extra ready_header ready_hash
    [ -f "$r" ] && [ ! -L "$r" ] && [ -f "$media/N24READY.TXT" ] && [ ! -L "$media/N24READY.TXT" ] || fail "SATA 布局凭据不完整。"
    {
        IFS= read -r header && IFS= read -r table_guid && IFS= read -r esp_guid && IFS= read -r setup_guid &&
        IFS= read -r planned_guid && IFS= read -r planned_bytes && IFS= read -r os_bytes || fail "分区凭据缺项。"
        if IFS= read -r extra;then fail "凭据包含多余内容。";fi
    } < "$r"
    [ -z "$extra" ] || fail "布局凭据结尾有多余数据。"
    [ "$header" = N24-SATA-11 ] || fail "凭据版本不符。"
    {
        IFS= read -r ready_header && IFS= read -r ready_hash || fail "缺少引导校验结果。"
        if IFS= read -r extra;then fail "完成凭据包含多余内容。";fi
    } < "$media/N24READY.TXT"
    [ -z "$extra" ] || fail "完成凭据结尾有多余数据。"
    [ "$ready_header" = N24-SATA-11 ] && [[ "$ready_hash" =~ ^[0-9a-f]{64}$ ]] || fail "引导尚未核验完成。"
    for u in "$table_guid" "$esp_guid" "$setup_guid" "$planned_guid"; do uuid_ok "$u" || fail "GUID 格式异常。"; done
    [ "$planned_guid" != "$setup_guid" ] && [ "$planned_guid" != "$esp_guid" ] && [ "$esp_guid" != "$setup_guid" ] || fail "发现重复分区标识。"
    [[ "$planned_bytes" =~ ^[0-9]{12,13}$ && "$os_bytes" =~ ^[0-9]{12}$ ]] || fail "容量字段有误。"
    [ "$planned_bytes" -ge 990000000000 ] && [ "$planned_bytes" -le 1010000000000 ] &&
    [ "$os_bytes" = "$(((planned_bytes-26843545600)/1048576*1048576))" ] || fail "目标容量不符合安装布局。"
}
list_parts(){ /usr/sbin/diskutil list -plist "$physical" > "$scratch/parts" || fail "分区表读取失败。"; }
# Validate all three GPT partitions, never infer the target from disk number.
inspect_plan(){
    local index=0 msrs=0 q id ct sz offset store_guid n_esp=0 n_stage=0 n_dest=0 table_id
    read_plan
    get_info "$media" source
    [ "$(field "$scratch/source" MountPoint)" = "$media" ] && [ "$(field "$scratch/source" VolumeName)" = NAVI24 ] || fail "请直接从 SATA 的 NAVI24 安装区运行。"
    [ "$(disk_guid "$scratch/source")" = "$setup_guid" ] || fail "安装区 GUID 不符。"
    physical=$(field "$scratch/source" ParentWholeDisk)
    setup_slice=$(field "$scratch/source" DeviceIdentifier)
    is_disk "$physical" && is_slice "$setup_slice" || fail "来源必须为物理 SATA 的独立安装分区。"
    check_sata_physical
    [ "$planned_bytes" = "$capacity" ] && [ "$(field "$scratch/physical" Content)" = GUID_partition_scheme ] || fail "SATA 容量或分区表类型不符。"
    table_id=$(disk_guid "$scratch/physical")
    [ -z "$table_id" ] || [ "$table_id" = "$table_guid" ] || fail "磁盘 GUID 已改变。"
    [ "$(field "$scratch/physical" DeviceBlockSize)" = 512 ] || fail "逻辑扇区尺寸不符。"
    list_parts
    [ "$(field "$scratch/parts" AllDisksAndPartitions.0.DeviceIdentifier)" = "$physical" ] && [ -z "$(field "$scratch/parts" AllDisksAndPartitions.1.DeviceIdentifier)" ] || fail "无法唯一定位 SATA。"
    while [ "$index" -lt 6 ]; do
        q="AllDisksAndPartitions.0.Partitions.$index"
        id=$(field "$scratch/parts" "$q.DeviceIdentifier")
        [ -n "$id" ] || break
        is_slice "$id" && [[ "$id" == "$physical"s* ]] || fail "发现不属于目标物理盘的分区。"
        ct=$(field "$scratch/parts" "$q.Content")
        sz=$(field "$scratch/parts" "$q.Size")
        [[ "$sz" =~ ^[0-9]+$ ]] || fail "无法读取分区大小。"
        case "$ct" in
          Microsoft_Reserved|"Microsoft Reserved"|Microsoft_Reserved_Partition|E3C9E316-0B5C-4DB8-817D-F92DF00215AE|e3c9e316-0b5c-4db8-817d-f92df00215ae)
            [ "$index" = 0 ] && [ "$sz" -le 134217728 ] || fail "MSR 不在预期位置。"
            msrs=$((msrs+1));index=$((index+1)); continue ;;
        esac
        get_info "$id" slice
        [ "$(field "$scratch/slice" DeviceIdentifier)" = "$id" ] && [ "$(field "$scratch/slice" ParentWholeDisk)" = "$physical" ] || fail "分区从属关系发生变化。"
        store_guid=$(disk_guid "$scratch/slice")
        offset=$(field "$scratch/slice" PartitionMapPartitionOffset)
        if [ "$store_guid" = "$esp_guid" ]; then
            [ "$ct" = EFI ] && [ "$sz" = 536870912 ] && [ -z "$offset" -o "$offset" = 268435456 ] || fail "EFI 分区类型或大小不符。"
            n_esp=$((n_esp+1));esp_slice="$id"
        elif [ "$store_guid" = "$setup_guid" ]; then
            case "$ct" in "Microsoft Basic Data"|Microsoft_Basic_Data|EBD0A0A2-B9E5-4433-87C0-68B6B72699C7|ebd0a0a2-b9e5-4433-87c0-68b6b72699c7) :;; *) fail "安装资料区分区类型不符。";; esac
            [ "$id" = "$setup_slice" ] && [ "$sz" = 25769803776 ] && [ -z "$offset" -o "$offset" = 805306368 ] || fail "资料区与 GPT 记录不匹配。"
            n_stage=$((n_stage+1))
        elif [ "${1:-raw}" = resume ]; then
            [ "$ct" = Apple_APFS ] && [ "$sz" = "$os_bytes" ] && [ -z "$offset" -o "$offset" = 26575110144 ] || fail "APFS 分区位置、类型或长度不符。"
            [ "$id" = "$approved_slice" ] && [ "$store_guid" = "$approved_store" ] || fail "APFS 分区身份不符。"
            n_dest=$((n_dest+1));dest_slice="$id"
        elif [ "$store_guid" = "$planned_guid" ]; then
            [ "$ct" = Apple_HFS ] && [ "$sz" = "$os_bytes" ] && [ -z "$offset" -o "$offset" = 26575110144 ] || fail "系统预留分区的类型、长度或位置与记录不符。"
            [ -z "$(field "$scratch/slice" MountPoint)" ] && [ -z "$(field "$scratch/slice" FilesystemType)" ] && [ -z "$(field "$scratch/slice" VolumeUUID)" ] && [ -z "$(field "$scratch/slice" FilesystemName)" ] || fail "目标已有文件系统或被挂载，拒绝格式化。"
            if is_true "$(field "$scratch/slice" MediaReadOnly)"; then fail "目标只读。"; fi
            n_dest=$((n_dest+1));dest_slice="$id"
        else fail "发现计划外的分区或 GPT 标识改变。"
        fi
        index=$((index+1))
    done
    [ "$n_esp" = 1 ] && [ "$n_stage" = 1 ] && [ "$n_dest" = 1 ] && [ "$msrs" -le 1 ] && [ "$index" = "$((3+msrs))" ] || fail "三分区布局不完整。"
    [ "$dest_slice" != "$esp_slice" ] && [ "$dest_slice" != "$setup_slice" ] && is_slice "$dest_slice" || fail "拒绝选择引导或安装资料区。"
    plan_key="$physical/$model/$capacity/$esp_slice/$setup_slice/$dest_slice/$table_guid/$planned_guid/$setup_guid/$esp_guid/$os_bytes"
}
format_reserved_slice(){
    # Only called after two full independent plan checks and interactive confirmation.
    /usr/sbin/diskutil apfs create "$dest_slice" MacLab || fail "预留分区转换为 APFS 失败。请保留原有 GPT 分区，不要抹掉整块磁盘。"
}
prepare_direct(){
    local before answer os_drive os_part
    [ "$target" = /Volumes/MacLab ] && [ ! -e "$target" ] && [ ! -L "$target" ] || fail "已存在名为 MacLab 的卷，拒绝重复创建。"
    inspect_plan
    before="$plan_key";os_drive="$physical";os_part="$dest_slice"
    printf '\n已核实独立 SATA 盘    %s   %s   %s 字节\n' "$physical" "$model" "$capacity"
    printf '保留 EFI %s 和安装资料 %s。只将无文件系统的预留分区 %s 建成 APFS 空卷 MacLab。\n' "$esp_slice" "$setup_slice" "$dest_slice"
    printf '仅在确认备份、盘号和用途无误后输入  APFS %s  并回车，直接回车退出    ' "$dest_slice"
    IFS= read -r answer || fail "用户取消。"
    [ "$answer" = "APFS $dest_slice" ] || fail "确认未通过，没有创建 APFS。"
    inspect_plan
    [ "$plan_key" = "$before" ] && [ "$physical" = "$os_drive" ] && [ "$dest_slice" = "$os_part" ] && [ ! -e "$target" ] && [ ! -L "$target" ] || fail "盘符或目标在确认后发生变化。"
    format_reserved_slice
    # Wait for delayed presentation of an already created volume. Never
    # reissue diskutil apfs create, even if the mount fails to appear.
    local ticks=0
    while [ ! -e "$target" ] && [ ! -L "$target" ] && [ "$ticks" -lt 12 ];do
        /bin/sleep 1
        ticks=$((ticks+1))
    done
    check_blank "$target"
    [ "$physical" = "$os_drive" ] && [ "$store" = "$os_part" ] || fail "新 APFS 容器不属于刚刚核对的预留分区。"
}

# Once APFS exists we never format it again. Require the same physical GPT
# members, same synthesized volume UUID, the local receipt and no installed OS.
direct_identity(){
    local whole="$physical" original="$store" vol
    approved_store=$(disk_guid "$scratch/store")
    approved_slice="$store"
    vol=$(field "$scratch/volume" VolumeUUID | normid)
    uuid_ok "$vol" && uuid_ok "$approved_store" && is_slice "$approved_slice" || fail "没有可靠的 APFS 唯一标识。"
    inspect_plan resume
    [ "$physical" = "$whole" ] && [ "$original" = "$dest_slice" ] || fail "MacLab 与 NAVI24 不在同一块批准的 SATA。"
    approved_volume="$vol"
    bound="N24-24H350/$setup_guid/$esp_guid/$planned_guid/$approved_store/$vol"
}
resume_identity(){
    local extra prior
    [ -d "$work" ] && [ ! -L "$work" ] && [ -f "$marker" ] && [ ! -L "$marker" ] || fail "已有同名卷却没有本次安装记录。不要重新抹盘。"
    check_blank "$target" "$work"
    direct_identity
    {
        IFS= read -r prior || fail "上次的安装记录不完整。"
        if IFS= read -r extra;then fail "安装记录有多余内容。";fi
        [ -z "$extra" ] && [ "$bound" = "$prior" ] || fail "MacLab 身份与上次不符。不会改动它。"
    } < "$marker"
}
inspect_direct(){
    local work="$target/.Navi24-24H350" marker="$target/.Navi24-24H350/Identity"
    if [ -e "$target" ] || [ -L "$target" ];then
        resume_identity
        printf '已核对 MacLab 及上次安装记录。继续时不会再次创建 APFS。\n'
    else
        inspect_plan
        printf '已核对安装资料、EFI 和 SATA 预留分区 %s。\n' "$dest_slice"
    fi
}
direct_work(){
    local answer prior marker
    work="$target/.Navi24-24H350"
    marker="$work/Identity"
    if [ -e "$target" ] || [ -L "$target" ]; then
        resume_identity
        prior="$bound"
        printf '发现上次已确认的 MacLab。只重新准备安装器，不再创建 APFS。输入 RESUME %s 继续    ' "$store"
        IFS= read -r answer || fail "已取消。"
        [ "$answer" = "RESUME $store" ] || fail "没有确认，不会写入。"
        resume_identity
        [ "$bound" = "$prior" ] && [ "$answer" = "RESUME $store" ] || fail "目标发生变化。"
    else
        prepare_direct
        direct_identity
        /bin/mkdir "$work" || fail "无法新建安装目录。"
        (set -C; printf '%s\n' "$bound" > "$marker") || fail "无法保存本地安装记录。"
    fi
}

# Some APFS conversions replace the GPT partition ID. Preserve both identities
# locally so the Windows service can still validate this exact layout. This
# optional hint is never consulted by a partitioner, formatter or BootNext.
record_conversion(){
    local receipt="$media/N24APFS.TXT" expected="$bound" line tail
    [ "$approved_store" != "$planned_guid" ] || return 0
    [ "$expected" = "N24-24H350/$setup_guid/$esp_guid/$planned_guid/$approved_store/$approved_volume" ] || return 1
    [ -d "$media" ] && [ ! -L "$media" ] && [ ! -L "$receipt" ] || return 1
    if [ ! -e "$receipt" ]; then
        (set -C; printf '%s\n' "$expected" > "$receipt") || return 1
    fi
    [ -f "$receipt" ] && [ ! -L "$receipt" ] || return 1
    { IFS= read -r line && [ "$line" = "$expected" ] || return 1
      if IFS= read -r tail; then return 1; fi
      [ -z "$tail" ] || return 1
    } < "$receipt"
}
