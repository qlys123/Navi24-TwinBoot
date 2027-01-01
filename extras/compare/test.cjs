// SPDX-License-Identifier: BSD-3-Clause
// No browser, devices, credentials, private files or network required.
"use strict";
const fs=require("node:fs"),path=require("node:path"),vm=require("node:vm"),strict=require("node:assert/strict");
const api=vm.runInNewContext(fs.readFileSync(path.join(__dirname,"summary.js"),"utf8")+"\nflow",Object.create(null),{timeout:2000});
const gpu=[
"Metal    本次单卡显示关联和 8 轮计算通过。仍须核实 6500 XT 实卡、冷启动和桌面稳定性。",
"绘制     4 帧离屏绘制和 921600 个像素回读通过。仍须目视检查屏幕、实际应用及唤醒。",
"显存传输    双队列 6 轮、48 MiB 回读和边界检查通过。该项不区分底层复制引擎。",
"屏幕呈现    8 帧屏幕呈现时间及像素回读通过。需目视确认 8 根色条，另测冷启动及睡眠唤醒。"
];
const fixture=rows=>[
"双盘引导助手    本次验收摘要","",
"存储    未发现 NVMe 控制器或型号记录。仍须核对磁盘，不能据此认定物理隔离。",
"显卡    观察到实验驱动服务。显示和实际计算结果见下。",
"驱动阶段    库 就绪    图形 就绪    显示 就绪    机型策略 无需变更",
"驱动报告 743F 三个组件就绪。仍需实际显示与 Metal 运算，Navi 24 视频引擎不在当前驱动支持范围。",
...rows,
"H.264    未证实硬解    /    已验证样本软解",
"HEVC     未证实硬解    /    未证实软解",
"有线     有接口，链路未激活。检查网线和交换机端口。",
"无线     N24Air 认证通过。接口活动。请用助手测试地址和无线通路。",
"天线策略    蓝牙状态持续为零，保留共享天线。",
"N24BT    固件加载器已回读确认。请另测配对、音频和唤醒。",
"蓝牙连接    系统报告当前连接 2 个设备。",
"蓝牙     匹配 USB ID，系统报告蓝牙已开启。请实测配对和唤醒，低功耗键鼠异常可试 K 或 H，闲置后断开可试 J。",
"音频     检测到音频引擎。请分开实测耳机、麦克风和显示器音频。",
"","本摘要只解释这次本地记录。语言、权限或中途退出均可能造成信息不全。",
"请用 Checklist.txt 记录启动、安装、实际播放、USB、音频和唤醒，保留 Result.txt。"
].join("\n");
const positive=fixture(gpu);
const summary=api.parse(positive);
strict.deepEqual({...summary},{metal:6,driver:0,air:4,bt:3,power:2,disk:0,h264:1,hevc:0,share:3,firmware:0,tx:0,handoff:0});
strict.deepEqual(api.parse("\ufeff"+positive.replaceAll("\n","\r\n")),summary);
strict.equal(api.parse(positive.replace("固件加载器已回读确认。请另测配对、音频和唤醒。","控制器原已运行，两次版本和缓冲区检查通过，未重传固件。")).bt,4);
strict.equal(api.parse(positive.replace("接口活动。","接口尚未确认活动，核对服务与 DHCP。")).air,3);
strict.equal(api.parse(positive.replace("存储 ","存储警告 ")).disk,1);
strict.equal(api.parse(fixture(["Metal    本次未运行计算。保存工作后可执行完整体检。"])).metal,0);
let refused=0;
function incomplete(s){
 let v=null;
 try{v=api.parse(s)}catch{}
 strict.ok(!v||v.metal!==6);
 refused++;
}
function permutations(xs){return xs.length?xs.flatMap((x,i)=>permutations(xs.filter((_,k)=>k!==i)).map(y=>[x,...y])):[[]]}
for(const p of permutations(gpu))if(fixture(p)!==positive)incomplete(fixture(p));
strict.equal(refused,23);
for(let i=0;i<4;i++){
 incomplete(fixture(gpu.filter((_,k)=>k!==i)));
 incomplete(fixture(gpu.concat(gpu[i])));
 for(let j=0;j<gpu[i].length;j++){
   if(/\s/.test(gpu[i][j]))continue;
   const t=gpu.slice();t[i]=t[i].slice(0,j)+"?"+t[i].slice(j+1);
   incomplete(fixture(t));
 }
}
for(const malformed of ["",positive.slice(1),positive.slice(0,-1),positive+"\nother",positive+"\n"+positive,positive.replace("Metal","Met\u0000al"),"x".repeat(50000)]){
 strict.throws(()=>api.parse(malformed));
}
const controls=api.empty();
const current=(n,tx,hand)=>positive.replace("显卡    ",[
 "驱动回读    24H350 三个组件共 48 处写入回读一致。请继续核对实际输出。",
 "固件交接    已按系统请求复制 "+n+"/4 份显卡固件。"+(n===4?"还需通过下方 Metal 测试。":"请稍后复测，启动阶段可能还没有发出全部请求。"),
 "N24Radeon    驱动确认单张目标卡，仍需运行 Metal。","显卡    "].join("\n"))
 .replace("天线策略    ","无线提交    直发 "+(tx&1?"4294967350":"0")+" 帧，拼接 "+(tx&2?"251":"0")+" 帧。累计值仅代表驱动提交，按 W 测实际通路。\n天线策略    ")
 .replace("蓝牙连接    ","蓝牙交接    "+["已回读控制器就绪标记。仍需测试实际配对。","控制器就绪标记未确认。请完全断电后重试。","记录缺失或冲突，请复查启动入口。"][hand]+"\n蓝牙连接    ");
