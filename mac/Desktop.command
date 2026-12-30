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
        /bin/mkdir "$app" "$app/Contents" "$app/Contents/MacOS"
        COPYFILE_DISABLE=1 /bin/cp -X "$src/Contents/Info.plist" "$app/Contents/Info.plist"
        COPYFILE_DISABLE=1 /bin/cp -X "$src/Contents/MacOS/ToWindows" "$app/Contents/MacOS/ToWindows"
        /usr/bin/cmp "$src/Contents/Info.plist" "$app/Contents/Info.plist"
        /bin/chmod 755 "$app/Contents/MacOS/ToWindows"
        /usr/bin/cmp "$src/Contents/MacOS/ToWindows" "$app/Contents/MacOS/ToWindows"
        /usr/bin/plutil -lint "$app/Contents/Info.plist"
        echo '已创建桌面应用。它会请求正常重启，保留保存文档的机会。'
        ;;
    esac
fi
# Write a small local launcher only after consent. It checks the original
# media components again on each use. No fixed user paths in the public build.
diagnostic="$HOME/Desktop/Navi24 体检.command"
if [ ! -e "$diagnostic" ] && [ ! -L "$diagnostic" ]; then
    printf '\n可选安装“Navi24 体检.command”，双击可选快速检查、声道与睡眠、视频解码或完整测试。需保留 NAVI24。\n'
    printf '输入 Y 并回车创建，直接回车跳过    '
    IFS= read -r choice || choice=""
    case "$choice" in
    Y|y)
        (
          set -eu
          umask 077
          for key in Verify.command N24/Summary.awk N24/Checklist.txt N24/N24Probe N24/Probe.sha N24/devices.sh N24/Devices.awk; do
              [ -f "$media/$key" ] && [ ! -L "$media/$key" ] || exit 1
          done
          hashes=$(/usr/bin/shasum -a 256 Verify.command N24/Summary.awk N24/Checklist.txt N24/N24Probe N24/Probe.sha N24/devices.sh N24/Devices.awk) || exit 1
          [ "$(printf '%s\n' "$hashes" | /usr/bin/wc -l)" -eq 7 ] || exit 1
          set -C
          {
            printf '#!/bin/bash\nset -eu\nexport PATH=/usr/bin:/bin:/usr/sbin:/sbin\n'
            printf 'media=%q\nexpected=%q\n' "$media" "$hashes"
            /bin/cat <<'N24_END'
if ! cd "$media" || [ -L N24 ] || [ -L Verify.command ] || ! printf '%s\n' "$expected" | /usr/bin/shasum -a 256 -c - >/dev/null; then
    printf '请接好原始 NAVI24 安装区，核对文件完整性，勿更改目录名。\n'
    exit 1
fi
printf '1    快速体检    查看显示、网线、无线、蓝牙、音频、USB 与磁盘状态\n'
printf '2    视频体检    加测 H.264 与 HEVC 的硬件及软件解码\n'
printf '3    完整体检    最后测试 Metal，实验驱动可能导致黑屏或重启\n'
printf '4    设备对比    查看显示与声音，可试听左右声道，手动睡眠前后复查设备\n'
printf '5    循环解码    H.264 和 HEVC 各测硬解与软解，每条路径最多 60 轮\n'
printf '请先保存工作。输入 1 至 5 并回车，直接回车默认快速体检    '
IFS= read -r answer
case "$answer" in
  1|"") mode=quick;;
  2) mode=video;;
  3) mode=full;;
  4) mode=devices;;
  5) mode=loop;;
  *) echo '已退出。';exit 0;;
esac
exec /bin/bash ./Verify.command "$mode"
N24_END
          } > "$diagnostic" || exit 1
          /bin/bash -n "$diagnostic" && /bin/chmod 700 "$diagnostic" || exit 1
          echo '已创建体检入口。结果仅保存在本机桌面。'
        ) || printf '未能创建体检入口，仍可直接运行安装区的 Verify.command。\n'
        ;;
    esac
fi
# The optional launcher is self contained. It never starts or installs VLC
# during POST. The consent for a per-user installation is in Player.command.
player="$HOME/Desktop/Navi24 兼容播放.command"
if [ ! -e "$player" ] && [ ! -L "$player" ] && [ -f "$media/N24/Player.command" ] && [ ! -L "$media/N24/Player.command" ]; then
    printf '\n可选在桌面创建“Navi24 兼容播放.command”。双击可用 VLC 尝试 CPU 解码。此处只复制入口。\n'
    printf '输入 Y 创建，直接回车跳过    '
    IFS= read -r choice || choice=""
    case "$choice" in
        Y|y)
            (
                set -eu
                set -C
                umask 077
                /bin/cat "$media/N24/Player.command" > "$player" || exit 1
                /usr/bin/cmp "$media/N24/Player.command" "$player" && /bin/bash -n "$player" && /bin/chmod 700 "$player" || exit 1
                echo '已创建兼容播放入口。首次需要下载播放器时会另行询问。'
            ) || echo '未创建播放入口，请检查桌面目录。';;
    esac
fi
if [ -f "$media/N24/Desk/Install.command" ] && [ ! -L "$media/N24/Desk/Install.command" ] && [ ! -L "$media/N24/Desk" ]; then
    /bin/bash "$media/N24/Desk/Install.command" || echo '设备助手安装未完成，其他入口仍可使用。'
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
