#!/bin/bash
# On the installed Sequoia desktop. Run normally, never through sudo.
set -eu
PATH=/usr/bin:/bin:/usr/sbin:/sbin
export PATH LANG=en_US.UTF-8
cd "$(dirname "$0")" || exit 1
media=$(pwd -P)
[ "$(/usr/bin/id -u)" != 0 ] || { echo '请从普通用户的 macOS 桌面运行此脚本。';exit 1; }
[ -d "$HOME/Desktop" ] && [ ! -L "$HOME/Desktop" ] && [ ! -e "/Install macOS Sequoia.app" ] || { echo '当前环境不适合安装桌面应用。';exit 1; }
case "$(/usr/bin/sw_vers -productVersion)" in 15.*) :;; *) echo '只支持 Sequoia 15。';exit 1;; esac
printf '桌面配置会新建“进入Windows.app”。不会覆盖已有应用或默认启动项。\n'
printf '请保留 PM9A1 的 Windows Boot Manager 为固件第一启动项，以便一次性切换后自动返回。\n'
app="$HOME/Desktop/进入Windows.app"
if [ -e "$app" ] || [ -L "$app" ]; then
    printf '桌面已经有同名应用。本次保留它，不覆盖。\n'
else
    printf '输入 Y 并回车安装桌面应用，其他键跳过    '
    IFS= read -r choice
    case "$choice" in
    Y|y)
        src="$media/N24/Windows.app"
        [ -f "$src/Contents/MacOS/ToWindows" ] && [ -f "$src/Contents/Info.plist" ] && [ -z "$(/usr/bin/find "$src" -type l -print)" ] || exit 1
        apphash=$(/usr/bin/shasum -a 256 "$src/Contents/MacOS/ToWindows" | /usr/bin/awk '{print $1}')
        [ -n "$apphash" ] && [ "$apphash" = "$(/bin/cat "$media/N24/App.sha")" ] || { echo '桌面应用校验失败。';exit 1; }
        /bin/mkdir "$app"
        COPYFILE_DISABLE=1 /bin/cp -R -X "$src/." "$app/"
        /bin/chmod 755 "$app/Contents/MacOS/ToWindows"
        /usr/bin/cmp "$src/Contents/MacOS/ToWindows" "$app/Contents/MacOS/ToWindows"
        /usr/bin/plutil -lint "$app/Contents/Info.plist"
        echo '已创建桌面应用。它会请求正常重启，保留保存文档的机会。'
        ;;
    esac
fi
if [ -f "$media/N24DISK.TXT" ] && [ -f "$media/N24READY.TXT" ]; then
    printf '检测到 SATA 直装资料区。独立 EFI 已在 Windows 准备，不会再次写入。请保留 NAVI24 以便恢复。\n'
    . "$media/N24/profile.sh"
    choose_profile || printf '没有更改配置。请检查 NAVI24 是否可写、清单是否正确。\n'
    exit 0
fi
printf '\n已用 U 盘验证正常启动与重启后，可安装 SATA 独立引导。输入 EFI 开始检查，直接回车退出    '
IFS= read -r choice
if [ "$choice" = EFI ]; then /usr/bin/sudo /bin/bash "$media/Independent.command"; fi
