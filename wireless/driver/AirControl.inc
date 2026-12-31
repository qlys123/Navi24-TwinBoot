/* SPDX-License-Identifier: GPL-2.0-or-later
 * N24Air, 2026-12-31. Console station control for one Realtek 8922 device.
 * Included by RTWEthernetController.cpp, not the native WCL frontend.
 */

void N24AirController::airState(unsigned int state, unsigned int radio)
{
    if (airRadio != radio) {
        setProperty(N24_BAND, (unsigned long long)radio, 32);
        airRadio = radio;
    }
    if (airStatus != state) {
        setProperty(N24_STATUS, (unsigned long long)state, 32);
        airStatus = state;
    }
}

IOReturn N24AirController::setProperties(OSObject *properties)
{
    // Check the caller before transferring the work to our command gate.
    if (IOUserClient::clientHasPrivilege(current_task(), "consolesession") != kIOReturnSuccess)
        return kIOReturnNotPrivileged;
    OSDictionary *dict = OSDynamicCast(OSDictionary, properties);
    if (!dict || dict->getCount()!=1)
        return kIOReturnBadArgument;
    OSData *body = OSDynamicCast(OSData, dict->getObject(N24_COMMAND));
    if (!body || body->getLength()!=sizeof(N24Join))
        return kIOReturnBadArgument;
    if (!airLoop || isInactive()) return kIOReturnNotReady;
    N24Join request = {};
    memcpy(&request, body->getBytesNoCopy(), sizeof(request));
    IOReturn result = n24_valid(&request)
        ? airLoop->runAction(&N24AirController::airAction, this, &request)
        : kIOReturnBadArgument;
    n24_wipe(&request, sizeof(request));
    return result;
}

IOReturn N24AirController::airAction(OSObject *owner, void *value, void *, void *, void *)
{
    N24AirController *self = OSDynamicCast(N24AirController, owner);
    const N24Join *q = static_cast<const N24Join *>(value);
    if (!self || !self->airReady || !self->fHalService || !self->fNetIf ||
        self->isInactive() || !n24_valid(q)) return kIOReturnNotReady;
    if (q->command!=N24_FORGET && (!self->airEnabled || self->airAsleep))
        return kIOReturnOffline;
    return self->airApply(*q);
}

void N24AirController::airForget()
{
    airEndBrowse();
    auto *ic = fHalService->get80211Controller();
    if (ic->ic_state!=IEEE80211_S_INIT)
        ieee80211_new_state(ic, IEEE80211_S_INIT, -1);
    ieee80211_sae_clear(ic, true);
    ieee80211_disable_rsn(ic);
    ieee80211_disable_wep(ic);
    n24_wipe(ic->ic_psk, sizeof(ic->ic_psk));
    n24_wipe(ic->ic_des_essid, sizeof(ic->ic_des_essid));
    ic->ic_des_esslen = 0;
    ic->ic_flags &= ~(IEEE80211_F_DESBSSID | IEEE80211_F_PSK | IEEE80211_F_MFPR);
    // An empty, automatic ESS list must never select an unrelated open network.
    ic->ic_flags |= IEEE80211_F_AUTO_JOIN;
    n24_begin(&airWindow);
    airWanted=false;
    airState(airEnabled ? N24_IDLE : N24_OFF);
}

