/* SPDX-License-Identifier: GPL-2.0-or-later */

#include <stdio.h>
#include <stdint.h>
#include <stdlib.h>
#include <stdbool.h>
#include <string.h>
#include <stdatomic.h>
#include "AirUI.h"
typedef void *R;typedef long L;
#define CHECK(x) do{if(!(x)){fprintf(stderr,"air check at %d: %s\n",__LINE__,#x);exit(1);}}while(0)
@@STUBS@@
#define FRAMEWORK(x) do{}while(0)
#define M1(t,a,b,c,d) ((t)(a))
static R delegate,statusLabel,detailLabel,surveyLabel,messageLabel,ssid,pass,auth,remember;
static R portButton;
static unsigned offerTicks;
static void caption(R p,const char *s){title(p,s);}
@@PORT@@
static PortTicket offered;
static int checkRC,createRC,inspected,added;
static int portSetup(PortTicket *t,int confirm) {
 if(!confirm){CHECK(!t->count);t->count=32;inspected++;return checkRC;}
 CHECK(t->count==32 && t->device.owner && t->device.child);added++;return createRC;
}
static R connectButton,loadButton,leaveButton,deleteButton,routeButton;
static N24Join pending;
static unsigned waiting,deleteWindow;
static int lastState=-1;
static void tell(const char *s){title(messageLabel,s);}
static void focus(R p){CHECK(p==pass||p==ssid);}
static void settings(void){settingsCalls++;}
static N24Readout stateNow;
static N24Nearby example;
static int offers,connections,disconnects,recalls,removals,saves,routes,submitRC,listRC,vaultRC,testRC,launchFail;
static N24Readout readAir(void){return stateNow;}
static unsigned epoch=1;
static int makeJoin(N24Join *q,const char *name,const char *key,int sae){
 size_t n=strlen(name);size_t p=strlen(key);
 if(!air_allow((unsigned)n,(unsigned)p))return 0;
 q->api=N24_API;q->command=sae?N24_SAE:N24_PSK;q->nameLength=(unsigned char)n;
 memcpy(q->name,name,n);
 return 1;
}
static int submit(N24Join *req){
 req->session=++epoch;
 if(req->command==N24_FORGET)disconnects++;else connections++;
 if(!submitRC){stateNow.state=req->command==N24_FORGET?N24_IDLE:N24_LOOKING;stateNow.session=epoch;}
 return submitRC;
}
enum {READ_ITEM,SAVE_ITEM,DELETE_ITEM};
static int vault(int mode,N24Join *request) {
 if(mode==DELETE_ITEM){CHECK(!request);removals++;}
 else if(mode==READ_ITEM){recalls++;request->api=N24_API;request->command=N24_PSK;}
 else {CHECK(mode==SAVE_ITEM&&request&&request->session==epoch);saves++;}
 return vaultRC;
}
static int nearby(N24Nearby *results){offers++;*results=example;return listRC;}
static int testRoute(const N24Readout *a){CHECK(air_online(a));routes++;return testRC;}
typedef unsigned long Thread;
static void *(*nextJob)(void *); static void *nextArg;
static int fakeCreate(Thread *t,void *args,void *(*proc)(void *),void *arg){
 CHECK(t&&!args&&proc&&arg&&!nextJob);
 if(launchFail)return -1;
 *t=1;nextJob=proc;nextArg=arg;return 0;
}
#define pthread_t Thread
#define pthread_create fakeCreate
#define pthread_detach(x) CHECK(x==1)
@@WORK@@
@@APP@@
static void tick(void){update(NULL,NULL,NULL);}
static void arrive(void){
 CHECK(atomic_load(&progress)==1&&nextJob&&nextArg==&job);nextJob(nextArg);nextJob=NULL;nextArg=NULL;
 CHECK(atomic_load(&progress)==2);
}
static void complete(void){arrive();tick();}
static bool empty(const void *b,size_t n){const unsigned char *p=b;for(size_t i=0;i<n;i++)if(p[i])return false;return true;}
static void clean(void){
 CHECK(!nextJob&&!nextArg&&!atomic_load(&progress)&&empty(&job,sizeof(job)));
 CHECK(!waiting&&empty(&pending,sizeof(pending)));
}
static void defaultRadio(void){stateNow=(N24Readout){.api=N24_API,.service=1,.state=N24_IDLE,.session=epoch,.interfaceName="en3",.owner=0x100000010ULL,.child=0x100000011ULL};}
static void prepareJoin(int save){
 defaultRadio();ui(remember)->state=save;title(ssid,"offline-fixture");title(pass,"placeholder");
 act(connectButton);CHECK(!ui(pass)->content[0]&&atomic_load(&progress)==1);
 act(leaveButton);act(loadButton);CHECK(job.task==JOIN_NEW);
 complete();
}

