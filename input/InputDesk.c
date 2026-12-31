/* SPDX-License-Identifier: BSD-3-Clause
 * Mac desktop control panel. Public AppKit, CoreFoundation, IOKit and
 * Quartz API. No command execution, login items or settings persistence.
 */
#include <dlfcn.h>
#include <stdint.h>
#include <string.h>
#include <stdlib.h>
#include <stdio.h>
#include <stdbool.h>
typedef void *R;
typedef signed char B;
typedef long L;
typedef unsigned long UL;
static R optional(const char *name){return dlsym(RTLD_DEFAULT,name);}
static R symbol(const char *name) {
    R address=dlsym(RTLD_DEFAULT,name);
    if(!address) exit(91);
    return address;
}
static void frame(const char *s) {
    if(!dlopen(s,RTLD_NOW|RTLD_GLOBAL)) exit(90);
}
#define FRAMEWORK(x) frame("/System/Library/Frameworks/" #x ".framework/" #x)
#define API(t,n,...) t (*n)(__VA_ARGS__)=(t (*)(__VA_ARGS__))symbol(#n)
#define CF(x) (*(R *)symbol(#x))

static void drop(R ref) {
    API(void,CFRelease,R);
    if(ref) CFRelease(ref);
}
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
static R window,root,delegate,keyInfo,mouseInfo,pick,mode,both,esc,apply,restore,refresh;
static R flip,side,invert,start,stop;
static R str(const char *t) { return P(cls("NSString"),"stringWithUTF8String:",(R)t); }
static void title(R o,const char *t) { SET(o,"setStringValue:",str(t)); }
static void caption(R o,const char *t) { SET(o,"setTitle:",str(t)); }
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
    R v=view("NSBox",32,y,590,1);
    NUM(v,"setBoxType:",2);
}
static R button(const char *s,double x,double y,double w,L tag) {
    R o=view("NSButton",x,y,w,34);
    NUM(o,"setBezelStyle:",1);
    SET(o,"setFont:",font(13,0)); caption(o,s);
    SET(o,"setTarget:",delegate); NUM(o,"setTag:",tag);
    SET(o,"setAction:",sel("press:"));
    return o;
}
static R menu(R bar,const char *titleText) {
    R m=P(O(cls("NSMenu"),"alloc"),"initWithTitle:",str(titleText));
    R item=O(O(cls("NSMenuItem"),"alloc"),"init");
    SET(bar,"addItem:",item); SET(item,"setSubmenu:",m);return m;
}
static void menuItem(R m,const char *labelText,const char *action,const char *key) {
    ((R(*)(R,R,R,R,R))sendObj)(m,sel("addItemWithTitle:action:keyEquivalent:"),str(labelText),sel(action),str(key));
}

