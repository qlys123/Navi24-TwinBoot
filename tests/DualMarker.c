/* Test-only message for an isolated synthetic disk. No runtime, variable, I/O or driver services. */
typedef unsigned long long U;
typedef unsigned int U32;
typedef unsigned short W;
typedef unsigned char B;
typedef void *H;
typedef struct {
 H reset; U (*print)(H,const W*); H test,query,mode;
 U (*color)(H,U); U (*clear)(H); H set; U (*cursor)(H,B);
} Output;
typedef struct {U sig;U32 rev,size,crc,pad;} Header;
typedef struct { Header h; H slots[28]; U (*stall)(U); } BS;
typedef struct {
 Header h; W*vendor;U32 revision;
 H inputHandle; H in;H outputHandle; Output*out; H errHandle,err,runtime;BS*bs;
} ST;
_Static_assert(__builtin_offsetof(ST,bs)==96,"Boot Services table");
_Static_assert(__builtin_offsetof(BS,stall)==248,"Stall service");
U efi_main(H self,ST*sys){
 (void)self;
 Output *o=sys->out;
 o->color(o,7);o->clear(o);o->cursor(o,0);
 o->color(o,11);o->print(o,L"\r\n   NAVI 24    /    VIRTUAL NVMe    /    CONTROL DISK\r\n\r\n");
 o->color(o,15);o->print(o,L"   Independent test loader reached. No operating system present.\r\n");
 o->color(o,7);o->print(o,L"   This image contains synthetic partition and directory data only.\r\n");
 for(int i=0;i<20;i++)sys->bs->stall(1000000);
 return 0;
}
