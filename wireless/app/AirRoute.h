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
    // Keep DNS preference, but interleave families so four answers of the
    // same family cannot exhaust the budget before a working fallback.
    struct addrinfo *peers[2][4]={{0}};
    unsigned counts[2]={0},seen[2]={0},next=0;
    for(struct addrinfo *it=list;it;it=it->ai_next) {
        const int v6=it->ai_family==AF_INET6;
        if(!it->ai_addr || (!v6 && it->ai_family!=AF_INET) || !(a->address&(1<<v6)) ||
           counts[v6]>=4 || it->ai_addrlen!=(v6?sizeof(struct sockaddr_in6):sizeof(struct sockaddr_in)) ||
           it->ai_addr->sa_family!=it->ai_family) continue;
        unsigned j=0;
        while(j<counts[v6] && memcmp(peers[v6][j]->ai_addr,it->ai_addr,it->ai_addrlen))++j;
        if(j!=counts[v6]) continue;
        if(!(counts[0]+counts[1])) next=(unsigned)v6;
        peers[v6][counts[v6]++]=it;
    }
    int answer=(counts[0]+counts[1])?2:5,attempts=0;
    while(attempts<4) {
        if(seen[next]>=counts[next])next^=1;
        if(seen[next]>=counts[next])break;
        const unsigned v6=next;
        next^=1;
        struct addrinfo *it=peers[v6][seen[v6]++];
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
        if(!air_current(a,&before) || !(before.address&(1<<v6)) || if_nametoindex(a->interfaceName)!=index) {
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
        if(rc==0) {
            const N24Readout after=readAir();
            answer=(air_current(a,&after) && (after.address&(1<<v6)) &&
                    if_nametoindex(a->interfaceName)==index) ? (v6?6:0) : 1;
            break;
        }
    }
    freeaddrinfo(list);
    return answer;
}
