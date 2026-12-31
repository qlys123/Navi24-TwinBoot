#!/bin/bash
# Test copies only. Never launch an app or mount any volume.
set -eu
set -o pipefail
cd "$(dirname "$0")"
[ -d "$1" ] && [ ! -L "$1" ] && [ -z "$(ls -A "$1")" ] || exit 1
export HOME="$1" LC_ALL=C
d="$HOME/Test Source"
mkdir "$HOME/Desktop" "$d" "$d/N24"
cp -R ../mac/N24/N24Input.app ../mac/N24/N24Air.app "$d/N24/"
printf 'ABIOQ\n' > "$d/N24MENU.TXT"
# Use exactly the two desktop install functions with a mock plist check.
sed -n '/^install_air()/,/^# Write a small local launcher/{ /^# Write a small local launcher/!p; }' ../mac/Desktop.command |
    sed -e 's@/usr/bin/shasum -a 256@/usr/bin/sha256sum@g' \
         -e 's@/usr/bin/plutil -lint@test -s@g' -e 's@/bin/cp -X@/bin/cp@g' > "$d/apps"
for f in input air; do grep -q "^install_$f()" "$d/apps"; done
# Extract only the two window handlers. Use recording stubs for open / IOKit.
sed -n '/^input_window(){/,/^}$/p; /^air_window(){/,/^}$/p' ../mac/N24/Desk/Panel.command |
    sed -e 's@/usr/bin/open@see_open@g' -e 's@/usr/bin/shasum -a 256@/usr/bin/sha256sum@g' -e 's@\[ -x @\[ -s @g' > "$d/window"
if grep -E 'sudo|/usr/bin/open|/usr/sbin|/usr/bin/say|osascript|launchctl' "$d/apps" "$d/window";then exit 3;fi
media="$d";export media
air_listing(){ echo active; }
see_open(){ printf '%s\n' "$1" >> "$HOME/opens"; }
. "$d/window"
input_window > "$HOME/missing"
grep -q 'POST 安装键鼠助手' "$HOME/missing"
[ ! -e "$HOME/opens" ]
air="$HOME/Desktop/N24Air 无线助手 1.8.app"
key="$HOME/Desktop/N24Input 键鼠助手.app"
old="$HOME/Desktop/N24Air 无线助手.app"
mkdir "$old"; printf 'keep\n' > "$old/original"
printf 'n\nn\n' | bash "$d/apps" > "$HOME/skip"
[ ! -e "$air" ] && [ ! -e "$key" ] || exit 4
printf 'Y\ny\n' | bash "$d/apps" > "$HOME/install"
grep -q '键鼠助手已放到桌面' "$HOME/install"
cmp "$key/Contents/MacOS/InputDesk" "$d/N24/N24Input.app/Contents/MacOS/InputDesk"
cmp "$air/Contents/MacOS/AirDesk" "$d/N24/N24Air.app/Contents/MacOS/AirDesk"
input_window > "$HOME/open"
air_window w >> "$HOME/open"
[ "$(wc -l < "$HOME/opens")" -eq 2 ]
grep -Fxq "$key" "$HOME/opens"
grep -Fxq "$air" "$HOME/opens"
grep -Fxq 'keep' "$old/original"
[ ! -e "$old/Contents" ]
printf 'changed' >> "$key/Contents/MacOS/InputDesk"
printf 'changed' >> "$air/Contents/Info.plist"
printf 'Y\nY\n' | bash "$d/apps" > "$HOME/again"
grep -q '已有同名键鼠助手' "$HOME/again"
input_window > "$HOME/reject" 2>&1
air_window u >> "$HOME/reject" 2>&1
[ "$(wc -l < "$HOME/opens")" -eq 2 ]
printf 'changed' >> "$d/N24/N24Input.app/Contents/Info.plist"
printf 'changed' >> "$d/N24/N24Air.app/Contents/MacOS/AirDesk"
mkdir "$HOME/other" "$HOME/other/Desktop"
printf 'Y\nY\n' | HOME="$HOME/other" bash "$d/apps" > "$HOME/badcopy" 2>&1
[ -z "$(ls -A "$HOME/other/Desktop")" ]
echo "PASS app opt-in, file verification, actual copies, both handlers, existing item preserved, changed media and post-copy tamper rejection. No application started."
