#!/bin/bash
# Save a single hotkey, never an executable path. No EFI mount or firmware calls.
choose_profile(){
    local allowed key old tmp data
    [ -f "$media/N24MENU.TXT" ] && [ ! -L "$media/N24MENU.TXT" ] || return 0
    IFS= read -r allowed < "$media/N24MENU.TXT" || return 1
    [ "$(/usr/bin/wc -c < "$media/N24MENU.TXT")" -eq $((${#allowed}+1)) ] || return 1
    case "$allowed" in AB|ABRT|ABWF|ABRTWF|ABSM|ABSMCL|ABWFSM|ABWFSMCL|ABRTSMKH|ABRTSMCLKH|ABRTWFSMKH|ABRTWFSMCLKH|ABSMVGEP|ABSMCLVGEDP|ABWFSMVGEPY|ABWFSMCLVGEDPY|ABRTSMKHVGEPJ|ABRTSMCLKHVGEDPJ|ABRTWFSMKHVGEPNJY|ABRTWFSMCLKHVGEDPNJY|ABSMVGEPX|ABSMCLVGEDPX|ABRTSMKHVGEPJX|ABRTSMCLKHVGEDPJX|ABWFSMVGEPYIOQXZ|ABWFSMCLVGEDPYIOQXZ|ABRTWFSMKHVGEPNJYIOQUXZ|ABRTWFSMCLKHVGEDPNJYIOQUXZ) :;; *) printf '本机配置清单异常。\n';return 1;; esac
    data="$media/N24MODE.TXT"
    old=B
    if [ -e "$data" ] || [ -L "$data" ]; then
        [ -f "$data" ] && [ ! -L "$data" ] || return 1
        IFS= read -r old < "$data" || return 1
        [[ "$old" =~ ^N24MODE=[ABRTWFSMCLKHVGEDPNJYIOQUXZ]$ ]] && [ "$(/usr/bin/wc -c < "$data")" -eq 10 ] || return 1
        old=$(printf '%s\n' "$old" | /usr/bin/cut -c 9)
    fi
    printf '\n当前默认配置 %s。只有实测能正常进入桌面、关机重启后再保存。\n' "$old"
    printf 'A 基础显示    B 实验显卡\n'
    case "$allowed" in *RT*) printf 'R 实验显卡与蓝牙    T 基础显示与蓝牙\n';; esac
    case "$allowed" in *WF*) printf 'W 实验显卡与无线    F 基础显示与无线（同时启用已匹配的蓝牙）\n';; esac
    case "$allowed" in *SM*) printf 'S 精简显示    M 精简显示与备用 UEFI 映射（均省略声卡、网络扩展与端口映射）\n';; esac
    case "$allowed" in *CL*) printf 'C 基础显示与备用声卡    L 实验显卡与备用声卡\n';; esac
    case "$allowed" in *KH*) printf 'K 基础显示与低功耗蓝牙键鼠    H 实验显卡与低功耗蓝牙键鼠\n';; esac
    case "$allowed" in *VGE*) printf 'V / G 请求 1080p 引导，启用有线时 V 用 N24Ether    E 原版显卡匹配表和旧有线    P 只读 CPU 传感器测试\n';; esac
    case "$allowed" in *D*) printf 'D 实验显卡与板载声卡延迟 500 毫秒\n';; esac
    case "$allowed" in *N*) printf 'N 实验显卡与 Wi-Fi，省略蓝牙扩展\n';; esac
    case "$allowed" in *J*) printf 'J 实验显卡与蓝牙，扩展不请求空闲挂起，可能增加耗电\n';; esac
    case "$allowed" in *IOQ*) printf 'I 基础显示与 N24Air    O 实验显卡与 N24Air    Q 同 O 关闭 802.11ax\n';; esac
    case "$allowed" in *U*) printf 'U 实验显卡与 N24Air、蓝牙。进入桌面后用无线助手连接。\n';; esac
    case "$allowed" in *X*) printf 'X 单独测试 N24Radeon 显卡驱动。需要对照时用 B。\n';; esac
    case "$allowed" in *Z*) printf 'Z 同时启用 N24Radeon、N24Air 和匹配的蓝牙。\n';; esac
    case "$allowed" in *Y*) printf 'Y 实验显卡与 Wi-Fi，省略蓝牙并尝试较保守的无线协商，可能降低速度\n';; esac
    printf '输入上面的大写字母并回车保存，直接回车保留当前项    '
    IFS= read -r key || return 0
    [ -n "$key" ] && [ "$key" != "$old" ] || return 0
    [[ "$key" =~ ^[ABRTWFSMCLKHVGEDPNJYIOQUXZ]$ && "$allowed" == *"$key"* ]] || { printf '未保存，不支持这个选项。\n';return 1; }
    tmp=$(/usr/bin/mktemp "$media/N24-mode-XXXXXXXX") || return 1
    printf 'N24MODE=%s\n' "$key" > "$tmp" || return 1
    /bin/mv -f "$tmp" "$data" || return 1
    [ "$(/bin/cat "$data")" = "N24MODE=$key" ] || return 1
    printf '已在 NAVI24 上保存 %s。只影响这块盘的选择器，不改主板顺序。需要回退时在第一个菜单按 A。\n' "$key"
}
