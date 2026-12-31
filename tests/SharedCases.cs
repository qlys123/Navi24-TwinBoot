using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
namespace TwinBoot {
 // Tests.exe only. Never link live downloads, settings or user data. A fresh
 // matrix is closed to editing, and all bytes are checked after linking.
 internal sealed class SharedCases {
    readonly string lab;
    readonly Dictionary<string,string> made=new Dictionary<string,string>(StringComparer.Ordinal);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)]
    static extern bool CreateHardLinkW(string dest,string first,IntPtr unused);
    // Optional test-only resume from another synthetic Twin folder on the same
    // NTFS volume. Hold read-only handles throughout the test. No symlinks,
    // external paths, kexts, receipts, real targets or partial pieces reused.
    internal sealed class CompletePieces : IDisposable {
        readonly List<FileStream> held=new List<FileStream>();
        public void Dispose(){foreach(var stream in held)stream.Dispose();held.Clear();}
        public void Attach(string first,string dest,SataPlan plan){
            string name=Path.GetFileName(first);
            Util.Require(Regex.IsMatch(name,@"\ATwin-[0-9]{8}-[0-9]{6}-[0-9a-f]{6}\z")&&
                Path.GetPathRoot(first)==Path.GetPathRoot(dest),"Same-volume test fixture required.");
            string prior=Path.Combine(first,"Installer");
            Util.CheckDir(first);Util.CheckDir(prior);Util.CheckDir(dest);
            SataBind.VerifyNote(prior,plan);
            SataBind.VerifyNote(Path.Combine(first,"Loader"),plan);
            Util.Require(File.Exists(Path.Combine(prior,SataReview.Done)),"Need completed file-only test run.");
            foreach(string sub in new[]{"N24FULL","com.apple.recovery.boot"}){
                string source=Path.Combine(prior,sub),target=Path.Combine(dest,sub);
                Util.CheckDir(source);Util.NoLink(target);Util.Require(!Directory.Exists(target),"Fresh fixture only.");
                Directory.CreateDirectory(target);
                if(sub=="N24FULL"){
                    for(int i=0;i<4;i++)Use(source,target,PieceStream.Name(i),PieceStream.Bytes(i),Maker.PartHash[i]);
                }else{
                    Use(source,target,Apple.DmgFile,Apple.RecoveryBytes,Apple.DmgSha);
                    Use(source,target,Apple.ListFile,3352,Apple.RecoveryDigest);
                }
            }
        }
        void Use(string source,string target,string name,long bytes,string hash){
            string a=Path.Combine(source,name),b=Path.Combine(target,name);
            Util.NoLink(a);Util.NoLink(b);
            Util.Require(new FileInfo(a).Length==bytes&&Util.ShaFile(a)==hash&&!File.Exists(b),"Partial or invalid input fixture.");
            Util.Require(CreateHardLinkW(b,a,IntPtr.Zero),"Unable to share sealed test inputs.");
            Util.NoLink(b);held.Add(Util.Read(a));held.Add(Util.Read(b));
            Util.Require(Util.ShaFile(b)==hash,"Read-only input changed.");
        }
    }
    public SharedCases(string path){
        lab=Path.GetFullPath(path).TrimEnd('\\')+"\\";
        Util.CheckDir(lab);
    }
    void Guard(string p){
        Util.Require(p.StartsWith(lab,StringComparison.OrdinalIgnoreCase)&&
            Regex.IsMatch(p.Substring(lab.Length),@"\AP[0-9]{3}\\EFI\\(OC\\Kexts\\[A-Za-z0-9]+\.kext\\Contents\\MacOS\\[A-Za-z0-9]+|(?:OC|BOOT)\\[A-Za-z0-9]+\.efi)\z",RegexOptions.IgnoreCase),
            "Unexpected test-only fixture path.");
        for(var d=new DirectoryInfo(Path.GetDirectoryName(p));d!=null;d=d.Parent)Util.NoLink(d.FullName);
    }
    public void Write(string path,byte[] b){
        string p=Path.GetFullPath(path);
        if(b.Length<160000||!p.Contains(@"\Contents\MacOS\")&&
           !p.EndsWith(@"\OpenCore.efi",StringComparison.OrdinalIgnoreCase)&&
           !p.EndsWith(@"\BOOTX64.EFI",StringComparison.OrdinalIgnoreCase)){
            Util.Save(p,b);return;
        }
        Guard(p);string sha=Util.Sha(b),first;
        if(!made.TryGetValue(sha,out first)){
            Util.Save(p,b);
            Util.Require(Util.ShaFile(p)==sha,"Fixture readback failure");
            made.Add(sha,p);
        }else{
            Guard(first);Util.NoLink(first);
            Directory.CreateDirectory(Path.GetDirectoryName(p));Guard(p);
            Util.Require(!File.Exists(p)&&CreateHardLinkW(p,first,IntPtr.Zero),"Cannot share test fixtures. Use a new NTFS directory or unset N24_TEST_SHARED.");
            Util.NoLink(p);Util.Require(Util.ShaFile(p)==sha,"Fixture digest changed.");
        }
    }
 }
}
