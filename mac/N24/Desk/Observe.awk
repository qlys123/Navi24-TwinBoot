# Read only known fields from networksetup, ifconfig, route, DNS and power tools.
# Never echo a device identifier, an address, SSID, DNS suffix or process name.
BEGIN { split("lan wifi phone",kind," "); d4="missing"; d6="missing" }
function v4(x,    oct,i) {
    if(split(x,oct,/[.]/)!=4)return 0
    for(i=1;i<=4;i++)if(oct[i]!~/^[0-9]+$/||length(oct[i])>3||oct[i]+0>255)return 0
    return oct[1]+0>0 && oct[1]+0<224 && oct[1]+0!=127 && !(oct[1]+0==169&&oct[2]+0==254)
}
function v6(x,    a,n,i,used,compressed) {
    x=tolower(x)
    if(x!~/^[23][0-9a-f][0-9a-f][0-9a-f]:[0-9a-f:]+$/ || length(x)>39 || x~/:::/ || x~/[^:]:$/)return 0
    compressed=index(x,"::")
    if(compressed && index(substr(x,compressed+2),"::"))return 0
    n=split(x,a,/:/);used=0
    for(i=1;i<=n;i++){
        if(length(a[i])>4)return 0
        if(length(a[i])>0)used++
    }
    return compressed?used<8:used==8
}
function route_kind(x){
    if(x in dup)return "other"
    if(x in port)return port[x]
    if(x~/^utun[0-9]+$/)return "tunnel"
    return "other"
}
function route_stat(k, family,   x) {
    x=(family==4?i4:i6)
    if((family==4?n4:n6)!=1 || !x || k=="tunnel" || k=="other" || (x in dup))return "unknown"
    if(status[x]=="inactive")return "down"
    if(status[x]!="active")return "unknown"
    return ((family==4?ip4[x]:ip6[x])?"address":"noaddress")
}
# One row per known USB function in diagnostics. In the panel, emit
# counts plus a stage only when the result belongs to one target device.
function radioFinish(    matched) {
    if(!nodesSeen || nvendor!=1 || nproduct!=1)return
    matched=(vid==3034&&(pid==35106||pid==55586||pid==55587))||
            (vid==5075&&(pid==13846||pid==13847))||(vid==1161&&pid==57648)
    if(!matched)return
    radios++
    if(mode=="btcheck")printf "USB %04X:%04X\n",vid,pid
    if(nstage!=1 || nresult!=1 || !length(stage) || !length(result))return
    if((stage==12)!=(result=="verified") || (stage==13)!=(result=="resident"))return
    validBT++
    safeStage=stage
    safeResult=result
    safeHand=(nhand==1 && length(hand) && (stage>=12 || hand==0))?hand:""
}
mode=="btcheck" || mode=="btpanel" {
    if(/<class IOUSBHostDevice([,> ]|$)/){
        radioFinish()
        nodesSeen++;nvendor=nproduct=nstage=nresult=nhand=vid=pid=0;stage=result=hand=""
    } else if(/"idVendor"[[:space:]]*=/) {nvendor++;if($NF~/^[0-9]+$/&&length($NF)<=5)vid=$NF+0}
    else if(/"idProduct"[[:space:]]*=/) {nproduct++;if($NF~/^[0-9]+$/&&length($NF)<=5)pid=$NF+0}
    else if(/"N24BTHandoff"[[:space:]]*=/) {nhand++;if($0~/"N24BTHandoff"[[:space:]]*=[[:space:]]*[01][[:space:]]*$/)hand=$NF}
    else if(/"N24BTStage"[[:space:]]*=/) {nstage++;if($NF~/^([1-9]|1[0-3])$/)stage=$NF+0}
    else if(/"N24BTResult"[[:space:]]*=/) {nresult++;if($NF~/^"(verified|unconfirmed|resident)"$/)result=substr($NF,2,length($NF)-2)}
    next
}
/^#N24:(air|ports|links|route4|route6|dns|power|radio|audio|assert|usb|display|ethernet)$/ {
    part=substr($0,6);k=dev=""
    next
}
# Consume only a unique N24Air service and its direct Ethernet child.
# No radio addresses, envelope text, user-supplied names or arbitrary values.
mode=="air" {
    if(/<class [^,> ]+[,> ]/){
        controller=($0~/<class N24AirController[,> ]/)
        child=($0~/<class IOEthernetInterface[,> ]/)
        if(controller)airCount++
        if(child)children++
    } else if(controller && /"N24API"[[:space:]]*=/){
        apiFields++
        if($NF=="1")api=1
    } else if(controller && /"N24State"[[:space:]]*=/){
        statusFields++
        if($NF~/^([0-9]|10|11)$/)airCode=$NF+0
    } else if(controller && /"N24TxDirect"[[:space:]]*=/){
        ndirect++
        if($0~/"N24TxDirect"[[:space:]]*=[[:space:]]*(0|[1-9][0-9]*)[[:space:]]*$/ && length($NF)<=19)direct=$NF
    } else if(controller && /"N24TxGather"[[:space:]]*=/){
        ngather++
        if($0~/"N24TxGather"[[:space:]]*=[[:space:]]*(0|[1-9][0-9]*)[[:space:]]*$/ && length($NF)<=19)gather=$NF
    } else if(controller && /"N24Survey"[[:space:]]*=/){
        surveyFields++
        if($NF~/^[0-9]+$/ && length($NF)<=3 && $NF+0<=127)survey=$NF+0
    } else if(controller && /"N24SharePolicy"[[:space:]]*=/){
        shareFields++
        if($NF~/^[0-5]$/)share=$NF+0
    } else if(child && /"BSD Name"[[:space:]]*=/){
        bsdFields++
        if($NF~/^"en[0-9]+"$/ && length($NF)<=8)airDevice=substr($NF,2,length($NF)-2)
    }
    next
}
part=="air" {
    if(/^AirDirect=/){directN++;if($0~/^AirDirect=(0|[1-9][0-9]*)$/ && length($0)<=29)directValue=substr($0,11)}
    if(/^AirGather=/){gatherN++;if($0~/^AirGather=(0|[1-9][0-9]*)$/ && length($0)<=29)gatherValue=substr($0,11)}
    if(/^AirShare=[0-5]$/){shareMode=substr($0,10);nshare++}
    if(/^AirSurvey=[0-9]+$/&&length($0)<=13 && substr($0,11)+0<=127){scanValue=substr($0,11);nscan++}
    if(/^AirIf=en[0-9]+$/ && length($0)<=12){airName=substr($0,7);airIfCount++}
    if(/^AirState=([0-9]|10|11)$/){airStatus=substr($0,10);airStateCount++}
    next
}
mode=="web" && NR==1 && $1=="#N24:via" && NF==2 {
    src=tolower($2);family=v4(src)?4:v6(src)?6:0;next
}
part=="ports" {
    if(/^Hardware Port:/){
        k=""
        if(/^Hardware Port: (Wi-Fi|AirPort)[[:space:]]*$/)k="wifi"
        else if(/^Hardware Port: (iPhone|iPad) USB[[:space:]]*$/)k="phone"
        else if(/Ethernet/ && !/Bridge|Thunderbolt Bridge|FireWire|Bluetooth|Wi-Fi/)k="lan"
    } else if(/^Device: en[0-9]+[[:space:]]*$/ && length($2)<=6){
        if(++seen[$2]>1)dup[$2]=1
        if(k!="")port[$2]=k
        k=""
    }
    next
}
part=="links" {
    if(/^[^[:space:]]/){
        dev=""
        if($1~/^en[0-9]+:$/ && length($1)<=7){
            dev=substr($1,1,length($1)-1)
            if(++block[dev]>1)dup[dev]=1
        }
    }
    if(mode=="web" && family && ($1=="inet"||$1=="inet6") && tolower($2)==src){
        matched++;webdev=dev
    }
    if(!dev)next
    if($1=="status:" && $2~/^(active|inactive)$/){
        if(dev in status)dup[dev]=1
        status[dev]=$2
    }
    if($1=="inet"&&v4($2))ip4[dev]=1
    if($1=="inet6"&&v6($2))ip6[dev]=1
    if($1=="media:"){
        line=tolower($0)
        if(line~/[( ](2500base|2[.]5gbase)/)speed[dev]=2500
        else if(line~/[( ](10000base|10gbase)/)speed[dev]=10000
        else if(line~/[( ](5000base|5gbase)/)speed[dev]=5000
        else if(line~/[( ]1000base/)speed[dev]=1000
        else if(line~/[( ]100base/)speed[dev]=100
        else if(line~/[( ]10base/)speed[dev]=10
    }
    next
}
part=="route4" && $1=="interface:" {n4++;i4=$2;d4=route_kind($2);next}
part=="route6" && $1=="interface:" {n6++;i6=$2;d6=route_kind($2);next}
part=="dns" && $1~/^nameserver\[[0-9]+\]$/ && $2==":" && $3~/^[.0-9a-fA-F:]+(%[a-z0-9]+)?$/ {dns=1;next}
part=="power" && /^Wi-Fi Power \(en[0-9]+\): (On|Off)[[:space:]]*$/ {radio=tolower($NF);radioN++;next}
part=="radio" && /^BT=(on|off)$/ {bt=substr($0,4);btN++;next}
part=="radio" && /^BTCount=[0-9][0-9]?$/ {paired=substr($0,9);pairN++;next}
part=="audio" && /^(out|in)=(builtin|hdmi|displayport|bluetooth|ble|usb|pci|aggregate|virtual|airplay|other|none|unknown)$/ {
    split($0,values,"=");a[values[1]]=values[2];count[values[1]]++;next
}
part=="ethernet" && /^Builtin=(yes|no)$/ {builtin=substr($0,9);builtN++;next}
part=="usb" && /^BTHandoff=/ {handN++;if($0~/^BTHandoff=[01]$/)handValue=substr($0,11);next}
part=="usb" && /^BTStep=([1-9]|1[0-3])$/ {stepValue=substr($0,8);nstep++;next}
part=="usb" && /^USB=[0-9][0-9]?[0-9]?$/ {nodes=substr($0,5);usbN++;next}
part=="usb" && /^Radio=[0-9][0-9]?$/ {radioUSB=substr($0,7);usbR++;next}
part=="display" && /^Screens=[0-9][0-9]?$/ {screens=substr($0,9);displayN++;next}
part=="assert" {
    if(/^Assertions? status system-wide:/){start=1;next}
    if(/^Listed by owning process|^Kernel Assertions|^Idle sleep preventers/)start=0
    if(start && NF==2 && $1~/^(PreventUserIdleSystemSleep|PreventSystemSleep|PreventUserIdleDisplaySleep|ExternalMedia|NetworkClientActive)$/ && $2~/^[01]$/){flag[$1]=$2;flagN[$1]++}
    next
}
function emitFlag(key,title){print title "=" (flagN[key]==1?flag[key]:"?")}
END {
    if(mode=="btcheck" || mode=="btpanel"){
        radioFinish()
        if(mode=="btpanel" && nodesSeen)print "USB=" nodesSeen "\nRadio=" (radios+0)
        if(radios==1 && validBT==1){
            if(mode=="btcheck")print "N24BTStage=" safeStage "\nN24BTResult=" safeResult
            else print "BTStep=" safeStage
            if(length(safeHand))print (mode=="btcheck"?"N24BTHandoff=":"BTHandoff=") safeHand
        }
        exit
    }
    if(mode=="air"){
        if(airCount==1 && apiFields==1 && api && statusFields==1 && length(airCode)){
            print "AirState=" airCode
            if(shareFields==1 && length(share))print "AirShare=" share
            if(surveyFields==1 && length(survey))print "AirSurvey=" survey
            if(ndirect==1 && ngather==1 && length(direct) && length(gather))
                print "AirDirect=" direct "\nAirGather=" gather
            if(children==1 && bsdFields==1 && length(airDevice))print "AirIf=" airDevice
        }
        exit
    }
    if(airIfCount==1 && airStateCount==1 && !(airName in dup)){
        if(airName in port && port[airName]!="lan")dup[airName]=1
        else port[airName]="wifi"
        if(n4==1)d4=route_kind(i4)
        if(n6==1)d6=route_kind(i6)
    }
    if(mode=="web"){
        # Kept in the caller for a second comparison only. No address, network
        # name, server-supplied string or arbitrary interface may pass through.
        if(family && matched==1 && (webdev in port) && !(webdev in dup) &&
           status[webdev]=="active" && ((family==4 && n4==1 && webdev==i4 && ip4[webdev]) ||
           (family==6 && n6==1 && webdev==i6 && ip6[webdev])))print port[webdev] "/" webdev
        exit
    }
    for(d in port){
        k=port[d];total[k]++
        if((d in dup)||!(d in status)){unknown[k]=1;continue}
        if(status[d]=="active"){
            link[k]++
            if(ip4[d])four[k]++
            if(ip6[d])six[k]++
            if(ip4[d]||ip6[d])addr[k]++
            if(k=="lan")mb=speed[d]
        }
    }
    for(i=1;i<=3;i++){
        k=kind[i];value="?"
        if(total[k] && !unknown[k]){
            value=addr[k]?"address":link[k]?"link":"down"
            print k "4=" (four[k]+0) "\n" k "6=" (six[k]+0)
        }
        print k "=" value
    }
    if(!unknown["lan"]&&link["lan"]==1&&mb)print "mb=" mb
    if(n4>1)d4="ambiguous"
    if(n6>1)d6="ambiguous"
    print "default4=" d4 "\ndefault6=" d6
    print "path4=" route_stat(d4,4) "\npath6=" route_stat(d6,6)
    print "dns=" (dns?"listed":"?")
    print "internal=" (builtN==1 && !("en0" in dup) && ("en0" in port)?builtin:"?")
    print "primaryKind=" (!("en0" in dup) && ("en0" in port)?port["en0"]:"?")
    if(airStateCount==1){
        print "airState=" airStatus
        if(nshare==1)print "airShare=" shareMode
        if(nscan==1)print "airSurvey=" scanValue
        if(directN==1 && gatherN==1 && length(directValue) && length(gatherValue))
            print "airDirect=" directValue "\nairGather=" gatherValue
    }
    if(usbR==1 && radioUSB+0==1 && nstep==1){
        print "btStep=" stepValue
        if(handN==1 && length(handValue))print "btHandoff=" handValue
    }
    print "radio=" (radioN==1?radio:"?")
    print "bt=" (btN==1?bt:"?")
    print "paired=" (btN==1&&bt=="on"&&pairN==1?paired+0:"?")
    print "out=" (count["out"]==1?a["out"]:"?") "\nin=" (count["in"]==1?a["in"]:"?")
    print "usb=" (usbN==1?nodes+0:"?") "\nusbBt=" (usbR==1?radioUSB+0:"?")
    print "display=" (displayN==1?screens+0:"?")
    emitFlag("PreventUserIdleSystemSleep","idle")
    emitFlag("PreventSystemSleep","system")
    emitFlag("PreventUserIdleDisplaySleep","screen")
    emitFlag("ExternalMedia","external")
    emitFlag("NetworkClientActive","client")
}
