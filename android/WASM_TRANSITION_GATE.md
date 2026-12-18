# .26 transition gate: activation forbidden until qualified

Product-shaped PR #121 only packages a dormant local WASM asset. It never
runs request cancellation. The published .25 remains unchanged.

| Transition | Browser/OS evidence needed before activation | Existing evidence / what it does not establish |
|---|---|---|
| Android background and same-task resume | Trusted Android foreground loss correlated with a browser-owned state available before request evaluation, hidden-document HTTPS request, no cancel while hidden, no grant rearm on resume or lost port | PR #122 tests actual Home, trusted document visibility, loopback observer, and resume. A delayed JS visibility/port message is not a synchronous lifecycle proof. |
| Process death and restoration | Old grant absent in a distinct process, fresh worker and existing browser state; restored public document not implicitly rearmed; repeat with actual OS reclamation as well as deliberate force-stop | Cold start and forced termination are separate from OS-driven process restoration. Configuration or disk-backed state must never store grant, epoch or proof. |
| Page-created new tab / external target | Distinguish link in same tab, target=_blank/new browser tab, and external handoff; observe trusted tab/session + top commit before any evaluation; old grant must neither migrate nor be treated as active during dispatch | #119 proves page href in the same session only. Existing product denies page window targets, but denial and external handoff need an end-to-end current-APK regression before enabling any sync authorizer. |
| BFCache and reused grant | Browser-owned start/commit and trusted restored top-frame proof with previous ID, while an old/concurrent request cannot win and no consent is restored | #119 and #120 observed actual BFCache under closed conditions, no inherited consent. They do not prove all process/background/interleavings or expose Gecko WebRequest documentLifecycle. |
| Missing, late or wrong ACK | Revocation must be committed in the extension first, ACK bound to same port/token/tab/epoch; Android may not execute the pending action before ACK; malformed, late, lost or disconnected channel must fail open, no retained/recreated consent | #112 proved a real delayed-revoke race, #118 covered matching ACK and deliberate lost reply after revocation. Not equivalent to a lost request before the extension sees revoke or a process suspension. |

Required redacted artifacts: pinned engine/app commit, stock renderer version,
ordered browser/OS event records without URLs, measured TLS hit counts, and
which negative scenarios were actually reached. Never equate a green shadow
test or absence of traffic with a browser cancellation. If trustworthy
pre-request state is absent, keep the asset inactive and the existing
Mozilla ETP separate. Do not add a domain-only fallback, lengthen a deadline
or infer active state from a document ID.
