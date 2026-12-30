/* x64 UEFI application. MS ABI per UEFI 2.10. It can only load one of
 * twelve fixed OpenCore paths on the volume from which it was started.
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
 Header h; H slots[16]; U (*protocol)(H,Guid*,H*); H skip[2];
 U (*locate)(U32,Guid*,H,U*,H*);H pad[2];
 U (*load)(B,H,H,H,U,H*); U (*start)(H,U*,W**);H more[4];U (*stall)(U);
} BS;
typedef struct {
 Header h; W*vendor;U32 revision;
 H inputHandle; Input*in;H outputHandle; Output*out; H errHandle,err,runtime;BS*bs;
} ST;
typedef struct {U32 rev;H parent;ST*sys;H device,path;} Loaded;
typedef struct {U rev; U (*open)(H,H*,const W*,U,U);U (*close)(H);H del;U (*read)(H,U*,H);} File;
typedef struct {U rev; U (*root)(H,H*);} FS;
static Guid loadedId={0x5b1b31a1,0x9562,0x11d2,{0x8e,0x3f,0,0xa0,0xc9,0x69,0x72,0x3b}};
static Guid pathId={0x09576e91,0x6d3f,0x11d2,{0x8e,0x39,0,0xa0,0xc9,0x69,0x72,0x3b}};
static Guid fsId={0x964e5b22,0x6459,0x11d2,{0x8e,0x39,0,0xa0,0xc9,0x69,0x72,0x3b}};
static W *const files[]={L"\\EFI\\OC\\OpenCore.efi",L"\\EFI\\N24B\\OpenCore.efi",L"\\EFI\\N24R\\OpenCore.efi",L"\\EFI\\N24W\\OpenCore.efi",L"\\EFI\\N24T\\OpenCore.efi",L"\\EFI\\N24F\\OpenCore.efi",
  L"\\EFI\\N24S\\OpenCore.efi",L"\\EFI\\N24M\\OpenCore.efi",L"\\EFI\\N24C\\OpenCore.efi",L"\\EFI\\N24L\\OpenCore.efi",L"\\EFI\\N24K\\OpenCore.efi",L"\\EFI\\N24H\\OpenCore.efi",
  L"\\EFI\\N24V\\OpenCore.efi",L"\\EFI\\N24G\\OpenCore.efi",L"\\EFI\\N24E\\OpenCore.efi",L"\\EFI\\N24D\\OpenCore.efi",L"\\EFI\\N24P\\OpenCore.efi",L"\\EFI\\N24N\\OpenCore.efi",
  L"\\EFI\\N24J\\OpenCore.efi",L"\\EFI\\N24Y\\OpenCore.efi"};
static const char keys[]="ABRWTFSMCLKHVGEDPNJY";
enum { choices=sizeof(keys)-1 };
_Static_assert(choices==sizeof(files)/sizeof(*files),"menu entry table");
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
_Static_assert(__builtin_offsetof(BS,locate)==176,"LocateHandle");
_Static_assert(__builtin_offsetof(File,read)==32,"File.Read");
static H volumes[128];
static B note[512],otherNote[512];
static B same(const B*a,const B*b,U n){
 for(U i=0;i<n;i++)if(a[i]!=b[i])return 0;
 return 1;
}
static U get(File *root,const W*path,B *out,U cap) {
 File *f=0;U size=cap;
 if(!root || root->open(root,(H*)&f,path,1,0)!=0 || !f)return 0;
 U rc=f->read(f,&size,out);f->close(f);
 return rc||size>=cap?0:size;
}
static U word64(const B*p){
 U v=0;for(int i=7;i>=0;i--)v=(v<<8)|p[i];return v;
}
// Reject short-form, expanded or non-GPT media descriptors. These are
// fixed LBAs for the 512-byte direct layout, not physical disk numbers.
static U geometry(const B*dp,U start,U size){
 U n=0;
 if(!dp)return 0;
 while(n+4<=4096){
   const B*q=dp+n;
   U len=q[2]+256U*q[3];
   if(len<4||n+len>4096||q[0]==127)return 0;
   if(q[0]==4){
     if(n+len+4>4096||q[1]!=1||len!=42||q[40]!=2||q[41]!=2||word64(q+8)!=start||word64(q+16)!=size)return 0;
     if(q[42]!=127||q[43]!=255||q[44]!=4||q[45]!=0)return 0;
     return n;
   }
   n+=len;
 }
 return 0;
}
// The EFI hard-drive media node stores the partition GUID in binary,
// with its first three fields little-endian. The receipt is canonical text.
static int hex(B c){
 if(c>='0'&&c<='9')return c-'0';
 if(c>='a'&&c<='f')return 10+c-'a';
 return -1;
}
static B partition(const B*node,const B*text){
 static const B order[16]={3,2,1,0,5,4,7,6,8,9,10,11,12,13,14,15};
 int pos=0,nz=0;
 for(int i=0;i<16;i++){
    if((i==4||i==6||i==8||i==10)&&text[pos++]!='-')return 0;
    int a=hex(text[pos++]),b=hex(text[pos++]);
    if(a<0||b<0||node[24+order[i]]!=16*a+b)return 0;
    nz|=a|b;
 }
 return nz!=0&&text[pos]=='\n';
}
static int preference(BS*bs,File *root,const B*dp,const B*present){
 U prefix=geometry(dp,524288,1048576);
 if(!prefix)return -1;
 U len=get(root,L"\\N24DISK.TXT",note,sizeof(note));
 if(len<160||!same(note,(const B*)"N24-SATA-11\n",12)||!partition(dp+prefix,note+49))return -1;
 U size=sizeof(volumes);
 if(bs->locate(2,&fsId,0,&size,volumes)||size>sizeof(volumes)||size%sizeof(H))return -1;
 int pick=-1;
 for(U i=0;i<size/sizeof(H);i++){
   B *here=0;FS *fs=0;File *s=0;
   if(bs->protocol(volumes[i],&pathId,(H*)&here)||geometry(here,1572864,50331648)!=prefix||!same(dp,here,prefix)||!partition(here+prefix,note+86))continue;
   if(bs->protocol(volumes[i],&fsId,(H*)&fs)||!fs||fs->root(fs,(H*)&s)||!s)continue;
   B choice[16];
   U nb=get(s,L"\\N24DISK.TXT",otherNote,sizeof(otherNote));
   U count=(nb==len&&same(note,otherNote,len))?get(s,L"\\N24MODE.TXT",choice,sizeof(choice)):0;
   s->close(s);
   if(count!=10||!same(choice,(const B*)"N24MODE=",8)||choice[9]!='\n')continue;
   for(int k=0;k<choices;k++)if(present[k]&&choice[8]==keys[k]){
     if(pick>=0)return -1;
     pick=k;
   }
 }
 return pick;
}
static U run(BS*bs,H self,const B*dp,int sel) {
 if(!dp||sel<0||sel>=choices)return ERROR(2);
 U n=0;
 while(n+4<sizeof(devicePath)&&dp[n]!=127) {
   U len=dp[n+2]+256U*dp[n+3];
   if(len<4||n+len+4>=sizeof(devicePath))return ERROR(2);
   n+=len;
 }
 if(!n||dp[n]!=127||dp[n+1]!=255||dp[n+2]!=4||dp[n+3]!=0)return ERROR(2);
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
 FS*vol=0; File*root=0; int def=0;B present[choices]={1,1};
 if(!bs->protocol(me->device,&fsId,(H*)&vol)&&vol&&!vol->root(vol,(H*)&root)&&root) {
    def=has(root,L"\\EFI\\BOOT\\DEFAULT.B")?1:0;
    for(int i=0;i<choices;i++)present[i]=has(root,files[i]);
    // An explicitly selected profile on the independent SATA volume wins.
    for(int i=0;i<choices;i++){
        W pick[]=L"\\N24BOOT.A";
        pick[9]=(W)keys[i];
        if(present[i]&&has(root,pick)){def=i;break;}
    }
    int remembered=preference(bs,root,dp,present);
    if(remembered>=0)def=remembered;
    root->close(root);
    if(!present[def]){
       // A broken default must not force an experimental driver, or trigger
       // an arbitrary alternate profile. Prefer known basic-display paths.
       if(present[0])def=0;
       else if(present[6])def=6;
       else return ERROR(14);
    }
 }
 Output*o=sys->out; Input*in=sys->in;
 if(!o||!in)return run(bs,self,dp,def);
 o->color(o,7);o->clear(o);o->cursor(o,0);
 o->color(o,11);o->print(o,L"\r\n   N A V I   2 4     /     DUAL BOOT                   SEQUOIA 15\r\n");
 o->color(o,8);o->print(o,L"   --------------------------------------------------------------\r\n\r\n");
 o->color(o,15);
 o->print(o,present[0]?L"   A   Basic display             ":L"   A   unavailable               ");
 o->print(o,present[1]?L"B   RX 6500 XT  /  experimental\r\n":L"B   unavailable\r\n");
 if(present[2]&&present[4]){o->color(o,11);o->print(o,L"   T   Basic + Bluetooth         R   GPU + Bluetooth\r\n");}
 if(present[3]&&present[5]){o->color(o,11);o->print(o,L"   F   Basic + Wi-Fi trial       W   GPU + Wi-Fi trial\r\n");}
 if(present[6]&&present[7]){
    o->color(o,14);o->print(o,L"\r\n   COMPATIBILITY    /    use after testing the normal profile\r\n");
    o->color(o,15);o->print(o,L"\r\n   S   Minimal display only      M   Minimal + alternate UEFI map\r\n");
    if(present[8]&&present[9])o->print(o,L"   C   Basic + alternate audio   L   GPU + alternate audio\r\n");
    if(present[10]&&present[11])o->print(o,L"   K   Basic + BLE keyboard      H   GPU + BLE keyboard\r\n");
    if(present[12]&&present[13])o->print(o,L"   V   Basic + 1080p boot        G   GPU + 1080p boot\r\n");
    if(present[14]){
       o->print(o,L"   E   Original GPU + old LAN");
       if(present[15])o->print(o,L"    D   GPU + delayed audio");
       o->print(o,L"\r\n");
    }
    if(present[16]){
       o->print(o,L"   P   GPU + CPU sensors (RO)");
       if(present[17])o->print(o,L"    N   GPU + Wi-Fi only");
       o->print(o,L"\r\n");
    }
    if(present[18]||present[19]){
       o->print(o,present[18]?L"   J   BT + no idle request      ":L"                                 ");
       if(present[19])o->print(o,L"Y   Wi-Fi compatibility");
       o->print(o,L"\r\n");
    }
    o->color(o,7);o->print(o,L"\r\n   S / M omit add-on network, USB map and onboard audio drivers.\r\n");
 }
 o->color(o,7);o->print(o,L"\r\n   For Windows, use F12 and choose Windows Boot Manager.\r\n");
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
      for(int i=0;i<choices;i++)if(present[i]&&keys[i]==c)pick=i;
      if(pick>=0){sel=pick;break;}
      if(c==13)break;
      if(c==32){pause=!pause;if(pause)o->print(o,L"\r   Paused. Space to resume.   ");}
   }
   bs->stall(50000);
 }
 o->color(o,7);o->cursor(o,1);
 o->print(o,L"\r\n   Loading  ");o->print(o,files[sel]);o->print(o,L"\r\n");
 U rc=run(bs,self,dp,sel);
 if(rc) {o->color(o,12);o->print(o,L"\r\n   Could not start OpenCore. Check the boot media and firmware.\r\n");bs->stall(6000000);o->color(o,7);}
 return rc;
}
