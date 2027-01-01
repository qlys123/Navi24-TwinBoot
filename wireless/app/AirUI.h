/* SPDX-License-Identifier: GPL-2.0-or-later */
#ifndef N24_AIR_UI_H
#define N24_AIR_UI_H
#include "../driver/AirMenu.h"
#include "../driver/AirCoex.h"
#include "../driver/AirSurvey.h"
typedef struct {
    unsigned int api,state,radio,session;
    int service,address;
    char interfaceName[16];
    unsigned survey,share;
    unsigned long long owner,child;
    unsigned long long direct,gather;
    int counted;
} N24Readout;
static inline const char *air_share(unsigned n) {
    switch(n) {
    case N24_SPLIT_PENDING:return "等待蓝牙状态";
    case N24_SPLIT_GRANT:return "蓝牙未报告，保留共享天线";
    case N24_SPLIT_NATIVE:return "由硬件报告蓝牙状态";
    case N24_SPLIT_INVALID:return "蓝牙状态读取异常";
    case N24_SPLIT_SEPARATE:return "独立天线";
    default:return "默认天线策略";
    }
}
static inline const char *air_survey(const N24Readout *a) {
    if(a->state==N24_SLEEP || a->state==N24_OFF) return "扫描暂停";
    if(a->state==N24_UP) return "安全连接已建立";
    if(a->survey>127 || !a->survey) return "等待扫描记录";
    if(a->survey&N24_SCAN_HAL) return "射频启动或切换异常";
    if(a->survey&N24_SCAN_RESTART) return "已恢复信道扫描";
    if(a->survey&N24_SCAN_PEER) return "连接准备未完成";
    if(a->survey&N24_SCAN_RX) return "已收到热点广播或响应";
    if(a->survey&N24_SCAN_VISIT) return "已切换信道，未见热点响应";
    return (a->survey&N24_SCAN_SKIP) ? "当前信道不可用" : "射频已进入扫描";
}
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
    if(!air_online(a) || !air_online(b) || a->session!=b->session ||
       !a->owner || !a->child || a->owner!=b->owner || a->child!=b->child) return 0;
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
