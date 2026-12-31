/* SPDX-License-Identifier: BSD-3-Clause */

/* UI values only. No platform I/O or framework calls. */
typedef signed char B;
typedef struct { long tag,selected,state,ready,items;char content[768]; } Item;
static Item controls[48]; static int countUI,dialogs,settingsCalls;
static Item *ui(R p){CHECK(p);return (Item *)p;}
static R fresh(long tag){CHECK(countUI<48);controls[countUI].tag=tag;return &controls[countUI++];}
static intptr_t getui(R p,const char *n){
 if(!strcmp(n,"tag"))return ui(p)->tag;
 if(!strcmp(n,"state")||!strcmp(n,"authorizationStatus"))return ui(p)->state;
 if(!strcmp(n,"indexOfSelectedItem"))return ui(p)->selected;
 if(!strcmp(n,"removeAllItems")){ui(p)->items=0;return 0;}
 if(!strcmp(n,"requestWhenInUseAuthorization")){dialogs++;return 0;}
 if(!strcmp(n,"runModal")){dialogs++;return 0;}
 CHECK(0);return 0;
}
static void title(R p,const char *t){CHECK(p&&t&&strlen(t)<760);snprintf(ui(p)->content,sizeof(ui(p)->content),"%s",t);}
static void setui(R p,const char *n,R v){
 if(!strcmp(n,"addItemWithTitle:")){ui(p)->items++;return;}
 if(!strcmp(n,"setTitle:")||!strcmp(n,"setMessageText:")||!strcmp(n,"setInformativeText:")){title(p,(const char *)v);return;}
 CHECK(0);
}
static R objui(R p,const char *n){
 if(!strcmp(n,"UTF8String"))return ui(p)->content;
 if(!strcmp(n,"stringValue")||!strcmp(n,"alloc")||!strcmp(n,"init"))return p;
 CHECK(0);return NULL;
}
#define O(o,m) objui(o,m)
#define M0(t,o,n) ((t)getui(o,n))
#define NUM(o,n,v) do{CHECK(!strcmp(n,"selectItemAtIndex:"));ui(o)->selected=(v);}while(0)
#define FLAG(o,n,v) do{CHECK(!strcmp(n,"setEnabled:"));ui(o)->ready=!!(v);}while(0)
#define SET(o,n,v) setui((o),(n),(v))
#define str(s) ((R)(s))
#define cls(s) (&controls[47])
#define act(x) press(NULL,NULL,(x))
#define status(p,t) CHECK(strstr(ui(p)->content,(t))!=NULL)
