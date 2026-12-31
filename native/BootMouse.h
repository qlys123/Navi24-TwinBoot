/* SPDX-License-Identifier: BSD-3-Clause
 * UEFI keyboards stay on Simple Text Input. Use GET requests only for an
 * unclaimed boot mouse. No driver binding, resets, async callbacks, HID
 * writes or storage. Some firmware has a console splitter but no mouse DXE.
 */
#ifndef N24_BOOT_MOUSE_H
#define N24_BOOT_MOUSE_H
typedef struct { B type,request; W value,index,length; } MouseRequest;
typedef struct {
 U (*control)(H,MouseRequest*,U32,U32,H,U,U32*);
 H reserved[6];
 U (*configDesc)(H,B*);
 U (*interfaceDesc)(H,B*);
 U (*endpointDesc)(H,B,B*);
} MouseIO;
typedef struct {
 H handle;
 MouseIO *io;
 B index,len,last,armed;
} BootMouse;
static Guid usbIoId={0x2b2f68d6,0x0cd2,0x44cf,{0x8e,0x8b,0xbb,0xa2,0x0b,0x1b,0x5b,0x75}};
_Static_assert(sizeof(MouseRequest)==8&&sizeof(MouseIO)==80,"USB IO layout");
_Static_assert(__builtin_offsetof(BS,opened)==24+34*8,"UEFI protocol information");
_Static_assert(__builtin_offsetof(BS,freePool)==24+6*8,"UEFI free pool");
// Allow a single unnumbered, relative, 8-bit X/Y mouse, optionally with
// a vertical wheel. Only fields before the exact end of the descriptor count.
// No report IDs, digitizers, multi-collection, vendor pages or long items.
static int mouseShape(const B *p,int n){
 int i=0,depth=0,page=0,usage=0,min=0,max=0,logical=0,upper=0,size=0,count=0;
 int buttons=0,bits=0,axes=0,order=0;
 while(i<n){
    int op=p[i++];
    if(!op){
        if(depth||!axes)return 0;
        while(i<n)if(p[i++])return 0;
        return 1+axes;
    }
    if(op==0xc0){if(!axes||depth<=0)return 0;depth--;continue;}
    if(i>=n||axes)return 0;
    int v=p[i++];
    switch(op){
    case 0x05: if(v!=1&&v!=9)return 0;page=v;break;
    case 0x09:
        if(page!=1||order>2)return 0;
        if(depth==2){
            if(v!=(order==0?0x30:order==1?0x31:0x38))return 0;
            order++;
        }else if(usage)return 0;
        usage=v;break;
    case 0xa1:
        if(page!=1||depth>1||(depth==0?(usage!=2||v!=1):(usage!=1||v!=0)))return 0;
        depth++;usage=0;break;
    case 0x19:min=v;break;
    case 0x29:max=v;break;
    case 0x15:logical=v;break;
    case 0x25:upper=v;break;
    case 0x75:size=v;break;
    case 0x95:count=v;break;
    case 0x81:
        if(depth!=2||!size||!count)return 0;
        if(!buttons){
            if(page!=9||size!=1||count<2||count>8||min!=1||max!=count||
               logical||upper!=1||v!=2||order)return 0;
            buttons=bits=count;
        }else if(bits<8){
            if((v!=1&&v!=3)||bits+size*count!=8||order)return 0;
            bits=8;
        }else{
            if(page!=1||size!=8||(count!=2&&count!=3)||v!=6||order!=count||
               (logical!=0x81&&logical!=0x80)||upper!=127)return 0;
            axes=count;
        }
        min=max=usage=0;break;
    default:return 0;
    }
 }
 return depth==0&&axes?1+axes:0;
}
static int usbIn(MouseIO *io,B index,B kind,B req,W value,B *data,W len){
 MouseRequest ask={kind,req,value,index,len};U32 flags=~0u;
 // EFI_USB_DATA_DIRECTION.EfiUsbDataIn. A timeout disables this fallback.
 return io->control(io,&ask,0,10,data,len,&flags)==0&&flags==0;
}
static int unusedMouse(BS *bs,H h){
 OpenInfo *entries=0;U n=0;
 if(bs->opened(h,&usbIoId,&entries,&n))return 0;
 int ok=n<=64&&(!n||entries);
 for(U i=0;ok&&i<n;i++)if(entries[i].attributes&~7u)ok=0;
 if(entries)bs->freePool(entries);
 return ok;
}
static int mouseInterface(MouseIO *io,B *number){
 B d[9]={0},e[8]={0};
 if(!io||!io->control||!io->interfaceDesc||!io->endpointDesc||
    io->interfaceDesc(io,d)||d[0]!=9||d[1]!=4||d[3]!=0||d[4]!=1||
    d[5]!=3||d[6]!=1||d[7]!=2||io->endpointDesc(io,0,e)||
    e[0]!=7||e[1]!=5||e[2]<0x81||e[2]>0x8f||e[3]!=3||
    e[4]<3||e[4]>64||e[5]!=0||!e[6])return 0;
 *number=d[2];return 1;
}
// Get the exact length from the active configuration. In particular, do
// not ask xHCI for a 160-byte transfer when the device advertises only 52.
static int reportBytes(const B *d,int n,B number){
 if(n<27||n>1024||d[0]!=9||d[1]!=2||d[2]+256*d[3]!=n||!d[4]||!d[5])return 0;
 int cursor=9,active=0,found=0,count=0;
 while(cursor<n){
    if(n-cursor<2)return 0;
    const B *p=d+cursor;int len=p[0];
    if(len<2||len>n-cursor)return 0;
    if(p[1]==4){
        if(len!=9)return 0;
        active=p[2]==number&&p[3]==0;
        if(active&&(++count!=1||p[4]!=1||p[5]!=3||p[6]!=1||p[7]!=2))return 0;
    }else if(active&&p[1]==0x21){
        if(len!=9||p[5]!=1||p[6]!=0x22||found)return 0;
        found=p[7]+256*p[8];if(found<16||found>160)return 0;
    }
    cursor+=len;
 }
 return found;
}
static int readShape(MouseIO *io,B number){
 static B config[1024],desc[160];B active[9]={0};
 if(!io->configDesc||io->configDesc(io,active)||active[0]!=9||active[1]!=2)return 0;
 int count=active[2]+256*active[3];
 if(count<27||count>(int)sizeof(config))return 0;
 for(int i=0;i<count;i++)config[i]=0;
 if(!usbIn(io,0,0x80,6,0x0200,config,(W)count))return 0;
 for(int i=0;i<9;i++)if(config[i]!=active[i])return 0;
 int bytes=reportBytes(config,count,number);if(!bytes)return 0;
 for(int i=0;i<bytes;i++)desc[i]=0;
 if(!usbIn(io,number,0x81,6,0x2200,desc,(W)bytes))return 0;
 return mouseShape(desc,bytes);
}
static void findUSB(BS *bs,BootMouse *out){
 static H handles[48];
 U bytes=sizeof(handles);
 if(!bs->locate||!bs->opened||!bs->freePool||
    bs->locate(2,&usbIoId,0,&bytes,handles)||bytes>sizeof(handles)||bytes%sizeof(H))return;
 H found=0;B number=0;MouseIO *one=0;
 for(U i=0;i<bytes/sizeof(H);i++){
    H h=handles[i],other=0;MouseIO *io=0;B candidate=0;
    if(!h||bs->protocol(h,&usbIoId,(H*)&io)||!mouseInterface(io,&candidate))continue;
    if(!bs->protocol(h,&pointerId,&other)||!unusedMouse(bs,h))continue;
    if(found)return; // two possible mice, keep the firmware pointer only
    found=h;one=io;number=candidate;
 }
 if(!found)return;
 B protocol=0xff;
 if(!usbIn(one,number,0xa1,3,0,&protocol,1)||protocol>1)return;
 int len=3;
 if(protocol){
    len=readShape(one,number);
    if(len!=3&&len!=4)return;
 }
 out->handle=found;out->io=one;out->index=number;out->len=(B)len;
 out->last=out->armed=0;
}
static int usbMouseKey(BS *bs,BootMouse *m){
 MouseIO *live=0;B report[4]={0xff,0,0,0},number=0;
 if(!m->handle)return 0;
 if(bs->protocol(m->handle,&usbIoId,(H*)&live)||live!=m->io||
    !mouseInterface(live,&number)||number!=m->index||!unusedMouse(bs,m->handle)||
    !usbIn(live,m->index,0xa1,1,0x100,report,m->len)){
    m->handle=0;return -1;
 }
 int act=0;B pressed=report[0];
 if(!pressed){
    if(m->armed&&m->len==4&&report[3])act=report[3]<128?4:3;
    m->armed=1;
 }else if(m->armed&&!m->last&&(pressed==1||pressed==2)){
    act=pressed==1?13:3;
 }
 m->last=pressed;
 return act;
}
#endif
