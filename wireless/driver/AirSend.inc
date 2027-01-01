/* SPDX-License-Identifier: GPL-2.0-or-later
 * RTW89 copies the whole borrowed frame into its own skb before returning.
 * Contiguous mbufs can be read in place, including management frames. Use a
 * temporary only for a real chain. The caller owns the mbuf and node.
 */
        const size_t length=mbuf_pkthdr_len(m);
        const size_t head=mbuf_len(m);
        const uint8_t *frame=nullptr;
        uint8_t *staging=nullptr;
        if (length>=24 && length<=4096 && head<=length) {
            if (head==length) {
                frame=static_cast<const uint8_t *>(mbuf_data(m));
            } else if (head<length && mbuf_next(m)) {
                staging=static_cast<uint8_t *>(IOMalloc(length));
                if (staging && !mbuf_copydata(m,0,length,staging)) frame=staging;
            }
        }
        if (!frame || !rtw89LinuxTransmit(&owner->linuxContext,frame,length,
                                           management,softwareEncrypted)) {
            ++ifp->netStat->outputErrors;
        } else {
            ++ifp->netStat->outputPackets;
            __atomic_fetch_add(&owner->n24Submitted[staging ? 1 : 0],1ULL,__ATOMIC_RELAXED);
        }
        if (staging) IOFree(staging,length);
