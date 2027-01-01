/* SPDX-License-Identifier: GPL-2.0-or-later */
#include "AirRoute.h"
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
