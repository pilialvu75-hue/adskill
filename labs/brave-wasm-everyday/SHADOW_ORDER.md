# Gecko 162 .26 shadow grant evidence

No WebRequest cancellation is enabled by this prototype. It gates an in-memory
WASM observation on a native QA button, the live browser-owned top document
(sender, exact ID, getFrame and commit equality checked before arming), and a
grant epoch. A navigation start invalidates the epoch; a delayed proof cannot
rearm after revocation. Requests use the source and type from Gecko and the
local WASM matcher synchronously; debug-only observer messages are off the
hypothetical blocking path. The existing product filter was never activated
in the test. This branch does not alter the .25 application.

[50225096468](https://github.com/pilialvu75-hue/adskill/actions/runs/50225096468),
commit `1e4a665`: one shadow match under explicit consent. A controlled probe
was false after each of pause, same-URL reload, switch to a new tab, return to
the previous tab, and navigation Back. The controlled server received all six
collector requests, so none were blocked. BFCache was not observed: the result
covers ordinary history return, not BFCache restoration. Gecko 162 did not
expose `documentLifecycle`. Follow-up `f2577f4` records only a browser-trusted
`pageshow` event with `persisted=true`; a scripted event is not evidence.

**Still not safe to activate.** These ordered probes ran after observing
revocation; they do not prove the absence of a racing request while the native
port message is in transit. UI tab/pause transitions need a pre-transition
revocation acknowledgment, no silent fallback on missing ACK, and a stress test
that sends old-document requests while messages are deliberately delayed. Also
test actual BFCache restoration when the engine elects to use it, and lifecycle
on background/resume. If the embedding cannot produce an authoritative active
document signal under those races, fail open and retain shadow mode. Do not
replace that check with the document ID alone or a domain-only network rule.
