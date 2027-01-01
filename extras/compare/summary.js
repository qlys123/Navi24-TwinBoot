/* SPDX-License-Identifier: BSD-3-Clause
 * Navi24 v1.9.0, a local worksheet for a human observer.
 * Read only fixed, public labels. Never display imported text or file names.
 */
"use strict";
const flow = (() => {
const topics={
 screen:"单屏直连，正常进入桌面", bars:"窗口可见，8 根色条逐根亮起", motion:"实际应用绘制和切换分辨率正常",
 address:"获得地址，助手的无线通路测试成功", web:"断开网线和其他上网通路后仍能浏览", file:"无线传输大文件不中断",
 pair:"成功配对并能在重启后重新连接", sound:"蓝牙耳机连续播放正常", input:"蓝牙键鼠能正常输入",
 wake:"睡眠唤醒后本项功能仍可用", mix:"无线传输时耳机和键鼠也稳定", usb:"有线键鼠和前后 USB 可用",
 board:"有线、板载音频和麦克风可用"
};
const gpu=["screen","bars","motion"], wlan=["address","web","file"], bluetooth=["pair","sound","input"];
const list=[
 ["X","显卡","N24Radeon","RX 6500 XT 显卡","单屏直连，先做快速体检。保存工作后选完整体检 3，保持小窗口可见。把结果与同一接口的 B 对照。",gpu],
 ["I","无线","N24Air","板载无线","用基础显示减少干扰。接好天线，打开 N24Air 无线助手 1.9，先检查网口，再扫描、连接、测试无线通路。",wlan],
 ["J0","蓝牙冷启","断电后开机","蓝牙 · 冷启动","正常关机并彻底断电后用 J 启动。先确认内部 USB 和控制器，再配对。准备有线键鼠备用。",bluetooth],
 ["J1","蓝牙热启","从 Windows 重启","蓝牙 · 热重启","从 Windows 选择重新启动，再选 J。分别比较两次控制器状态。控制器已有可用固件时可能直接复用。",bluetooth],
 ["U","三项合测","显卡、无线、蓝牙","三项同时使用","各单项稳定后才选 U。分别用 2.4 和 5 GHz 传文件，同时听蓝牙音频并操作键鼠。先留好单项结果。",[...gpu,...wlan,...bluetooth,"mix"]],
 ["B","默认引导","上游显卡驱动","首次引导对照","安装先用网线、有线键鼠和单屏。B 使用上游实验显卡驱动。没有画面时改用 A，先核实基础显示。",gpu],
 ["A","基础显示","黑屏时回退","基础显示与键鼠","先确认显示和输入，A 仅作基础显示对照。没有 Metal 结果符合预期，不能由此断定显卡已损坏。",["screen","usb"]],
 ["O","无线对照","上游显卡 + 无线","无线与上游显示驱动","I 能联网后再用 O。比较单屏、同一网络和同一距离下的结果。",["screen",...wlan]],
 ["Q","无线兼容","关闭 AX 协商","无线兼容模式","连接不稳定时与 I、O 对照，先用自有 2.4 或 5 GHz WPA2 个人网络。",wlan],
 ["R","蓝牙对照","上游蓝牙驱动","蓝牙上游对照","与 J 对比控制器、配对和唤醒，保持主板端口与外设一致。",bluetooth],
 ["Z","综合试验","加测主板设备","扩展设备合测","U 稳定后再尝试 Z。单独核对有线网卡、声卡和 USB。出现异常先回 U 或最近稳定配置。",[...gpu,...wlan,...bluetooth,"mix","board","usb"]]
].map(([id,title,sub,name,help,checks])=>({id,key:id[0],title,sub,name,help,checks:[...checks,"wake"]}));
const bad=()=>{throw Error("invalid data")};
const need=x=>{if(!x)bad()};
const decode=v=>{
 if(v==="已验证合成样本硬解 / 已验证样本软解")return 3;
 if(v==="已验证合成样本硬解 / 未证实软解")return 2;
 if(v==="未证实硬解 / 已验证样本软解")return 1;
 let loop=/^硬解 (\d{1,2})\/60 (通过|未通过) \/ 软解 (\d{1,2})\/60 (通过|未通过)$/.exec(v);
 if(!loop)return 0;
 need(+loop[1]<=60&&+loop[3]<=60 && (+loop[1]===60)===(loop[2]==="通过") && (+loop[3]===60)===(loop[4]==="通过"));
 return (loop[2]==="通过"?2:0)+(loop[4]==="通过"?1:0);
};
const limits={metal:6,driver:3,air:10,bt:6,power:2,disk:1,h264:3,hevc:3,share:4,firmware:6,tx:4,handoff:3};
function readings(v){
 need(v && typeof v==="object"&&!Array.isArray(v)&&Object.keys(v).length===Object.keys(limits).length);
 const clean={};
 for(const [k,n] of Object.entries(limits)){
  need(Object.prototype.hasOwnProperty.call(v,k)&&Number.isInteger(v[k])&&v[k]>=0&&v[k]<=n);
  clean[k]=v[k];
 }
 need(!(clean.driver===3&&clean.metal>=3));
 need(!(clean.metal===2&&(clean.h264||clean.hevc)&&clean.driver!==3));
 need(!(clean.power&&clean.bt===0));
 need(!clean.share||(clean.air!==0&&clean.air!==7&&clean.air!==10));
 need(!clean.handoff||[3,4].includes(clean.bt));
 need(!clean.tx||![0,7,10].includes(clean.air));
 need(!clean.firmware||(clean.firmware===6?[1,2].includes(clean.driver):clean.driver===2));
 return clean;
}
function parse(input){
 need(typeof input==="string"&&input.length<16000&&!/[\u0000-\u0008\u000b\u000c\u000e-\u001f\u007f\u202a-\u202e\u2066-\u2069\ufffd]/.test(input));
 let lines=input.replace(/^\ufeff/,"").trim().split(/\r?\n/).map(x=>x.trim()).filter(Boolean);
 need(lines.length>=11&&lines.length<=42&&lines.every(x=>x.length<330));
 need(lines.shift().replace(/ +/g," ")==="双盘引导助手 本次验收摘要");
 need(lines.pop()==="请用 Checklist.txt 记录启动、安装、实际播放、USB、音频和唤醒，保留 Result.txt。");
 need(lines.pop()==="本摘要只解释这次本地记录。语言、权限或中途退出均可能造成信息不全。");
 const fields=new Map, collapse=s=>s.replace(/[ \t]+/g," ");
 const notes=[
  "驱动报告 743F 三个组件就绪。仍需实际显示与 Metal 运算，Navi 24 视频引擎不在当前驱动支持范围。",
  "未确认三个组件同时就绪。可在桌面稳定后再测，黑屏请先试 A 或 S。",
  "轮数为连续通过的独立解码会话数。使用同一 720p 合成样本，不能代表连播、吞吐量或编解码器全部规格。"
 ];
 const labels="存储 存储警告 驱动回读 固件交接 N24Radeon 显卡 显卡警告 驱动阶段 Metal 绘制 显存传输 屏幕呈现 H.264 HEVC 网卡警告 网卡扩展 音频分支 传感器 有线 无线 无线警告 无线提交 天线策略 搜索状态 无线提示 N24BT 蓝牙警告 蓝牙交接 蓝牙连接 手机USB 蓝牙 音频".split(" ");
 let pos=-1,info=-1,loop=false;
 for(const line of lines){
  const tag=notes.indexOf(line);
  if(tag===0||tag===1){need(info===-1&&labels[pos]==="驱动阶段");info=tag;continue}
  if(tag===2){need(!loop&&labels[pos]==="HEVC");loop=true;continue}
  const m=/^(\S+)[ \t]{2,}(.+)$/.exec(line);
  need(m&&labels.includes(m[1])&&(!fields.has(m[1])||m[1]==="传感器"));
  const p=labels.indexOf(m[1]);
  need(p>=pos);pos=p;
  fields.set(m[1],collapse(m[2]));
 }
 const r=k=>fields.get(k)||"";
 for(const k of ["Metal","H.264","HEVC","有线","蓝牙","音频"])need(r(k));
 for(const k of ["存储","显卡","无线"])need(!!r(k)!==!!r(k+"警告"));
 need(!(r("蓝牙警告")&&r("N24BT")));
 need(!!r("驱动阶段")===(info!==-1)&&(!r("驱动回读")||r("N24Radeon")));
 need(!r("存储")||r("存储")==="未发现 NVMe 控制器或型号记录。仍须核对磁盘，不能据此认定物理隔离。");
 need(!r("蓝牙连接")||r("蓝牙").startsWith("匹配 USB ID，系统报告蓝牙已开启。"));
 let driver=r("显卡警告")?3:0;
 if(!driver && (r("驱动回读")||r("N24Radeon"))){
  driver=/^24H350 三个组件共 [1-9]\d{0,3} 处写入回读一致。请继续核对实际输出。$/.test(r("驱动回读"))&&r("N24Radeon")==="驱动确认单张目标卡，仍需运行 Metal。"&&info===0&&r("驱动阶段").startsWith("库 就绪 图形 就绪 显示 就绪 ")&&r("显卡").startsWith("观察到实验驱动服务。")?2:1;
 }
 // 0 skipped, 1 inconclusive, 2 conflicting/virtual, 3..6 ordered evidence.
 let metal=/^本次未运行计算。/.test(r("Metal"))?0:1;
 if(r("Metal").includes("虚拟化迹象")||driver===3)metal=2;
 const proof=[
  ["Metal","本次单卡显示关联和 8 轮计算通过。仍须核实 6500 XT 实卡、冷启动和桌面稳定性。"],
  ["绘制","4 帧离屏绘制和 921600 个像素回读通过。仍须目视检查屏幕、实际应用及唤醒。"],
  ["显存传输","双队列 6 轮、48 MiB 回读和边界检查通过。该项不区分底层复制引擎。"],
  ["屏幕呈现","8 帧屏幕呈现时间及像素回读通过。需目视确认 8 根色条，另测冷启动及睡眠唤醒。"]
 ];
 for(const [i,[key,t]] of proof.entries()){
  if(r(key)===t){
    need(metal!==(2)&&(!i||metal===i+2));
    metal=i+3;
  }
 }
 need((!r("显存传输")||metal>=4)&&(!r("屏幕呈现")||metal>=5));
 let air=0,share=0;
 const wifi=r("无线");
 if(r("无线警告"))air=7;
 else if(wifi.startsWith("N24Air ")){
   const auth=wifi.startsWith("N24Air 认证通过。");
   air=auth?(wifi==="N24Air 认证通过。接口活动。请用助手测试地址和无线通路。"?4:3):
     wifi.startsWith("N24Air 连接超时。")?5:wifi.startsWith("N24Air 设备异常。")?6:
     wifi.includes("未找到唯一的 N24Air")?9:/^N24Air (查找网络|认证中|关联中|建立安全连接|恢复连接|选网中)。/.test(wifi)?2:1;
   if(r("搜索状态").startsWith("射频扫描启动或切换异常。"))air=8;
   let t=r("天线策略");
   share=!t?0:t.startsWith("蓝牙状态读取异常")?4:t.includes("持续为零")?3:t.startsWith("跟随硬件")?2:1;
 } else if(wifi.startsWith("观察到活动链路。"))air=10;
 let power=r("蓝牙").startsWith("匹配 USB ID，系统报告蓝牙已开启。")?1:0;
 if(power&&/^系统报告当前连接 [1-9]\d{0,2} 个设备。$/.test(r("蓝牙连接")))power=2;
 let bt=r("蓝牙").startsWith("匹配 USB ID，")?(power?2:1):0;
 if(r("蓝牙警告"))bt=6;
 else if(r("N24BT")){
    bt=bt&&r("N24BT")==="固件加载器已回读确认。请另测配对、音频和唤醒。"?3:
       bt&&["控制器原已运行，两次版本和缓冲区检查通过，未重传固件。","控制器原已运行，版本、缓冲区和双模能力检查通过，未重传固件。"].includes(r("N24BT"))?4:5;
 }
 // Keep the three observations separate from functional results. Discard
 // counts after classifying traffic. Never retain the original strings.
 let firmware=0,tx=0,handoff=0;
 if(r("固件交接")){
   if(r("固件交接")==="记录缺失或冲突，请核对当前引导版本。")firmware=6;
   else {
     const copy=/^已按系统请求复制 ([0-4])\/4 份显卡固件。(.+)$/.exec(r("固件交接"));
     need(copy&&r("驱动回读").startsWith("24H350 三个组件共 48 处")&&
         copy[2]===(copy[1]==="4"?"还需通过下方 Metal 测试。":"请稍后复测，启动阶段可能还没有发出全部请求。"));
     firmware=Number(copy[1])+1;
   }
 }
 if(r("无线提交")){
   const frames=/^直发 (0|[1-9][0-9]{0,18}) 帧，拼接 (0|[1-9][0-9]{0,18}) 帧。累计值仅代表驱动提交，按 W 测实际通路。$/.exec(r("无线提交"));
   need(frames&&wifi.startsWith("N24Air "));
   tx=1+(frames[1]!=="0"?1:0)+(frames[2]!=="0"?2:0);
 }
 if(r("蓝牙交接")){
   handoff=["已回读控制器就绪标记。仍需测试实际配对。","控制器就绪标记未确认。请完全断电后重试。","记录缺失或冲突，请复查启动入口。"].indexOf(r("蓝牙交接"))+1;
   need(handoff!==0);
 }
 return readings({metal,driver,air,bt,power,firmware,tx,handoff,disk:r("存储警告")?1:0,h264:decode(r("H.264")),hevc:decode(r("HEVC")),share});
}
const empty=()=>list.map(x=>({report:null,manual:x.checks.map(()=>0)}));
function pack(data){return JSON.stringify({format:"N24-Compare-1.9.0",rows:data.map((d,i)=>[list[i].id,d.report,d.manual])},null,2)}
function unpack(text){
 need(typeof text==="string"&&text.length<16000);
 const item=JSON.parse(text);
 const old=item&&item.format==="N24-Compare-1.8.0";
 need(item&&(old||item.format==="N24-Compare-1.9.0")&&Object.keys(item).length===2&&Array.isArray(item.rows)&&item.rows.length===list.length);
 return item.rows.map((row,i)=>{
    need(Array.isArray(row)&&row.length===3&&row[0]===list[i].id);
    const [_,v,m]=row;
    need(Array.isArray(m)&&m.length===list[i].checks.length&&m.every(n=>[0,1,2].includes(n)));
    if(old&&v!==null){
       need(v&&typeof v==="object"&&!Array.isArray(v)&&
            ["firmware","tx","handoff"].every(k=>!Object.prototype.hasOwnProperty.call(v,k)));
       return {report:readings({...v,firmware:0,tx:0,handoff:0}),manual:m.slice()};
    }
    return {report:v===null?null:readings(v),manual:m.slice()};
 });
}
return {topics,list,empty,parse,pack,unpack};
})();
