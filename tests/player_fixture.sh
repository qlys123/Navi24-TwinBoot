#!/bin/bash
# Simulated desktop only. Do not contact VideoLAN, mount an image, touch
# Applications, invoke a real codesigning check or open the player.
set -eu
cd "$(dirname "$0")"
[ -d "$1" ] && [ ! -L "$1" ] && [ -z "$(ls -A "$1")" ] || exit 1
export HOME="$1"
m="$HOME/Source"
mkdir "$HOME/Desktop" "$m" "$m/N24"
cat > "$m/mocks" <<'STUB'
fake_id(){ echo 501; }
fake_arch(){ echo x86_64; }
fake_vers(){ echo 15.8.5; }
fake_meta(){ echo "$VERSION"; }
fake_sign(){ [[ "$*" == *'75GAHG3SZQ'* && "$*" == *'org.videolan.vlc'* && "$TEST" != invalid ]]; }
fake_spctl(){ [[ "$*" == *'--assess --type execute'* && "$TEST" != blocked ]]; }
fake_fetch(){
    [[ "$*" == *'https://download.videolan.org/pub/videolan/vlc/3.0.24/macosx/vlc-3.0.24-intel64.dmg'* ]] || return 1
    echo fetch >> "$HOME/trace";: > "$image"
}
fake_size(){ if [ "$TEST" = short ];then echo 12;else echo 63465193;fi; }
fake_sum(){ if [ "$TEST" = changed ];then echo 1234;else echo 1ef6c903e2dc026d4e58ddf7b2a9ed0eb6f8caf80a9a9f46f96490340b962707;fi; }
fake_image(){
    if [ "$1" = attach ];then
        [[ "$*" == *"-readonly"* && "$*" == *"$private/media"* ]] || return 1
        echo attach >> "$HOME/trace"
        mkdir -p "$private/media/VLC.app/Contents/MacOS"
        echo '#!/bin/bash' > "$private/media/VLC.app/Contents/MacOS/VLC"
        chmod 700 "$private/media/VLC.app/Contents/MacOS/VLC"
    else
        [ "$1" = detach ] && [ "$2" = "$private/media" ] || return 1
        echo detach >> "$HOME/trace"
    fi
}
fake_rm(){
    [ "$1" = -f ] && [ "$2" = "$private/$name" ] && [[ "$private" == "$HOME/n24-vlc."???????? ]] || exit 32
    echo clean >> "$HOME/cleanup"
}
fake_rmdir(){ [ "$1" = "$private/media" ] && [ "$2" = "$private" ]; }
fake_copy(){ [ "$2" = "$slot/VLC.app" ] || return 1; echo copy >> "$HOME/trace"; /bin/cp -R "$1" "$2"; }
fake_play(){
    [ "$1" = -n ] && [ "$2" = "$slot/VLC.app" ] && [ "$3" = --args ] || return 1
    shift 3
    [ "$*" = '--ignore-config --no-videotoolbox --avcodec-hw=none --no-media-library --no-metadata-network-access' ] || return 1
    echo play >> "$HOME/trace"
}
STUB
sed -e '/^set -eu$/a . "$FIX/mocks"' -e 's@/usr/bin/id -u@fake_id@g' -e 's@/usr/bin/uname -m@fake_arch@g' \
    -e 's@/usr/bin/sw_vers@fake_vers@g' -e 's@/usr/bin/codesign@fake_sign@g' -e 's@/usr/sbin/spctl@fake_spctl@g' \
    -e 's@/usr/libexec/PlistBuddy@fake_meta@g' -e 's@/usr/bin/open@fake_play@g' -e 's@/usr/bin/curl@fake_fetch@g' \
    -e 's@/usr/bin/hdiutil@fake_image@g' -e 's@/usr/bin/stat@fake_size@g' -e 's@/usr/bin/ditto@fake_copy@g' \
    -e 's@/bin/rmdir@fake_rmdir@g' -e 's@/bin/rm @fake_rm @g' \
    -e 's@/usr/bin/shasum@fake_sum@g' -e 's@"/tmp/n24-vlc@"$HOME/n24-vlc@g' \
    -e 's@in /Applications/VLC.app@in "$HOME/System/VLC.app"@g' ../mac/N24/Player.command > "$m/N24/Player.command"
! grep -E '(/(usr/)?s?bin/(id |uname|sw_vers|codesign|spctl|open |curl |hdiutil |stat |ditto |shasum|rm |rmdir)|/tmp/|in /Applications/)' "$m/N24/Player.command" || exit 3
sed -n '/^player=/,/^if .*N24DISK[.]TXT/p' ../mac/Desktop.command | sed '$d' > "$m/post"
! grep -E 'sudo|hdiutil|curl|spctl|reboot' "$m/post" || exit 4
media="$m"
. "$m/post" <<< '' >/dev/null
[ ! -e "$player" ]
. "$m/post" <<< Y >/dev/null
[ -x "$player" ]
export VERSION=3.0.24 TEST=normal FIX="$m"
check(){ [ "$(tr '\n' ' ' < "$HOME/trace")" = "$1" ] || { cat "$HOME/trace";exit 9; }; }
: > "$HOME/trace"
/bin/bash "$player" <<< '' >/dev/null
check ''
for TEST in short changed;do
    : > "$HOME/trace"
    if /bin/bash "$player" <<< Y >/dev/null 2>&1;then exit 5;fi
    check 'fetch '
done
for TEST in invalid blocked;do
    : > "$HOME/trace"
    if /bin/bash "$player" <<< Y >/dev/null 2>&1;then exit 6;fi
    check 'fetch attach detach '
done
TEST=normal
mkdir "$HOME/Downloads"
echo stub > "$HOME/Downloads/vlc-3.0.24-intel64.dmg"
: > "$HOME/trace"
/bin/bash "$player" <<< Y >/dev/null
check 'attach copy detach play '
/bin/bash "$player" <<< '' >/dev/null
check 'attach copy detach play play '
VERSION=3.0.23
if /bin/bash "$player" <<< Y >/dev/null 2>&1;then exit 7;fi
check 'attach copy detach play play '
VERSION=3.0.25
/bin/bash "$player" <<< '' >/dev/null
check 'attach copy detach play play play '
[ "$(wc -l < "$HOME/cleanup")" = 5 ] && [ "$(cat "$HOME/Downloads/vlc-3.0.24-intel64.dmg")" = stub ] || exit 31
echo 'PASS exact temp cleanup target, original retained'
echo 'PASS synthetic per-user player consent, local reuse, exact software decoder flags, unsigned/blocked/older application and modified/short image refusals. No real app or mount.'
