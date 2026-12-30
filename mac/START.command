#!/bin/bash
# Run from macOS Recovery Terminal. The installer still requires a manual target selection.
set -eu
set -o pipefail
cd "$(dirname "$0")" || exit 1
media=$(pwd -P)
case "$#/${1:-}" in 0/) check_only=0;; 1/CHECK) check_only=1;; *) echo '只接受可选参数 CHECK。';exit 1;;esac
. "$media/N24/guard.sh"
scratch=$(/usr/bin/mktemp -d /tmp/n24-start.XXXXXXXX) || fail "无法准备临时目录。"
finish() { /bin/rm -f "$scratch/volume" "$scratch/apfs" "$scratch/store" "$scratch/physical" "$scratch/source" "$scratch/slice" "$scratch/parts"; /bin/rmdir "$scratch" 2>/dev/null || :; }
trap finish EXIT
[ "$(/usr/bin/uname -m)" = x86_64 ] || fail "需要 x86_64 恢复环境。"
[ "$(/usr/bin/id -u)" = 0 ] || fail "请从恢复环境的“实用工具 → 终端”运行。"
case "$(/usr/bin/sw_vers -productVersion)" in 15.*) :;; *) fail "请使用配套的 Sequoia 恢复环境。";; esac
[ -x "/Install macOS Sequoia.app/Contents/MacOS/InstallAssistant" ] || fail "没有识别到 Sequoia 恢复环境。"
source_dir="$media/N24FULL"
. "$media/N24/assemble.sh"
printf '\n双盘引导助手    macOS Sequoia 15.8.5 · 24H350\n'
printf '请确认已经备份。PM9A1 必须保持独立，禁止选择 Windows 盘。\n'
if [ "$check_only" = 0 ];then /usr/sbin/diskutil list;fi
target=/Volumes/MacLab
boot_source='F12 选择原 U 盘'
direct=0
if [ -e "$media/N24DISK.TXT" ] || [ -e "$media/N24READY.TXT" ] || [ -L "$media/N24DISK.TXT" ] || [ -L "$media/N24READY.TXT" ]; then
    . "$media/N24/sata.sh"
    direct=1
    boot_source='F12 选择 870 EVO 上的 UEFI 入口'
    inspect_direct
else
    check_blank "$target"
fi
check_parts
if [ "$check_only" = 1 ];then
    if [ "$direct" = 1 ];then inspect_direct;else check_blank "$target";fi
    printf '介质与目标检查通过。本次只检查，未创建分区、合并安装包或启动安装器。\n'
    exit 0
fi
if [ "$direct" = 1 ];then
    direct_work
    record_conversion || printf '未能保存分区标识变更记录。之后可在 macOS 运行 POST 管理启动菜单。\n'
else
    printf 'U 盘模式只使用用户已准备的 APFS 空卷 MacLab。\n'
    check_blank "$target"
    previous="$target_key"
    confirm_sata PREPARE
    check_blank "$target"
    [ "$previous" = "$target_key" ] || fail "两次检查的目标盘不一致。"
    work=$(/usr/bin/mktemp -d "$target/.Navi24-XXXXXXXX") || fail "无法新建工作目录。"
fi
attempt=$(/usr/bin/mktemp -d "$work/attempt-XXXXXXXX") || fail "无法分配本次安装目录。"
printf '临时安装器目录为 %s。中途出错会保留目录以便检查。\n' "$work"
assemble_pkg
# This exact .pkg is a valid UDIF container as well. Its Apple postinstall links the entire package.
printf '3 / 4    正在准备安装器应用。\n'
fast="$source_dir/Assistant.cpio"
if [ -f "$fast" ] && [ ! -L "$fast" ] && [ "$(sha "$fast")" = 2ba4b9e0b649bc2791c726006fd694753dfa5d528ba924df46d1671bb5595f40 ]; then
    /bin/mkdir "$attempt/App"
    (cd "$attempt/App" && /usr/bin/cpio -idm < "$fast") || fail "安装器归档展开失败。"
    app="$attempt/App/Applications/Install macOS Sequoia.app"
else
    printf '未采用快速归档，改用系统 pkgutil 完整展开。\n'
    /usr/sbin/pkgutil --expand-full "$pkg" "$attempt/Expanded" || fail "系统解包失败。可重新制作含快速归档的完整介质。"
    app=$(/usr/bin/find "$attempt/Expanded" -type d -name 'Install macOS Sequoia.app' -print | /usr/bin/head -n 1)
fi
[ -d "$app" ] && [ ! -L "$app" ] || fail "没有找到配套的安装器应用。"
exe="$app/Contents/MacOS/InstallAssistant"
[ -x "$exe" ] && [ ! -L "$exe" ] || fail "安装器程序缺失或没有执行权限。"
[ "$(field "$app/Contents/Info.plist" CFBundleVersion)" = "20822" ] || fail "安装器版本与 24H350 不符。"
support="$app/Contents/SharedSupport"
[ ! -L "$support" ] || fail "发现异常的 SharedSupport 路径。"
/bin/mkdir -p "$support"
[ ! -e "$support/SharedSupport.dmg" ] && [ ! -L "$support/SharedSupport.dmg" ] || fail "目标文件已存在。"
/bin/ln "$pkg" "$support/SharedSupport.dmg" || fail "创建本地 APFS 硬链接失败。"
[ -f "$pkg" ] && [ ! -L "$pkg" ] || fail "安装器文件已变化。"
if [ -f "$media/N24DISK.TXT" ]; then
    # During setup, prefer the APFS installer and later MacLab over the old DMG.
    # The unmodified recovery image remains reachable with Space in OpenCore.
    aux="$media/com.apple.recovery.boot/.contentVisibility"
    if [ ! -e "$aux" ] && [ ! -L "$aux" ]; then
        (set -C; printf 'Auxiliary' > "$aux") || printf '恢复入口保持可见，重启时请手动选择安装器。\n'
    fi
    printf '要重新使用恢复入口，在 OpenCore 菜单按空格即可。\n'
fi
/bin/sync
printf '\n4 / 4    正在打开完整安装器。请只选 MacLab，拒绝其他磁盘。\n'
printf '每次重启用 %s，选同一配置，再优先选 macOS Installer，最后选 MacLab。\n' "$boot_source"
printf '此窗口需保持打开。苹果安装器仍可能联网核验或请求补充内容。\n'
"$exe" || fail "安装器退出。检查日期、网络与安装器日志，勿改选 Windows 盘。"
