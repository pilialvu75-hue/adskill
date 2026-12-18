# Decision memo: consent scope with stock GeckoView

Status: **not approved for activation**. This is a source audit and future
design comparison, not a change to consent language, filtering, Gecko
version or the published .25. ETP already qualified independently as
Mozilla's engine-native tracker protection; it is not Brave.

## Is visibility available at request time?

No supported stock API presenting authoritative Android visible/hidden state
on each WebRequest was found. This is a bounded source audit, not a claim
about all Gecko internals.

- [WebRequest onBeforeRequest](https://developer.mozilla.org/en-US/docs/Mozilla/Add-ons/WebExtensions/API/webRequest/onBeforeRequest)
  exposes contextual request fields, including document ID on Firefox. But
  [BCD](https://raw.githubusercontent.com/mdn/browser-compat-data/main/webextensions/api/webRequest.json)
  marks Firefox's documentLifecycle unsupported and Android mirrors that;
  the field is absent from [Firefox-main schema](https://searchfox.org/firefox-main/source/toolkit/components/extensions/schemas/web_request.json).
  An ID proves identity, not whether a document is visible, still current,
  restored from cache, or in an Activity that has already lost foreground.
- [GeckoSession.setActive](https://mozilla.github.io/geckoview/javadoc/mozilla-central/org/mozilla/geckoview/GeckoSession.html#setActive(boolean))
  lets the embedder signal visibility. The [implementation](https://searchfox.org/firefox-main/source/mobile/android/geckoview/src/main/java/org/mozilla/geckoview/GeckoSession.java#5681)
  dispatches a message and returns void; there is no atomic request barrier
  or visibility value attached to the same channel decision. It is useful to
  the renderer, not proof at the filtering point.
- [tabs.Tab.active](https://developer.mozilla.org/en-US/docs/Mozilla/Add-ons/WebExtensions/API/tabs/Tab)
  describes selection in a window, not whether Android shows that window;
  [tabs.get](https://developer.mozilla.org/en-US/docs/Mozilla/Add-ons/WebExtensions/API/tabs/get)
  is a later asynchronous lookup. A sampled page visibility from a trusted
  content-script event is useful diagnosis, not a request-time invariant:
  PR #122 demonstrated the race even with a genuinely hidden document.
- [Gecko NavigationDelegate](https://mozilla.github.io/geckoview/javadoc/mozilla-central/org/mozilla/geckoview/GeckoSession.NavigationDelegate.html)
  is a navigation interface and does not document an authoritative
  visibility value for each image request. Engine internals such as
  [BrowsingContext](https://firefox-source-docs.mozilla.org/dom/navigation/BrowsingContext.html)
  are not supported WebExtension contracts. Do not rely on private hooks,
  priority hints, test-only extension experiments, URL guessing, or DNR as
  a substitute.

[PR #123 / run 50236048408](https://github.com/pilialvu75-hue/adskill/actions/runs/50236048408)
verified the actual comparison on an Android 15 emulator with Gecko 162.
The document was truly hidden under Android Home and its request reached
loopback TLS. WebRequest carried the correct document ID but no lifecycle or
visibility field. The later browser tabs snapshot returned active=false and
hidden=false both in foreground and after Home; it did not even discriminate
those states empirically in this embedder. The test never canceled requests or
changed preferences. This is a negative result for the tested public API, not
a promise about all possible upstream implementations.

## Two possible future user-facing contracts

| Contract | Meaning | Trade-off and remaining gates |
|---|---|---|
| **Only while this page is visible** | Explicit top-document grant; moving to Android Home/other app or leaving the tab ends it. Return needs a new opt-in. | Matches current expectations and limits unexpected interference. Stock embedding has no verified pre-request state for Android hide; current implementation remains disabled. Requires an upstream supported signal or engine-side atomic guard. |
| **For this open document, even in the background** | Separate explicit and clearly labeled opt-in. The same committed public document may still filter when another tab/app is visible, but only until acknowledged Pause, close, replaced navigation, expiry, grant/port failure or process loss. No inheritance to a new document or after BFCache/restore. | Removes foreground visibility from the condition by changing what the user authorized, not by guessing it; remaining top-document and liveness/revocation gates must still be proven against close/navigation, missing ACK, BFCache, unrelated tabs, credentials/auth, private/Tor and OS restore. It is not permission to broadly filter background browsing, and never a silent fallback. |

Recommendation: keep WASM dormant and use already-qualified stock ETP where
the product explicitly offers it. Prefer the first contract for a future
default because it creates the least surprise. Evaluate the second only
after an explicit product/user decision and a new review of revocation and
document liveness; the completed tests do not authorize it. Neither contract
is Brave Shields or YouTube in-video blocking.
