using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Collections.Generic;

namespace TwinBoot {
 // These choices never specify a disk, device path, firmware variable, command
 // line or driver location. The worker resolves all IDs again on the target.
 internal sealed class BoardFit {
    public const string Settings="Board-17.txt";
    public int AudioId;
    public bool Bt,Wifi,Map,VirtualMap,Debug,Rebar,InternalLan;
    public bool Locked;
    public string Stamp;
    public static string Codec(Hardware h){
        if(h==null)return "1220";
        bool alc=h.Devices.Any(x=>x.StartsWith("HDA 10EC:1220 ")),s=h.Devices.Any(x=>x.StartsWith("HDA 10EC:1168 "));
        return alc==s?"":alc?"1220":"1168";
    }
    public static int[] Layouts(Hardware h){
        switch(Codec(h)){
            // AppleALC 1.9.8: 3 = native 3-jack topology on ALC1220.
            // 69 is an AMD B450/B550 alternative. S1220A has a different list.
            case "1220":return new[]{3,1,69,20,5,7,11,2,0};
            case "1168":return new[]{1,3,20,5,7,11,2,0};
            default:return new[]{0};
        }
    }
    public static int Alternate(Hardware h,int chosen){
        Util.Require(chosen!=0&&Layouts(h).Contains(chosen),"声卡未匹配，跳过备用布局。");
        return Codec(h)=="1220"?(chosen==69?3:69):(chosen==3?1:3);
    }
    public static string Meaning(Hardware h,int layout){
        bool alc=Codec(h)=="1220";
        switch(layout){
            case 0:return "关闭板载音频扩展";
            case 3:return alc?"3  ·  后置三孔，保留输入":"3  ·  S1220A 三孔备选";
            case 1:return "1  ·  五至六孔，旧版首选";
            case 2:return "2  ·  三孔改多声道输出，可能无后置输入";
            case 69:return "69  ·  AMD B450 / B550 切换备选";
            case 20:return alc?"20  ·  技嘉 B550 Vision D 备选":"20  ·  S1220A 立体声备选";
            default:return layout.ToString(CultureInfo.InvariantCulture)+"  ·  其他音频布线";
        }
    }
    public static bool CanBt(Hardware h){
        return h.Exact&&h.Wifi&&h.Bt&&h.Devices.Where(x=>x.StartsWith("USB ")&&Hardware.IsRadio(x.Substring(4)))
          .Select(x=>x.Split(' ')[1]).Distinct().Count()==1&&h.Ports.Count(p=>Hardware.IsRadio(p.Device))<=1;
    }
    public static bool CanMap(Hardware h,PortSurvey survey){
        return h.Exact&&!h.BluetoothAmbiguous&&h.RadioDevices<=1&&survey!=null&&survey.Conflict==0&&survey.Ready&&(!h.Bt||survey.Radio==1);
    }
    public static BoardFit Auto(Hardware h,PortSurvey survey){
        return new BoardFit{AudioId=Layouts(h)[0],Bt=CanBt(h)&&(survey==null||survey.Conflict==0),Wifi=h.Wifi&&h.Exact,InternalLan=h.BuiltInPath.Length!=0,Rebar=h.GpuOK&&h.WideWindow,
            Map=CanMap(h,survey)&&survey.Radio==1&&survey.Confirmed==1&&survey.Ignored==0};
    }
    public void Check(Hardware h,PortSurvey survey){
        Util.Require(h.Exact&&h.GpuOK&&h.CpuOK,"主机与本次适配目标不符。");
        Util.Require(Layouts(h).Contains(AudioId),"声卡、布局与本次设备不符。");
        Util.Require(!Bt||(CanBt(h)&&(survey==null||survey.Conflict==0)),"没有唯一匹配的板载蓝牙候选。请复核 USB 设备。");
        Util.Require(!InternalLan||h.BuiltInPath.Length!=0,"没有唯一匹配的技嘉板载有线网卡位置。");
        Util.Require(!Wifi||h.Wifi,"无线芯片未匹配。");
        Util.Require(!Map||CanMap(h,survey),"所需 USB 映射不可用，检查内部端口和控制器。");
        Util.Require(!Map||!Bt||survey.Radio==1,"采用端口映射时需保留唯一的内置蓝牙端口。");
    }
    internal DriverPlan Bind(Hardware h,PortSurvey survey){
        Check(h,survey);
        string hash=null;
        if(Map){
            var portSet=new Hardware{Controllers=h.Controllers.ToList(),Ports=survey.Proposed.ToList()};
            var raw=Pl.Export(PortMap.Render(portSet));PortMap.Check(raw);
            hash=Util.Sha(raw);
        }
        return new DriverPlan(h,InternalLan?h.BuiltInPath:"",hash,AudioId,AudioId==0?0:Alternate(h,AudioId),
            Bt,Wifi,Rebar,Debug,VirtualMap);
    }
    static string Bit(bool b){return b?"1":"0";}
    public string Encode(Hardware h,PortSurvey survey){
        Check(h,survey);
        var ids=h.Devices.Where(x=>x.StartsWith("PCI 10EC:")||x.StartsWith("HDA 10EC:")||
            (x.StartsWith("USB ")&&Hardware.IsRadio(x.Substring(4)))).OrderBy(x=>x,StringComparer.Ordinal);
        string fingerprint=Util.Sha(Util.Utf8.GetBytes(h.Board+"\n"+h.Revision+"\n"+h.Cpu+"\n"+h.Cards[0].Id+"\n"+
            String.Join("\n",ids)+"\n"+Bit(h.WifiAmbiguous)+Bit(h.BluetoothAmbiguous)+"\n"+(Map?survey.Fingerprint():"no-map")+"\n"+(InternalLan?h.BuiltInPath:"no-lan-tag")));
        return "B17/"+AudioId.ToString(CultureInfo.InvariantCulture)+"/"+Bit(Bt)+Bit(Wifi)+Bit(Map)+Bit(VirtualMap)+Bit(Debug)+Bit(Rebar)+Bit(InternalLan)+"/"+fingerprint;
    }
    public static BoardFit Decode(string input,Hardware h,PortSurvey survey){
        var m=Regex.Match(input??"",@"\AB17/([0-9]{1,2})/([01]{7})/([a-f0-9]{64})\z");
        Util.Require(m.Success,"硬件选项格式不符合本版要求。");
        var q=m.Groups[2].Value;
        var v=new BoardFit{AudioId=Int32.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture),Bt=q[0]=='1',Wifi=q[1]=='1',
            Map=q[2]=='1',VirtualMap=q[3]=='1',Debug=q[4]=='1',Rebar=q[5]=='1',InternalLan=q[6]=='1',Stamp=input};
        Util.Require(v.Encode(h,survey)==input,"硬件、板载无线或 USB 端口发生变化。请保持原始连接再复查。");
        return v;
    }
    public static BoardFit Load(string kit,Hardware h,PortSurvey survey){
        Util.CheckDir(kit);string path=Path.Combine(kit,Settings);Util.NoLink(path);
        string v16=Path.Combine(kit,"Board-16.txt");Util.NoLink(v16);
        Util.Require(!File.Exists(v16)&&!Directory.Exists(v16),"检测到 1.6.0 未完成的任务。请用原版启动器继续。");
        string v15=Path.Combine(kit,"Board-15.txt");Util.NoLink(v15);
        Util.Require(!File.Exists(v15)&&!Directory.Exists(v15),"检测到 1.5.0 未完成的任务。请继续用原版启动器。");
        string v14=Path.Combine(kit,"Board-14.txt");Util.NoLink(v14);
        Util.Require(!File.Exists(v14)&&!Directory.Exists(v14),"检测到 1.4.0 未完成的任务。请继续用原版启动器。");
        string earlier=Path.Combine(kit,"Board-13.txt");Util.NoLink(earlier);
        Util.Require(!File.Exists(earlier)&&!Directory.Exists(earlier),"检测到 1.3.0 未完成的任务。请用原版启动器继续，不要混用介质。");
        Util.Require(!Directory.Exists(path),"硬件设置的位置被占用，未修改。");
        if(!File.Exists(path))return Auto(h,survey);
        using(var f=Util.Read(path)){
            Util.Require(f.Length>0&&f.Length<128,"硬件设置大小异常。");
            string raw=Util.Utf8.GetString(Util.Bytes(f,(int)f.Length));
            var v=Decode(raw,h,survey);v.Locked=true;return v;
        }
    }
    internal static string Summary(BoardFit cfg,Hardware h){
        return (cfg.AudioId>0?"音频 "+cfg.AudioId+" / 备选 "+Alternate(h,cfg.AudioId):"不注入音频")+"    "+(cfg.Map?"实测 USB":"系统枚举")+
          (cfg.InternalLan?"    内置有线":"")+(cfg.Bt?"    蓝牙":"")+(cfg.Wifi?"    无线":"")+(cfg.VirtualMap?"    虚拟映射":"")+(cfg.Debug?"    显卡日志":"")+(cfg.Rebar?"    ReBAR":"");
    }
 }
}
