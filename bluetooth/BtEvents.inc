// SPDX-License-Identifier: GPL-3.0-only
// Receive only. A single deadline covers every status, interrupt and wait.
// A cleared interrupt stall can re-arm one read. Never resend the command.
    uint8_t evtBuf[CMD_BUF_MAX_SIZE];
    bool retried=false;
    for (unsigned i=0;i<16;++i) {
        uint32_t got=0;
        uint64_t elapsed=0;
        absolutetime_to_nanoseconds(mach_absolute_time()-start,&elapsed);
        if (elapsed/1000000ULL>=timeout) return false;
        uint32_t remaining=timeout-static_cast<uint32_t>(elapsed/1000000ULL);
        ret=m_pUSBDeviceController->interruptPipeRead(evtBuf,sizeof(evtBuf),&got,remaining);
        if (ret!=kIOReturnSuccess) {
            if (ret==kIOUSBPipeStalled) {
                if (retried || !m_pUSBDeviceController->n24ClearInterruptStall()) {
                    m_n24Stop=true;
                    return false;
                }
                retried=true;
                continue;
            }
            if (ret==kIOReturnNotAttached || ret==kIOReturnNoDevice) m_n24Stop=true;
            return false;
        }
        absolutetime_to_nanoseconds(mach_absolute_time()-start,&elapsed);
        if (elapsed/1000000ULL>timeout) return false;
        int action=N24BT::event(evtBuf,got,opcode,respBufSize);
        if (action==N24BT::Stop) {m_n24Stop=true;return false;}
        if (action==N24BT::Ignore) continue;
        uint32_t count=got-HCI_CMD_COMPLETE_HDR_SIZE;
        if (!respPayload || !respPayloadLen) return false;
        memcpy(respPayload,evtBuf+HCI_CMD_COMPLETE_HDR_SIZE,count);
        *respPayloadLen=count;
        return true;
    }
    return false;
