#!/bin/bash
# Git Bash on an ordinary test directory. Replaces the Darwin stat and clone
# command only in a scratch copy. Does not load any disk or firmware utility.
set -eu
set -o pipefail
export LC_ALL=C
cd "$(dirname "$0")"
[ -d "$1" ] && [ ! -L "$1" ] && [ -z "$(ls -A "$1")" ] || exit 1
tmp="$1"
fail(){ printf 'blocked %s\n' "$*" >&2;exit 1; }
sha(){ /usr/bin/sha256sum "$1" | awk '{print $1}'; }
sed -e 's@/usr/bin/stat -f %z@/usr/bin/stat -c %s@g' -e 's@/usr/bin/stat -f %l@/usr/bin/stat -c %h@g' \
    -e 's@/bin/cp -cnX@/bin/cp -n@g' ../mac/N24/assemble.sh > "$tmp/assemble"
. "$tmp/assemble"
direct=1
if [ "$#" = 2 ];then
    # Read real approved parts but write only under the empty test directory.
    source_dir="$2"
    check_parts
    work="$tmp/Full Test"
    attempt="$work/First"
    mkdir "$work" "$attempt"
    # Model the interruption by preparing a completed 8 GB prefix. Avoid
    # temporary copies of the other checkpoints on a non-APFS test host.
    cat "$source_dir/InstallAssistant.pkg.0" "$source_dir/InstallAssistant.pkg.1" > "$work/Join-2"
    mkdir "$work/Join-3"
    assemble_pkg
    [ "$pkg" = "$attempt/Resume-2.pkg" ] && [ "$pkg" -ef "$work/InstallAssistant.pkg" ] || exit 2
    digest_matches "$work/Join-2" "${prefix_hash[2]}"
    attempt="$work/Retry"
    mkdir "$attempt"
    assemble_pkg
    [ "$pkg" = "$work/InstallAssistant.pkg" ] && [ -z "$(ls -A "$attempt")" ] || exit 3
    echo 'PASS all four production part hashes, real 8 GB resume, original unchanged, whole digest and read-only reuse.'
    exit 0
fi
source_dir="$tmp/Media"
mkdir "$source_dir"
part_bytes=5
last_bytes=3
whole_bytes=18
: > "$tmp/ref"
for k in 0 1 2 3;do
    piece="$source_dir/InstallAssistant.pkg.$k"
    if [ "$k" = 3 ];then echo -n end > "$piece";else echo -n "part$k" > "$piece";fi
    cat "$piece" >> "$tmp/ref"
    part_hash[$k]=$(sha "$piece")
    prefix_hash[$((k+1))]=$(sha "$tmp/ref")
done
check_parts
for k in 0 1 2 3;do
    piece="$source_dir/InstallAssistant.pkg.$k"
    cp "$piece" "$tmp/part$k"
    if [ "$k" = 3 ];then echo -n bad > "$piece";else echo -n wrong > "$piece";fi
    if (check_parts) > "$tmp/check$k" 2>&1;then exit 4;fi
    grep -Fq "pkg.$k " "$tmp/check$k"
    echo 'a' >> "$piece"
    if (check_parts) > "$tmp/short$k" 2>&1;then exit 5;fi
    cp "$tmp/part$k" "$piece"
done
begin(){
    work="$tmp/$1"
    attempt="$work/Try again"
    mkdir "$work" "$attempt"
}
begin Fresh
assemble_pkg
cmp "$pkg" "$tmp/ref"
for k in 1 2 3;do
    [ -f "$work/Join-$k" ] && digest_matches "$work/Join-$k" "${prefix_hash[$k]}" || exit 6
done
attempt="$work/Complete";mkdir "$attempt"
assemble_pkg
[ "$pkg" = "$work/InstallAssistant.pkg" ] && [ -z "$(ls -A "$attempt")" ] || exit 7
for k in 1 2 3;do
    begin "Interrupt $k"
    cp "$tmp/Fresh/Join-$k" "$work/Join-$k"
    assemble_pkg
    [ "$pkg" = "$attempt/Resume-$k.pkg" ] && cmp "$pkg" "$tmp/ref" && cmp "$tmp/Fresh/Join-$k" "$work/Join-$k" || exit 8
done
begin Damaged
cp "$tmp/Fresh/Join-1" "$work/"
printf 'badprefix!' > "$work/Join-2"
printf 'badprefix!!!xxx' > "$work/Join-3"
assemble_pkg
[ "$pkg" = "$attempt/Resume-1.pkg" ] && cmp "$pkg" "$tmp/ref" && [ "$(cat "$work/Join-2")" = badprefix! ] || exit 9
begin Old
printf '123456789012345678' > "$work/InstallAssistant.pkg"
assemble_pkg
cmp "$pkg" "$tmp/ref"
[ "$(cat "$work/InstallAssistant.pkg")" = 123456789012345678 ] || exit 10
begin Stale
echo -n unrelated > "$attempt/Combined.pkg"
if (assemble_pkg) > "$tmp/stale.txt" 2>&1;then exit 11;fi
grep -q "不能安全新建" "$tmp/stale.txt"
[ "$(cat "$attempt/Combined.pkg")" = unrelated ] || exit 12
begin Late
echo -n error > "$source_dir/InstallAssistant.pkg.2"
if (assemble_pkg) > "$tmp/race" 2>&1;then exit 13;fi
[ ! -e "$work/InstallAssistant.pkg" ] || exit 14
cp "$tmp/part2" "$source_dir/InstallAssistant.pkg.2"
begin Removable
direct=0
assemble_pkg
cmp "$pkg" "$tmp/ref"
[ ! -e "$work/Join-1" ] || exit 15
echo 'PASS all source segments, wrong sizes and hashes, new, 3 resume boundaries, bad checkpoints, full reuse, conflict, damage after check and portable mode.'
# Run the integrity checks only, replacing both final exec statements with a
# harmless marker. No command in START.command or Desktop.command is run.
cp -R ../mac "$tmp/kit"
for tool in GO POST;do
    sed -e '/^exec /c echo SAFE_ENTRY' -e 's@/usr/bin/shasum -a 256@/usr/bin/sha256sum@g' -e 's@/usr/bin/shasum@/usr/bin/sha256sum@g' "$tmp/kit/$tool" > "$tmp/kit/test"
    [ "$(bash "$tmp/kit/test")" = SAFE_ENTRY ] || exit 16
    count=0
    while read -r h file;do
        cp "$tmp/kit/$file" "$tmp/saved"
        echo 'changed' >> "$tmp/kit/$file"
        if bash "$tmp/kit/test" > "$tmp/reject" 2>&1;then exit 17;fi
        grep -Fq "$file" "$tmp/reject"
        cp "$tmp/saved" "$tmp/kit/$file"
        count=$((count+1))
    done < <(grep -E '^[a-f0-9]{64}  ' "$tmp/kit/$tool")
    if [ "$tool" = GO ];then [ "$count" = 4 ];else [ "$count" = 22 ];fi
    echo "PASS $tool checked $count helpers and rejected changed copies"
done
echo 'PASS synthetic content and temporary files only.'
