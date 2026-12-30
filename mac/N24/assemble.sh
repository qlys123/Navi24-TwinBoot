#!/bin/bash
# Only used by START.command after the matching Recovery environment is confirmed.
# All writes are inside the newly allocated private attempt or a new name in
# the bound staging folder. Never append to a file from an earlier run.
part_bytes=4000000000
last_bytes=3653327810
whole_bytes=15653327810
part_hash=(
    e8cfac870fd1c429d2cb7f2ac7523931e92c301e034c417f23d49aca7e5538d7
    f65cacc59449881778595d8276f18a208704c4797f3d841cff5de30b3fc86bd8
    3b07145987a6f84da582f6780c34878a4970652c967a2fada8c188815cf8967e
    6160981a7670d48bb5c3e55e04985a236c55a80461cba3c9de34f9a3eea5f48c
)
prefix_hash=(
    unused
    e8cfac870fd1c429d2cb7f2ac7523931e92c301e034c417f23d49aca7e5538d7
    1bb78f76786a7a7cd0622a986f11a95bef17617c027042022b7e2fd947291499
    a37beb610c6540470137308f9a50b208df470d145d2a568611bb9a5daea8423d
    545eaf52ee93ba09f5a6be082736d8f92ee6cd65062fd7a471e1e4434125e4ad
)
byte_size(){ /usr/bin/stat -f %z "$1"; }
single_link(){ [ "$(/usr/bin/stat -f %l "$1")" = 1 ]; }
has_size(){
    [ -f "$1" ] && [ ! -L "$1" ] && [ "$(byte_size "$1")" = "$2" ]
}
digest_matches(){
    local result
    result=$(sha "$1") || return 1
    [ "$result" = "$2" ]
}
check_parts(){
    local k part size
    [ -d "$source_dir" ] && [ ! -L "$source_dir" ] || fail "安装包目录缺失或是链接。"
    printf '正在读取 15.65 GB 完整安装包。校验通过前不会改动系统区。\n'
    for k in 0 1 2 3; do
        part="$source_dir/InstallAssistant.pkg.$k"
        size="$part_bytes"
        if [ "$k" = 3 ]; then size="$last_bytes"; fi
        printf '  检查 %s / 4    InstallAssistant.pkg.%s\n' "$((k+1))" "$k"
        has_size "$part" "$size" || fail "InstallAssistant.pkg.$k 缺失、是链接或长度不符。请回 Windows 复核介质。"
        digest_matches "$part" "${part_hash[$k]}" || fail "InstallAssistant.pkg.$k 校验不通过。系统区未改动。请在 Windows 启动器中重新验证。"
    done
}
# cp -c requests a copy-on-write clone on APFS. Plain copy is valid too.
# The snapshots are a speed optimization only, never a source of trust.
fresh_copy(){
    [ ! -e "$2" ] && [ ! -L "$2" ] && has_size "$1" "$3" &&
        /bin/cp -cnX "$1" "$2" && has_size "$2" "$3" &&
        single_link "$2" && [ ! "$1" -ef "$2" ]
}
keep_prefix(){
    local k="$1" size="$2" file dst
    file="$attempt/Keep-$k"
    dst="$work/Join-$k"
    [ "$direct" = 1 ] && [ ! -e "$dst" ] && [ ! -L "$dst" ] || return 0
    if fresh_copy "$building" "$file" "$size" &&
       [ ! -e "$dst" ] && [ ! -L "$dst" ] && /bin/ln "$file" "$dst"; then
        printf '  已记录第 %s 段进度。中断后仅在重新校验通过时复用。\n' "$k"
    else
        printf '  未保存第 %s 段进度，继续校验完整包。\n' "$k"
    fi
}
resume_prefix(){
    local k file old size
    [ "$direct" = 1 ] || return 0
    for k in 3 2 1; do
        old="$work/Join-$k"
        size=$((k*part_bytes))
        file="$attempt/Resume-$k.pkg"
        if has_size "$old" "$size"; then
            printf '  正在核对前 %s 段的存档…\n' "$k"
            if fresh_copy "$old" "$file" "$size" && digest_matches "$file" "${prefix_hash[$k]}"; then
                building="$file";completed="$k"
                printf '  已复用前 %s 段，原件保持不变。\n' "$k"
                return 0
            fi
            printf '  没有采用前 %s 段的存档。将尝试更早的进度。\n' "$k"
        fi
    done
    return 0
}
assemble_pkg(){
    local building completed k bytes existing part
    [ -d "$work" ] && [ ! -L "$work" ] && [ -d "$attempt" ] && [ ! -L "$attempt" ] &&
        [ "$(/usr/bin/dirname "$attempt")" = "$work" ] || fail "安装目录异常。"
    existing="$work/InstallAssistant.pkg"
    if [ -e "$existing" ] || [ -L "$existing" ]; then
        [ -f "$existing" ] && [ ! -L "$existing" ] || fail "旧安装包位置异常，保留现场。"
        printf '1 / 4    发现旧安装包。只检查原件，不会执行旧应用。\n'
        if has_size "$existing" "$whole_bytes" && digest_matches "$existing" "${prefix_hash[4]}"; then
            pkg="$existing"
            printf '2 / 4    已复核完整安装包，无需再次合并。\n'
            return 0
        fi
        printf '  旧安装包未通过校验。保留原件，将新包放在本次临时目录。\n'
    fi
    printf '1 / 4    合并 Apple 完整安装包，期间请保持通电。\n'
    building="$attempt/Combined.pkg";completed=0
    resume_prefix
    if [ "$completed" = 0 ]; then
        [ ! -e "$building" ] && [ ! -L "$building" ] && (set -C; : > "$building") || fail "不能安全新建安装包。"
    fi
    for ((k=completed;k<4;k++));do
        part="$source_dir/InstallAssistant.pkg.$k"
        printf '  合并第 %s / 4 段…\n' "$((k+1))"
        bytes=$((k*part_bytes))
        has_size "$building" "$bytes" && single_link "$building" && [ -f "$part" ] && [ ! -L "$part" ] ||
            fail "合并期间文件或长度发生变化。"
        /bin/cat "$part" >> "$building" || fail "分段读写失败。保留本次进度，不要抹盘。"
        if [ "$k" -lt 3 ];then
            bytes=$(((k+1)*part_bytes))
            has_size "$building" "$bytes" || fail "分段读取不完整。"
            keep_prefix "$((k+1))" "$bytes"
        fi
    done
    printf '2 / 4    校验完整 SHA-256，可能需要几分钟。\n'
    has_size "$building" "$whole_bytes" && single_link "$building" && digest_matches "$building" "${prefix_hash[4]}" ||
        fail "合并包校验不通过，未启用本次文件。请回 Windows 复核介质。"
    pkg="$building"
    if [ ! -e "$existing" ] && [ ! -L "$existing" ];then
        /bin/ln "$pkg" "$existing" && [ "$pkg" -ef "$existing" ] || fail "保存本地安装包时出现冲突。"
    fi
}
