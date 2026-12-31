/* SPDX-License-Identifier: BSD-3-Clause */

static R keyInfo,mouseInfo,pick,mode,both,esc,apply,restore,refresh,flip,side,invert,start,stop;
static void openSettings(const char *url,R l){CHECK(url&&l);settingsCalls++;}
@@KEYS@@
int main(void) {
 keyInfo=fresh(0);mouseInfo=fresh(0);pick=fresh(0);mode=fresh(0);both=fresh(0);esc=fresh(0);
 apply=fresh(2);restore=fresh(3);refresh=fresh(1);flip=fresh(0);side=fresh(0);invert=fresh(0);start=fresh(4);stop=fresh(5);
 clear();missing=1;act(refresh);CHECK(!boardCount&&!ui(apply)->ready&&!ui(restore)->ready);
 status(keyInfo,"接口不可用");missing=0;act(refresh);CHECK(boardCount==3&&ui(pick)->items==4&&!ui(pick)->selected);
 CHECK(!ui(apply)->ready&&!ui(start)->ready&&!ui(stop)->ready);
 int applied=0;
 for(int board=0;board<3;board++)for(int m=0;m<3;m++)for(int flags=0;flags<4;flags++){
  clear();act(refresh);CHECK(boardCount==3);ui(pick)->selected=board+1;
  ui(mode)->selected=m;ui(both)->state=flags&1;ui(esc)->state=!!(flags&2);act(mode);
  Layout expected=layoutFor(m,flags&1,flags&2);CHECK(ui(apply)->ready==!!expected.count);
  if(!expected.count)continue;
  rows.list[0]=&devices[2];rows.list[2]=&devices[0];act(apply);
  CHECK(last==board&&session.owner==boards[board].identity&&!ui(pick)->ready&&!ui(refresh)->ready&&!ui(apply)->ready);
  CHECK(ui(restore)->ready&&writes==1&&!memcmp(&session.original,&expected,sizeof(expected)));
  CHECK(data[board]&&!data[(board+1)%3]&&!data[(board+2)%3]);
  if(m==2)status(keyInfo,"Ctrl + C");if(m==1)status(keyInfo,"Alt + C");int before=writes;
  act(refresh);act(apply);CHECK(writes==before);act(restore);
  CHECK(!session.owner&&last==board&&ui(refresh)->ready&&!ui(restore)->ready&&writes==2);applied++;
 }
 CHECK(applied==30);clear();act(refresh);ui(mode)->selected=2;ui(pick)->selected=2;
 denied=1;act(apply);CHECK(!session.owner&&!data[1]);status(keyInfo,"未接受");denied=0;
 modifier=make(ARR);((Obj*)modifier)->n=1;act(apply);CHECK(!session.owner&&writes==1);status(keyInfo,"已有");
 ((Obj*)modifier)->n=0;clear();act(refresh);ui(pick)->selected=1;act(apply);CHECK(session.owner);
 int savedWrites=writes;rows.list[0]=&devices[3];act(restore);CHECK(!session.owner&&writes==savedWrites);
 status(keyInfo,"断开");clear();act(refresh);ui(pick)->selected=1;act(apply);CHECK(session.owner);
 // Another program now owns the selected service. Preserve it.
 drop(data[0]);data[0]=make(ARR);((Obj*)data[0])->n=1;savedWrites=writes;
 act(restore);CHECK(!session.owner&&writes==savedWrites);status(keyInfo,"外部设置");
 ((Obj*)data[0])->n=0;clear();rows.n=1;act(refresh);CHECK(boardCount==1&&ui(pick)->selected==1);
 for(int t=6;t<=8;t++)act(fresh(t));CHECK(settingsCalls==3);
 ui(flip)->state=1;act(flip);CHECK(ui(start)->ready);
 stage=2;act(start);CHECK(!tap&&!refs&&!ui(stop)->ready);status(mouseInfo,"权限");
 for(int i=0;i<4;i++){
  stage=0;ui(side)->state=1;ui(invert)->state=i&1;act(side);act(start);CHECK(tap&&refs==2&&ui(stop)->ready&&!ui(start)->ready&&!ui(flip)->ready);
  if(i==0)act(stop);
  else if(i==1){stage=2;checkMouse(NULL,NULL,NULL);}
  else if(i==2){stopped=true;checkMouse(NULL,NULL,NULL);}
  else{active=0;checkMouse(NULL,NULL,NULL);}
  CHECK(!tap&&!refs&&!added&&!ui(stop)->ready&&ui(start)->ready&&ui(flip)->ready);
 }
 stage=0;act(start);act(apply);CHECK(session.owner&&tap&&systemClient);CHECK(onClose(NULL,NULL,NULL));
 onQuit(NULL,NULL,NULL);CHECK(!tap&&!session.owner&&!systemClient&&!refs&&!added&&!dialogs);
 clear();CHECK(!allocated);
 puts("PASS controls: three devices, 30 UI round trips with reordered USB/Bluetooth/BLE rows, missing or denied service, prior and foreign maps, unplug, three settings links, permission revoked, tap timeout, disabled event source, stop and quit restoration.");
 return 0;
}
