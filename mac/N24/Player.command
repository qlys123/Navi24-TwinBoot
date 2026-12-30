#!/bin/bash
# Use the current user's official VLC, or install one pinned, unmodified
# VideoLAN disk image in a fresh private directory after explicit consent.
set -eu
set -o pipefail
PATH=/usr/bin:/bin:/usr/sbin:/sbin
export PATH
umask 077
fail(){ printf '%s\n' "$1" >&2;exit 1; }
[ "$(/usr/bin/id -u)" != 0 ] && [ "$(/usr/bin/uname -m)" = x86_64 ] || fail '请在 x86_64 的 macOS 普通用户桌面运行。'
case "$(/usr/bin/sw_vers -productVersion)" in 15.*) :;;*) fail '此入口只为 Sequoia 15 准备。';;esac
name=vlc-3.0.24-intel64.dmg
digest=1ef6c903e2dc026d4e58ddf7b2a9ed0eb6f8caf80a9a9f46f96490340b962707
origin=https://download.videolan.org/pub/videolan/vlc/3.0.24/macosx
base="$HOME/Applications"
slot="$base/Navi24-VLC-3.0.24"
volume=""
private=""
detach(){
    if [ -n "$volume" ]; then
        if ! /usr/bin/hdiutil detach "$volume" >/dev/null; then
            echo '临时镜像仍在使用。请在访达正常推出 VLC media player。'
            return 0
        fi
        volume=""
    fi
}
cleanup(){
    detach
    [ -z "$volume" ] || return 0
    case "$private" in "/tmp/n24-vlc."????????) :;; *) return 0;;esac
    [ -d "$private" ] && [ ! -L "$private" ] || return 0
    # Only remove the single private copy. Never clean the user's Downloads.
    if [ -f "$private/$name" ] && [ ! -L "$private/$name" ]; then
        /bin/rm -f "$private/$name" || return 0
    fi
    /bin/rmdir "$private/media" "$private" 2>/dev/null || :
}
trap cleanup EXIT
trap 'exit 1' HUP INT TERM
validate(){
    local path="$1" v
    [ -d "$path" ] && [ ! -L "$path" ] && [ -x "$path/Contents/MacOS/VLC" ] && [ ! -L "$path/Contents/MacOS/VLC" ] || return 1
    /usr/bin/codesign --verify --strict --deep -R='anchor apple generic and identifier "org.videolan.vlc" and certificate leaf[subject.OU] = "75GAHG3SZQ"' "$path" >/dev/null 2>&1 || return 1
    v=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleShortVersionString' "$path/Contents/Info.plist") || return 1
    [[ "$v" =~ ^3[.]0[.]([0-9]{2,3})$ ]] && [ "${BASH_REMATCH[1]}" -ge 24 ] || return 1
    /usr/sbin/spctl --assess --type execute "$path" >/dev/null 2>&1 || return 1
}
play(){
    printf '本次用 VLC 播放，关闭 VideoToolbox 和 FFmpeg 硬解请求。请在播放器中按 ⌘O 选择本地视频。\n'
    printf '先试 720p 或 1080p。软件解码占用 CPU，画面仍需可用的桌面显示，无法保证 4K、HDR 或受保护内容。\n'
    /usr/bin/open -n "$1" --args --ignore-config --no-videotoolbox --avcodec-hw=none --no-media-library --no-metadata-network-access || fail '播放器未能打开。请通过官方安装方式重试。'
    exit 0
}
for app in /Applications/VLC.app "$base/VLC.app" "$slot/VLC.app";do
    if validate "$app";then play "$app";fi
done
[ ! -e "$slot" ] && [ ! -L "$slot" ] && [ ! -L "$base" ] || fail '应用目录已存在或不符合预期。已保留原文件，请检查 VLC 版本与签名。'
localfile="$HOME/Downloads/$name"
if [ -f "$localfile" ] && [ ! -L "$localfile" ]; then
    source=local
    printf '发现下载文件夹内的 VLC 3.0.24 Intel 镜像。将只使用通过版本和 SHA-256 校验的副本。\n'
else
    source=online
    printf '未找到可用的 VideoLAN 签名版 VLC 3.0.24 或更新的 3.0.x。可从 download.videolan.org 下载 63.5 MB 安装镜像。\n'
fi
printf '仅将原版 VLC 放到你的用户应用目录 Navi24-VLC-3.0.24。保留现有软件，不改默认播放器。系统仍会检查签名。\n'
printf '输入 Y 后校验、只读打开镜像、安装并启动 VLC，其他输入退出    '
IFS= read -r answer || exit 0
case "$answer" in Y|y) :;;*)exit 0;;esac
private=$(/usr/bin/mktemp -d "/tmp/n24-vlc.XXXXXXXX") || fail '临时目录不可用。'
image="$private/$name"
if [ "$source" = local ]; then
    [ "$(/usr/bin/stat -f %z "$localfile")" = 63465193 ] || fail '本地镜像不是匹配的版本，保留原文件。'
    /bin/cp "$localfile" "$image" || fail '无法读取已有镜像。'
else
    /usr/bin/curl -q --proto '=https' --proto-redir '=https' --fail --location --max-redirs 4 --retry 2 --connect-timeout 12 --max-time 600 --max-filesize 63465193 --output "$image" "$origin/$name" || fail '官方下载未完成。也可将原版 Intel 镜像放入下载文件夹后重试。'
fi
[ -f "$image" ] && [ ! -L "$image" ] && [ "$(/usr/bin/stat -f %z "$image")" = 63465193 ] || fail '镜像大小异常。'
actual=$(/usr/bin/shasum -a 256 "$image" | /usr/bin/awk '{print $1}')
[ "$actual" = "$digest" ] || fail '不是本版已核验的 VideoLAN 镜像。未打开。'
/bin/mkdir "$private/media"
/usr/bin/hdiutil attach -readonly -nobrowse -noautoopen -mountpoint "$private/media" "$image" >/dev/null || fail '系统未能以只读方式打开原版镜像。'
volume="$private/media"
validate "$volume/VLC.app" || fail '系统未认可镜像内的 VLC 应用。已停止，不会降低安全设置。'
[ -d "$base" ] || /bin/mkdir "$base"
[ ! -L "$base" ] && /bin/mkdir "$slot" || fail '无法新建独立目录，现有文件未替换。'
/usr/bin/ditto "$volume/VLC.app" "$slot/VLC.app" || fail '未能完成复制，请检查用户应用目录。'
detach
validate "$slot/VLC.app" || fail '安装后签名、系统准入或版本检查未通过。'
play "$slot/VLC.app"
