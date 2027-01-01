/* SPDX-License-Identifier: GPL-2.0-or-later
 * Read-only aggregate counts. These prove submission, not delivery. Sample
 * once after the first second and then at most once per five watchdog ticks.
 */
if (!owner->n24Sample) {
    auto *controller=owner->getController();
    if (controller) {
        for (unsigned i=0;i<2;++i) {
            const auto value=__atomic_load_n(&owner->n24Submitted[i],__ATOMIC_RELAXED);
            if ((value!=owner->n24Previous[i] || !(owner->n24Sampled & (1u<<i))) &&
                controller->setProperty(i?"N24TxGather":"N24TxDirect",uint64_t(value),64)) {
                owner->n24Previous[i]=value;
                owner->n24Sampled|=(1u<<i);
            }
        }
    }
}
owner->n24Sample=(owner->n24Sample+1)%5;
