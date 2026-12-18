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

## Measured Android background counterexample

[PR #122, run 50235014620](https://github.com/pilialvu75-hue/adskill/actions/runs/50235014620),
commit 43a523b, compared fresh emulator sessions. Android Home moved the actual
Activity out of foreground. A browser-trusted visibility event from the
genuinely hidden document triggered a real image request at the controlled
TLS server before resuming the task. The unmodified observer retired the
grant in time for its sample. When the same revoke receiver was deliberately
delayed, the original valid-WASM shadow match remained true while the
document was hidden. WebRequest had no lifecycle field in either trial.
All packets were still allowed, since this was only an observer. The deliberate
delay establishes reachability, not frequency under normal Android scheduling.

Same-task resume stayed in the same PID and did not recover a grant. Forced
termination produced a distinct PID and no grant on the new document; it
did not exercise Android reclaiming and restoring tasks under memory pressure.
A genuine target=_blank exit attempt neither left the browser Activity nor
reached the controlled destination. That is evidence for ordinary denied
targets, not external-intent app handoff or browser cross-process restoration.

**Activation remains blocked.** Android-to-extension retirement alone cannot
provide the missing pre-request lifecycle property, even with ACK on the
explicit pause and tab controls. A viable engine-side current-visible-
document guard (or reliable atomic equivalent) must be demonstrated against
both spontaneous background and browser transitions. The .26 product-shaped
asset stays dormant; no release changes.
