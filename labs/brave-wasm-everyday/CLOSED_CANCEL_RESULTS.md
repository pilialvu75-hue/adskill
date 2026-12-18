# Real cancellation in the closed .26 laboratory

[Run 50231723967](https://github.com/pilialvu75-hue/adskill/actions/runs/50231723967)
at c9ba677 passed on Android x86 Gecko 162 with the single-thread pinned
Brave adblock-rust 0.13.7 engine compiled into a local WASM extension asset.
The only executable change is an ephemeral CI overlay, gated by the
synthetic URL marker and controlled test hosts. The TLS interceptor speaks
only to loopback and cannot relay traffic to the named tracker. No release
APK, main, published .25 or Gecko dependency changed.

- With one explicit, verified foreground top-document grant, 40/40 eligible
  synthetic collectors were canceled and the TLS proxy received zero of
  them. It received 40/40 neutral images; no false positives in this
  controlled sample.
- The proxy received all five additional collector requests after confirmed
  Pause, on an unapproved new tab, on a different origin, after Back with
  BFCache observed, and after the 25-second QA grant expired.
- Callback timing was at the Gecko JS clock's granularity: median bucket
  0 ms, maximum 1 ms for 40 cancels; maximum 7 ms for 45 passes. This is
  callback timing, not page latency or a Galaxy benchmark. A 0 ms bucket
  does not mean zero physical work.

The experiment preserves exact commit ID, top frame, initiator, non-private
GET image, grant owner/epoch, port and freshness guards. Missing or ambiguous
conditions fall back to allow. Companion proofs: PR #112 establishes the
old-document revocation race, #118 tests pre-ACK UI treatment, and #119 verifies
trusted history/BFCache provenance and no consent inheritance after a real
restore. No broad lifecycle guarantee was established for arbitrary
navigation/background interleavings, other sites, redirects, physical Galaxy,
Brave Shields or YouTube in-video ads. This is not release qualification.