#include "Keyboard.h"
#include "Mouse.h"
static bool checked(R item){return M0(L,item,"state")==1;}
static L optionIndex(void){return M0(L,pick,"indexOfSelectedItem")-1;}
static void buttons(void){
    bool active=session.owner!=0;
    L pos=optionIndex();
    FLAG(apply,"setEnabled:",!active&&pos>=0&&pos<(L)boardCount&&
        (M0(L,mode,"indexOfSelectedItem")>0||checked(esc)));
    FLAG(pick,"setEnabled:",!active&&boardCount>0);
    FLAG(restore,"setEnabled:",active);
    FLAG(refresh,"setEnabled:",!active);
    FLAG(mode,"setEnabled:",!active);
    FLAG(both,"setEnabled:",!active&&M0(L,mode,"indexOfSelectedItem")>0);
    FLAG(esc,"setEnabled:",!active);
    FLAG(flip,"setEnabled:",!tap);
    FLAG(side,"setEnabled:",!tap);
    FLAG(invert,"setEnabled:",!tap&&checked(side));
    FLAG(start,"setEnabled:",!tap&&(checked(side)||checked(flip)));
    FLAG(stop,"setEnabled:",!!tap);
}
static void scan(void){
    if(session.owner)return;
    M0(void,pick,"removeAllItems");
    if(!systemClient)initKeyboard();
    enumerate(0);
    SET(pick,"addItemWithTitle:",str(boardCount?"请选择一把键盘":"没有可选的外接键盘"));
    for(unsigned i=0;i<boardCount;i++){
        External *e=&boards[i];char buf[260];
        snprintf(buf,sizeof buf,"%u   ·   %s   ·   %s",i+1,
            e->transport==1?"USB":e->transport==2?"蓝牙":"低功耗蓝牙",e->product[0]?e->product:"键盘接口");
        SET(pick,"addItemWithTitle:",str(buf));
    }
    NUM(pick,"selectItemAtIndex:",boardCount==1?1:0);
    title(keyInfo,!systemClient?"系统 HID 接口不可用。可打开键盘设置，选择键盘快捷键中的修饰键。":
      !boardCount?"请直连 USB 键盘、插入接收器或先在蓝牙中配对，然后刷新。":
      boardCount==1?"常规 PC 键盘上，Win 对应 ⌘，Alt 对应 ⌥。应用前先选方案，默认保留右 Alt。":
      "发现多个键盘接口。请先选中一个，无法分辨时可拔下多余设备后刷新。");
    buttons();
}
static int undo(void){
    if(!session.owner)return REMOVED;
    int rc=updateMap(&session,&hid,session.owner,NULL);
    if(rc==REMOVED)title(keyInfo,"已恢复所选键盘的原始键位。");
    else if(rc==REPLACED)title(keyInfo,"系统里的映射已经变化，已保留外部设置。");
    else if(rc==MISSING){
        memset(&session,0,sizeof(session));
        title(keyInfo,"原键盘已断开或无法确认。重新接入后请刷新并检查，不会自动套用到别的键盘。");
    }else title(keyInfo,"无法确认恢复。请将该键盘断开再接入，或重新启动。");
    buttons();return rc;
}
static void applyKeys(void){
    L pos=optionIndex();if(pos<0||pos>=(L)boardCount||session.owner)return;
    int scheme=(int)M0(L,mode,"indexOfSelectedItem");
    Layout map=layoutFor(scheme,checked(both),checked(esc));
    int rc=updateMap(&session,&hid,boards[pos].identity,&map);
    const char *s=rc==APPLIED?(scheme==1?"已回读确认。Alt + C 复制，Win 变为 ⌥。关闭本窗口时尝试恢复原键位。":
          scheme==2?"已回读确认。Ctrl + C 复制，Win 变为 ⌃。终端中断改用 Win + C。":
          "已回读确认。Caps Lock 与 Esc 已交换。关闭窗口时尝试恢复。"):
        rc==BUSY?"已有键位映射或不能确认所有权。未覆盖，请在原工具中调整。":
        rc==MISSING?"键盘接口已变化，请刷新并重新选择。":
        rc==UNCERTAIN?"请求已发出，系统未确认。先测试键位，如有异常请恢复或将键盘断开再接入。":
        "系统未接受映射。请用系统设置的键盘快捷键 → 修饰键。";
    title(keyInfo,s);buttons();
}
static void mouseOn(void){
    unsigned options=(checked(flip)?FlipScroll:0)|(checked(side)?SideNavigation:0)|
        (checked(invert)?ReverseButtons:0);
    int rc=startMouse(options);
    title(mouseInfo,rc==Started?"鼠标功能已开启。可在浏览器里测试，部分应用和非美式布局可能使用其他快捷键。":
        rc==Permission?"需要辅助功能权限。可打开设置，手动允许本工具后重新启动它。":
        rc==NoOptions?"请先选择至少一项鼠标功能。":"系统未提供鼠标接口，设置未生效。请检查权限或改用系统鼠标设置。");
    buttons();
}
static void openSettings(const char *url,R labelView){
    R u=P(cls("NSURL"),"URLWithString:",str(url));
    if(!u||!M1(B,O(cls("NSWorkspace"),"sharedWorkspace"),"openURL:",R,u))
        title(labelView,"请手动打开系统设置，选择键盘、鼠标，或隐私与安全性中的辅助功能。");
}
static void press(R self,R cmd,R sender){
    (void)self;(void)cmd;
    switch(M0(L,sender,"tag")){
        case 1:scan();break;
        case 2:applyKeys();break;
        case 3:undo();break;
        case 4:mouseOn();break;
        case 5:stopMouse();title(mouseInfo,"已关闭本工具的所有鼠标功能。");break;
        case 6:openSettings("x-apple.systempreferences:com.apple.Keyboard-Settings.extension",keyInfo);break;
        case 7:openSettings("x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility",mouseInfo);break;
        case 8:openSettings("x-apple.systempreferences:com.apple.Mouse-Settings.extension",mouseInfo);break;
    }
    buttons();
}
static void checkMouse(R self,R cmd,R timer){
    (void)self;(void)cmd;(void)timer;
    if(tap&&(stopped||!enabled(tap)||!trusted())){
        stopMouse();title(mouseInfo,"鼠标功能已被系统暂停，已释放。确认权限后可手动重开。");buttons();
    }
}
static B onClose(R self,R cmd,R app){
    (void)self;(void)cmd;(void)app;return 1;
}
static void onQuit(R self,R cmd,R note){
    (void)self;(void)cmd;(void)note;
    stopMouse();
    int rc=undo();
    if(rc!=REMOVED&&rc!=REPLACED){
        R alert=O(O(cls("NSAlert"),"alloc"),"init");
        SET(alert,"setMessageText:",str("请检查外接键盘"));
        SET(alert,"setInformativeText:",str("系统没有确认原键位。如果按键仍被交换，请将该键盘或接收器断开再接入，或重新启动电脑。"));
        M0(L,alert,"runModal");
    }
    drop(systemClient);systemClient=NULL;
}
static R observe(R item){
    SET(item,"setTarget:",delegate);NUM(item,"setTag:",0);
    SET(item,"setAction:",sel("press:"));return item;
}
static R box(const char *text,double x,double y,double w){
    R o=view("NSButton",x,y,w,27);
    NUM(o,"setButtonType:",3);NUM(o,"setState:",0);
    caption(o,text);SET(o,"setFont:",font(13,0));return observe(o);
}
static R choose(const char *hint,double y,double width){
    Rect b={120,y,width,32};
    R p=((R(*)(R,R,Rect,B))sendObj)(O(cls("NSPopUpButton"),"alloc"),sel("initWithFrame:pullsDown:"),b,0);
    SET(root,"addSubview:",p);SET(p,"setAccessibilityLabel:",str(hint));return observe(p);
}
static void makeWindow(void) {
    Rect b={0,0,654,590};
    window=((R(*)(R,R,Rect,UL,UL,B))sendObj)(O(cls("NSWindow"),"alloc"),
        sel("initWithContentRect:styleMask:backing:defer:"),b,7,2,0);
    FLAG(window,"setReleasedWhenClosed:",0);caption(window,"N24Input 键鼠助手");
    root=O(window,"contentView");
    label("外接键盘",32,531,240,34,24,1,0);
    button("键盘设置…",498,530,132,6);
    label("输入设备",33,488,87,22,14,0,0);
    pick=choose("选择键盘",483,415);refresh=button("刷新",539,482,91,1);
    label("键位方案",33,445,87,22,14,0,0);
    mode=choose("选择修饰键方案",440,510);
    SET(mode,"addItemWithTitle:",str("保留修饰键    ·    Win = ⌘  /  Alt = ⌥  /  Ctrl = ⌃"));
    SET(mode,"addItemWithTitle:",str("Mac 键位     ·    交换左 Alt 和左 Win，Alt + C 复制"));
    SET(mode,"addItemWithTitle:",str("PC 快捷键   ·    交换左 Ctrl 和左 Win，Ctrl + C 复制"));
    NUM(mode,"selectItemAtIndex:",0);
    both=box("也交换右侧修饰键",122,403,220);
    esc=box("交换 Caps Lock 和 Esc",363,403,259);
    apply=button("应用到所选键盘",114,357,177,2);
    restore=button("恢复键位",297,357,117,3);
    keyInfo=label("",33,304,592,43,13,0,1);
    line(295);
    label("鼠标",32,245,262,34,24,1,0);
    button("鼠标设置…",498,243,132,8);
    flip=box("反转滚轮上下方向，跳过连续滚动和手势",32,207,588);
    side=box("侧键 4 / 5 发送后退和前进  ⌘[  /  ⌘]",32,174,367);
    invert=box("交换两个侧键",410,174,210);
    start=button("打开鼠标功能",25,128,156,4);
    stop=button("关闭",185,128,89,5);
    button("辅助功能权限…",459,128,171,7);
    mouseInfo=label("需手动允许辅助功能。适用于当前登录会话的鼠标，不采集键盘内容。",33,75,586,42,13,0,1);
    line(69);
    label("退出时关闭鼠标功能，尝试还原本工具的键位。异常退出后可断开重连键盘。",33,13,588,38,12,0,1);
    M0(void,window,"center");
}
int main(void){
    FRAMEWORK(AppKit);FRAMEWORK(CoreFoundation);FRAMEWORK(IOKit);
    FRAMEWORK(CoreGraphics);FRAMEWORK(ApplicationServices);
    cls=symbol("objc_getClass");sel=symbol("sel_registerName");sendObj=symbol("objc_msgSend");
    API(R,objc_allocateClassPair,R,const char *,size_t);
    API(B,class_addMethod,R,R,R,const char *);
    API(void,objc_registerClassPair,R);
    R pool=O(O(cls("NSAutoreleasePool"),"alloc"),"init");
    R app=O(cls("NSApplication"),"sharedApplication");
    M1(B,app,"setActivationPolicy:",L,0);
    R type=objc_allocateClassPair(cls("NSObject"),"N24InputDelegate",0);
    if(!type||!class_addMethod(type,sel("press:"),(R)press,"v@:@")||
       !class_addMethod(type,sel("watch:"),(R)checkMouse,"v@:@")||
       !class_addMethod(type,sel("applicationWillTerminate:"),(R)onQuit,"v@:@")||
       !class_addMethod(type,sel("applicationShouldTerminateAfterLastWindowClosed:"),(R)onClose,"c@:@"))return 2;
    objc_registerClassPair(type);
    delegate=O(O(type,"alloc"),"init");SET(app,"setDelegate:",delegate);
    R bar=O(O(cls("NSMenu"),"alloc"),"init");
    R m=menu(bar,"N24Input");menuItem(m,"退出键鼠助手","terminate:","q");
    SET(app,"setMainMenu:",bar);
    makeWindow();scan();
    ((R(*)(R,R,double,R,R,R,B))sendObj)(cls("NSTimer"),
        sel("scheduledTimerWithTimeInterval:target:selector:userInfo:repeats:"),2.0,delegate,sel("watch:"),NULL,1);
    SET(window,"makeKeyAndOrderFront:",NULL);
    FLAG(app,"activateIgnoringOtherApps:",1);M0(void,app,"run");
    M0(void,pool,"drain");return 0;
}
