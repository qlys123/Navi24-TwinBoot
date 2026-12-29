/* x64 UEFI application. MS ABI per UEFI 2.10. It can only load one of
 * six fixed OpenCore paths on the volume from which it was started.
 * No variable services, file writes, disk I/O protocols or network APIs.
 */
typedef unsigned long long U;
typedef unsigned int U32;
typedef unsigned short W;
typedef unsigned char B;
typedef void *H;
typedef struct { U32 a; W b,c; B d[8]; } Guid;
typedef struct { W scan,code; } Key;
typedef struct { H reset; U (*key)(H,Key*); H wait; } Input;
typedef struct {
 H reset; U (*print)(H,const W*); H test,query,mode;
 U (*color)(H,U); U (*clear)(H); H set; U (*cursor)(H,B);
} Output;
typedef struct {U sig;U32 rev,size,crc,pad;} Header;
typedef struct {
 Header h; H slots[16]; U (*protocol)(H,Guid*,H*); H skip[5];
 U (*load)(B,H,H,H,U,H*); U (*start)(H,U*,W**);H more[4];U (*stall)(U);
} BS;
typedef struct {
 Header h; W*vendor;U32 revision;
 H inputHandle; Input*in;H outputHandle; Output*out; H errHandle,err,runtime;BS*bs;
} ST;
typedef struct {U32 rev;H parent;ST*sys;H device,path;} Loaded;
typedef struct {U rev; U (*open)(H,H*,const W*,U,U);U (*close)(H);} File;
typedef struct {U rev; U (*root)(H,H*);} FS;
static Guid loadedId={0x5b1b31a1,0x9562,0x11d2,{0x8e,0x3f,0,0xa0,0xc9,0x69,0x72,0x3b}};
static Guid pathId={0x09576e91,0x6d3f,0x11d2,{0x8e,0x39,0,0xa0,0xc9,0x69,0x72,0x3b}};
static Guid fsId={0x964e5b22,0x6459,0x11d2,{0x8e,0x39,0,0xa0,0xc9,0x69,0x72,0x3b}};
static W *const files[]={L"\\EFI\\OC\\OpenCore.efi",L"\\EFI\\N24B\\OpenCore.efi",L"\\EFI\\N24R\\OpenCore.efi",L"\\EFI\\N24W\\OpenCore.efi",L"\\EFI\\N24T\\OpenCore.efi",L"\\EFI\\N24F\\OpenCore.efi"};
static const char keys[]="ABRWTF";
static B devicePath[8192];
#define ERROR(x) (0x8000000000000000ULL|(x))
_Static_assert(__builtin_offsetof(BS,load)==200,"LoadImage");
_Static_assert(__builtin_offsetof(BS,stall)==248,"Stall");
_Static_assert(__builtin_offsetof(ST,bs)==96,"boot services");
static B has(File *root,const W*name) {
 File *f=0;
 if(!root || root->open(root,(H*)&f,name,1,0)!=0 || !f) return 0;
 f->close(f);return 1;
}
static U run(BS*bs,H self,const B*dp,int sel) {
 U n=0;
 while(n+4<sizeof(devicePath)&&dp[n]!=127) {
   U len=dp[n+2]+256U*dp[n+3];
   if(len<4||n+len+4>=sizeof(devicePath))return ERROR(2);
   n+=len;
 }
 if(dp[n]!=127||dp[n+1]!=255)return ERROR(2);
 const W *file=files[sel];
 U len=0;while(file[len])len++;
 U bytes=4+(len+1)*2;
 if(n+bytes+4>sizeof(devicePath))return ERROR(4);
 for(U i=0;i<n;++i)devicePath[i]=dp[i];
 devicePath[n++]=4;devicePath[n++]=4;devicePath[n++]=(B)bytes;devicePath[n++]=(B)(bytes>>8);
 for(U i=0;i<=len;i++) {devicePath[n++]=(B)file[i];devicePath[n++]=0;}
 devicePath[n++]=127;devicePath[n++]=255;devicePath[n++]=4;devicePath[n++]=0;
 H child=0;
 U status=bs->load(0,self,devicePath,0,0,&child);
 if(status || !child)return status?status:ERROR(14);
 return bs->start(child,0,0);
}
U efi_main(H self,ST*sys) {
 Loaded*me=0; BS*bs=sys->bs; B*dp=0;
 if(bs->protocol(self,&loadedId,(H*)&me)||!me||!me->device)return ERROR(14);
 if(bs->protocol(me->device,&pathId,(H*)&dp)||!dp)return ERROR(14);
 FS*vol=0; File*root=0; int def=0;B present[6]={1,1,0,0,0,0};
 if(!bs->protocol(me->device,&fsId,(H*)&vol)&&vol&&!vol->root(vol,(H*)&root)&&root) {
    def=has(root,L"\\EFI\\BOOT\\DEFAULT.B")?1:0;
    for(int i=2;i<6;i++)present[i]=has(root,files[i]);
    // An explicitly selected profile on the independent SATA volume wins.
    for(int i=0;i<6;i++){
        W pick[]=L"\\N24BOOT.A";
        pick[9]=(W)keys[i];
        if(present[i]&&has(root,pick)){def=i;break;}
    }
    root->close(root);
 }
 Output*o=sys->out; Input*in=sys->in;
 if(!o||!in)return run(bs,self,dp,def);
 o->color(o,7);o->clear(o);o->cursor(o,0);
 o->color(o,11);o->print(o,L"\r\n   N A V I  2 4    /    DUAL BOOT                 SEQUOIA 15\r\n");
 o->color(o,8);o->print(o,L"   ---------------------------------------------------------\r\n\r\n");
 o->color(o,15);o->print(o,L"   A   Basic display         Recovery / no Metal\r\n\r\n");
 o->color(o,14);o->print(o,L"   B   RX 6500 XT            Experimental / HackbookRadeon\r\n\r\n");
 if(present[2]){o->color(o,11);o->print(o,L"   R   Bluetooth trial       B + Realtek Bluetooth\r\n");}
 if(present[3]){o->color(o,11);o->print(o,L"   W   Wireless trial        B + native Wi-Fi profile\r\n");}
 if(present[4]){o->color(o,7);o->print(o,L"\r\n   T   Basic + Bluetooth     A + Realtek Bluetooth\r\n");}
 if(present[5]){o->color(o,7);o->print(o,L"   F   Basic + Wi-Fi         A + native Wi-Fi profile\r\n");}
 o->print(o,L"\r\n");
 o->color(o,7);o->print(o,L"   For Windows, use F12 and choose Windows Boot Manager.\r\n");
 o->print(o,L"   Press a letter, Enter to continue, or Space to pause.\r\n\r\n");
 o->color(o,15);
 int sel=def,pause=0;
 for(int t=180;t>0;t-=!pause){
   if(!pause && t%20==0){
     W line[]=L"\r   Default  A     9 s      ";
     line[13]=(W)keys[def];line[19]=(W)('0'+t/20);o->print(o,line);
   }
   Key key={0,0};
   if(in->key(in,&key)==0) {
      W c=key.code;
      int pick=-1;
      if(c>='a'&&c<='z')c=(W)(c-'a'+'A');
      for(int i=0;i<6;i++)if(present[i]&&keys[i]==c)pick=i;
      if(pick>=0){sel=pick;break;}
      if(c==13)break;
      if(c==32){pause=!pause;if(pause)o->print(o,L"\r   Paused. Space to resume.   ");}
   }
   bs->stall(50000);
 }
 o->color(o,7);o->cursor(o,1);
 o->print(o,L"\r\n   Loading  ");o->print(o,files[sel]);o->print(o,L"\r\n");
 U rc=run(bs,self,dp,sel);
 if(rc) {o->color(o,12);o->print(o,L"\r\n   Could not start OpenCore. Check the USB files and firmware.\r\n");bs->stall(6000000);o->color(o,7);}
 return rc;
}
