#!/bin/bash
# Argument is a newly-created empty directory reserved for test files.
set -eu
cd "$(dirname "$0")"
. ../mac/N24/profile.sh
media="$1"
[ -d "$media" ] && [ ! -L "$media" ] && [ -z "$(ls -A "$media")" ] || exit 2
printf 'ABRTWFSMCLKHVGEDPNJYIOQUXZ\n' > "$media/N24MENU.TXT"
choose_profile <<< '' >/dev/null
[ ! -e "$media/N24MODE.TXT" ] || exit 3
for k in W A T S M C L K H R B V G E D P N J Y I O Q U X Z F; do
    choose_profile <<< "$k" >/dev/null
    [ "$(cat "$media/N24MODE.TXT")" = "N24MODE=$k" ] && [ "$(wc -c < "$media/N24MODE.TXT")" -eq 10 ] || exit 4
done
printf 'AB\n' > "$media/N24MENU.TXT"
if choose_profile <<< W >/dev/null;then exit 5;fi
if choose_profile <<< '../../X' >/dev/null;then exit 6;fi
[ "$(cat "$media/N24MODE.TXT")" = N24MODE=F ] || exit 7
printf 'unexpected\n' > "$media/N24MODE.TXT"
if choose_profile <<< B >/dev/null;then exit 8;fi
[ "$(cat "$media/N24MODE.TXT")" = unexpected ] || exit 9
printf 'ABRTWFSMCLKHVGEDPNJYIOQUXZ\nEXTRA\n' > "$media/N24MENU.TXT"
if choose_profile <<< A >/dev/null;then exit 10;fi
echo "PASS rejected extra menu data"
printf 'ABRTWF\n' > "$media/N24MENU.TXT"
printf 'N24MODE=A\n' > "$media/N24MODE.TXT"
choose_profile <<< B >/dev/null
[ "$(cat "$media/N24MODE.TXT")" = N24MODE=B ]
printf 'PASS 26 defaults and legacy media, blank selection, unavailable profile, invalid input, foreign file protected.\n'
