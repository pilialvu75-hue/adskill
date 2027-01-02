# Windows ordinary browser: first explicit cosmetic panel pilot

The normal Windows browser has a separate bottom-right ADS Kill control. It does not modify the existing renderer popup/new-window rule, HTTPS document admission, network, HOSTS, WebView2 settings, consent prompts, auth, Nexus, or the navigation status line.

The first candidate is intentionally scoped to the current user-reported site: canonical query-free HTTPS pages on the exact ManhuaPlus apex or www origin, excluding sensitive/error routes, with a successful 2xx completed ordinary top-level document and a matching visible native address. No action on isolated/public audit tabs, private mode, another origin, unsent address drafts, or an uncommitted SPA route. No external service or script is fetched by ADS Kill. The bundled script runs in the WebView2 top-level page world only; it is not an isolated extension world or a trustworthy proof about a hostile page. It receives native JSON literals, never uses page-provided JavaScript/selectors, and has no web messages, host objects, DevTools, network calls, storage or frame access.

[AdsKeeper's official WordPress installation](https://help.adskeeper.com/how-to-install-an-adskeeper-widget-on-wordpress) documents the exact public numeric widget identity `data-type="_mgwidget"` + `data-widget-id` and the `jsc.adskeeper.com/site/<id>.js` preloader. This pilot requires both markers, or a separately doubly marked advertisement with exact language label and numeric ad slot. Only the marked visible fixed/sticky box itself is eligible, directly under body or one neutral body child, bounded geometry and unambiguous exact marker. No generic fixed ancestor, frame, simulated X click, hidden/alert/form/video/consent/login/paywall container or sibling is changed. In-page outline is noninteractive; an ordinary native Yes/No/Cancel dialog defaults to Cancel. Yes hides and remembers; No hides this page; Cancel removes preview only. Inline display ownership is retained for restoration. An explicitly identified same-slot replacement may be hidden once, with fresh proof; ambiguity/changed identity/unsafe structure or viewport/route change disarms. Revocation marks the state inactive before cleanup; a callback already queued at Undo cannot hide a replacement. The button restores/forgets on request. Existing navigation errors remain separate.

The optional local per-profile memory retains one validated numeric rule per exact origin (at most two) in `cosmetic-panels-v1.txt`, no URL path, page text, frame data, selectors or network transfer. A later successful ordinary same-origin document may recall that exact unique rule automatically, using only bounded delayed attempts; no new rule is learned. Undo removes the local origin rule. Different slot/host, missing markers, malformed proof, and protected routes stay visible. A new complete document is required for automatic recall; no SPA privilege extension.

## Evidence and limits

The Node test exercises the exact bundled script with a synthetic DOM; the pure C# tests exercise the local policy and file. A separate hosted Windows test packages the normal application, runs as a disposable standard user on closed synthetic TLS with inert AdsKeeper marker, proves native preview/cancel/hide/undo, different slot denial, chapter recall, actual process relaunch, and forget/login denial, while the independent fixture observes zero rectangles for the marked ad and its child, protected error/media still visible, no click on the ad close button, no external traffic. This is not a real AdsKeeper rendering or real ManhuaPlus chapter test: official installation markers don't establish the live sticky wrapper/empty X in the user's screenshots. The real site may use a different geometry, iframe, wrapper or slot. Do not claim that live ManhuaPlus ads are fixed until physical qualification; do not broaden the selector to compensate without positive DOM evidence.

## Local diagnosis for real beta27 no-match

Physical ASUS reported the native ADS Kill button on ManhuaPlus 954/955 returned no eligible panel while a sticky AdsKeeper/aliexpress visual remained. Current selection is deliberately unchanged: the marked element itself must be fixed/sticky, own exact numeric vendor/label marker, exact singleton loader and no protected descendants; nested fixed ancestor, marker-only wrapper, loader query shape or frame may be refused. We cannot infer which actual topology without evidence.

After an unsuccessful explicit native preview the operator may opt into **local diagnosis** (default No). It is separately guarded by same committed exact origin/page/navigation epoch; no automatic reads after recall, no hide/undo/memory changes, no persistence, clipboard, host bridge, DevTools or network. A bounded enumerated receipt shows known marker type/tag, numeric boolean (no ID/slot), loader status (including strict URL shape mismatch but no URL/path/query), coarse geometry, refusal reason, protected category and up to four ancestor tags/positions/neutral status/child-count buckets. At most four rows, capped candidate count and up to 128 descendant references per inspection. Unknown/exceeded inspections never infer safety. No raw HTML/text/id/class, URL, source or frame content; no numeric geometry; unknown fields/enums rejected by native parser. Vendor frame marker is observation only, never eligible. No broad ancestor/click, no false success.

Closed fixture 958 deliberately combines nested static marked child in fixed wrapper, strict loader query shape, protected iframe/error, and positive original panels still tested. Native default-No decline then opt-in shows only permitted topology categories; visible widget/notice/media and empty remembered store unchanged. Physical ManhuaPlus diagnostic still needs owner opt-in before a narrowly justified actual hide fix.


### Narrow fixed wrapper shape (ManhuaPlus reader only)

Physical Windows beta28 diagnosis found a unique offscreen static vendor marker
inside a relative DIV with multiple children, then a fixed DIV with one child.
The user's visible creative exposed the exact HTTPS host
`clck.adskeeper.com` (no path/query retained). The vendor's documented loader
and body marker are described at
https://help.adskeeper.com/direct-installation-of-adskeeper-simple-js-widget-code .
This does **not** by itself prove the actual live overlay ancestry.

The wrapper candidate requires the same exact loader and unique numeric marker,
a fixed bounded grandparent, the marker's specific offscreen geometry, one
to four visible exact HTTPS vendor-host creative links within a single branch
(the physical AX exposed image/headline/attribution), one visible close control, and
all three inside the same bounded subtree. Unknown branches, text outside the
ad/control, protected elements/markers and ambiguous or out-of-box geometry
refuse. No link is followed or resource fetched. The wrapper has a separate
typed remembered identity; older direct-widget memory cannot acquire a parent.
Live revalidation and Undo remain mandatory. The optional local diagnostic
reports one additional bounded wrapper-reason enum, never a URL, text, slot,
selector or DOM fragment. The closed native fixture models this exact observed
topology; physical success still requires the live page to satisfy it.


### Explicit manual picker fallback, Classic interaction restored

On canonical public `/manga/<series>/chapter-<number>/` only, a failed strict
preview can offer an explicit manual picker (default Cancel). A real owned
modal native overlay confines input to the WebView, with uniform nonzero alpha,
no click-through transparency, no screenshot and no synthetic page click.
It consumes pointer down/up and waits through the double-click interval. Only
ephemeral normalized coordinates go to the bundled page function. The picked
point must hit an existing exact vendor creative link inside the positive
unique widget/fixed wrapper proof. The user sees the exact outline and confirms
or cancels. Unknown branches, unrelated links, protected elements, media and
frames remain denied. Only audited inert typography inside the verified link
and static SVG/path/line decoration inside the independent close can be
considered by the manual path; no script, external references, event handlers,
foreignObject, arbitrary SVG or unrecognized elements. Every recall rechecks
all constraints. The separate `adskeeper-manual` type and hashed exact
canonical chapter-series scope are stored in `cosmetic-manual-v1.txt`, not the
legacy origin-wide store; no coordinates, page text or selectors persist.
Undo restores and forgets the current selected scope. The additional finite
strict/manual refusal categories report no raw DOM or tracking data.

Closed native gates use actual pointer input at a synthetic advertising link
and a wrong target, independently count any document pointer event or link
click as INVALID, prove Cancel no hide, explicit remember, same series and
cold reopen, different series/protected sibling refusal, and Undo. This
models known presentation shapes, not a confirmed real ManhuaPlus DOM fill.

### Manual picker lifecycle hardening

Cancellation on focus/capture loss, Escape, double press or observed host bounds, DPI, zoom, navigation epoch drift now clears the pick and keeps the owner disabled until every pointer button is released and a full settling interval elapses. No recapture from WM_CAPTURECHANGED. Real hosted native pointer tests explicitly hold a second press, transfer focus to a disposable empty QA window, move/resize and restore host geometry before release, and cancel with Escape; any page pointer event, preview, hidden region or remembered rule on cancellation fails the gate. DPI/zoom equality is covered in typed snapshot tests; actual multi-monitor DPI hardware is not claimed.

### Manual-only open author shadow vendor shape

Read-only authorized public Edge observation matched one marker, exact fixed parent and independent close, two light-DOM SCRIPT siblings (official loader and documented exact bootstrap), and creative anchors in the marker's open author root. Its vendor container had three typed styles and one vendor-host script. The direct-only close handler identifies the parent but is never invoked; metadata is classified by exact shape/nonrendering/host and is not fetched or executed by ADS Kill. No arbitrary script/style or generic shadow exception. The separate `adskeeper-shadow` rule remains series scoped, revalidates the bounded known open-root tree, and requires positive composed hit on real vendor anchor for original preview, then same root/anchor/geometry at confirmation. Shadow mutations are observed; unrelated/protected content, unexpected metadata, nested open/custom/iframe and visible unaccounted opaque leaf refuse. A closed marker refuses; DOM cannot inspect every hidden nested closed root on an ordinary element. This is not a claim of absolute hidden-root detection.

Closed fixture uses local inert loader and non-executing shadow innerHTML script metadata; no actual vendor resources fetched. Actual native pointer/zero page input, preview/cancel, same series and cold recall, different series, protected, closed marker, visible nested closed host, unexpected bootstrap/close/extra link/iframe and changed geometry, Undo. Physical ManhuaPlus remains to be verified.

Second authorized read-only Edge inspection on the public reader independently matched exactly three style-class selectors `AdskeeperC` + the same numeric slot (no added class), and exact HTTPS `cm.adskeeper.com/i.js?cbuster=` (letter i, not digit 1). The visible numeric cache-buster shape was 22 ASCII decimal digits; no raw values retained. The corrected shape replaces the mistaken synthetic-only strings, with maximum 22 decimal digits and no additional parameters. The exact metadata remains nonrendered; no execution/fetch or change of protections, pointer confirmation, geometry, scope or Undo. Negative fixtures include previous mistaken class/path, unexpected attributes and overlong cache-buster; Node also rejects 33 digits, nondecimal and extra parameters. Physical ADS Kill is still unqualified.

The opt-in local diagnostic now subdivides `shadow_metadata` into one finite first-failing label: style index 0–2 and tag/attrs/id/class/type/rect/display, or script tag/attrs/type/charset/async/source scheme/host/path/query/length/digits-over/text/rect/display. Re-evaluation is diagnostic-only and a changed observation reports `changed`; the original normal matcher refusal is unchanged. The native parser accepts only the enumerated labels, never a raw string or exact query length. No DOM mutation, selection, rule, logging outside the local dialog or data transmission.

The beta33 physical diagnostic isolated `style2_id`; independent anonymous public chapter14 read-only DOM inspection found exact generic prefix `new-mcvideo-styles_` + the same marker UID, all three styles otherwise exact and nonrendered, and existing SCRIPT metadata valid. Replace the mistaken synthetic-only prefix `new-mvideo-styles_`. First two style IDs, exact UID relationship, classes, metadata constraints, all selection/content/geometry/recall/Undo gates remain unchanged. Closed fixture positive and previous typo negative (including finite opt-in `style2_id` receipt). The public anonymous fill also differed downstream (`mgline type-w` rather than `teaser`, header/foreign anchor/unsupported tag), so this is not physical closure qualification or a blanket expansion; those gates still refuse.

A distinct manual-only `adskeeper-shadow-creative` variant is intentionally card-only. It requires the observed `mgline type-w` exact same slot and image/text card, and validates the distinct sibling `mgheader` / `mg_addad<slot> mglogo` / `logo,adchoices` / hidden exact vendor logo chain strictly as retained structure, never a pick target. Actual pointer must hit a visible exact creative anchor. The preview outlines the card. The native confirmation says the X and AdChoices remain. Only the card's owned reversible display is changed; no ancestor or pointer-events/CSS/network/link/close handler changes. A bounded page-local snapshot of retained/parent attributes and independent controls is never sent or persisted. After hide, require zero card/anchor rects, unchanged identities and control attributes/state, former area not intersected by residual parent rectangles, sampled former creative points not intercepted, retained close reachable; otherwise rollback synchronously and return obstructed with no learnable rule. Fresh recall repeats these gates; later retained control/geometry/protection changes disarm and restore, never auto-replace. This preserves separately exposed AdChoices and may refuse fixed-size actual wrappers instead of falsely claiming success. Closed native fixture covers auto-shrink, residual fixed-size rollback, retained control exposure, unsafe SVG/foreign/overlap/extra content/other series, real pointer/no page events/no egress, relaunch/Undo. Only fixture driver/step timeout expanded for additional tests; all assertions unchanged. Physical site efficacy and complete non-obstruction remain unqualified until an actual successful test.
The same existing opt-in local diagnosis includes a finite `creative` reason for the separate route; no raw metadata or state change.
The entire creative hidden-state check (including query, identity and structural proof) has a cleanup boundary; an exception disarms and restores the owned card style. Creative feedback explicitly describes the successful hide and possible automatic restore if structure changes, not a continuous live-state guarantee. No new polling or bridge.


Beta34's local physical diagnosis reported `script_source_length` for the exact `https://cm.adskeeper.com/i.js?` prefix. The actual query schema was not captured: the anonymous cloud fill did not load this vendor. For the distinct manual **card-only** path, the nonrendered exact-endpoint script is retained and is non-authorizing corroboration, so volatile query context is syntactically bounded rather than interpreted (4096 ASCII characters total, 32 unique name/value fields; names 1–40 ASCII identifier characters; values 1–2048 URL-query characters with valid percent escapes; no raw control, whitespace, fragment, backslash, alternate origin/path or empty field). The whole-wrapper path still requires the original sole 1–22-digit cbuster. No new script loads, execution, disclosure, persistence or network action; a script reference (not query value or hash) is retained to ensure identity throughout the card proof. Unknown/consent/identity parameter names grant no authority. All prior card, actual pointer, independent protected control, retention, post-hide release, rollback, scoped memory and Undo checks are unchanged. Closed synthetic native fixtures use a long invented context, verify original script and AdChoices/close remain and no egress, and reject deceptive host/path/overflow. Node also covers malformed/duplicate fields, bounds, and query context alone cannot bypass foreign creative or overlapping consent. This is not a claim that the actual Beta34 query, live geometry or site closure is qualified.


Beta35 real ManhuaPlus diagnosis reached `creative=outer_geometry` after the prior opaque-context correction; the aggregate did not distinguish the selected card from its retained fixed shell. The target card still requires fully visible bounded 100×35 geometry, ≤40% viewport, visible exact anchor and actual pointer. New finite `card_geometry` distinguishes unsafe target geometry. Only the existing manual card-only path accepts a finite retained shell with overflow/narrow/zero size or out-of-viewport geometry, bounded to 4× viewport, since it is never selected or modified; the independently verified X must be visibly adjacent to the card's upper right and the actual native DOM hit must be that X. All existing structure, protected controls, AdChoices, retained script, scoped memory, fresh proofs, and Undo remain unchanged. After hiding, the full existing postcondition still rolls back on any residual parent overlap/intercept or changed controls. No whole-wrapper/automatic change or new selector. Closed actual native fixtures model a narrow fixed shell with overflowing card, a larger offscreen shell that collapses, fixed residual rollback, nonadjacent close, partially offscreen target, independent consent, chapter/relaunch recall and Undo, plus finite diagnostic privacy. The actual failure subpredicate and live efficacy remain unverified; this correction is confined to the target/shell distinction and cannot promise a real fixed-size wrapper will disappear.

## Independent local evidence when the loader is absent

Physical beta36 chapter955 reports one bounded static numeric widget, `loader=none`, `reject=loader`, and `shadow_topology` for both shadow routes. The existing top-document loader check fails before later structure is examined; this does not prove which local bootstrap or shadow branch is present. The opt-in diagnostic now separately reports bounded light child order (including close/marker/init with loader absent), exact close/init grammar compared in memory, open-root/container/style relationship, retained script endpoint category, card variant, coarse card visibility, header category and bounded card anchor corroboration. These are only finite observations, not proof of eligibility/protected absence. No source, URL, text, ID, coordinates, frame data, state or network is emitted or changed; original 4096-byte native response limit, enum-only validation, four-row cap and default-No choice remain. No matcher, rule, recall/Undo or permission is changed. Synthetic native missing-loader fixture remains visible and unlearned. Physical failure is not corrected by this diagnostic; further evidence is required before any narrower safe change.

Additional beta36 physical AX showed three links (image/title/brand) on exact HTTPS `clck.idealmedia.io` with `/ghits/` route prefix. Association with AdsKeeper is NOT independently established; classify only as `idealmedia_endpoint` when every bounded parsed card anchor has that exact host/path, no credentials or nondefault port. Other, mixed, deceptive or non-HTTPS anchors remain foreign; no URL/opaque suffix/query returned. This category never becomes a rule. The independent direct light script source category distinguishes absent/multiple/same known loader host/known context endpoint/other HTTPS/invalid without disclosing any actual source. The native missing-loader fixture includes invented idealmedia endpoint links without invocation, is still rejected, and does not change content or memory.
