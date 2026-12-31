/* Execute the production selector with memory-only x64 ABI protocol stubs.
 * The checked pathname is independent of the selector's key-to-path table. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "../native/selector.c"

#define check(x) do{if(!(x)){fprintf(stderr,"failed at line %d: %s\n",__LINE__,#x);exit(1);}}while(0)
typedef struct {FS fs;File root;B dp[80],stamp[520],choice[20];U n,m;} Disk;
static Disk disk[3];
static Loaded loaded;
static File temp;
static U bytes;
static const void *view;
static B available[128],original,localChoice,two,deny,overflow,badRead,badLoad;
static char path[120],chars[8];
static int loads,started,step,waits,tests,closings;
static const char all[]="ABRTWFSMCLKHVGEDPNJYIOQUXZ";
static const char receipt[]="N24-SATA-11\n"
 "60bdf2e5-72dd-48a8-ac01-bbbbeeee0001\n"
 "12345678-9abc-4def-8aaa-010203040506\n"
 "44332211-6655-4877-9988-102030405060\n"
 "44001001-1100-4888-9888-000000000001\n"
 "1000204886016\n973896417280\n";
static void ascii(const W*w,char *s){
 int i=0;
 for(;w[i];i++){check(i<118&&w[i]<128);s[i]=(char)w[i];}
 s[i]=0;
}
static U shutdownFile(H f){check(f);closings++;return 0;}
static U readFile(H f,U*n,H buf){
 check(f==&temp&&view&&n&&buf);
 if(badRead)return ERROR(7);
 if(*n>bytes)*n=bytes;
 memcpy(buf,view,(size_t)*n);return 0;
}
static U openFile(H r,H*f,const W*name,U mode,U attr){
 char raw[120];ascii(name,raw);check(mode==1&&attr==0);
 Disk*d=0;
 for(int i=0;i<3;i++)if(&disk[i].root==r)d=&disk[i];
 check(d);
 view=0;bytes=0;
 if(!strcmp(raw,"\\N24DISK.TXT")){view=d->stamp;bytes=d->n;}
 else if(!strcmp(raw,"\\N24MODE.TXT")){view=d->choice;bytes=d->m;}
 else if(d!=disk)return ERROR(14);
 else if(!strcmp(raw,"\\EFI\\BOOT\\DEFAULT.B")){if(!original)return ERROR(14);}
 else if(!strncmp(raw,"\\N24BOOT.",9)){if(raw[9]!=localChoice||raw[10])return ERROR(14);}
 else {
    int ix=!strcmp(raw,"\\EFI\\OC\\OpenCore.efi")?'A':(int)raw[8];
    if(ix<0||ix>=128||!available[ix])return ERROR(14);
 }
 *f=&temp;return 0;
}
static U rootFile(H f,H*out){*out=&((Disk*)f)->root;return 0;}
static const char *events;static int pointerStep,kind;
static U nextMouse(H h,MouseState*s){
 check(h&&events);
 if(!events[pointerStep])return ERROR(6);
 switch(events[pointerStep++]){
    case 'm':s->x=123;s->y=-81;break;
    case 'r':s->right=1;break;
    case 'l':s->left=1;break;
    case 'b':s->right=s->left=1;break;
    case 'u':s->z=2;break;
    case 'd':s->z=-1;break;
    case 'x':return ERROR(7);
    case 'z':s->right=2;break;
 }
 return 0;
}
static Pointer fake={.get=nextMouse};
static U protocol(H h,Guid*g,H*out){
 if(g==&pointerId&&h==&fake){*out=&fake;return 0;}
 if(h==&loaded&&g==&loadedId){*out=&loaded;return 0;}
 for(int i=0;i<3;i++)if(h==disk+i){
    if(g==&pathId){*out=disk[i].dp;return 0;}
    if(g==&fsId){*out=&disk[i].fs;return 0;}
 }
 return ERROR(14);
}
static U locate(U32 what,Guid*g,H key,U*n,H*out){
 if(g==&pointerId){
    check(what==2&&!key&&*n==sizeof(H));
    if(!events)return ERROR(14);
    *n=kind==2?1:sizeof(H);*out=&fake;return 0;
 }
 check(what==2&&g==&fsId&&!key&&*n>=3*sizeof(H));
 if(deny)return ERROR(14);
 if(overflow){*n=overflow==1?65535:9;return 0;}
 out[0]=disk;out[1]=disk+1;out[2]=disk+2;*n=(two?3:2)*sizeof(H);return 0;
}
static U load(B policy,H self,H p,H buf,U len,H*out){
 const B*d=p;int i=48,j=0;
 loads++;
 check(!policy&&self==&loaded&&!buf&&!len&&out);
 check(memcmp(d,disk[0].dp,48)==0&&d[i]==4&&d[i+1]==4);
 int n=d[i+2]+256*d[i+3],end=i+n;
 check(n>=6&&n<240&&n%2==0);
 for(i+=4;i<end;i+=2){check(d[i+1]==0);path[j++]=(char)d[i];}
 check(j>1&&path[j-1]==0&&!memcmp(d+i,"\x7f\xff\x04\x00",4));
 if(badLoad==1)return ERROR(3);
 *out=badLoad==2?0:&temp;return 0;
}
static U start(H h,U*n,W**s){check(h==&temp&&!n&&!s);started++;return 0;}
static U stall(U duration){check(duration==50000||duration==6000000);check(++waits<200);return 0;}
static U key(H h,Key*k){
 check(h&&k);
 if(!chars[step])return ERROR(6);
 char c=chars[step++];
 if((c>=1&&c<=6)||c==23)k->scan=(W)c;else k->code=(W)c;
 return 0;
}
static U print(H h,const W*txt){check(h&&txt);return 0;}
static U clear(H h){check(h);return 0;}
static U color(H h,U c){check(h&&c<16);return 0;}
static U cursor(H h,B x){check(h&&x<=1);return 0;}
static BS bs={.protocol=protocol,.locate=locate,.load=load,.start=start,.stall=stall};
static Input input={.key=key};
static Output output={.print=print,.color=color,.clear=clear,.cursor=cursor};
static ST systemTable={.in=&input,.out=&output,.bs=&bs};
static void put(B*p,U n){
 for(int i=0;i<8;i++){p[i]=(B)n;n>>=8;}
}
static void init(void){
 static const B ids[2][16]={
   {0x78,0x56,0x34,0x12,0xbc,0x9a,0xef,0x4d,0x8a,0xaa,1,2,3,4,5,6},
   {0x11,0x22,0x33,0x44,0x55,0x66,0x77,0x48,0x99,0x88,0x10,0x20,0x30,0x40,0x50,0x60}};
 memset(disk,0,sizeof(disk));memset(available,0,sizeof(available));
 for(int i=0;i<3;i++){
    Disk*d=disk+i;
    d->fs.root=rootFile;d->root.open=openFile;d->root.close=shutdownFile;
    B*p=d->dp+6;memcpy(d->dp,"\x01\x01\x06\x00\x07\x0c",6);
    p[0]=4;p[1]=1;p[2]=42;p[4]=i?3:2;p[40]=2;p[41]=2;
    put(p+8,i?1572864:524288);put(p+16,i?50331648:1048576);
    memcpy(p+24,ids[i?1:0],16);
    memcpy(p+42,"\x7f\xff\x04\x00",4);
    memcpy(d->stamp,receipt,sizeof(receipt)-1);d->n=sizeof(receipt)-1;
    memcpy(d->choice,"N24MODE=S\n",10);d->m=10;
 }
 for(size_t i=0;all[i];i++)available[(int)all[i]]=1;
 events=0;kind=pointerStep=0;systemTable.inputHandle=0;
 input.key=key;systemTable.in=&input;systemTable.out=&output;
 temp.close=shutdownFile;temp.read=readFile;loaded.device=&disk[0];
 original=1;localChoice=two=deny=overflow=badRead=badLoad=0;
}
static void play(const char*seq,char expected){
 char wanted[120];memset(path,0,sizeof(path));step=waits=loads=started=closings=0;
 check(strlen(seq)<sizeof(chars));strcpy(chars,seq);
 U rc=efi_main(&loaded,&systemTable);tests++;
 if(!expected){check(rc!=0&&started==0);return;}
 if(expected=='A')strcpy(wanted,"\\EFI\\OC\\OpenCore.efi");
 else snprintf(wanted,sizeof(wanted),"\\EFI\\N24%c\\OpenCore.efi",expected);
 if(strcmp(path,wanted))fprintf(stderr,"case %d got %s want %s\n",tests,path,wanted);
 check(!rc&&loads==1&&started==1&&closings>0&&!strcmp(path,wanted));
}
int main(void){
 check(sizeof(all)==sizeof(keys));
 for(size_t i=0;all[i];i++){
    init();char c=all[i];
    play((char[]){c,0},c);
    play((char[]){' ',(char)(c+32),0},c);
    disk[1].choice[8]=(B)c;play("\r",c);
    localChoice=(B)c;disk[0].n=0;play("\r",c);
 }
 for(int i=0;i<choices;i++){
    init();disk[1].choice[8]=grid[i];
    play("\1\r",grid[(i+choices-2)%choices]);play("\2\r",grid[(i+2)%choices]);
    play("\3\r",grid[(i+1)%choices]);play("\4\r",grid[(i+choices-1)%choices]);
    play("\5\r",'A');play("\6\r",'Z');play("\5\3\27\r",grid[i]);
    init();events="mrrml";disk[1].choice[8]=grid[i];play("",grid[(i+1)%choices]);
    init();events="ul";systemTable.inputHandle=&fake;disk[1].choice[8]=grid[i];play("",grid[(i+choices-1)%choices]);
 }
 init();events="mbbmllml";play("",'S');check(waits==7);
 init();events="lrrlz";play("",'S');check(waits==180);
 init();events="dx";play("",'S');check(waits==182);
 init();events="dml";kind=2;play("",'S');check(waits==180);
 init();events="mmmm";play("",'S');check(waits==180);
 init();available['M']=0;play("\3\r",'C');available['C']=0;play("\2\r",'L');
 init();play("\3 \r",'S');play("\2\27",'S');
 init();play("",'S');check(waits==180);play("  \r",'S');check(waits==2);
 init();play("1\r",'S');systemTable.in=0;play("",'S');
 init();two=1;play("\r",'B');disk[2].dp[4]^=1;play("\r",'S');
 init();disk[1].dp[5]^=1;play("\r",'B');
 init();disk[1].dp[30]^=1;play("\r",'B');
 init();disk[0].dp[44]^=1;play("\r",'B');
 init();disk[1].dp[14]^=1;play("\r",'B');
 init();disk[1].dp[22]^=1;play("\r",'B');
 init();disk[1].dp[46]=1;play("\r",'B');
 init();disk[1].stamp[40]^=1;play("\r",'B');
 init();disk[0].stamp[0]^=1;play("\r",'B');
 init();disk[0].stamp[57]=disk[1].stamp[57]='_';play("\r",'B');
 init();disk[0].n=159;play("\r",'B');
 init();disk[0].n=512;play("\r",'B');
 init();badRead=1;play("\r",'B');
 init();deny=1;play("\r",'B');
 init();overflow=1;play("\r",'B');overflow=2;play("\r",'B');
 init();disk[1].m=9;play("\r",'B');disk[1].m=16;play("\r",'B');
 init();disk[1].choice[8]='s';play("\r",'B');
 init();disk[1].choice[9]='\r';play("\r",'B');
 init();available['S']=0;play("s\r",'B');
 init();available['B']=0;disk[1].m=0;play("b\r",'A');
 available['A']=0;play("\r",'S');available['S']=0;play("\r",0);check(!loads);
 init();badLoad=1;play("s",0);badLoad=2;play("s",0);
 init();disk[0].dp[2]=3;play("b",0);check(!loads);
 init();disk[0].dp[50]=3;play("b",0);check(!loads);
 init();disk[0].dp[3]=254;play("b",0);check(!loads);
 check(run(&bs,0,0,0)!=0&&run(&bs,0,disk[0].dp,choices)!=0);
 printf("PASS %d selector cases, 26 paths, arrows, Home, End, pointer, held buttons and both key cases, stored preference, media binding and failure handling.\n",tests);
 puts("Memory-only protocol stubs. No firmware state or devices touched.");return 0;
}