for(let n=0;n<5;n++)for(let tx=0;tx<4;tx++)for(let h=0;h<3;h++){
 const r=api.parse(current(n,tx,h));
 strict.equal(r.metal,6);strict.equal(r.driver,2);strict.equal(r.firmware,n+1);
 strict.equal(r.tx,tx+1);strict.equal(r.handoff,h+1);
 strict.ok(!JSON.stringify(r).includes("4294967350"));
}
const now=current(4,3,0);
for(const bad of ["4/4","4294967350","已回读控制器就绪标记","48 处","无线提交","蓝牙交接","固件交接"]){
 strict.throws(()=>api.parse(now.replace(bad,"PRIVATE")));
}
strict.equal(api.parse(now.replace("固件加载器已回读确认。请另测配对、音频和唤醒。","控制器原已运行，版本、缓冲区和双模能力检查通过，未重传固件。")).bt,4);
strict.equal(api.parse(now.replace(gpu.join("\n"),"Metal    本次未运行计算。")).metal,0);
const exercise=()=>{
 const body=api.pack(controls);
 strict.equal(api.pack(api.unpack(body)),body);
 strict.ok(!body.includes("本次单卡")&&!body.includes("Summary.txt")&&!body.includes("N24Air"));
};
for(const row of controls){
 row.report=summary;
 for(const state of [0,1,2]){row.manual.fill(state);exercise()}
}
const prior=JSON.parse(api.pack(controls));prior.format="N24-Compare-1.8.0";
for(const [,r] of prior.rows){delete r.firmware;delete r.handoff;delete r.tx}
strict.equal(api.pack(api.unpack(JSON.stringify(prior))),api.pack(controls));
prior.rows[0][1].handoff=1;strict.throws(()=>api.unpack(JSON.stringify(prior)));
for(const update of [
 j=>j.rows[0][1].tx=5,j=>j.rows[0][1].handoff=4,j=>j.rows[0][1].firmware=5,
 j=>j.format="other",j=>j.rows.pop(),j=>j.rows[0][0]="Z",j=>j.rows[0][1].metal=7,
 j=>j.rows[0][1].air=-1,j=>j.rows[0][1].bt="4",j=>j.rows[1][2].push(1),
 j=>j.rows[0][1].privateValue=42,j=>j.rows[1][2][0]=3,j=>j.rows.reverse()
]){
 const j=JSON.parse(api.pack(controls));update(j);strict.throws(()=>api.unpack(JSON.stringify(j)));
}
console.log("PASS",refused,"non-complete or reordered graphics cases, 11 entries, 60 driver states, 1.8 migration and 1.9 progress schema, synthetic data only");