int main(void){
 statusLabel=fresh(0);detailLabel=fresh(0);surveyLabel=fresh(0);messageLabel=fresh(0);
 portButton=fresh(CHECK_PORT);
 ssid=fresh(0);pass=fresh(0);auth=fresh(0);remember=fresh(0);
 connectButton=fresh(JOIN_NEW);loadButton=fresh(RECALL);leaveButton=fresh(LEAVE);deleteButton=fresh(DELETE_SAVED);routeButton=fresh(ROUTE);
 pick=fresh(11);refresh=fresh(10);location=fresh(0);delegate=fresh(0);
 // No host API is linked. The public callbacks are driven by deterministic UI and I/O values.
 tick();CHECK(!ui(connectButton)->ready&&!ui(refresh)->ready&&!ui(routeButton)->ready);status(statusLabel,"未找到");
 defaultRadio();stateNow.api=99;tick();CHECK(!ui(connectButton)->ready&&!ui(leaveButton)->ready);status(statusLabel,"版本不匹配");
 int runs=0;
 for(unsigned phase=0;phase<=11;phase++)for(unsigned service=0;service<=1;service++)for(unsigned api=0;api<3;api++)
 for(unsigned flags=0;flags<4;flags++)for(unsigned id=0;id<2;id++)for(unsigned valid=0;valid<2;valid++){
  defaultRadio();stateNow.api=api;stateNow.service=service;stateNow.state=phase;stateNow.address=(int)flags;stateNow.session=id;
  if(!valid)strcpy(stateNow.interfaceName,"x2");tick();
  int current=service&&api==N24_API;
  CHECK(ui(connectButton)->ready==(current&&phase!=N24_OFF&&phase!=N24_SLEEP));
  CHECK(ui(refresh)->ready==(current&&(phase==N24_IDLE||phase==N24_TIMEOUT||phase==N24_FAULT)));
  CHECK(ui(routeButton)->ready==(current&&phase==N24_UP&&id&&valid&&flags));
  CHECK(ui(portButton)->ready==(current&&valid&&(phase==N24_IDLE||phase==N24_UP||phase==N24_TIMEOUT||phase==N24_OFF)));
  CHECK(ui(deleteButton)->ready&&ui(statusLabel)->content[0]&&ui(detailLabel)->content[0]);runs++;
 }
 defaultRadio();tick(); CHECK(runs==1152);clean();
 // Consent handling, list bounds, choosing, data removal, denied scan, stale expiry and cancellation.
 example.api=N24_API;example.status=N24_CHOOSE_DONE;
 N24Ranking ranking={.view=&example};
 n24_rank(&ranking,(const unsigned char*)"Alpha",5,1,20);
 n24_rank(&ranking,(const unsigned char*)"Beta",4,2,50);
 n24_rank(&ranking,(const unsigned char*)"Alpha",5,2,80);
 CHECK(n24_list_valid(&example)&&example.count==2);
 act(refresh);CHECK(dialogs==1&&awaitAccess==45&&!offers&&!nextJob);act(refresh);CHECK(dialogs==1);tick();CHECK(!ui(refresh)->ready);
 ui(location)->state=2;tick();CHECK(!awaitAccess&&!choices&&!offers);status(messageLabel,"没有位置许可");
 ui(location)->state=0;act(refresh);for(int i=0;i<45;i++)tick();
 CHECK(!awaitAccess&&!offers&&ui(refresh)->ready);status(messageLabel,"未取得许可");
 act(refresh);ui(location)->state=3;tick();CHECK(job.task==BROWSE&&nextJob);complete();
 CHECK(offers==1&&choices==2&&expiry==89&&ui(pick)->items==3&&ui(pick)->ready);
 ui(location)->state=1;locationChanged(NULL,NULL,location);
 CHECK(!choices&&!expiry&&!ui(pick)->ready&&empty(available,sizeof(available)));clean();
 for(int a=3;a<=4;a++)for(int c=1;c<=2;c++){
  ui(location)->state=a;act(refresh);complete();CHECK(choices==2&&expiry==89);
  ui(pick)->selected=c;title(pass,"discard");act(pick);
  CHECK(!ui(pass)->content[0]&&!strcmp(ui(ssid)->content,c==1?"Alpha":"Beta"));
  CHECK(ui(auth)->selected==c-1&&choices==0&&expiry==0&&empty(available,sizeof(available)));
 }
 act(refresh);complete();for(unsigned i=0;i<89;i++)tick();
 CHECK(!choices&&!expiry&&!ui(pick)->ready&&empty(available,sizeof(available)));
 act(refresh);arrive();ui(location)->state=1;tick();CHECK(!choices&&!expiry&&!ui(pick)->ready);clean();
 ui(location)->state=4;listRC=-6;act(refresh);complete();status(messageLabel,"未取得网络列表");CHECK(!choices);listRC=0;
 example.count=N24_PICK_COUNT+1;act(refresh);complete();CHECK(!choices&&!expiry);clean();
 example.count=2;launchFail=1;act(refresh);CHECK(!nextJob&&!choices);clean();launchFail=0;
 title(ssid,"");title(pass,"short");act(connectButton);CHECK(!connections&&!ui(pass)->content[0]);clean();status(messageLabel,"请输入");
 // Real pending-save state machine. Mock storage reports only call counts.
 submitRC=-3;prepareJoin(1);status(messageLabel,"匹配版本");clean();CHECK(!saves);
 submitRC=-1;prepareJoin(1);status(messageLabel,"未接受");clean();CHECK(!saves);
 submitRC=0;prepareJoin(0);stateNow.state=N24_UP;tick();clean();CHECK(!saves);
 for(int k=0;k<8;k++){
  prepareJoin(1);CHECK(waiting&&pending.session==epoch);CHECK(!saves);
  if(k==0)stateNow.service=0;
  if(k==1){stateNow.state=N24_UP;stateNow.session++;}
  if(k==2)stateNow.state=N24_TIMEOUT;
  if(k==3)stateNow.state=N24_FAULT;
  if(k==4)stateNow.state=N24_IDLE;
  if(k==5)stateNow.state=N24_OFF;
  if(k==6)for(int i=0;i<66;i++)tick();
  if(k==7){stateNow.state=N24_UP;launchFail=1;}
  tick();clean();CHECK(!saves);launchFail=0;
 }
 prepareJoin(1);
 for(int k=N24_LOOKING;k<=N24_KEYS;k++){stateNow.state=k;tick();CHECK(waiting&&saves==0);}
 stateNow.state=N24_UP;tick();CHECK(job.task==SAVE&&nextJob&&!waiting);complete();CHECK(saves==1);status(messageLabel,"认证成功");clean();
 act(leaveButton);complete();CHECK(disconnects==1&&!removals);clean();
 act(deleteButton);CHECK(deleteWindow==10&&!removals);for(int i=0;i<10;i++)tick();CHECK(!deleteWindow&&!removals);
 act(deleteButton);act(deleteButton);complete();CHECK(removals==1);clean();
 vaultRC=-1;act(loadButton);complete();CHECK(recalls==1);status(messageLabel,"没有可用");clean();
 vaultRC=0;act(loadButton);complete();CHECK(recalls==2&&!waiting);clean();
 // No TCP request is sent. Model the result arriving after the link changes.
 defaultRadio();act(routeButton);CHECK(!routes&&!nextJob);
 for(int k=0;k<8;k++){
  defaultRadio();stateNow.state=N24_UP;stateNow.address=1;
  testRC=k<5?0:k-4;
  act(routeButton);arrive();CHECK(job.task==ROUTE);if(k==1)stateNow.session++;if(k==2)strcpy(stateNow.interfaceName,"en4");
  if(k==3)stateNow.address=0;if(k==4)stateNow.service=0;
  tick();clean();
  if(k==0)status(messageLabel,"无线通路通过");
  else if(k<=5)status(messageLabel,"结果已作废");
  else if(k==6)status(messageLabel,"无法绑定");
  else status(messageLabel,"解析");
 }
 CHECK(routes==8);
 for(int k=0;k<5;++k){
  defaultRadio();stateNow.state=N24_UP;stateNow.address=3;stateNow.counted=1;
  stateNow.direct=4294967297ULL;stateNow.gather=319;
  testRC=k<3?6:(k==3?4:5);
  act(routeButton);arrive();if(k==1)stateNow.address=1;if(k==2)stateNow.owner++;
  tick();clean();status(surveyLabel,"4294967297");
  status(messageLabel,k==0?"IPv6":k<3?"结果已作废":k==3?"未连通":"地址类型");
 }
 CHECK(routes==13);defaultRadio();tick();
 // A port scan must never create a service on the initial click.
 for(checkRC=PORT_ERROR;checkRC<=PORT_DONE;checkRC++){
  act(portButton);CHECK(job.task==CHECK_PORT);complete();CHECK(!added);
  if(checkRC==PORT_MISSING){
   CHECK(offerTicks);status(portButton,"创建服务");
   for(unsigned i=0;i<20;i++)tick();CHECK(!offerTicks);
  }
  CHECK(!offerTicks&&empty(&offered,sizeof(offered)));clean();
 }
 checkRC=PORT_MISSING;act(portButton);complete();stateNow.child++;tick();CHECK(!offerTicks);
 act(portButton);complete();act(fresh(9));CHECK(!offerTicks && !added);
 for(createRC=PORT_ERROR;createRC<=PORT_DONE;createRC++){
  act(portButton);complete();CHECK(offerTicks);act(portButton);
  CHECK(job.task==CREATE_PORT&&!offerTicks);act(portButton);complete();
  CHECK(added==1+createRC && !offerTicks);status(portButton,"检查网口");clean();
 }
 printf("PASS port scan and consent, 20-tick expiry, controller replacement, cancellation, duplicate press and %d completion paths. Mock preferences only.\n",added);
 defaultRadio();act(refresh);complete();CHECK(choices==2);
 title(pass,"discard");pending.session=123;waiting=20;awaitAccess=32;
 CHECK(onClose(NULL,NULL,NULL)==1&&!choices&&!expiry&&!awaitAccess&&!ui(pass)->content[0]);clean();
 printf("PASS %d UI states; permission denial, revoke and expiry, two kinds of personal network and mixed mode, duplicate, cancellation, invalid reply, pending-save lifecycle, thirteen route outcomes, shared command completion, closing. Synthetic I/O only.\n",runs);
 return 0;
}
