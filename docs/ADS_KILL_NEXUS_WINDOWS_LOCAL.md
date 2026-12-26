# ADS Kill Windows — local AIVEXUS Nexus prototype

Native WinForms tab-group port aligned with Android NexusGroup at PR #229 commit f475b716. The group is local in-memory only, with at most four live opaque browser-local monotonic serials, twenty messages up to 2000 characters each, user-chosen labels and source assertions, thirty-two independent repository intention flags. No URLs, page titles, DOM, WebView messages, account/session/token or clipboard reads, no background polling, no browser automation or permission delegation. The group is not an authenticated chat.

Open Nexus from the browser toolbar or Ctrl+Shift+N. Explicitly select existing tabs, optionally label them, add a manually entered owner message, copied external response (unverified) or evidence. The HTTPS locator sanitizer uses Android-equivalent restrictive syntax, strips query/fragment, rejects obvious secrets, credentials, private/access/auth surfaces and encoded paths; it is not a DNS/privacy guarantee. Select a message and use Leggi messaggio to view its complete text and original provenance without choosing a recipient or copying anything. Forwarding requires a manually selected existing group recipient and exact preview; only the confirmation copies to the system clipboard and selects that existing tab. The owner performs any actual paste/submission. No automatic navigation to the payload, no command execution. Membership or alias change invalidates previews; closing a tab revokes its local flags and alias. Local flags are notes, not GitHub grants; exact owner/repo, independent audit/propose/branch-PR/merge defaults deny, optional revoke-all or group clear. No persistent group data. The labels “Dudù”, “AI Coder”, etc. do not connect services. Genuine shared conversation/bridge remains separate.

This PR leaves saved sites, navigation/TLS guards, updater, Tor, existing installer and version unchanged. Model tests exercise parity and limits; the packaged native smoke exercises two blank tabs, group selection, label, local intent save/revoke, owner message, full detail read without clipboard/tab changes, preview/cancel preserving clipboard and tab, explicit copy/select existing target, then existing saved-page and TLS fixtures. This is synthetic hosted Windows UI qualification, not a physical ASUS test. No production release or physical device test.


## Local named-participant parity with Android

The Windows participant preset now distinguishes **ChatGPT** from **Dudù**.
Neither label authenticates an account. Select a member and either save an
existing preset or enter a custom local name (max 32 UTF-16 characters,
trimmed; reject credentials, URLs, email addresses, Unicode controls and
format characters). The current name is displayed in the member, manually
selected source and explicitly selected destination. A message stores the
name at the time the owner enters its content, so later renaming or unlinking
does not rewrite provenance. Unlink removes the current label and local
repository intentions. Changing a name or group membership invalidates
earlier forwarding previews. The owner still verifies the exact recipient
serial/name and payload before copying to the system clipboard and opening
only that existing tab; paste and submission remain manual.

The hosted native smoke now assigns both preset ChatGPT and a custom
recipient, verifies the exact named preview, cancels and then confirms with
no account or page interaction. This is cross-platform **local workflow
parity**, not a shared remote chat, authenticated model response, effective
GitHub permission grant, or connected Dudù/AI Coder channel. The existing
owner-only synthetic AI Coder Web pilot is a distinct service with its own
limited command contract; Nexus cannot turn this into arbitrary repository
dispatch. No private content or browser context is forwarded automatically.

### Estratto esplicito dalla scheda scelta
Come Android: «Aggiungi estratto da questa scheda» propone soltanto un editor nativo vuoto. Il nome locale identifica la sorgente dichiarata; nessun contenuto è letto da pagina o appunti. La sorgente deve restare nel gruppo e mantenere lo stesso identificatore opaco di documento; chiusura, revisione del gruppo, navigazione o sostituzione del browser annullano l'operazione. Anche l'anteprima di copia è revocata se cambia la pagina destinataria. Incolla e invia manualmente; le intenzioni repository non sono grant reali.
