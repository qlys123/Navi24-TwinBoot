(() => {
const $=id=>document.getElementById(id), make=(tag,cls,value)=>{
 const e=document.createElement(tag);
 if(cls)e.className=cls;if(value!=null)e.textContent=value;return e;
};
const {list,topics,empty}=flow;
const stateLabel=["未测","通过","异常"];
const active=d=>d.report!==null||d.manual.some(Boolean);
const issue=d=>d.manual.includes(2)||!!(d.report&&(d.report.disk||d.report.driver===3||d.report.handoff>=2||d.report.air===7||d.report.bt===6));
const meterLabel=["显卡 · Metal","板载无线","蓝牙控制器"];
const hasGPU=x=>"XUZ".includes(x.key), hasAir=x=>"IOQUZ".includes(x.key), hasBT=x=>"JUZ".includes(x.key);
let data=empty(),slot=0,serial=0,dirty=false,action=null;
let origin="摘要";
const set=(id,s)=>{$(id).textContent=s};
function note(s="",fail=false){set("notice",s);$("notice").classList.toggle("bad",fail)}
function modified(){
 dirty=true;set("restoreTip","本轮记录已更改。关闭页面或重新启动前，请保存进度。")
}
function ask(title,detail,save){
 set("question",title);set("detail",detail);action=save;
 $("confirm").showModal();$("no").focus();
}
$("no").onclick=()=>{$("confirm").close();action=null};
$("confirm").oncancel=()=>{action=null};
$("yes").onclick=()=>{const go=action;action=null;$("confirm").close();if(go)go()};
const describe=(r)=>{
 if(!r)return meterLabel.map((_,i)=>["未导入",["计算、绘制、传输和呈现","认证和接口状态","固件与系统连接状态"][i],""]);
 const gpu=[
  ["未运行计算","本次摘要没有运行完整检查",""],
  ["未确认计算","复查设备、显示和计算报告","caution"],
  ["记录有冲突","虚拟化或显卡冲突，不能验收","caution"],
  ["1 / 4　计算","未确认离屏绘制","caution"],
  ["2 / 4　绘制","未确认显存回读","caution"],
  ["3 / 4　传输","未确认窗口呈现","caution"],
  ["4 / 4　呈现","四项读数齐全，仍需目视确认","signal"]
 ][r.metal].slice();
 if(r.driver===1)gpu[1]+="。驱动回读不全";
 if(r.driver===2)gpu[1]+="。三个组件已回读";
 if(r.firmware)gpu[1]+=r.firmware===6?"。固件记录不全":"。已复制 "+(r.firmware-1)+"/4 份固件";
 const air=[
  ["无有效读数","未确认 N24Air 连接",""],
  ["尚未连接","在无线助手 1.9 查看网口和状态",""],
  ["连接中","检查天线，等待认证完成",""],
  ["已认证","接口未确认活动，核对 DHCP","caution"],
  ["认证并活动","仍须核对获址和实际联网","signal"],
  ["认证超时","核对安全模式，尝试 Q 对照","caution"],
  ["设备异常","核实芯片与驱动，先留网线","caution"],
  ["驱动冲突","先只用 I 或 O","caution"],
  ["扫描异常","检查天线，关机断电后复测","caution"],
  ["未找到服务","先在无线助手点“检查网口”","caution"],
  ["其他接口活动","不能确认 N24Air",""]
 ][r.air].slice();
 if(r.share>=3)air[1]+=r.share===3?"。保留共享天线":"。天线状态异常";
 if(r.tx)air[1]+=["","。两项计数均为零","。已有直发帧","。已有拼接帧","。已有直发与拼接帧"][r.tx];
 const blue=[
  ["未确认 USB","核对内置 USB 端口和硬件 ID",""],
  ["仅见 USB","系统未报告蓝牙已开启",""],
  ["已开启","未确认 N24BT 固件回读",""],
  ["固件已回读","已完成装载和版本复核","signal"],
  ["已有固件可用","版本与缓冲区已复核","signal"],
  ["固件未确认","核对 J 冷启与热启记录","caution"],
  ["记录有冲突","核对驱动和 USB 控制器","caution"]
 ][r.bt].slice();
 if(r.handoff===1)blue[1]+="。就绪标记已回读";
 if(r.handoff>=2)blue=["交接待复查",r.handoff===2?"控制器未报告就绪标记":"交接记录缺失或冲突","caution"];
 if(r.power===2)blue[1]+="。系统报告有设备连接";
 else if(r.power===1)blue[1]+="。另测配对";
 else if([3,4].includes(r.bt))blue[1]+="。未确认开关";
 return [gpu,air,blue];
};
function cue(x,d){
 const r=d.report,lines=[],reports=Object.fromEntries(list.map((v,i)=>[v.id,data[i].report]));
 let warn=false;
 if(r){
  if(r.disk){lines.push("存储警告　先停下并核实系统盘是否可见，勿写入 PM9A1。");warn=true}
  if(r.handoff>=2){lines.push("先完全关机断电，再进入 J。对照冷启动和从 Windows 重启后的控制器状态。");warn=true}
  if(r.firmware&&r.firmware!==5)lines.push("确认桌面稳定后再做一次完整体检，区分固件请求未齐和实际 Metal 运行结果。");
  if(r.tx&&hasAir(x))lines.push("提交记录为本次启动的累计值，不能单凭帧数判断无线能够上网。用无线助手单独测试通路。");
  if(r.driver===3||r.metal===2){lines.push("显卡证据有冲突。保留记录，回 A 核对独显、扩展和单屏。");warn=true}
  if(hasGPU(x)&&r.driver!==2&&r.driver!==3)lines.push("本次未确认新版显卡驱动的三组件回读。核对首层字母、24H350 构建号和 X 的驱动状态。");
  if(hasGPU(x)||x.key==="B"){
    if(r.metal===0)lines.push("保存工作后，运行桌面体检 3 获取完整显卡记录。");
    if(r.metal===6)lines.push("呈现记录齐全。请目视核对色条、桌面滚动和唤醒，视频解码要另测。");
    if([1,3,4,5].includes(r.metal)){
     const failed=["","Metal","","Draw","Transfer","Present"][r.metal];
     lines.push("先查看 Before-"+failed+".txt 和 Result.txt。若黑屏，用 F12 返回 Windows，或切回 A。");warn=true;
    }
  }
  if(hasAir(x)){
   if(!r.air||r.air===10)lines.push("没有找到 N24Air 连接证据。确认实际网卡 ID，检查 I 入口与扩展状态。");
   else if(r.air===4)lines.push("先在无线助手测试通路，再断开网线、手机热点等其他通路，实测浏览和文件传输。");
   else if(r.air===9||r.air===3)lines.push("打开无线助手的“检查网口”。确认服务和 DHCP，保留现有手工网络设置。");
   else lines.push("先用 I 独立测试。靠近自有热点，用 WPA2 个人级 AES 复测，连接不稳可对照 Q。");
  }
  if(hasBT(x)){
   if([3,4].includes(r.bt))lines.push(r.power?"控制器有响应。请另测配对、键鼠、耳机和唤醒。":"固件回读已记录，但未确认系统蓝牙开关。请先看系统设置。");
   else lines.push("蓝牙先核对 USB ID 和内置口。J 冷开机与热重启分别测试，保留有线键鼠。");
  }
  if(x.key==="U"||x.key==="Z"){
    const lost=[];
    if(reports.X&&reports.X.metal===6&&r.metal>0&&r.metal<6)lost.push("显卡四项");
    if(reports.I&&reports.I.air===4&&r.air!==4)lost.push("无线认证和接口");
    if([reports.J0,reports.J1].some(v=>v&&[3,4].includes(v.bt))&&![3,4].includes(r.bt))lost.push("蓝牙固件");
    if(lost.length){warn=true;lines.push("与单项相比，这次缺少"+lost.join("、")+"的完整读数。请用相同方式再测。")}
  }
  if(x.key==="J"&&reports.J0&&reports.J1&&reports.J0.bt!==reports.J1.bt)lines.push("两次记录不同。冷启装载、热启复用可以是正常结果。请分别核对配对、声音及唤醒。");
 }
 const different=d.manual.some((v,j)=>{
    if(v!==2||!"UZ".includes(x.key))return false;
    const ref=list.map((v,i)=>[v,i]).filter(([v])=>["I","J0","J1","X"].includes(v.id));
    return ref.some(([v,i])=>data[i].manual[v.checks.indexOf(x.checks[j])]===1)
 });
 if(different){warn=true;lines.push("单测通过的项目在合测时出现了异常。先用相同外设、接口和网络复测单项，别急着保存默认引导。")}
 if(d.manual.includes(2)&&!different){warn=true;lines.push("有手动记录的异常。保留本轮结果，先回到最近稳定的启动项。")}
 return [lines,warn];
}
function drawReadings(){
 const d=data[slot],r=d.report;
 $("meters").replaceChildren();
 describe(r).forEach(([title,desc,level],i)=>{
   const box=make("div","meter "+level),head=make("div","headmeter");
   head.append(make("h4","",meterLabel[i]),make("span","dot"));box.append(head,make("strong","",title),make("p","",desc));
   $("meters").append(box);
 });
 set("importTitle",r?origin+"已载入":"导入本次体检摘要");
 set("importHelp",r?"可换一份摘要，手动记录会单独保留。":"选择或拖入一份 Summary.txt");
 set("open",r?"更换摘要":"选择摘要");
 renderHint();
}
function renderHint(){
 const [lines,warn]=cue(list[slot],data[slot]);
 $("advice").replaceChildren(...lines.map(s=>make("p","",s)));
 $("advice").classList.toggle("warn",warn);
}
function tally(d){
 let issue=d.manual.filter(v=>v===2).length,done=d.manual.filter(Boolean).length;
 return done+" / "+d.manual.length+" 已记"+(issue?"，"+issue+" 项异常":"");
}
const nav=list.map((x,i)=>{
 const b=make("button","choice"),t=make("span","",x.title);
 t.append(make("small","",x.sub));b.append(make("span","index",x.key),t,make("i"));
 b.onclick=()=>select(i,matchMedia("(max-width:920px)").matches);
 $(i<6?"choices":"others").append(b);return b;
});
function update(){
 $("reset").disabled=!active(data[slot]);
 const total=data.filter(active).length;
 $("save").disabled=$("text").disabled=$("clear").disabled=total===0;
 set("done","已记录 "+total+" 项");set("observed",tally(data[slot]));
 $("table").replaceChildren();
 list.forEach((x,i)=>{
    const d=data[i],n=nav[i];
    n.setAttribute("aria-current",i===slot?"true":"false");
    n.lastChild.className=issue(d)?"issue":active(d)?"written":"";
    n.setAttribute("aria-label",[x.key,x.title,x.sub,issue(d)?"有异常":active(d)?"已记录":"未记录"].join("，"));
    if(i>=6&&i!==slot&&!active(d))return;
    const tr=make("tr",i===slot?"current":""),left=make("td"),go=make("button","",x.key+"　"+x.title);
    go.onclick=()=>select(i,true);
    left.append(go);tr.append(left);
    for(const [title,_,level] of describe(d.report))tr.append(make("td",level,d.report?title:"—"));
    tr.append(make("td",d.manual.includes(2)?"caution":"",tally(d)));
    Array.from(tr.children).forEach((td,j)=>td.dataset.label=["入口","显卡检查","无线","蓝牙","手动记录"][j]);$("table").append(tr);
 });
}
function select(i,jump=false){
 slot=i;serial++;origin="本轮读数";const x=list[slot],d=data[slot];
 if(slot>=6)$("more").open=true;
 set("which","引导 "+x.key+"　/　"+x.sub);set("current",x.name);set("method",x.help);
 note();$("checks").replaceChildren();
 x.checks.forEach((check,k)=>{
    const line=make("div","row"),label=make("span","",topics[check]);
    const buttons=make("div","states");buttons.setAttribute("role","group");buttons.setAttribute("aria-label",topics[check]);
    stateLabel.forEach((s,j)=>{
      const action=make("button","",s);action.setAttribute("aria-pressed",String(d.manual[k]===j));
      action.onclick=()=>{
        if(d.manual[k]===j)return;
        serial++;d.manual[k]=j;modified();note();
        Array.from(buttons.children).forEach((b,n)=>b.setAttribute("aria-pressed",String(n===j)));
        update();renderHint();
      };
      buttons.append(action);
    });
    line.append(label,buttons);$("checks").append(line);
 });
 drawReadings();update();
 if(jump){$("current").focus({preventScroll:true});$("current").scrollIntoView({block:"start"})}
}
async function read(files,restore){
 const id=++serial,index=slot;
 try{
  if(files.length!==1)throw Error();
  const f=files[0];
  if(!f||!f.size||f.size>48000)throw Error();
  if(!restore&&(!/^(?:[A-Za-z0-9][A-Za-z0-9 _-]{0,31}[-_ ])?Summary(?: \([0-9]+\))?\.txt$/i.test(f.name)||/^Before[-_ ]/i.test(f.name)))throw Error();
  const buf=await f.arrayBuffer();
  if(id!==serial)return;
  const raw=new TextDecoder("utf-8",{fatal:true}).decode(buf);
  if(restore){
   const next=flow.unpack(raw);
   if(!next.some(active))throw Error();
   const place=()=>{data=next;dirty=false;select(next.findIndex(active),true);note("已载入本地进度。请按实际启动字母核对，进度文件仅为记录。");set("restoreTip","已载入进度。再次修改后请保存新文件。")};
   if(data.some(active))ask("替换这一轮记录？","载入进度会替换当前所有入口。需要保留时请先取消并保存。",place);
   else place();
  }else{
   const next=flow.parse(raw);
   const place=()=>{
    data[index].report=next;origin="体检摘要";drawReadings();update();modified();
    const dup=data.some((d,i)=>i!==index&&JSON.stringify(d.report)===JSON.stringify(next));
    note(dup?"另一入口的摘要读数相同，请核对此次字母和文件。":"已按选中的入口记录。摘要不包含本次启动字母，请按实物确认。",dup);
   };
   if(data[index].report)ask("替换本项摘要？","仅替换 "+list[index].key+" 的摘要读数。若测试条件已变，请同时复核手动观察。",place);
   else place();
  }
 }catch(_){
  if(id!==serial)return;
  note(restore?"未载入。请选用本工具保存的 1.8 或 1.9 JSON 进度文件，当前记录未变。":"未导入。请单独选择 1.8 或 1.9 的完整中文 Summary.txt，大小不超过 48 KB。原始结果、截图和不完整的摘要无法识别，当前记录未变。",true);
  $("notice").focus();
 }
}
function picker(button,input,restore){
 $(button).onclick=()=>$(input).click();
 $(input).onchange=()=>{const fs=Array.from($(input).files);$(input).value="";if(fs.length)void read(fs,restore)};
}
picker("open","file",false);picker("load","restore",true);
for(const name of ["dragover","drop"])window.addEventListener(name,e=>{e.preventDefault()});
$("drop").ondragover=e=>{e.preventDefault();$("drop").classList.add("over")};
$("drop").ondragleave=()=>$("drop").classList.remove("over");
$("drop").ondrop=e=>{e.preventDefault();$("drop").classList.remove("over");if(!$("confirm").open)void read(Array.from(e.dataTransfer.files),false)};
$("reset").onclick=()=>ask("清除这个入口？","仅清除 "+list[slot].key+" 的本次记录，硬盘上的原始报告不受影响。",()=>{
 data[slot]=empty()[slot];modified();select(slot);note("已清除本项记录。")
});
$("clear").onclick=()=>ask("清空本轮全部记录？","此操作会清空页面中的摘要和上机观察。已下载的文件不受影响。",()=>{
 data=empty();dirty=false;select(0,true);set("restoreTip","未保留任何读数。切换系统前可保存进度。");note("本轮已清空。")
});
const codec=["未证实或未测","样本软解","样本硬解","样本硬解及软解"];
function textReport(){
 const out=["NAVI 24    1.9.0    实机对照记录","入口及上机观察由用户选择。摘要读数来自本地文件，未做真实性认证。"];
 data.forEach((d,i)=>{
  if(!active(d))return;
  const x=list[i];out.push("",x.key+"    "+x.name);
  if(d.report){
   describe(d.report).forEach(([title,line],j)=>out.push(meterLabel[j]+"    "+title+"    "+line));
   out.push("样本解码    H.264 "+codec[d.report.h264]+"    HEVC "+codec[d.report.hevc]);
  }else out.push("本项未导入摘要");
  out.push("手动观察");
  d.manual.forEach((v,k)=>out.push("  "+stateLabel[v]+"    "+topics[x.checks[k]]));
  out.push(...cue(x,d)[0]);
 });
 return "\ufeff"+out.join("\r\n")+"\r\n";
}
function download(txt,save){
 try{
  const blob=new Blob([txt],{type:save?"application/json":"text/plain;charset=utf-8"});
  const url=URL.createObjectURL(blob);
  const a=make("a");
  a.href=url;a.download="Navi24-"+(save?"Progress":"Notes")+"-"+new Date().toISOString().replace(/[-:]/g,"").slice(0,15)+(save?".json":".txt");
  document.body.append(a);a.click();a.remove();
  setTimeout(()=>URL.revokeObjectURL(url),30000);
  if(save){dirty=false;set("restoreTip","已请求下载 JSON 进度。请确认文件已保存再离开。下次点“载入进度”继续。")}
  else set("restoreTip","已请求下载文字记录。请确认浏览器已保存。要在重启后继续，另点“保存进度”。")
 }catch(_){note("无法启动下载。请检查浏览器的下载权限，记录仍在本页。",true)}
}
$("save").onclick=()=>download(flow.pack(data),true);
$("text").onclick=()=>download(textReport(),false);
window.addEventListener("beforeunload",e=>{if(dirty){e.preventDefault();e.returnValue=""}});
select(0);
})();
