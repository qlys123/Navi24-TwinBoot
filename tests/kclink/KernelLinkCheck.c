/* Offline ABI/relocation test against a read-only, local copy of a boot KC.
 * No kernel/quirk patches, persistent output, firmware, hardware or networking.
 * Uses OpenCorePkg 1.0.8 under BSD-3-Clause (TestKextInject API sequence).
 */
#include <Library/DebugLib.h>
#include <Library/MemoryAllocationLib.h>
#include <Library/OcAppleKernelLib.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
typedef struct {
  const char *name; char plistPath[768],exePath[768],path[190],exec[108];
  UINT8 *data; CHAR8 *info; UINT32 dataSize,infoSize;
} Module;
static Module module[24];
static void *read_input(const char *path, UINT32 *size, UINT32 limit,UINT32 add) {
  FILE *f=fopen(path,"rb");
  if(!f || fseek(f,0,SEEK_END)) { fprintf(stderr,"missing input\n");exit(5); }
  long length=ftell(f);
  if(length<1 || (unsigned long)length>limit || fseek(f,0,SEEK_SET)) exit(6);
  unsigned char *buf=calloc((size_t)length+add+1,1);
  if(!buf || fread(buf,1,length,f)!=(size_t)length || fclose(f))exit(7);
  *size=(UINT32)length;
  return buf;
}
#define CHECK(op) do { EFI_STATUS rc=(op); if(EFI_ERROR(rc)) { printf("FAIL step %d rc=%llx\n",__LINE__,(unsigned long long)rc); return 9; } } while(0)
int main(int argc,char **argv) {
  setvbuf(stdout,NULL,_IONBF,0);
  if(argc<4 || argc>50 || (argc-2)%2) return 1;
  UINT32 count=(argc-2)/2,ri=PRELINK_INFO_RESERVE_SIZE,re=0;
  for(UINT32 i=0;i<count;++i){
    Module *m=module+i;
    m->name=argv[2*i+3];const char *root=argv[2*i+2];
    if(!m->name[0] || strlen(m->name)>72 || strspn(m->name,"0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz")!=strlen(m->name) || strlen(root)>510) return 2;
    snprintf(m->plistPath,sizeof(m->plistPath),"%s/%s.kext/Contents/Info.plist",root,m->name);
    snprintf(m->exePath,sizeof(m->exePath),"%s/%s.kext/Contents/MacOS/%s",root,m->name,m->name);
    snprintf(m->path,sizeof(m->path),"/Library/Extensions/%s.kext",m->name);
    snprintf(m->exec,sizeof(m->exec),"Contents/MacOS/%s",m->name);
    m->info=read_input(m->plistPath,&m->infoSize,2*1024*1024,0);
    if(strcmp(m->name,"B550Ports"))m->data=read_input(m->exePath,&m->dataSize,32*1024*1024,0);
    CHECK(PrelinkedReserveKextSize(&ri,&re,m->infoSize,m->data,m->dataSize,FALSE));
  }
  UINT32 extra=KcGetSegmentFixupChainsSize(re),orig=0;
  if(!extra || (UINT64)ri+re+extra>160*1024*1024)return 4;
  UINT32 add=ri+re+extra+4*1024*1024;
  UINT8 *buf=read_input(argv[1],&orig,128*1024*1024,add);
  PRELINKED_CONTEXT ctx;
  CHECK(PrelinkedContextInit(&ctx,buf,orig,orig+add,FALSE));
  if(!ctx.IsKernelCollection) return 12;
  CHECK(PrelinkedInjectPrepare(&ctx,extra,re));
  for(UINT32 i=0;i<count;++i) {
    Module *m=module+i;
    CHAR8 ver[MAX_INFO_BUNDLE_VERSION_KEY_SIZE]={0};
    printf("Checking %s\n",m->name);
    UINT32 before=ctx.PrelinkedSize;
    CHECK(PrelinkedInjectKext(&ctx,NULL,m->path,m->info,m->infoSize,m->data?m->exec:NULL,m->data,m->dataSize,ver));
    if(m->data && ctx.PrelinkedSize<=before) return 14;
    printf("OK %s executable_bytes=%u aligned_growth=%u\n",m->name,m->dataSize,ctx.PrelinkedSize-before);
  }
  CHECK(PrelinkedInjectComplete(&ctx));
  PrelinkedContextFree(&ctx);
  free(buf);
  for(UINT32 i=0;i<count;++i){free(module[i].info);free(module[i].data);}
  printf("PASS read-only KC link, %u modules\n",count);
  return 0;
}
