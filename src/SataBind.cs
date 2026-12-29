using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;
using System.Collections.Generic;
using System.Threading;

namespace TwinBoot {
 internal static class SataBind {
    public static SataPlan Current(){return SataPlan.Read(Inventory.Storage());}
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool GetVolumeNameForVolumeMountPoint(string path,StringBuilder volume,uint n);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetFirmwareType(out uint type);
    public static void Preflight(){
        uint type;Util.Require(GetFirmwareType(out type)&&type==2,"需要 UEFI 启动的 Windows。");
        var b=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\SecureBoot\State","UEFISecureBootEnabled",null);
        Util.Require(b!=null&&Convert.ToInt32(b)==0,"无法确认当前固件会接受此测试版 EFI。已停止，程序不会修改安全启动或 BIOS。");
    }
    public static string Volume(string path){
        var b=new StringBuilder(128);
        Util.Require(GetVolumeNameForVolumeMountPoint(path,b,128)&&b.Length>=48,"无法复核分区挂载关系。");
        return b.ToString();
    }
    public static bool SystemFile(string p) {
        var n=Path.GetFileName(p);
        return (n.Equals("System Volume Information",StringComparison.OrdinalIgnoreCase)||n.Equals("$RECYCLE.BIN",StringComparison.OrdinalIgnoreCase))&&Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    }
    public static void VolumeCheck(SataPlan p){
        p.VerifyPrepared(false);
        string b=p.LoaderRoot,s=p.StageRoot;
        Util.NoLink(b);Util.NoLink(s);
        Util.Require(Volume(b)!=Volume(s)&&Volume(b)!=Volume(Path.GetPathRoot(Environment.SystemDirectory))&&Volume(s)!=Volume(Path.GetPathRoot(Environment.SystemDirectory)),"拒绝 Windows 或重复卷。");
        foreach(string path in new[]{b,s}){
            var d=new DriveInfo(path);var part=path==b?p.Loader:p.Setup;
            Util.Require(d.DriveType==DriveType.Fixed&&d.IsReady&&d.DriveFormat=="FAT32"&&d.TotalSize<=part.Bytes&&d.TotalSize>part.Bytes*9/10&&d.VolumeLabel==(path==b?SataPlan.BootLabel:SataPlan.TargetLabel),"盘符、文件系统、空间或卷名不符，未继续。");
        }
    }
    public static void VerifyNote(string root,SataPlan p){
        var file=Path.Combine(root,SataPlan.Stamp);Util.NoLink(file);
        Util.Require(File.Exists(file)&&new FileInfo(file).Length<512&&File.ReadAllText(file,Util.Utf8)==p.Receipt(),"本卷没有匹配的本地分区凭据，禁止覆盖或重新初始化。");
    }
    public static SataPlan Reopen(string layout){
        var p=Current();Util.Require(p.LayoutKey==layout,"设备身份或分区布局已经改变。");VolumeCheck(p);VerifyNote(p.StageRoot,p);VerifyNote(p.LoaderRoot,p);return p;
    }
    public static string StageFolder(SataPlan p){
        var dir=Path.Combine(p.StageRoot,SataPlan.Kit);Util.CheckDir(dir);return dir;
    }
    public static bool Elevated {
        get { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
    }
    public static void RequireAdmin(){
        Util.Require(Elevated,"分区操作须由管理员本人确认。");
    }
 }
 // Volume names remain stable when a drive letter is reassigned. Confirm them cheaply
 // on the download threads and re-read the physical plan at each publish boundary.
 internal sealed class SataWatch {
    readonly SataPlan start;
    readonly string setup,boot;
    readonly object gate=new object();
    readonly System.Diagnostics.Stopwatch timer=System.Diagnostics.Stopwatch.StartNew();
    public SataWatch(SataPlan p){
        start=p;SataBind.VolumeCheck(p);
        setup=SataBind.Volume(p.StageRoot);boot=SataBind.Volume(p.LoaderRoot);Check();
    }
    void Letters(){
        Util.Require(SataBind.Volume(start.StageRoot)==setup&&SataBind.Volume(start.LoaderRoot)==boot,"安装卷盘符或设备发生变化。已停止。");
    }
    public void Poll(){
        lock(gate){if(timer.ElapsedMilliseconds<200)return;Letters();timer.Restart();}
    }
    public void Check(){
        lock(gate){
            Letters();var n=SataBind.Reopen(start.LayoutKey);start.Unchanged(n);
            Util.Require(n.StageRoot==start.StageRoot&&n.LoaderRoot==start.LoaderRoot,"分区挂载路径已改变。");
            Letters();timer.Restart();
        }
    }
 }
}
