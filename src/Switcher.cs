using System;
using System.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Security.Principal;
using System.Diagnostics;
using System.Windows.Forms;
namespace TwinBoot {
    internal static class Switcher {
        const string Namespace="{8BE4DF61-93CA-11D2-AA0D-00E098032B8C}";
        const string Title="进入 macOS  ·  单次启动";
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)] static extern bool SetFirmwareEnvironmentVariableExW(string k,string ns,byte[] b,uint n,uint attr);
        static void Note(string s){MessageBox.Show(s,Title,MessageBoxButtons.OK,MessageBoxIcon.Information);}
        [STAThread]public static int Main(string[] args){
            Application.EnableVisualStyles();
            try{
                if(args.Length==1&&args[0]=="--about"){Note("只使用现有固件项。不会安装系统、覆盖 EFI 或修改启动顺序。");return 0;}
                bool preview=args.Length==1&&args[0]=="--check";
                Util.Require(preview||args.Length==0,"无法识别的启动参数。未发起切换。");
                if(!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)){
                    try{Process.Start(new ProcessStartInfo{FileName=Application.ExecutablePath,Arguments=preview?"--check":"",UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory});}
                    catch(System.ComponentModel.Win32Exception e){if(e.NativeErrorCode!=1223)throw;}
                    return 0;
                }
                BootRead.FirmwareAccess();
                if(preview){Note(BootRead.Preview(BootRead.Read));return 0;}
                var p=BootRead.Read();
                string warning="当前系统    "+p.Windows.Title+"\n下次启动    "+p.Sata.Title+"\nUEFI    Boot"+p.Mac.Id.ToString("X4")+"   "+(p.Mac.Path==""?"UEFI OS 默认路径":p.Mac.Path)+"\n\n"+
                  "请先保存文件、拔下安装 U 盘，备妥 BitLocker 恢复密钥。首次启动请选择 NAVI24 (dmg)，已经安装的请选择 MacLab。\n\n"+
                  (p.Pending?"已存在相同的一次性选项，是否现在重启？":"是否仅为下一次重启选择此项，然后重新启动？")+
                  "\n默认保持 Windows。不会改动 Windows BCD 或长期启动顺序。";
                if(MessageBox.Show(warning,Title,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return 0;
                Util.Require(p.Same(BootRead.Read()),"设备或启动记录有变化，本次取消。");
                byte[] id=BitConverter.GetBytes(p.Mac.Id);
                if(!p.Pending)Util.Require(SetFirmwareEnvironmentVariableExW("BootNext",Namespace,id,2,7),"固件拒绝 BootNext。请使用 F12，不会尝试改动启动顺序。");
                var actual=BootRead.Get("BootNext");
                Util.Require(actual!=null&&actual.SequenceEqual(id),"BootNext 回读未能确认，未发起重启。请手动检查。");
                using(var process=Process.Start(new ProcessStartInfo{FileName=Path.Combine(Environment.SystemDirectory,"shutdown.exe"),Arguments="/r /t 0",UseShellExecute=false,CreateNoWindow=true})){
                    if(process.WaitForExit(8000)&&process.ExitCode!=0)throw new InvalidDataException("系统未接受重启请求。BootNext 已设置，下次重启会优先尝试 macOS。");
                }
                return 0;
            }catch(Exception ex){Note(Util.SafeError(ex)+"\n\n可关机后按 F12 手动选择，勿修改 PM9A1 分区。");return 1;}
        }
    }
}
