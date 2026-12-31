/* SPDX-License-Identifier: GPL-2.0-or-later */
#ifndef N24_AIR_UI_H
#define N24_AIR_UI_H
#include "../driver/AirMenu.h"
typedef struct {
    unsigned int api,state,radio,session;
    int service,address;
    char interfaceName[16];
} N24Readout;
static inline int air_device_name(const char *p) {
    if (!p || p[0]!='e' || p[1]!='n' || p[2]<'0' || p[2]>'9') return 0;
    unsigned i=2;
    while(i<7 && p[i]>='0' && p[i]<='9') ++i;
    return !p[i];
}
static inline int air_online(const N24Readout *a) {
    return a && a->service && a->api==N24_API && a->state==N24_UP &&
        a->session && air_device_name(a->interfaceName) && a->address;
}
static inline int air_current(const N24Readout *a,const N24Readout *b) {
    if(!air_online(a) || !air_online(b) || a->session!=b->session) return 0;
    for(unsigned i=0;i<sizeof(a->interfaceName);++i) {
        if(a->interfaceName[i]!=b->interfaceName[i]) return 0;
        if(!a->interfaceName[i]) return 1;
    }
    return 0;
}
static inline int air_ipv4(unsigned ip) {
    return (ip>>24)!=0 && (ip>>24)!=127 && (ip>>16)!=0xa9fe && (ip>>24)<224;
}
static inline int air_allow(unsigned int length,unsigned int password) {
    return length>=1 && length<=32 && password>=8 && password<=63;
}
static inline const char *air_label(const N24Readout *a) {
    if(!a->service) return "未找到 N24Air 网卡";
    if(a->api!=N24_API) return "驱动与助手版本不匹配";
    switch(a->state) {
    case N24_PICKING:return "正在查找附近的个人网络";
    case N24_IDLE:return "无线已就绪";
    case N24_OFF:return "网络服务未启用";
    case N24_LOOKING:return "正在查找指定网络";
    case N24_AUTH:return "正在认证";
    case N24_ASSOC:return "正在关联路由器";
    case N24_KEYS:return "正在完成安全连接";
    case N24_UP:return air_online(a)?"已连接并取得地址":"认证成功，等待网络地址";
    case N24_SLEEP:return "无线已休眠";
    case N24_TIMEOUT:return "连接超时，已停止尝试";
    case N24_FAULT:return "无线设备启动或配置失败";
    case N24_RECOVER:return "连接中断，正在恢复";
    default:return "正在读取驱动状态";
    }
}
#endif
