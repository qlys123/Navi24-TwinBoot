#!/bin/bash
# Exercise GO argument forwarding and preflight control flow inside a private
# directory. Replace every platform tool or writer in the copy before use.
set -eu
set -o pipefail
cd "$(dirname "$0")"
export LC_ALL=C
box="$1"
[ -d "$box" ] && [ ! -L "$box" ] && [ -z "$(ls -A "$box")" ] || exit 1
kit="$box/Test Kit"
mkdir "$kit" "$kit/N24"
cat > "$kit/N24/guard.sh" <<'STUB'
fail(){ echo "$1";exit 1; }
check_blank(){ echo blank >> "$media/trace"; }
confirm_sata(){ echo confirm >> "$media/trace"; }
direct_work(){ echo direct >> "$media/trace"; }
record_conversion(){ echo recorded >> "$media/trace"; }
target_key=TEST
STUB
cat > "$kit/N24/assemble.sh" <<'STUB'
check_parts(){
    echo parts >> "$media/trace"
    if [ "$SIM" = damage ];then fail damaged;fi
}
STUB
cat > "$kit/N24/sata.sh" <<'STUB'
inspect_direct(){
    echo metadata >> "$media/trace"
    if [ "$SIM" = swap ] && [ "$(wc -l < "$media/trace")" -gt 1 ];then fail swap;fi
}
STUB
# Cut off the program before its packaging or installer phase. There are no
# diskutil, OS version, firmware, formatting or physical device calls.
sed '/^attempt=/,$d' ../mac/START.command |
 sed -e '/^scratch=/c scratch="$media"' -e '/^finish()/d' -e '/^trap finish/d' \
 -e 's@/usr/bin/uname -m@echo x86_64@g' -e 's@/usr/bin/id -u@echo 0@g' -e 's@/usr/bin/sw_vers -productVersion@echo 15.6.1@g' \
 -e '/^\[ -x "\/Install macOS Sequoia/c :' -e 's@/usr/sbin/diskutil list@echo listing >> "$media/trace"@g' \
 -e '/^    work=.*mktemp/c \    work=placeholder' > "$kit/START.command"
printf 'echo handoff >> "$media/trace"\n' >> "$kit/START.command"
if grep -Eq '(^|/)(diskutil|mount|sudo|id |sw_vers |mktemp |rm |exe|uname |installer )' "$kit/START.command";then exit 2;fi
# Re-create only the fixture manifest. assemble_fixture.sh independently
# checks the genuine release hashes and rejects every modified dependency.
sed -e 's@/usr/bin/shasum -a 256@/usr/bin/sha256sum@g' -e 's@/usr/bin/shasum@/usr/bin/sha256sum@g' \
 -e '/^[0-9a-f]\{64\}  /d' ../mac/GO > "$box/go-form"
sed '/^N24_FILES$/,$d' "$box/go-form" > "$kit/GO"
(cd "$kit";sha256sum START.command N24/guard.sh N24/sata.sh N24/assemble.sh) | sed 's/ \*/  /' >> "$kit/GO"
sed -n '/^N24_FILES$/,$p' "$box/go-form" >> "$kit/GO"
run(){
    local result="$1" mock="$2" steps="$3" rc=0
    shift 3
    : > "$kit/trace"
    SIM="$mock" bash "$kit/GO" "$@" > "$box/result" || rc=$?
    [ "$rc" = "$result" ] && [ "$(tr '\n' ' ' < "$kit/trace")" = "$steps" ] || {
        cat "$box/result" "$kit/trace";exit 13;
    }
}
run 1 test '' unknown
run 1 test '' CHECK extra
run 1 test '' ""
run 0 test 'blank parts blank ' CHECK
run 1 damage 'blank parts ' CHECK
run 0 test 'listing blank parts blank confirm blank handoff '
touch "$kit/N24DISK.TXT"
run 0 test 'metadata parts metadata ' CHECK
run 1 swap 'metadata parts metadata ' CHECK
run 1 damage 'metadata parts ' CHECK
run 1 damage 'listing metadata parts '
run 0 test 'listing metadata parts direct recorded handoff '
echo 'PASS 11 recovery entry cases. CHECK is read only. Damaged parts stop before write intent. Stubbed tools and ordinary files only.'
