#!/bin/bash
# Run from macOS Recovery Terminal. The installer still requires a manual target selection.
set -eu
set -o pipefail
cd "$(dirname "$0")" || exit 1
media=$(pwd -P)
. "$media/N24/guard.sh"
scratch=$(/usr/bin/mktemp -d /tmp/n24-start.XXXXXXXX) || fail "无法准备临时目录。"
finish() { /bin/rm -f "$scratch/volume" "$scratch/apfs" "$scratch/store" "$scratch/physical"; /bin/rmdir "$scratch" 2>/dev/null || :; }
trap finish EXIT
[ "$(/usr/bin/uname -m)" = x86_64 ] || fail "需要 x86_64 恢复环境。"
[ "$(/usr/bin/id -u)" = 0 ] || fail "请从恢复环境的“实用工具 → 终端”运行。"
case "$(/usr/bin/sw_vers -productVersion)" in 15.*) :;; *) fail "请使用配套的 Sequoia 恢复环境。";; esac
[ -x "/Install macOS Sequoia.app/Contents/MacOS/InstallAssistant" ] || fail "没有识别到 Sequoia 恢复环境。"
source_dir="$media/N24FULL"
for k in 0 1 2 3; do
    part="$source_dir/InstallAssistant.pkg.$k"
    size=4000000000
    if [ "$k" = 3 ]; then size=3653327810; fi
    [ -f "$part" ] && [ ! -L "$part" ] && [ "$(/usr/bin/stat -f %z "$part")" = "$size" ] || fail "第 $k 段缺失或长度错误。"
done
printf '\n双盘引导助手    macOS Sequoia 15.8.5 · 24H350\n'
printf '本工具只在已确认的空白 MacLab 卷创建安装器目录，不会抹盘、分区或选择安装目标。\n'
printf '请核实已妥善隔离 Windows 盘。若还能看到 PM9A1，请停止，先关机检查。\n'
/usr/sbin/diskutil list
target=/Volumes/MacLab
check_blank "$target"
previous="$target_key"
confirm_sata PREPARE
check_blank "$target"
[ "$previous" = "$target_key" ] || fail "两次检查的目标盘不一致。"
work=$(/usr/bin/mktemp -d "$target/.Navi24-XXXXXXXX") || fail "无法新建工作目录。"
printf '临时安装器目录为 %s。中途出错会保留目录以便检查。\n' "$work"
pkg="$work/InstallAssistant.pkg"
printf '1 / 4    正在合并 15,653,327,810 字节的 Apple 完整安装包。请勿拔出 U 盘。\n'
set -C
/bin/cat "$source_dir/InstallAssistant.pkg.0" "$source_dir/InstallAssistant.pkg.1" "$source_dir/InstallAssistant.pkg.2" "$source_dir/InstallAssistant.pkg.3" > "$pkg" || fail "分段读取或写入失败。"
set +C
printf '2 / 4    校验完整 SHA-256。机械盘或 USB 2.0 会花较长时间。\n'
[ "$(sha "$pkg")" = 545eaf52ee93ba09f5a6be082736d8f92ee6cd65062fd7a471e1e4434125e4ad ] || fail "完整包校验不通过。请回 Windows 重新验证介质。"
# This exact .pkg is a valid UDIF container as well. Its Apple postinstall links the entire package.
printf '3 / 4    正在准备安装器应用。\n'
fast="$source_dir/Assistant.cpio"
if [ -f "$fast" ] && [ ! -L "$fast" ] && [ "$(sha "$fast")" = 2ba4b9e0b649bc2791c726006fd694753dfa5d528ba924df46d1671bb5595f40 ]; then
    /bin/mkdir "$work/App"
    (cd "$work/App" && /usr/bin/cpio -idm < "$fast") || fail "安装器归档展开失败。"
    app="$work/App/Applications/Install macOS Sequoia.app"
else
    printf '未采用快速归档，改用系统 pkgutil 完整展开。\n'
    /usr/sbin/pkgutil --expand-full "$pkg" "$work/Expanded" || fail "系统解包失败。可重新制作含快速归档的完整介质。"
    app=$(/usr/bin/find "$work/Expanded" -type d -name 'Install macOS Sequoia.app' -print | /usr/bin/head -n 1)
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
/bin/chmod 0644 "$pkg"
/bin/sync
printf '\n4 / 4    正在打开完整安装器。请只选 MacLab，拒绝其他磁盘。\n'
printf '保持 U 盘连接，每次重启用 F12 选 U 盘，选同一配置，再优先选 macOS Installer，最后选 MacLab。\n'
printf '此窗口需保持打开。苹果安装器仍可能联网核验或请求补充内容。\n'
"$exe" || fail "安装器退出。检查日期、网络与安装器日志，勿改选 Windows 盘。"