IOReturn N24AirController::airApply(const N24Join &req)
{
    auto *ic = fHalService->get80211Controller();
    if (req.command != N24_FORGET && (!(ic->ic_if.if_flags & IFF_RUNNING) || !ic->ic_bss || !ic->ic_media.ifm_cur))
        return kIOReturnNotReady;
    airForget();
    setProperty(N24_EPOCH,(unsigned long long)req.session,32);
    if (req.command == N24_FORGET) return kIOReturnSuccess;
    ieee80211_wpaparams params = {};
    params.i_enabled = 1;
    params.i_protos = IEEE80211_WPA_PROTO_WPA2;
    params.i_akms = req.command==N24_SAE ? IEEE80211_WPA_AKM_SAE :
        (IEEE80211_WPA_AKM_PSK | IEEE80211_WPA_AKM_SHA256_PSK);
    params.i_ciphers = params.i_groupcipher = IEEE80211_WPA_CIPHER_CCMP;
    int error = ieee80211_ioctl_setwpaparms(ic, &params);
    if (error && error!=ENETRESET) {
        airForget(); airState(N24_FAULT);
        return kIOReturnUnsupported;
    }
    if (req.command == N24_PSK) {
        static_assert(sizeof(ic->ic_psk)==32, "WPA2 station key size");
        memcpy(ic->ic_psk, req.key, sizeof(ic->ic_psk));
    } else {
        static_assert(sizeof(ic->ic_sae_password)>=sizeof(req.key), "SAE input size");
        ic->ic_sae_enabled = true;
        ic->ic_sae_password_len = req.keyLength;
        memcpy(ic->ic_sae_password, req.key, req.keyLength);
        ic->ic_flags |= IEEE80211_F_MFPR;
    }
    ic->ic_flags |= IEEE80211_F_PSK;
    ic->ic_flags &= ~IEEE80211_F_AUTO_JOIN;
    memcpy(ic->ic_des_essid, req.name, req.nameLength);
    ic->ic_des_esslen = req.nameLength;
    airWanted = true;
    airState(N24_LOOKING);
    // Request the INIT -> SCAN transition exactly once. The original
    // net80211 handler performs begin_scan after the HAL enters scan mode.
    ieee80211_new_state(ic, IEEE80211_S_SCAN, -1);
    if (ic->ic_state!=IEEE80211_S_SCAN) {
        airForget(); airState(N24_FAULT);
        return kIOReturnNotReady;
    }
    return kIOReturnSuccess;
}

void N24AirController::airTick()
{
    if (!airReady || !airEnabled || airAsleep) return;
    if (airListing && ++airBrowseTicks>=15) airEndBrowse();
    if (!airWanted) return;
    auto *ic = fHalService->get80211Controller();
    auto *node = ic->ic_bss;
    bool up = n24_carrier(ic->ic_state==IEEE80211_S_RUN, node && node->ni_port_valid,
                          ic->ic_if.if_link_state==LINK_STATE_UP);
    int decision = n24_tick(&airWindow,up);
    if (decision==N24_GIVEUP) {
        airForget();
        airState(N24_TIMEOUT);
        return;
    }
    if (decision==N24_RESTART) {
        if (ic->ic_state!=IEEE80211_S_INIT)
            ieee80211_new_state(ic, IEEE80211_S_INIT, -1);
        ieee80211_new_state(ic, IEEE80211_S_SCAN, -1);
        if (ic->ic_state!=IEEE80211_S_SCAN) {
            airForget(); airState(N24_FAULT);
            return;
        }
        airState(N24_RECOVER);
        return;
    }
    if (up) {
        unsigned int channel=0;
        if (node->ni_chan && node->ni_chan!=IEEE80211_CHAN_ANYC)
            channel=ieee80211_chan2ieee(ic,node->ni_chan);
        unsigned int phy=(node->ni_flags & IEEE80211_NODE_HE) ? 4 :
            (node->ni_flags & IEEE80211_NODE_VHT) ? 3 :
            (node->ni_flags & IEEE80211_NODE_HT) ? 2 : 1;
        airState(N24_UP,(channel & 255U) | (phy << 8));
    } else if (ic->ic_state==IEEE80211_S_RUN) airState(N24_KEYS);
    else if (ic->ic_state==IEEE80211_S_ASSOC) airState(N24_ASSOC);
    else if (ic->ic_state==IEEE80211_S_AUTH) airState(N24_AUTH);
    else airState(airWindow.linked ? N24_RECOVER : N24_LOOKING);
}
