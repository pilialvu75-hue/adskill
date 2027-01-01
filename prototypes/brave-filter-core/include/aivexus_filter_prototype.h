#ifndef AIVEXUS_BRAVE_FILTER_PROTOTYPE_H
#define AIVEXUS_BRAVE_FILTER_PROTOTYPE_H
#include <stddef.h>
#include <stdint.h>
#ifdef __cplusplus
extern "C" {
#endif
/* Offline prototype, not a released ABI. Caller owns readable input buffers;
   the opaque handle must remain live during every concurrent query. Free once,
   only after all users have finished. No input buffer is retained. */
typedef struct AivexusFilterCore AivexusFilterCore;
enum AivexusDecision { AIVEXUS_ALLOW=0, AIVEXUS_BLOCK_AD=1, AIVEXUS_DENY_PROTECTION=2 };
enum AivexusResource { AIVEXUS_IMAGE=1, AIVEXUS_SCRIPT=2, AIVEXUS_STYLESHEET=3,
    AIVEXUS_FONT=4, AIVEXUS_XHR=5, AIVEXUS_SUBDOCUMENT=6 };
AivexusFilterCore *adskill_filter_new(const uint8_t *rules, size_t rules_len,
                                     const uint8_t *allow, size_t allow_len);
uint8_t adskill_filter_decide(const AivexusFilterCore *core,
                             const uint8_t *source, size_t source_len,
                             const uint8_t *target, size_t target_len,
                             uint8_t resource, uint8_t get, uint8_t browser_admitted);
void adskill_filter_free(AivexusFilterCore *core);
#ifdef __cplusplus
}
#endif
#endif
