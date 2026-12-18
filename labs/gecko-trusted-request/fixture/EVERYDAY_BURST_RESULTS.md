# Everyday renderer: controlled burst qualification

This is a diagnostic, not a product change or acceptance bypass. Base #102
`9cd138877edb05fbb827b611291a98d4617f2e34`; the APK is compiled from temporary
instrumented candidate sources. The TLS proxy recognizes a closed set through
loopback and cannot relay traffic to those hosts. No accounts or real trackers
are contacted. The 5 ms Rust and 80 ms Gecko budgets were unchanged.

Each fresh x86 Android emulator verifies 12 eligible collectors and 12 neutral
images reach the proxy without consent. With the foreground/document consent
enabled, it issues one DOM burst of 40 collectors and 40 neutral images. The
collector counter is network evidence, not a reported matcher decision.

| Run 50218892795, variant / trial | Collector reached server / 40 | Neutral reached server / 40 | Java queue full | Joined pending decision |
|---|---:|---:|---:|---:|
| baseline 1 | 36 | 40 | 35 | 0 |
| baseline 2 | 40 | 40 | 5 | 0 |
| same-grant in-flight coalescence 1 | 40 | 40 | 0 | 24 |
| same-grant in-flight coalescence 2 | 40 | 40 | 0 | 22 |

Baseline plus coalescence kept per-request browser provenance and grant checks,
bounded queues, and fail-open defaults. The experiment only reused a pending
native result for an identical endpoint/source/commit in one live grant, never
cached it. It reduced Java overload but **did not improve network blocking**.
Do not port it to the product on this evidence.

In baseline 2, Java produced 35 still-valid `Block` values and the server still
saw 40 collector requests. In separate reproduction 50218153581, a native JNI
timeout was 15.20 ms wall vs 0.55 ms calling-thread CPU; the slowest late Rust
calculation was 21.17 ms wall vs 1.30 ms worker CPU. Ordinary Rust worker work in
that run was at most 0.79 ms wall and 0.29 ms CPU. This supports scheduling/transport
contention; it does not identify which Gecko IPC/frame check, timeout or dispatch
stage lost each result. Logging itself adds load; no physical Galaxy evidence.

## Pre-release gate

- Keep ordinary single-resource controlled positive/negative, tab switch,
  reload/navigation, paused/revoked consent, exact path, auth and neutral
  regression checks independent of this diagnostic. A green native verdict is
  not sufficient; the controlled server must not see an eligible blocked request.
- Add redacted Gecko-side stage counters and durations for pre- and post-native
  frame checks, native reply, timeout winner and completed request versus
  cancellation. Pair counts with the TLS server using synthetic IDs or isolated
  phases, not raw browser URLs. Keep existing budgets and all proof checks.
- Replay cold/warm, spaced accesses and repeatable bursts at different rates.
  Record fail-open counts, readiness, Java queue depth/rejections and p50/p95/p99
  phase wall/CPU, with throttling and scheduling load noted. Include multiple
  independent runs and exact APK/commit before setting a release threshold.
- Repeat on ARM64 Galaxy (foreground, tabs, externally loaded app activity)
  without importing private profiles. Never turn a fail-open into an
  unconditional block, weaken provenance, or treat this as Brave Shields or
  YouTube in-video verification.

## Gecko stage follow-up: release blocked

Run [50219714579](https://github.com/pilialvu75-hue/adskill/actions/runs/50219714579),
commit `31ac9e7`, uses uncoalesced app logic, retains both budget values and
counts browser terminal results as well as proxy arrivals. A delayed aggregate
contains only durations and ordinal outcome states; no URLs travel in its
telemetry. The measurements below represent two fresh x86 emulator trials, not
a Galaxy benchmark.

| Trial | pre-getFrame median | native messaging median | post-getFrame median | timer median (observed) | Timeout winners | Returned cancels | Proxy collectors reached |
|---|---:|---:|---:|---:|---:|---:|---:|
| 1 | 75 ms | 235 ms | 94 ms | 118 ms | 40/40 | 0/40 | 40/40 |
| 2 | 43 ms | 56 ms | 3 ms | 81 ms | 40/40 | 0/40 | 40/40 |

Post-frame samples only exist for the 29 and 26 timely native Block results,
respectively. Native wall/CPU still differs materially; the timely Rust worker
CPU maxima were 0.566 and 0.257 ms. Gecko emitted 40 request-completed and zero
request-error events per trial. The delayed timer was still the winner every
time. Timing stages overlap across requests; medians should not be added as a
per-request measurement.

**Do not activate as reliable protection.** The current request-time chain
through cross-process document proof, Android native messaging and post-proof
cannot sustain this burst inside its protection budget. Keep the trusted
boundary, exact consent revocations, and fail-open safety. Investigate whether
an engine/network-side policy can receive authoritative exact origin, frame,
document identity, grant epoch and redirect state without a request-time Android
round trip. If not attainable with supported APIs, the architecture must change
or this filter stays explicitly experimental. Declarative session rules alone
do not establish exact origin/port, document identity or a top-frame grant.
