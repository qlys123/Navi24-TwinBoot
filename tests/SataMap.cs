using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
namespace TwinBoot {
 // Test-only recipe for a synthetic virtual SATA. No raw disk or Windows storage access.
 internal sealed partial class FatImage {
    FatImage(long size,int stride,string label,List<Item> files){
        items=files;bytes=size+2L*First*Sector;spc=stride;cb=spc*Sector;volumeLabel=label;
        partSectors=(int)(bytes/Sector-2*First);
        fatSectors=((partSectors/spc+2)*4+Sector-1)/Sector;
        dataStart=First+Reserved+2*fatSectors;
        clusters=(partSectors-Reserved-2*fatSectors)/spc;
        Util.Require(clusters>=65525 && clusters<0x0ffffff5,"FAT32 簇数越界。");
        fat=new byte[fatSectors*Sector];D(fat,0,0x0ffffff8);D(fat,4,0xffffffff);
        foreach(Item f in files)Add(f);Allocate(root);Boot();
    }

    static void Segment(BinaryWriter w,long offset,byte[] b){
        w.Write(offset);w.Write(b.Length);w.Write(b);
    }
    static void VolumeMap(BinaryWriter w,string dir,string sub,Part part,bool esp){
        var files=new List<Item>();
        var where=Path.Combine(dir,sub);
        foreach(string file in Directory.EnumerateFiles(where,"*",SearchOption.AllDirectories).OrderBy(x=>x,StringComparer.Ordinal)){
            string rel=file.Substring(where.Length+1).Replace('\\','/');
            if(rel.StartsWith("N24Kit/")||rel.StartsWith("N24TMP-"))continue;
            Util.NoLink(file);var n=new FileInfo(file).Length;
            files.Add(new Item(rel,file,0,n,Util.ShaFile(file)));
        }
        var vol=new FatImage(part.Bytes,esp?8:32,esp?SataPlan.BootLabel:SataPlan.TargetLabel,files);
        long start=part.Offset-First*Sector;
        foreach(var pair in vol.records){
            if(pair.Key==First*Sector||pair.Key==(First+6)*Sector)D(pair.Value,28,part.Offset/Sector);
            Segment(w,start+pair.Key,pair.Value);
        }
        foreach(var f in files){
            byte[] name=Encoding.UTF8.GetBytes(sub+"/"+f.Name);
            w.Write(start+f.Offset);w.Write(-name.Length);w.Write(name);w.Write(f.Length);w.Write(Util.Unhex(f.Hash));
        }
        Console.WriteLine(sub+" "+files.Count+" items, "+files.Sum(f=>f.Length)+" bytes");
    }
    public static int SataMap(string path){
        Util.CheckDir(path);string map=Path.Combine(path,"SataTest.map");
        var p=new SataCases.Memory{Step=4,Activated=true,BootFat=true,SetupFat=true}.Scan();
        SataBind.VerifyNote(Path.Combine(path,"Installer"),p);SataBind.VerifyNote(Path.Combine(path,"Loader"),p);
        long last=p.Target.Bytes/512-1;
        using(var w=new BinaryWriter(Util.New(map))){
            w.Write(p.Target.Bytes);
            var m=new byte[Sector];m[448]=2;m[450]=238;m[451]=m[452]=m[453]=255;
            D(m,454,1);D(m,458,Math.Min(last,(long)UInt32.MaxValue));W(m,510,0xaa55);Segment(w,0,m);
            byte[] table=new byte[16384];
            foreach(var entry in p.Target.Parts){
                int off=128*(entry.Number-1);Put(table,off,Guid.Parse(entry.GptType).ToByteArray());Put(table,off+16,entry.GptId.ToByteArray());
                Q(table,off+32,entry.Offset/512);Q(table,off+40,(entry.Offset+entry.Bytes)/512-1);
                Put(table,off+56,Encoding.Unicode.GetBytes(entry==p.Setup?"NAVI24":entry==p.Loader?"EFI system partition":entry==p.SystemArea?"Mac reserved":"Microsoft reserved partition"));
            }
            foreach(long lba in new[]{1L,last}){
                var h=new byte[512];S(h,0,"EFI PART");D(h,8,65536);D(h,12,92);
                Q(h,24,lba);Q(h,32,lba==1?last:1);Q(h,40,34);Q(h,48,last-33);Put(h,56,p.Target.DiskId.ToByteArray());
                long array=lba==1?2:last-32;Q(h,72,array);D(h,80,128);D(h,84,128);D(h,88,Crc(table,table.Length));D(h,16,Crc(h,92));
                Segment(w,array*Sector,table);Segment(w,lba*Sector,h);
            }
            VolumeMap(w,path,"Loader",p.Loader,true);VolumeMap(w,path,"Installer",p.Setup,false);
        }
        Console.WriteLine("PASS virtual layout recipe, actual installation files, no physical devices.");return 0;
    }
 }
}
