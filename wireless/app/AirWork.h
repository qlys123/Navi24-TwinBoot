/* SPDX-License-Identifier: GPL-2.0-or-later
 * Optional single-host reachability test. Interface binding is mandatory.
 * No HTTP body, identifier, SSID, address report, or password is sent.
 */
static int testRoute(const N24Readout *a) {
    if(!air_online(a)) return 1;
    unsigned index=if_nametoindex(a->interfaceName);
    if(!index) return 2;
    struct addrinfo hints={0},*list=NULL;
    hints.ai_family=AF_UNSPEC;
    hints.ai_socktype=SOCK_STREAM;
    hints.ai_protocol=IPPROTO_TCP;
    if(getaddrinfo("www.apple.com","443",&hints,&list)!=0) return 3;
    int answer=2,attempts=0;
    for(struct addrinfo *it=list;it && attempts<4;it=it->ai_next) {
        const int v6=it->ai_family==AF_INET6;
        if(!it->ai_addr || (!(a->address & (v6?2:1))) || (!v6 && it->ai_family!=AF_INET)) continue;
        int fd=socket(it->ai_family,SOCK_STREAM,IPPROTO_TCP);
        if(fd<0) continue;
        int level=v6?IPPROTO_IPV6:IPPROTO_IP;
        int option=v6?IPV6_BOUND_IF:IP_BOUND_IF;
        unsigned verify=0; socklen_t n=sizeof(verify);
        if(setsockopt(fd,level,option,&index,sizeof(index)) ||
           getsockopt(fd,level,option,&verify,&n) || n!=sizeof(verify) || verify!=index ||
           fcntl(fd,F_SETFL,O_NONBLOCK)<0) { close(fd); continue; }
        ++attempts; answer=4;
        N24Readout before=readAir();
        if(!air_current(a,&before) || if_nametoindex(a->interfaceName)!=index) {
            close(fd);answer=1;break;
        }
        int rc=connect(fd,it->ai_addr,it->ai_addrlen);
        if(rc<0 && errno==EINPROGRESS) {
            struct pollfd p={fd,POLLOUT,0};
            if(poll(&p,1,2300)>0 && (p.revents&POLLOUT)) {
                int err=1; socklen_t count=sizeof(err);
                if(!getsockopt(fd,SOL_SOCKET,SO_ERROR,&err,&count) && !err) rc=0;
            }
        }
        close(fd);
        if(rc==0 && if_nametoindex(a->interfaceName)==index) { answer=0;break; }
    }
    freeaddrinfo(list);
    return answer;
}
enum Request { JOIN_NEW, RECALL, SAVE, DELETE_SAVED, LEAVE, ROUTE, BROWSE, CHECK_PORT, CREATE_PORT };
typedef struct {
    enum Request task;
    int result,remember;
    N24Join req;
    N24Readout snapshot;
    N24Nearby page;
    PortTicket ticket;
} Work;
static Work job;
static atomic_int progress;
static void *background(void *ptr) {
    Work *w=ptr;
    switch(w->task) {
    case RECALL:
        if(vault(READ_ITEM,&w->req)!=0) { w->result=-8;break; }
        w->result=submit(&w->req); break;
    case JOIN_NEW:
    case LEAVE: w->result=submit(&w->req); break;
    case SAVE: w->result=vault(SAVE_ITEM,&w->req); break;
    case DELETE_SAVED: w->result=vault(DELETE_ITEM,NULL); break;
    case BROWSE: w->result=nearby(&w->page); break;
    case CHECK_PORT:
    case CREATE_PORT: w->result=portSetup(&w->ticket,w->task==CREATE_PORT); break;
    case ROUTE: w->result=testRoute(&w->snapshot); break;
    }
    atomic_store(&progress,2);
    return NULL;
}
static int beginWork(const Work *w) {
    if(atomic_load(&progress)!=0) return 0;
    job=*w;
    atomic_store(&progress,1);
    pthread_t t;
    if(pthread_create(&t,NULL,background,&job)) {
        n24_wipe(&job,sizeof(job)); atomic_store(&progress,0);return 0;
    }
    pthread_detach(t);
    return 1;
}
