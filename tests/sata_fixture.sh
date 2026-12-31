#!/bin/bash
# Entirely synthetic. Never queries diskutil. The operation is replaced before use.
set -eu
set -o pipefail
cd "$(dirname "$0")"
. ../mac/N24/guard.sh
. ../mac/N24/sata.sh
scratch=fixture
if (( $# < 1 || $# > 2 )) || [[ ! -f "$1/N24DISK.TXT" ]]; then
    echo 'Usage: sata_fixture.sh TEST_INSTALLER_FOLDER [NEW_EMPTY_TEST_DIRECTORY]' >&2
    exit 2
fi
media="$1"
target=/Volumes/MacLab
get_info(){ :; }
list_parts(){ :; }
mock=0
format_reserved_slice(){
    [ "$dest_slice" = disk2s4 ] || exit 77
    mock=$((mock+1))
}
check_blank(){ store=disk2s4; }
field(){
    local s="$1/$2" idx tp val
    case "$s" in
    fixture/source/MountPoint) echo "$media" ;;
    fixture/source/VolumeName) echo NAVI24 ;;
    fixture/source/DiskUUID) echo "$id3" ;;
    fixture/source/ParentWholeDisk|fixture/physical/DeviceIdentifier|fixture/slice/ParentWholeDisk|fixture/parts/AllDisksAndPartitions.0.DeviceIdentifier) echo disk2 ;;
    fixture/source/DeviceIdentifier) echo disk2s3 ;;
    fixture/physical/Content) echo GUID_partition_scheme ;;
    fixture/physical/DiskUUID) echo "$table" ;;
    fixture/volume/VolumeUUID) echo "$vol_mock" ;;
    fixture/store/DiskUUID) echo "$after_guid" ;;
    fixture/physical/Whole|fixture/physical/Internal) echo "$internal" ;;
    fixture/physical/MediaName) echo "$device" ;;
    fixture/physical/TotalSize) echo "$bytes" ;;
    fixture/physical/BusProtocol) echo "$protocol_test" ;;
    fixture/physical/DeviceBlockSize) echo "$sector" ;;
    fixture/physical/MediaReadOnly) echo "$ro" ;;
    fixture/parts/AllDisksAndPartitions.0.Partitions.*)
        idx=${2#AllDisksAndPartitions.0.Partitions.}
        idx=${idx%%.*}
        tp=${2##*.}
        case "$idx.$tp" in
        0.DeviceIdentifier) echo disk2s1 ;; 0.Content) echo Microsoft_Reserved ;;0.Size) echo 16777216 ;;
        1.DeviceIdentifier) echo disk2s2 ;; 1.Content) echo "$boot_type";;1.Size) echo 536870912 ;;
        2.DeviceIdentifier) echo disk2s3 ;; 2.Content) echo "$stage_type" ;;2.Size) echo 25769803776 ;;
        3.DeviceIdentifier) echo "$dest_id" ;; 3.Content) echo "$ostype";; 3.Size) echo "$osn";;
        4.DeviceIdentifier) echo "$fourth" ;;
        esac ;;
    fixture/slice/DeviceIdentifier) echo "$id" ;;
    fixture/slice/DiskUUID)
        case "$id" in
        disk2s2) echo "$id2";;disk2s3) echo "$id3";;disk2s4) echo "$id4";;
        esac ;;
    fixture/slice/PartitionMapPartitionOffset)
        case "$id" in
        disk2s2)echo 268435456;;disk2s3)echo 805306368;;disk2s4)echo "$oso";;
        esac ;;
    fixture/slice/FilesystemType) echo "$existing" ;;
    fixture/slice/MountPoint) echo "$mount" ;;
    esac
}
id2=8f7c6611-436a-471d-8d2b-000000000012
id3=8f7c6611-436a-471d-8d2b-000000000013
id4=8f7c6611-436a-471d-8d2b-000000000014
table=8f7c6611-436a-471d-8d2b-000000000002
vol_mock=8f7c6611-436a-471d-8d2b-000000001129
after_guid="$id4"
stage_type="Microsoft Basic Data"
internal=true
device="Samsung SSD 870 EVO 1TB Media"
bytes=1000204886016
sector=512
protocol_test=SATA
ro=false
boot_type=EFI
dest_id=disk2s4
ostype=Apple_HFS
osn=973360594944
oso=26575110144
fourth=""
existing=""
mount=""
inspect_direct
inspect_plan
[ "$plan_key" != "" ] && [ "$mock" = 0 ] || exit 8
printf 'PASS all partition IDs match Windows test output\n'
prepare_direct <<< 'APFS disk2s4'
[ "$mock" = 1 ] || exit 9
echo 'PASS mocked APFS created only on confirmed exact slice'
if (prepare_direct <<< 'APFS disk2s1') >/dev/null 2>&1;then exit 10;fi
echo 'PASS wrong typed slice blocked'
bad(){
  if (inspect_plan) >/dev/null 2>&1;then echo "Unexpectedly accepted $1";exit 11;fi
  echo "PASS blocked $1"
}
table="$id2" bad other-physical-GPT
stage_type="Apple_HFS" bad unexpected-stage-format
protocol_test=NVMe bad NVMe
protocol_test=USB bad external
internal=false bad non-internal
device='SAMSUNG PM9A1' bad PM9A1
device='SAMSUNG 870 QVO' bad QVO
device='Samsung SSD 870 EVO Plus 1TB' bad ambiguous-name
bytes=1000204886015 bad changed-capacity
sector=4096 bad incompatible-sector
ro=true bad read-only
boot_type=Data bad EFI-not-activated
ostype=Apple_APFS bad already-installed
ostype='Microsoft Basic Data' bad existing-Windows
osn=973360594945 bad changed-extent
oso=26575110143 bad relocated
dest_id=disk1s4 bad foreign-slice
id4="$id2" bad reused-GUID
id4=8f7c6611-436a-471d-8d2b-000000000015 bad changed-destination
id3="$id2" bad replaced-installer
fourth=disk2s5 bad extra-partition
existing=ntfs bad contains-filesystem
mount=/Volumes/Work bad already-mounted
ostype=Apple_APFS
store=disk2s4
physical=disk2
direct_identity
[ "$bound" = "N24-24H350/$id3/$id2/$id4/$id4/$vol_mock" ] || exit 12
echo 'PASS bound previous APFS, volume, source and EFI'
if (after_guid="$id2" direct_identity) >/dev/null 2>&1;then exit 13;fi
echo 'PASS reject mismatched APFS physical store'
if (vol_mock=unknown direct_identity) >/dev/null 2>&1;then exit 14;fi
echo 'PASS reject no volume identity'
if (store=disk3s4 direct_identity) >/dev/null 2>&1;then exit 15;fi
echo 'PASS reject other volume'
if [ -n "${2:-}" ];then
    [ -d "$2" ] && [ ! -e "$2/.Navi24-24H350" ] || exit 16
    (
        media="$2"
        record_conversion
        [ ! -e "$media/N24APFS.TXT" ] || exit 30
        approved_store=8f7c6611-436a-471d-8d2b-000000001200
        bound="N24-24H350/$setup_guid/$esp_guid/$planned_guid/$approved_store/$approved_volume"
        record_conversion
        record_conversion
        [ "$(cat "$media/N24APFS.TXT")" = "$bound" ] || exit 31
        prior="$bound"
        approved_store=8f7c6611-436a-471d-8d2b-000000001201
        bound="N24-24H350/$setup_guid/$esp_guid/$planned_guid/$approved_store/$approved_volume"
        if record_conversion;then exit 32;fi
        [ "$(cat "$media/N24APFS.TXT")" = "$prior" ] || exit 33
    )
    printf 'PASS optional service-only identity before and after APFS conversion, no overwrite\n'
    mkdir "$2/target"
    target="$2/target"
    mkdir "$target/.Navi24-24H350"
    printf '%s\n' "$bound" > "$target/.Navi24-24H350/Identity"
    check_blank(){ store=disk2s4;physical=disk2; check_empty "$1" "$2"; }
    inspect_direct
    [ "$mock" = 1 ] || exit 34
    printf '%s\nextra' "$bound" > "$target/.Navi24-24H350/Identity"
    if (inspect_direct) >/dev/null 2>&1;then exit 35;fi
    printf '%s\nextra\n' "$bound" > "$target/.Navi24-24H350/Identity"
    if (direct_work <<< 'RESUME disk2s4') >/dev/null 2>&1;then exit 36;fi
    printf '%s\n' "$bound" > "$target/.Navi24-24H350/Identity"
    echo 'PASS read-only preflight before APFS or resume and rejection of extended receipts'
    direct_work <<< 'RESUME disk2s4'
    [ "$mock" = 1 ] || exit 17
    echo 'PASS existing work resumed without another APFS request'
    if (direct_work <<< 'APFS disk2s4') >/dev/null 2>&1;then exit 18;fi
    echo 'PASS cannot request APFS when resuming'
    if (vol_mock=8f7c6611-436a-471d-8d2b-000000001130 direct_work <<< 'RESUME disk2s4') >/dev/null 2>&1;then exit 19;fi
    echo 'PASS APFS replacement refused'
    mkdir "$target/Users"
    if (direct_work <<< 'RESUME disk2s4') >/dev/null 2>&1;then exit 20;fi
    echo 'PASS previous users or installation files refused'
fi
echo 'PASS all recovery fixture checks. No diskutil or format call.'
