/* SPDX-License-Identifier: GPL-2.0-or-later
 * A missing Ethernet service can strand an otherwise loaded N24Air driver.
 * Never enable, replace, reorder or remove existing services. No subprocess.
 * Only a separate, confirmed action may commit a new service. See PortCases.c.
 */
enum PortResult {
    PORT_ERROR, PORT_MISSING, PORT_ACTIVE, PORT_DISABLED, PORT_EXTERNAL,
    PORT_MANUAL, PORT_CONFLICT, PORT_CHANGED, PORT_DENIED, PORT_SAVED, PORT_DONE
};
typedef struct {
    N24Readout device;
    unsigned index;
    unsigned char generation[256];
    L count;
} PortTicket;

static int portReady(const N24Readout *a) {
    return a->service && a->api==N24_API && a->owner && a->child &&
        air_device_name(a->interfaceName) && (a->state==N24_OFF ||
        a->state==N24_IDLE || a->state==N24_TIMEOUT || a->state==N24_UP);
}
static int portMatches(const PortTicket *t) {
    N24Readout now=readAir();
    return portReady(&now) && portReady(&t->device) && t->index &&
        now.owner==t->device.owner && now.child==t->device.child &&
        !strcmp(now.interfaceName,t->device.interfaceName) &&
        if_nametoindex(now.interfaceName)==t->index;
}
static int portGeneration(PortTicket *t,R prefs,int confirm) {
    API(R,SCPreferencesGetSignature,R);
    API(L,CFDataGetLength,R);
    API(const unsigned char *,CFDataGetBytePtr,R);
    R sig=SCPreferencesGetSignature(prefs);
    L n=sig?CFDataGetLength(sig):0;
    if(n<=0 || n>(L)sizeof(t->generation)) return 0;
    const unsigned char *bytes=CFDataGetBytePtr(sig);
    if(!bytes) return 0;
    if(confirm) return n==t->count && !memcmp(bytes,t->generation,(size_t)n);
    t->count=n;memcpy(t->generation,bytes,(size_t)n);
    return 1;
}
static int portEqual(R left,R right) {
    API(B,CFEqual,R,R);
    return left && right && CFEqual(left,right);
}
static L portCount(R list) {
    API(L,CFArrayGetCount,R);
    L n=list?CFArrayGetCount(list):-1;
    return n>=0 && n<=4096 ? n : -1;
}
static R portItem(R list,L i) {
    API(R,CFArrayGetValueAtIndex,R,L);
    return CFArrayGetValueAtIndex(list,i);
}
static int portIs(R iface,R name) {
    API(R,SCNetworkInterfaceGetBSDName,R);
    return iface && portEqual(SCNetworkInterfaceGetBSDName(iface),name);
}
static int portEthernet(R iface) {
    API(R,SCNetworkInterfaceGetInterfaceType,R);
    API(R,SCNetworkInterfaceGetInterface,R);
    return iface && !SCNetworkInterfaceGetInterface(iface) &&
        portEqual(SCNetworkInterfaceGetInterfaceType(iface),CF(kSCNetworkInterfaceTypeEthernet));
}
/* Refuse a wired group, a virtual interface on top of this port or an
 * unreadable inventory. A service may already exist in another location. */
