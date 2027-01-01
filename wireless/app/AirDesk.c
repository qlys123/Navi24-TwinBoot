/* SPDX-License-Identifier: GPL-2.0-or-later
 * Finder app for N24Air. Uses AppKit and the public Objective-C runtime.
 * See AirIO.h for the only IOKit and optional Keychain calls.
 */
#include "AirIO.h"
#include "AirPortSetup.h"
#include "AirWork.h"
typedef struct { double x,y,width,height; } Rect;
static R (*cls)(const char *);
static R (*sel)(const char *);
static R sendObj;
#define M0(t,o,m) ((t(*)(R,R))sendObj)((o),sel(m))
#define M1(t,o,m,t1,a) ((t(*)(R,R,t1))sendObj)((o),sel(m),(a))
#define O(o,m) M0(R,(o),m)
#define P(o,m,a) M1(R,(o),m,R,a)
#define SET(o,m,a) M1(void,(o),m,R,a)
#define FLAG(o,m,a) M1(void,(o),m,B,(a))
#define NUM(o,m,a) M1(void,(o),m,L,(a))
static R window,root,delegate,statusLabel,detailLabel,surveyLabel,messageLabel,ssid,pass,auth,remember;
static R connectButton,loadButton,leaveButton,deleteButton,routeButton;
static N24Join pending;
static unsigned waiting,deleteWindow;
static int lastState=-1;
static R portButton;
static PortTicket offered;
static unsigned offerTicks;
static R str(const char *t) { return P(cls("NSString"),"stringWithUTF8String:",(R)t); }
static void title(R o,const char *t) { SET(o,"setStringValue:",str(t)); }
static void caption(R o,const char *t) { SET(o,"setTitle:",str(t)); }
static void tell(const char *s) { title(messageLabel,s); }
static void focus(R field) { M1(B,window,"makeFirstResponder:",R,field); }
static R font(double size,int bold) {
    return M1(R,cls("NSFont"),bold?"boldSystemFontOfSize:":"systemFontOfSize:",double,size);
}
static R view(const char *type, double x, double y, double width, double height) {
    Rect b={x,y,width,height};
    R p=M1(R,O(cls(type),"alloc"),"initWithFrame:",Rect,b);
    SET(root,"addSubview:",p);
    return p;
}
static R label(const char *s,double x,double y,double w,double h,double size,int strong,int subdued) {
    R o=view("NSTextField",x,y,w,h);
    FLAG(o,"setBordered:",0); FLAG(o,"setEditable:",0);
    FLAG(o,"setSelectable:",0); FLAG(o,"setDrawsBackground:",0);
    FLAG(O(o,"cell"),"setWraps:",1);
    FLAG(O(o,"cell"),"setScrollable:",0);
    NUM(o,"setLineBreakMode:",0);
    SET(o,"setFont:",font(size,strong));
    SET(o,"setTextColor:",O(cls("NSColor"),subdued?"secondaryLabelColor":"labelColor"));
    title(o,s);
    return o;
}
static void line(double y) {
    R v=view("NSBox",32,y,544,1);
    NUM(v,"setBoxType:",2);
}
static R field(const char *type,const char *prompt,double y) {
    R p=view(type,136,y,436,29);
    SET(p,"setFont:",font(15,0));
    SET(p,"setPlaceholderString:",str(prompt));
    FLAG(O(p,"cell"),"setUsesSingleLineMode:",1);
    FLAG(O(p,"cell"),"setScrollable:",1);
    return p;
}
static R button(const char *s,double x,double y,double w,L tag) {
    R o=view("NSButton",x,y,w,34);
    NUM(o,"setBezelStyle:",1);
    SET(o,"setFont:",font(13,0)); caption(o,s);
    SET(o,"setTarget:",delegate); NUM(o,"setTag:",tag);
    SET(o,"setAction:",sel("press:"));
    return o;
}
static void settings(void) {
    R url=P(cls("NSURL"),"URLWithString:",str("x-apple.systempreferences:com.apple.Network-Settings.extension"));
    if(!url || !M1(B,O(cls("NSWorkspace"),"sharedWorkspace"),"openURL:",R,url))
        tell("请打开系统设置的“网络”，查看 N24Air 对应的以太网服务。");
}
static void clearPending(void) {
    n24_wipe(&pending,sizeof(pending)); waiting=0;
}
static R pick,refresh,location;
static unsigned awaitAccess,expiry;
static N24Choice available[N24_PICK_COUNT];
static unsigned choices;
static R popup(double x,double y,double w) {
    Rect b={x,y,w,30};
    R o=((R(*)(R,R,Rect,B))sendObj)(O(cls("NSPopUpButton"),"alloc"),
        sel("initWithFrame:pullsDown:"),b,0);
    SET(root,"addSubview:",o);
    return o;
}
static void resetMenu(void) {
    n24_wipe(available,sizeof(available));choices=expiry=0;
    M0(void,pick,"removeAllItems");
    SET(pick,"addItemWithTitle:",str("点刷新查找，或在下方手动填写"));
    NUM(pick,"selectItemAtIndex:",0);
    FLAG(pick,"setEnabled:",0);
}
static int accessState(void) {
    if(!location) return 0;
    return M0(int,location,"authorizationStatus");
}
static int canChoose(void) {
    int state=accessState();return state==3 || state==4;
}
static void activateList(const N24Nearby *page) {
    resetMenu();
    if(!canChoose() || !n24_list_valid(page)) {tell("结果已丢弃，可手动输入网络名称。");return;}
    for(unsigned i=0;i<page->count;++i) {
        const N24Choice *entry=&page->networks[i];
        char raw[33]={0},line[108]={0};
        memcpy(raw,entry->name,entry->len);
        if(!str(raw)) continue;
        const char *kind=entry->personal==3?"WPA2/3":entry->personal==N24_PERSONAL3?"WPA3":"WPA2";
        snprintf(line,sizeof(line),"%02u   %s    ·   %s",choices+1,raw,kind);
        R display=str(line);
        if(!display) continue;
        available[choices++]=*entry;
        SET(pick,"addItemWithTitle:",display);
    }
    if(!choices) {tell("暂未发现兼容的个人网络。可手填名称，或在靠近路由器后重试。");return;}
    expiry=90;
    SET(M1(R,pick,"itemAtIndex:",L,0),"setTitle:",str("按信号强度选择无线网络"));
    FLAG(pick,"setEnabled:",1);
    tell(page->more?"已按信号列出前 24 个兼容网络。找不到时可手动输入。":
         page->status==N24_CHOOSE_PARTIAL?"部分信道尚未检查完，可先选网络或稍后刷新。":
         "选择网络后请核对名称与安全模式，再输入密码。列表 90 秒后清空。");
}
static void useNetwork(void){
    long index=M0(L,pick,"indexOfSelectedItem");
    if (!canChoose() || !expiry || index<=0 || (unsigned long)index>choices) {resetMenu();return;}
    N24Choice item=available[index-1];
    char text[33]={0};memcpy(text,item.name,item.len);
    title(ssid,text);title(pass,"");NUM(auth,"selectItemAtIndex:",item.personal==N24_PERSONAL3?1:0);
    tell(item.personal==3?"该网络提供两种模式，默认 WPA2 个人级。也可以选择 WPA3。":
        "已填入网络名称和安全模式。请核对后输入密码。");
    n24_wipe(&item,sizeof(item));resetMenu();focus(pass);
}
static void askNearby(void){
    if(!location) {
        // Core Location permission only. Never request or observe coordinates.
        FRAMEWORK(CoreLocation);
        location=O(O(cls("CLLocationManager"),"alloc"),"init");
        if(!location) {tell("系统未提供定位授权服务。可手动输入名称。");return;}
        SET(location,"setDelegate:",delegate);
    }
    if(accessState()==0) {
        if(!awaitAccess) {awaitAccess=45;M0(void,location,"requestWhenInUseAuthorization");}
        tell("附近网络名称涉及位置隐私。允许后会刷新一次。手填名称无需许可。");return;
    }
    awaitAccess=0;
    if(!canChoose()) {resetMenu();tell("没有位置许可。可手填网络，或在系统设置的隐私与安全性中允许本助手使用定位服务。");return;}
    if(atomic_load(&progress)) return;
    Work w={0};w.task=BROWSE;
    resetMenu();
    tell(beginWork(&w)?"正在查找 WPA2 或 WPA3 个人网络，首次未发现时会多听一轮，最多约 13 秒。":"助手正忙，请稍后重试。");
}
static void locationChanged(R self,R action,R manager) {
    (void)self;(void)action;(void)manager;
    if (pick && !canChoose()) resetMenu();
}
static void cancelOffer(void) {
    offerTicks=0;
    n24_wipe(&offered,sizeof(offered));
    if(portButton) caption(portButton,"检查网口");
}
static void finishPort(int rc) {
    cancelOffer();
    switch(rc) {
    case PORT_MISSING:
        if(job.task==CHECK_PORT && job.ticket.count) {
            offered=job.ticket;offerTicks=21;
            caption(portButton,"创建服务");
            char info[330];
            snprintf(info,sizeof(info),"缺少 %s 的以太网服务。20 秒内点“创建服务”可添加 N24Air 并使用自动 DHCP。可能需要系统授权。现有服务保持原样。",offered.device.interfaceName);
            tell(info);
        } else tell("网口有变化，请重新检查。");
        break;
    case PORT_DONE:tell("已添加 N24Air 并回读自动 DHCP 配置。等待网卡就绪后刷新列表，再选择网络。");break;
    case PORT_SAVED:tell("新服务已保存，但未确认系统已应用。请在网络设置里核对 N24Air，不要重复添加。");break;
    case PORT_ACTIVE:tell("当前网口已启用自动 DHCP。若认证成功但仍无地址，请在网络设置中续租 DHCP，或切换手机热点测试。");break;
    case PORT_DISABLED:tell("现有服务已停用。请在网络设置里手动启用对应网口，再刷新列表。");break;
    case PORT_EXTERNAL:tell("其他网络位置可能已配置这个接口。请在网络设置中检查当前位置，现有配置保持原样。");break;
    case PORT_MANUAL:tell("已有服务未启用自动 DHCP，已保留原来的 IP 配置。请在网络设置中核对。");break;
    case PORT_DENIED:tell("未取得系统授权或网络设置正在使用。可关闭设置后重试，或在网络设置里手动添加。");break;
    case PORT_CONFLICT:tell("发现多个服务、重名或组合网口。已停止，请在网络设置里核对。");break;
    case PORT_CHANGED:tell("网卡、网络位置或配置有变化。请等待状态稳定后重新检查。");break;
    default:tell("无法确认网口配置。请在网络设置里手动核对以太网服务与 DHCP。");break;
    }
}
static void press(R self,R selector,R sender) {
    (void)self; (void)selector;
    long tag=M0(L,sender,"tag");
    if(tag!=CHECK_PORT) cancelOffer();
    if(tag==9) { settings(); return; }
    if(atomic_load(&progress)) return;
    if(tag==10) {askNearby();return;}
    if(tag==11) {useNetwork();return;}
    awaitAccess=0; resetMenu();
    Work w={0};
    w.task=(enum Request)tag;
    if(tag!=DELETE_SAVED) deleteWindow=0;
    switch(tag) {
    case CHECK_PORT:
        if(offerTicks) {
            w.task=CREATE_PORT;w.ticket=offered;cancelOffer();
            tell("正在重新核对接口，可能需要在 macOS 授权窗口确认…");
        } else {
            w.ticket.device=readAir();
            if(!portReady(&w.ticket.device)) { tell("请等待唯一的 N24Air 网卡就绪。");return; }
            tell("正在只读检查网络位置、服务与 DHCP…");
        }
        break;
    case JOIN_NEW: {
        const char *name=O(O(ssid,"stringValue"),"UTF8String");
        const char *key=O(O(pass,"stringValue"),"UTF8String");
        int valid=makeJoin(&w.req,name,key,M0(L,auth,"indexOfSelectedItem")==1);
        title(pass,"");
        if(!valid) {
            n24_wipe(&w,sizeof(w));
            tell("请输入 1–32 字节的网络名称和 8–63 字节的密码，均按 UTF-8 计算，不能含控制字符。");
            focus(pass); return;
        }
        w.remember=M0(L,remember,"state")==1;
        clearPending(); tell("正在提交给本机无线驱动…"); break;
    }
    case RECALL: clearPending(); title(pass,""); tell("正在读取 N24Air 自己保存的唯一网络…"); break;
    case LEAVE: clearPending(); title(pass,"");
        w.req.api=N24_API;w.req.command=N24_FORGET; tell("正在断开无线连接…"); break;
    case DELETE_SAVED:
        if(!deleteWindow) {
            deleteWindow=10;
            tell("再次点“删除已存网络”将从钥匙串移除 N24Air 这条记录，当前连接会保留。");
            return;
        }
        deleteWindow=0; clearPending(); tell("正在删除 N24Air 的钥匙串记录…"); break;
    case ROUTE: w.snapshot=readAir();
        if(!air_online(&w.snapshot)) { tell("请等待无线认证成功并取得地址。"); return; }
        tell("用系统 DNS 解析域名，再仅从无线接口连接 www.apple.com 的 443 端口。"); break;
    default:return;
    }
    if(!beginWork(&w)) tell("暂时无法开始操作，请稍后重试。");
    n24_wipe(&w,sizeof(w));
}
static void finishWork(const N24Readout *a) {
    if(atomic_load(&progress)!=2) return;
    int rc=job.result;
    switch(job.task) {
    case CHECK_PORT:
    case CREATE_PORT:finishPort(rc);break;
    case BROWSE:
        if(rc) {
            char note[192];
            snprintf(note,sizeof(note),"未取得网络列表（%08X）。请启用网卡并先断开当前无线，或手动输入名称。",(unsigned)rc);
            tell(note);
        } else activateList(&job.page);
        break;
    case JOIN_NEW:
    case RECALL:
        if(rc==-8) tell("没有可用的 N24Air 钥匙串记录，或系统未允许读取。请手动连接。");
        else if(rc==-3) tell("找不到匹配版本的 N24Air 驱动，请检查所选启动入口。");
        else if(rc) {
            char msg[240]; snprintf(msg,sizeof(msg),"驱动未接受请求（0x%08x）。请使用当前登录桌面并启用对应网络服务。",(unsigned)rc);
            tell(msg);
        } else {
            tell("请求已接收。请看上方认证与地址状态，首次连接最多等待约 45 秒。");
            if(job.remember) {pending=job.req;waiting=65;}
        }
        break;
    case LEAVE:tell(rc?"未能断开。请检查网卡服务状态。":"已断开并清除驱动中的网络资料，保留钥匙串中的可选记录。");break;
    case SAVE:tell(rc?"无线已经认证，但钥匙串未能保存。下次可手动连接。":"认证成功，已存入本机钥匙串。下次点“连接已存网络”。");break;
    case DELETE_SAVED:tell(rc==-25300?"钥匙串里没有 N24Air 记录。":rc?"系统未允许删除，记录可能仍在。":"已移除 N24Air 的钥匙串记录。"); break;
    case ROUTE:
        if(rc==1 || !air_current(a,&job.snapshot) ||
           (rc==0 && !(a->address&1)) || (rc==6 && !(a->address&2)))
            tell("测试时无线连接有变化，结果已作废。");
        else if(!rc) tell("无线通路通过。已从该无线接口通过 IPv4 连接 www.apple.com 的 443 端口。");
        else if(rc==6) tell("无线通路通过。已从该无线接口通过 IPv6 连接 www.apple.com 的 443 端口。");
        else if(rc==3) tell("系统未能解析测试域名，请检查 DNS 或更换网络后再试。");
        else if(rc==5) tell("域名结果与无线网口的地址类型不匹配。请检查 IPv4 或 IPv6 配置。");
        else if(rc==2) tell("无法绑定到该无线网卡，已停止测试。不会借用其他网卡。");
        else tell("无线已有地址，但未连通测试站点。请检查路由器、认证页面或网络限制。");
        break;
    }
    n24_wipe(&job,sizeof(job)); atomic_store(&progress,0);
}
static void update(R self,R action,R timer) {
    (void)self;(void)action;(void)timer;
    N24Readout a=readAir();
    finishWork(&a);
    if(awaitAccess) {
        if(!--awaitAccess) tell("未取得许可。仍可手动输入网络名称。");
        else if(accessState()!=0 && !atomic_load(&progress)) askNearby();
    }
    if(expiry && (!canChoose() || !--expiry)) resetMenu();
    if(waiting && !atomic_load(&progress)) {
        if(!a.service || a.session!=pending.session || a.state==N24_TIMEOUT || a.state==N24_FAULT ||
           a.state==N24_IDLE || a.state==N24_OFF || --waiting==0) clearPending();
        else if(a.state==N24_UP && a.api==N24_API) {
            Work work={0};work.task=SAVE;work.req=pending;
            if(!beginWork(&work)) tell("系统未能保存。下次请手动连接。");
            n24_wipe(&work,sizeof(work));clearPending();
        }
    }
    if(offerTicks && (!--offerTicks || a.owner!=offered.device.owner ||
       a.child!=offered.device.child || !portReady(&a))) {
        cancelOffer();tell("创建提示已关闭。如有需要，请重新检查网口。");
    }
    if(deleteWindow && --deleteWindow==0) tell("已取消删除。");
    title(statusLabel,air_label(&a));
    char text[330];
    if(!a.service) snprintf(text,sizeof(text),"请从 N24Air 启动入口进入系统。原生无线入口请在系统设置中连接 Wi-Fi。");
    else if(a.api!=N24_API) snprintf(text,sizeof(text),"请使用与 EFI 同一版本的桌面助手。");
    else if(a.state==N24_UP) {
        static const char *phy[]={"Wi-Fi","802.11","802.11n","802.11ac","802.11ax"};
        unsigned p=(a.radio>>8)&255, ch=a.radio&255;
        snprintf(text,sizeof(text),"%s   ·   %s   ·   信道 %u   ·   %s",a.interfaceName[0]?a.interfaceName:"等待接口",
            phy[p<5?p:0],ch,a.address==3?"IPv4 + IPv6":a.address==1?"IPv4":a.address==2?"IPv6":"检查 DHCP");
    } else if(a.state==N24_OFF || !a.interfaceName[0])
        snprintf(text,sizeof(text),"点“检查网口”查看服务和 DHCP。如已停用，请到网络设置启用。%s",a.interfaceName);
    else snprintf(text,sizeof(text),"Realtek RTL8922AE   ·   %s   ·   2.4 / 5 GHz   ·   以太网接口",a.interfaceName);
    title(detailLabel,text);
    if(a.service && a.api==N24_API && a.state==N24_UP && a.counted &&
       a.direct<1000000000000ULL && a.gather<1000000000000ULL)
        snprintf(text,sizeof(text),"%s   ·   累计提交帧  直发 %llu  /  拼接 %llu",air_share(a.share),a.direct,a.gather);
    else if(a.service && a.api==N24_API)
        snprintf(text,sizeof(text),"%s    ·    %s",air_survey(&a),air_share(a.share));
    else text[0]=0;
    title(surveyLabel,text);
    if(lastState!=(int)a.state && a.service) {
        if(a.state==N24_TIMEOUT && (a.survey&N24_SCAN_VISIT) && !(a.survey&N24_SCAN_RX))
            tell("未收到热点响应。请检查外接天线，用附近的 2.4 或 5 GHz 热点再试。仍无响应可试 Q 入口。");
        else if(a.state==N24_TIMEOUT) tell("核对名称、密码和安全模式。建议先试 5 GHz、WPA2 个人级 AES，或手机热点。");
        if(a.state==N24_FAULT) tell("请关机断电后再试，并检查设备 ID 与所选启动入口。");
        lastState=(int)a.state;
    }
    int freeNow=atomic_load(&progress)==0;
    int usable=freeNow && a.service && a.api==N24_API && a.state!=N24_OFF && a.state!=N24_SLEEP;
    int idle=usable && (a.state==N24_IDLE || a.state==N24_TIMEOUT || a.state==N24_FAULT);
    FLAG(portButton,"setEnabled:",freeNow && portReady(&a) && !waiting);
    FLAG(refresh,"setEnabled:",idle && !awaitAccess);
    FLAG(pick,"setEnabled:",idle && expiry && choices);
    FLAG(connectButton,"setEnabled:",usable);FLAG(loadButton,"setEnabled:",usable);
    FLAG(leaveButton,"setEnabled:",freeNow && a.service && a.api==N24_API);
    FLAG(deleteButton,"setEnabled:",freeNow);FLAG(routeButton,"setEnabled:",freeNow && air_online(&a));
}
static R menu(R bar,const char *titleText) {
    R m=P(O(cls("NSMenu"),"alloc"),"initWithTitle:",str(titleText));
    R item=O(O(cls("NSMenuItem"),"alloc"),"init");
    SET(bar,"addItem:",item); SET(item,"setSubmenu:",m);return m;
}
static void menuItem(R m,const char *labelText,const char *action,const char *key) {
    ((R(*)(R,R,R,R,R))sendObj)(m,sel("addItemWithTitle:action:keyEquivalent:"),str(labelText),sel(action),str(key));
}
static B onClose(R self,R action,R app) {
    (void)self; (void)action; (void)app;
    cancelOffer();awaitAccess=0;resetMenu();clearPending();title(pass,"");
    return 1;
}
static void makeWindow(void) {
    Rect b={0,0,608,590};
    window=((R(*)(R,R,Rect,UL,UL,B))sendObj)(O(cls("NSWindow"),"alloc"),
        sel("initWithContentRect:styleMask:backing:defer:"),b,7,2,0);
    FLAG(window,"setReleasedWhenClosed:",0); caption(window,"N24Air 无线助手");
    root=O(window,"contentView");
    label("N24Air    /    无线连接",32,540,253,24,14,1,1);
    portButton=button("检查网口",302,535,137,CHECK_PORT);
    button("网络设置…",443,535,140,9);
    statusLabel=label("",31,493,549,37,24,1,0);
    detailLabel=label("",32,461,546,27,13,0,1);
    surveyLabel=label("",32,433,546,24,13,0,1);
    line(450);
    label("可用网络",32,397,95,25,14,0,0);
    pick=popup(132,395,308);
    refresh=button("刷新列表",445,393,137,10);
    SET(pick,"setTarget:",delegate); SET(pick,"setAction:",sel("press:"));
    NUM(pick,"setTag:",11);resetMenu();
    label("网络名称",32,351,95,25,14,0,0);
    ssid=field("NSTextField","填写完整的 Wi-Fi 名称，区分大小写",351);
    label("安全模式",32,305,95,25,14,0,0);
    auth=popup(132,303,444);
    SET(auth,"addItemWithTitle:",str("WPA2 个人级  ·  AES"));
    SET(auth,"addItemWithTitle:",str("WPA3 个人级  ·  SAE（实验）"));
    NUM(auth,"selectItemAtIndex:",0);
    label("无线密码",32,261,95,25,14,0,0);
    pass=field("NSSecureTextField","密码长度 8–63 字节",260);
    remember=view("NSButton",133,220,442,28);
    NUM(remember,"setButtonType:",3); NUM(remember,"setState:",0);
    caption(remember,"认证后用钥匙串记住此网络，替换本助手的旧记录");
    SET(remember,"setFont:",font(13,0));
    connectButton=button("连接",127,171,106,JOIN_NEW);
    SET(connectButton,"setKeyEquivalent:",str("\r"));
    loadButton=button("连接已存网络",235,171,155,RECALL);
    leaveButton=button("断开",393,171,87,LEAVE);
    deleteButton=button("删除已存网络",25,102,149,DELETE_SAVED);
    routeButton=button("测试无线通路",431,102,153,ROUTE);
    label("测试目标为 www.apple.com 的 443 端口",180,105,249,23,11,0,1);
    line(149);
    messageLabel=label("点“刷新列表”查找网络，或手动填写完整名称。只有勾选记住网络并认证成功，才会写入钥匙串。",32,26,545,57,13,0,1);
    SET(ssid,"setNextKeyView:",auth); SET(auth,"setNextKeyView:",pass);
    SET(pass,"setNextKeyView:",remember); SET(remember,"setNextKeyView:",connectButton);
    M0(void,window,"center");
}
int main(void) {
    FRAMEWORK(AppKit); FRAMEWORK(IOKit); FRAMEWORK(Security); FRAMEWORK(CoreFoundation);
    FRAMEWORK(SystemConfiguration);
    cls=symbol("objc_getClass"); sel=symbol("sel_registerName");sendObj=symbol("objc_msgSend");
    API(R,objc_allocateClassPair,R,const char *,size_t);
    API(B,class_addMethod,R,R,R,const char *);
    API(void,objc_registerClassPair,R);
    R pool=O(O(cls("NSAutoreleasePool"),"alloc"),"init");
    R app=O(cls("NSApplication"),"sharedApplication");
    M1(B,app,"setActivationPolicy:",L,0);
    R type=objc_allocateClassPair(cls("NSObject"),"N24AirDelegate",0);
    if(!type || !class_addMethod(type,sel("press:"),(R)press,"v@:@") ||
       !class_addMethod(type,sel("locationManagerDidChangeAuthorization:"),(R)locationChanged,"v@:@") ||
       !class_addMethod(type,sel("tick:"),(R)update,"v@:@") ||
       !class_addMethod(type,sel("applicationShouldTerminateAfterLastWindowClosed:"),(R)onClose,"c@:@")) return 2;
    objc_registerClassPair(type);
    delegate=O(O(type,"alloc"),"init");SET(app,"setDelegate:",delegate);
    R bar=O(O(cls("NSMenu"),"alloc"),"init");
    R m=menu(bar,"N24Air");menuItem(m,"退出无线助手","terminate:","q");
    m=menu(bar,"编辑");menuItem(m,"剪切","cut:","x");menuItem(m,"复制","copy:","c");
    menuItem(m,"粘贴","paste:","v");menuItem(m,"全选","selectAll:","a");
    SET(app,"setMainMenu:",bar);
    makeWindow();
    update(NULL,NULL,NULL);
    ((R(*)(R,R,double,R,R,R,B))sendObj)(cls("NSTimer"),
        sel("scheduledTimerWithTimeInterval:target:selector:userInfo:repeats:"),1.0,delegate,sel("tick:"),NULL,1);
    SET(window,"makeKeyAndOrderFront:",NULL); focus(ssid);
    FLAG(app,"activateIgnoringOtherApps:",1);
    M0(void,app,"run");clearPending();M0(void,pool,"drain");
    return 0;
}
