#!/bin/bash
# No diskutil invocation. This unit test supplies simulated fields to the same disk-identity policy.
set -eu
cd "$(dirname "$0")"
. ../mac/N24/guard.sh
scratch=simulated
get_info() { :; }
field() {
    case "$1/$2" in
    simulated/volume/DeviceIdentifier) echo disk7s1 ;;
    simulated/volume/APFSContainerReference) echo disk7 ;;
    simulated/volume/VolumeUUID) echo "${vu:-A}" ;;
    simulated/apfs/Containers.0.ContainerReference) echo "${ac:-disk7}" ;;
    simulated/apfs/Containers.0.PhysicalStores.0.DeviceIdentifier) echo "${storetest:-disk4s2}" ;;
    simulated/apfs/Containers.0.PhysicalStores.1.DeviceIdentifier) echo "${extra:-}" ;;
    simulated/store/ParentWholeDisk|simulated/physical/DeviceIdentifier) echo "${unit:-disk4}" ;;
    simulated/physical/Whole) echo true ;;
    simulated/physical/Internal) echo "${internal:-true}" ;;
    simulated/physical/BusProtocol) echo "${bus:-SATA}" ;;
    simulated/physical/MediaName) echo "${name:-Samsung SSD 870 EVO 1TB Media}" ;;
    simulated/physical/TotalSize) echo "${size:-1000204886016}" ;;
    simulated/physical/MediaReadOnly) echo "${ro:-false}" ;;
    esac
}
list_apfs() { :; }
ok() {
 (resolve_sata /Volumes/MacLab) || exit 3
 echo "PASS accept $1"
}
reject() {
 if (resolve_sata /Volumes/MacLab) >/dev/null 2>&1;then echo "FAIL $1";exit 4;fi
 echo "PASS reject $1"
}
ok "870 EVO SATA"
bus="Serial ATA" name="SAMSUNG MZ-77E1T0" ok "model number"
bus=NVMe name="Samsung PM9A1" reject "Windows NVMe"
bus=NVMe reject "spoofed SATA name on NVMe"
bus=USB reject "external USB"
name="Samsung 970 EVO Plus 1TB" reject "970 EVO Plus"
name="Samsung 870 QVO" reject "870 QVO"
size=500107862016 reject "wrong capacity"
size=NaN reject "unknown capacity"
internal=false reject "not internal"
extra=disk1s2 reject "more than one physical store"
ro=true reject "read only"
ac=disk6 reject "unrelated APFS"
storetest=disk4 reject "invalid store"
unit=disk7 reject "synthetic device"
resolve_sata /
[ "$store" = disk4s2 ] && [ "$physical" = disk4 ] || exit 15
echo 'PASS verified physical store available to caller'
prev="$target_key"
vu=B resolve_sata /
[ "$prev" != "$target_key" ] || exit 6
echo 'PASS volume switched between confirmations detected'
check_empty "$1"
if (check_empty "$2") >/dev/null 2>&1; then exit 7; fi
echo 'PASS non-empty directory refused'
echo 'Simulated properties only. Real diskutil, writes, EFI mount and macOS UI were not tested.'
