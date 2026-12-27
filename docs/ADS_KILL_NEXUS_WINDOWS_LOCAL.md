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

## Explicit public-file audit timing candidate

The Windows public-file action prepares an isolated InPrivate tab without
navigating. Include that exact tab and a distinct recipient in the group,
select the recipient's local audit intent for the exact repository, then
confirm the public file and recipient. Only this click permits one pinned
HTTPS document GET; its matching response event may open the single bounded
JSON stream. A matching successful top-level completion and the still-live
recipient ticket are also necessary before a preview can be shown. No login,
extra request, normal-tab read, automatic paste or submission is added.
Cancel, timeout, invalid metadata, incorrect document, or revocation deny the
capture. An already used isolated tab cannot retry; close it to start a new
explicit audit. The event-time response read is a qualification candidate,
not proof of real GitHub access or an automated conversation with Gemini.
Clipboard copy remains a separate explicit confirmation of the exact preview.

## Link-only handoff to Gemini (system browser)

After the existing isolated public file check succeeds, choose a recipient
with the **Gemini** preset and the existing exact repository audit intent.
The verified file preview offers **Solo link → Gemini** or **Link + prompt →
Gemini**. The second preview displays only the verified `github.com/.../blob/`
commit URL, optionally followed by a fixed neutral prompt. Confirmation
copies exactly that preview; no source text or credentials are copied. The
optional next confirmation opens only the fixed Gemini site in the OS default
browser, without pasting or submitting anything. The user signs in normally,
pastes and sends, and checks Gemini's result. The recipient label is still
local and unverified. The existing public-source consent, bounded isolated
file read, exact live source and recipient revocation gates are unchanged.
This does not fetch another file, import a repository, connect an account,
prove Gemini can retrieve every URL, or bypass a failed public file check.
