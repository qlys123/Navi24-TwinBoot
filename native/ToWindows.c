/* A standard Finder app. Reboot with normal macOS save prompts.
   The companion Windows program checks that PM9A1 Windows Boot Manager
   is first in firmware and changes BootNext for one boot only. */
#include <unistd.h>
#include <stdio.h>
int main(void) {
 const char *script=
  "try\n"
  "set bodyText to \"Windows 端使用的是一次性启动。重启后，固件会按原有顺序启动。\" & return & return & "
  "\"请先保存工作，确认 PM9A1 已连接且 Windows Boot Manager 位于固件首位。若已断开 PM9A1，请取消并彻底关机断电后再接回。若启动顺序不同，开机按 F12 选 Windows Boot Manager。\"\n"
  "display dialog bodyText with title \"返回 Windows\" buttons {\"取消\", \"确认并重启\"} default button \"取消\" cancel button \"取消\" with icon caution\n"
  "if button returned of result is \"确认并重启\" then\n"
  "tell application \"System Events\" to restart\n"
  "end if\n"
  "on error msg number codeNumber\n"
  "if codeNumber is not -128 then display alert \"没有发起重启\" message \"请从苹果菜单手动选择重新启动，然后按需按 F12。该应用不会修改启动磁盘。\" as warning\n"
  "end try\n";
 execl("/usr/bin/osascript","osascript","-e",script,(char*)0);
 perror("osascript");return 1;
}
