/* SPDX-License-Identifier: BSD-3-Clause
 * Exercise only the selector's USB mouse code, with in-memory USB descriptors.
 */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "../native/selector.c"
#define check(x) do{ if(!(x)){fprintf(stderr,"failed %d: %s\n",__LINE__,#x);exit(1);} }while(0)
static B descriptor[]={
 5,1,9,2,0xa1,1,9,1,0xa1,0,5,9,0x19,1,0x29,5,0x15,0,0x25,1,
 0x95,5,0x75,1,0x81,2,0x95,1,0x75,3,0x81,1,5,1,9,0x30,9,0x31,9,0x38,
 0x15,0x81,0x25,127,0x75,8,0x95,3,0x81,6,0xc0,0xc0};
static B iface[9]={9,4,3,0,1,3,1,2,0},ep[7]={7,5,0x81,3,8,0,8};
static int proto,claims,queries,pending,duplicate,pointerDriver,malformed,gone,errors;
static B reply[4];
static OpenInfo info;
static MouseIO io;
static B config[]={9,2,34,0,1,1,0,0x80,25, 9,4,3,0,1,3,1,2,0,
 9,0x21,0x11,0x01,0,1,0x22,52,0, 7,5,0x81,3,8,0,8};
static U getConfig(H h,B*d){check(h==&io);memcpy(d,config,9);return 0;}
static U poll(H h,MouseRequest*r,U32 dir,U32 ms,H data,U n,U32 *out){
 check(h==&io&&!dir&&ms==10&&r->length==n&&r->index==(r->type==0x80?0:iface[2])&&(r->type&128));
 check(!claims&&!duplicate&&!gone&&!pointerDriver);
 if(errors==1)return ERROR(18);
 *out=errors==2?1:0;queries++;
 if(r->type==0x80&&r->request==6&&r->value==0x0200){
    check(n==sizeof(config));memcpy(data,config,n);
 }else if(r->type==0x81&&r->request==6&&r->value==0x2200){
    check(n==sizeof(descriptor));memcpy(data,descriptor,sizeof(descriptor));
    if(malformed)((B*)data)[0]=0x85;
 }else if(r->type==0xa1&&r->request==3&&!r->value){
    check(n==1);*(B*)data=(B)proto;
 }else{
    check(r->type==0xa1&&r->request==1&&r->value==0x100&&n==(U)(proto?4:3));memcpy(data,reply,n);
 }
 return 0;
}
static U inter(H h,B*d){check(h==&io);memcpy(d,iface,9);return 0;}
static U endpoint(H h,B n,B*e){check(h==&io&&!n);memcpy(e,ep,7);return 0;}
static U locate(U32 type,Guid*g,H key,U *n,H*handles){
 check(type==2&&g==&usbIoId&&!key&&*n>=2*sizeof(H));handles[0]=handles[1]=&io;
 *n=sizeof(H)*(duplicate?2:1);return 0;
}
static U protocol(H h,Guid*g,H*out){
 check(h==&io);
 if(g==&pointerId)return pointerDriver?0:ERROR(14);
 check(g==&usbIoId);*out=h;return gone?ERROR(14):0;
}
static U opened(H h,Guid*g,OpenInfo**arr,U*count){
 check(h==&io&&g==&usbIoId&&!pending);
 pending=1;info.attributes=claims?claims:1;*arr=&info;*count=1;
 return 0;
}
static U release(H ptr){check(ptr==&info&&pending);pending=0;return 0;}
static BS ops={.locate=locate,.protocol=protocol,.freePool=release,.opened=opened};
static void refused(void){
 BootMouse m={0};queries=0;findUSB(&ops,&m);check(!m.handle&&!pending&&!queries);
}
static int step(BootMouse *m,B press,B wheel){
 reply[0]=press;reply[3]=wheel;int action=usbMouseKey(&ops,m);check(!pending);return action;
}
int main(void){
 io=(MouseIO){.control=poll,.configDesc=getConfig,.interfaceDesc=inter,.endpointDesc=endpoint};
 for(int i=0;i<65536;i++){
    config[25]=(B)i;config[26]=(B)(i>>8);
    check(reportBytes(config,sizeof(config),3)==(i>=16&&i<=160?i:0));
 }
 config[25]=52;config[26]=0;
 for(int i=0;i<(int)sizeof(config);i++)check(!reportBytes(config,i,3));
 check(reportBytes(config,sizeof(config),3)==52&&!reportBytes(config,sizeof(config),2));
 for(int i=0;i<256;i++){
    config[9]=(B)i;if(i!=9)check(!reportBytes(config,sizeof(config),3));
 }
 config[9]=9;
 check(sizeof(descriptor)==52&&mouseShape(descriptor,sizeof(descriptor))==4);
 for(int i=0;i<52;i++)check(!mouseShape(descriptor,i));
 B d[160]={0};memcpy(d,descriptor,sizeof(descriptor));check(mouseShape(d,160)==4);
 for(int i=0;i<160;i++){
    B save=d[i];d[i]=0x85;check(!mouseShape(d,160));d[i]=save;
 }
 for(int k=0;k<65536;k++){
    iface[5]=(B)(k>>8);iface[7]=(B)k;
    if(k!=0x302)refused();
 }
 iface[5]=3;iface[7]=2;
 for(int i=0;i<256;i++){
    ep[2]=i;if(i<0x81||i>0x8f)refused();
 }
 ep[2]=0x81;claims=8;refused();claims=16;refused();claims=32;refused();claims=0;
 duplicate=1;refused();duplicate=0;pointerDriver=1;refused();pointerDriver=0;
 for(int boot=0;boot<2;boot++){
    proto=boot;BootMouse m={0};findUSB(&ops,&m);check(m.handle==&io&&m.len==3+boot);
    check(!step(&m,1,0)&&!step(&m,1,0)&&!step(&m,0,0));
    check(step(&m,2,0)==3&&!step(&m,2,0)&&!step(&m,0,0));
    check(step(&m,1,0)==13&&!step(&m,0,0));
    for(int i=3;i<256;i++)check(!step(&m,(B)i,0)&&!step(&m,0,0));
    for(int i=1;i<256;i++)check(step(&m,0,(B)i)==(boot?(i<128?4:3):0));
    gone=1;check(step(&m,2,0)==-1&&!m.handle);gone=0;
    findUSB(&ops,&m);claims=16;check(step(&m,1,0)==-1&&!m.handle);claims=0;
    findUSB(&ops,&m);iface[7]=1;check(step(&m,1,0)==-1&&!m.handle);iface[7]=2;
    for(errors=1;errors<=2;errors++){findUSB(&ops,&m);check(!m.handle&&!pending);}errors=0;
 }
 BootMouse m={0};proto=2;findUSB(&ops,&m);check(!m.handle);
 proto=1;malformed=1;findUSB(&ops,&m);check(!m.handle);
 puts("PASS USB boot mouse and wheel, 65535 non-mouse class/protocol pairs refused, 65536 report lengths, 212 shape edge cases, keyboard exclusion, hotplug, busy/duplicate mouse, transfer failures. Read-only stubs.");
 return 0;
}
