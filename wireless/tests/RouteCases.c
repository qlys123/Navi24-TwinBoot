/* SPDX-License-Identifier: GPL-2.0-or-later
 * Synthetic DNS and TCP. No host sockets or network changes.
 */
#include <assert.h>
#include <stdio.h>
#include <stdint.h>
#include <errno.h>
#include <string.h>
#include "../app/AirUI.h"
enum { AF_UNSPEC,AF_INET,AF_INET6,SOCK_STREAM,IPPROTO_TCP,IPPROTO_IPV6,IPPROTO_IP,
       IPV6_BOUND_IF,IP_BOUND_IF,F_SETFL,O_NONBLOCK,POLLOUT,SOL_SOCKET,SO_ERROR };
typedef unsigned socklen_t;
struct sockaddr {int sa_family,id;};
struct sockaddr_in {struct sockaddr a;unsigned pad[2];};
struct sockaddr_in6 {struct sockaddr a;unsigned pad[5];};
struct addrinfo {
    int ai_family,ai_socktype,ai_protocol;
    struct sockaddr *ai_addr;
    socklen_t ai_addrlen;
    struct addrinfo *ai_next;
};
struct pollfd {int fd,events,revents;};
static struct sockaddr_in6 raw[12];
static struct addrinfo rec[12];
static N24Readout a;
static int active,idx,okType,jitter,dnsFailed,sent,tries[8],opened,released,reports,bindFailed,polled;
static int fake_getaddrinfo(const char *url,const char *port,struct addrinfo *h,struct addrinfo **lst) {
    assert(!strcmp(url,"www.apple.com") && !strcmp(port,"443"));
    assert(h->ai_family==AF_UNSPEC && h->ai_protocol==IPPROTO_TCP && h->ai_socktype==SOCK_STREAM);
    *lst=dnsFailed?NULL:rec;return dnsFailed;
}
static void fake_free(struct addrinfo *r){assert(r==rec);++released;}
static unsigned interfaceIndex(const char *name){assert(!strcmp(name,"en4"));return jitter==3 && sent?19u:11u;}
static N24Readout readAir(void){
    N24Readout b=a;reports++;
    if(jitter==1 || (jitter==2 && sent)) ++b.child;
    if(jitter==4 && sent)b.address=2;
    return b;
}
static int fake_socket(int domain,int type,int proto) {
    assert(!active && (domain==AF_INET || domain==AF_INET6) && type==SOCK_STREAM && proto==IPPROTO_TCP);
    active=domain;opened++;idx=0;return 71;
}
static void opts(int fd,int level,int opt,unsigned size){
    assert(fd==71 && active && size==sizeof(unsigned));
    assert(level==(active==AF_INET6?IPPROTO_IPV6:IPPROTO_IP) &&
           opt==(active==AF_INET6?IPV6_BOUND_IF:IP_BOUND_IF));
}
static int bindOpt(int fd,int level,int opt,unsigned *n,socklen_t z) {
    opts(fd,level,opt,z);assert(*n==11);idx=11;return bindFailed==1;
}
static int readOpt(int fd,int level,int opt,void *dst,socklen_t *z) {
    if(level==SOL_SOCKET){assert(opt==SO_ERROR && fd==71);*(int *)dst=active==okType?0:1;return 0;}
    opts(fd,level,opt,*z);
    *(unsigned *)dst=bindFailed==2?15:11;if(bindFailed==3)*z=0;return 0;
}
static int nonblock(int fd,int flag,int value){
    assert(fd==71 && flag==F_SETFL && value==O_NONBLOCK);return bindFailed==4?-1:0;
}
static int fake_connect(int fd,struct sockaddr *addr,socklen_t size){
    assert(fd==71 && active==addr->sa_family && idx==11 && sent<4);
    assert(size==(active==AF_INET6?sizeof(struct sockaddr_in6):sizeof(struct sockaddr_in)));
    tries[sent++]=addr->id;
    if(polled){errno=EINPROGRESS;return -1;}
    errno=ECONNREFUSED;return okType==active?0:-1;
}
static int fake_poll(struct pollfd *p,int count,int timeout){
    assert(p->fd==71 && count==1 && timeout==2300 && p->events==POLLOUT);
    p->revents=POLLOUT;return polled==1;
}
static void finish(int fd){assert(fd==71 && active);active=0;--opened;}
#define if_nametoindex interfaceIndex
#define getaddrinfo fake_getaddrinfo
#define freeaddrinfo fake_free
#define socket fake_socket
#define setsockopt bindOpt
#define getsockopt readOpt
#define fcntl nonblock
#define connect fake_connect
#define poll fake_poll
#define close finish
#include "../app/AirRoute.h"
static void reset(unsigned lead,int capability) {
    a=(N24Readout){.api=N24_API,.state=N24_UP,.session=78,.service=1,.address=capability,
                   .interfaceName="en4",.owner=11,.child=12};
    assert(!active && !opened);
    for(int i=0;i<12;i++){
        raw[i].a.sa_family=rec[i].ai_family=(int)(i<6?lead:3-lead);
        raw[i].a.id=i+1;
        rec[i].ai_addr=&raw[i].a;
        rec[i].ai_addrlen=rec[i].ai_family==AF_INET6?sizeof(struct sockaddr_in6):sizeof(struct sockaddr_in);
        rec[i].ai_next=i<11?&rec[i+1]:NULL;
    }
    released=sent=reports=dnsFailed=jitter=bindFailed=okType=polled=0;
}
int main(void) {
    unsigned attempts=0;
    for(int first=1;first<=2;first++)for(int caps=1;caps<=3;caps++)
    for(int works=0;works<=2;works++)for(int wait=0;wait<3;wait++)
    for(int fail=0;fail<=4;fail++){
        reset(first,caps);okType=works;polled=wait;bindFailed=fail;
        const int success=wait!=2 && (works&caps);
        int rc=testRoute(&a);
        assert(released==1 && !opened);
        if(fail)assert(rc==2 && !sent && !reports);
        else if(success) {
            assert(rc==(works==2?6:0));
            assert(sent==1+(caps==3 && works!=first));
            assert(tries[0]==((first&caps)?1:7));
        } else {
            assert(rc==4 && sent==4);
            if(caps==3)assert(tries[0]==1 && tries[1]==7 && tries[2]==2 && tries[3]==8);
        }
        ++attempts;
    }
    for(int change=1;change<=4;change++){
        reset(1,3);okType=1;jitter=change;
        assert(testRoute(&a)==1 && sent==(change!=1) && !opened && released==1);
    }
    reset(2,3);dnsFailed=1;assert(testRoute(&a)==3 && !sent && !released);
    reset(2,1);rec[5].ai_next=NULL;assert(testRoute(&a)==5 && !sent && released==1);
    reset(2,3);rec[0].ai_addr=NULL;rec[1].ai_addrlen=1;raw[2].a.sa_family=AF_INET;
    raw[4].a.id=4;assert(testRoute(&a)==4 && tries[0]==4 && tries[2]==6 && !opened && released==1);
    puts("PASS wireless IPv4/IPv6 fallback, duplicate results, malformed replies, timeout, binding readback and stale links. Mock sockets only.");
    assert(attempts==270);
}