static int portIndependent(R prefs,R name) {
    API(R,SCBridgeInterfaceCopyAll,R);
    API(R,SCBridgeInterfaceGetMemberInterfaces,R);
    API(R,SCBondInterfaceCopyAll,R);
    API(R,SCBondInterfaceGetMemberInterfaces,R);
    API(R,SCVLANInterfaceCopyAll,R);
    API(R,SCVLANInterfaceGetPhysicalInterface,R);
    for(unsigned kind=0;kind<3;++kind) {
        R all=kind==2?SCVLANInterfaceCopyAll(prefs):
            kind?SCBondInterfaceCopyAll(prefs):SCBridgeInterfaceCopyAll(prefs);
        L n=portCount(all);
        int ok=n>=0;
        for(L i=0;i<n && ok;++i) {
            R group=portItem(all,i);
            if(!group) { ok=0;break; }
            if(kind==2) {
                R base=SCVLANInterfaceGetPhysicalInterface(group);
                ok=base && !portIs(base,name);
            } else {
                R members=kind?SCBondInterfaceGetMemberInterfaces(group):
                    SCBridgeInterfaceGetMemberInterfaces(group);
                L length=portCount(members);
                ok=length>=0;
                for(L j=0;j<length && ok;++j) {
                    R member=portItem(members,j);
                    ok=member && !portIs(member,name);
                }
            }
        }
        drop(all);
        if(!ok) return 0;
    }
    return 1;
}
static int portDHCP(R service) {
    API(R,SCNetworkServiceCopyProtocol,R,R);
    API(B,SCNetworkProtocolGetEnabled,R);
    API(R,SCNetworkProtocolGetConfiguration,R);
    API(R,CFDictionaryGetValue,R,R);
    R ip=SCNetworkServiceCopyProtocol(service,CF(kSCNetworkProtocolTypeIPv4));
    R cfg=(ip && SCNetworkProtocolGetEnabled(ip))?SCNetworkProtocolGetConfiguration(ip):NULL;
    R method=cfg?CFDictionaryGetValue(cfg,CF(kSCPropNetIPv4ConfigMethod)):NULL;
    int dhcp=portEqual(method,CF(kSCValNetIPv4ConfigMethodDHCP));
    drop(ip);
    return dhcp;
}
static int portMember(R set,R service) {
    API(R,SCNetworkSetCopyServices,R);
    API(R,SCNetworkServiceGetServiceID,R);
    R list=SCNetworkSetCopyServices(set);
    L count=portCount(list);
    int matches=0;
    R id=SCNetworkServiceGetServiceID(service);
    for(L i=0;i<count;++i) {
        R candidate=portItem(list,i);
        if(candidate && portEqual(id,SCNetworkServiceGetServiceID(candidate))) ++matches;
    }
    drop(list);
    return matches==1;
}
/* If wanted is non-NULL, require the exact ID of the newly committed service. */
static int portStatus(R prefs,R set,R name,R label,R wanted) {
    API(R,SCNetworkServiceCopyAll,R);
    API(R,SCNetworkServiceGetInterface,R);
    API(R,SCNetworkInterfaceGetInterface,R);
    API(R,SCNetworkServiceGetServiceID,R);
    API(R,SCNetworkServiceGetName,R);
    API(B,SCNetworkServiceGetEnabled,R);
    R all=SCNetworkServiceCopyAll(prefs);
    L n=portCount(all);
    int conflict=n<0;
    R hit=NULL;
    for(L i=0;i<n && !conflict;++i) {
        R s=portItem(all,i);
        R child=s?SCNetworkServiceGetInterface(s):NULL;
        if(!child) { conflict=1;break; }
        if(portIs(child,name)) {
            if(hit || !portEthernet(child)) conflict=1;
            hit=s;
        } else if(portEqual(SCNetworkServiceGetName(s),label)) conflict=1;
        for(unsigned k=0;child && !conflict;++k) {
            child=SCNetworkInterfaceGetInterface(child);
            if(k>=15 || portIs(child,name)) conflict=1;
        }
    }
    int status=PORT_CONFLICT;
    if(!conflict && portIndependent(prefs,name)) {
        if(!hit) status=wanted?PORT_CHANGED:PORT_MISSING;
        else if(wanted && !portEqual(SCNetworkServiceGetServiceID(hit),wanted)) status=PORT_CHANGED;
        else if(!portMember(set,hit)) status=PORT_EXTERNAL;
        else if(!SCNetworkServiceGetEnabled(hit)) status=PORT_DISABLED;
        else status=portDHCP(hit)?PORT_ACTIVE:PORT_MANUAL;
    }
    drop(all);
    return status;
}
static int portSetup(PortTicket *t,int confirm) {
    API(Err,AuthorizationCreate,R,R,unsigned,R *);
    API(Err,AuthorizationFree,R,unsigned);
    API(R,SCPreferencesCreate,R,R,R);
    API(R,SCPreferencesCreateWithAuthorization,R,R,R,R);
    API(B,SCPreferencesLock,R,B);
    API(B,SCPreferencesUnlock,R);
    API(R,SCNetworkSetCopyCurrent,R);
    API(R,SCNetworkSetGetSetID,R);
    API(R,SCNetworkInterfaceCopyAll,void);
    API(R,SCNetworkServiceCreate,R,R);
    API(B,SCNetworkServiceSetName,R,R);
    API(B,SCNetworkServiceEstablishDefaultConfiguration,R);
    API(B,SCNetworkServiceGetEnabled,R);
    API(R,SCNetworkServiceGetServiceID,R);
    API(R,SCNetworkServiceGetInterface,R);
    API(B,SCNetworkSetAddService,R,R);
    API(B,SCPreferencesCommitChanges,R);
    API(B,SCPreferencesApplyChanges,R);
    int result=PORT_ERROR,locked=0,applied=0;
    R role=NULL,label=NULL,name=NULL,authRef=NULL,prefs=NULL,set=NULL,interfaces=NULL;
    R target=NULL,service=NULL,createdID=NULL,readback=NULL,current=NULL;
    if(!confirm) {
        t->count=0;
        if(!portReady(&t->device)) return PORT_CHANGED;
        t->index=if_nametoindex(t->device.interfaceName);
    }
    if(!portMatches(t) || (confirm && !t->count)) return PORT_CHANGED;
    name=string(t->device.interfaceName);
    role=string("N24Air Wireless Assistant");
    label=string("N24Air");
    if(!role || !label || !name) goto cleanup;
    if(confirm) {
        result=PORT_DENIED;
        /* No password is requested or handled by this app. Let SystemConfiguration
           request authorization through macOS, and hold the preferences lock. */
        if(AuthorizationCreate(NULL,NULL,0,&authRef)!=0 || !authRef) goto cleanup;
        prefs=SCPreferencesCreateWithAuthorization(NULL,role,NULL,authRef);
        if(!prefs || !SCPreferencesLock(prefs,0)) goto cleanup;
        locked=1;
    } else prefs=SCPreferencesCreate(NULL,role,NULL);
    result=PORT_ERROR;
    if(!prefs || !(set=SCNetworkSetCopyCurrent(prefs)) || !SCNetworkSetGetSetID(set)) goto cleanup;
    interfaces=SCNetworkInterfaceCopyAll();
    L count=portCount(interfaces);
    for(L i=0;i<count;++i) {
        R candidate=portItem(interfaces,i);
        if(portIs(candidate,name)) {
            if(target || !portEthernet(candidate)) { result=PORT_CONFLICT;goto cleanup; }
            target=candidate;
        }
    }
    if(!target || !portMatches(t)) { result=PORT_CHANGED;goto cleanup; }
    result=portStatus(prefs,set,name,label,NULL);
    if(result!=PORT_MISSING) goto cleanup;
    if(!portGeneration(t,prefs,confirm)) { result=PORT_CHANGED;goto cleanup; }
    if(!confirm) goto cleanup;
    /* No mutating calls on the scan path. Discard uncommitted changes by
       releasing this preferences session on every pre-commit failure. */
    result=PORT_ERROR;
    service=SCNetworkServiceCreate(prefs,target);
    if(!service || !SCNetworkServiceEstablishDefaultConfiguration(service) ||
       !SCNetworkServiceSetName(service,label) || !SCNetworkSetAddService(set,service) ||
       !SCNetworkServiceGetEnabled(service) || !portDHCP(service) ||
       !portMember(set,service) || !portIs(SCNetworkServiceGetInterface(service),name) ||
       !(createdID=SCNetworkServiceGetServiceID(service))) goto cleanup;
    if(!portMatches(t)) { result=PORT_CHANGED;goto cleanup; }
    if(!SCPreferencesCommitChanges(prefs)) goto cleanup;
    result=PORT_SAVED;
    applied=SCPreferencesApplyChanges(prefs);
    if(!SCPreferencesUnlock(prefs)) goto cleanup;
    locked=0;
    if(!applied || !portMatches(t)) goto cleanup;
    readback=SCPreferencesCreate(NULL,role,NULL);
    current=readback?SCNetworkSetCopyCurrent(readback):NULL;
    if(current && portEqual(SCNetworkSetGetSetID(current),SCNetworkSetGetSetID(set)) &&
       portStatus(readback,current,name,label,createdID)==PORT_ACTIVE && portMatches(t))
        result=PORT_DONE;
cleanup:
    if(locked) SCPreferencesUnlock(prefs);
    drop(current);drop(readback);drop(service);drop(interfaces);drop(set);drop(prefs);
    if(authRef) AuthorizationFree(authRef,0);
    drop(name);drop(role);drop(label);
    return result;
}
