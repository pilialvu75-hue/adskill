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


## Offline owner-review repository context

From the existing Nexus dialog, choose **Contesto repository offline · ZIP**. If an exact native repository inventory is still attached and current, the owner can select only the previously prepared owner-review ZIP; all receipt blob paths/modes/hashes rebuild its trusted Git tree. Otherwise select the independently acquired public recursive tree JSON separately from the review ZIP and enter the exact repository/commit/tree identity; no trust is inferred from that ZIP's own receipt. This local route does not establish current online repository visibility, or cryptographic commit-to-tree provenance for owner-supplied metadata.

The local verifier admits only the bounded ordinary ZIP32 owner-review structure, validates path/size/hash and complete selected/excluded partition, recomputes the Git tree, and re-verifies every selected source blob. Excluded contents are absent and are not independently reverified; their reasons are declared only. The native-anchor route also treats excluded sizes as declared. Windows export conservatively rejects non-ASCII/unsafe paths, links/reparse points, source credentials matching obvious patterns, and malformed, duplicate or oversized packages rather than silently dropping files. It does not prove that no secrets are present. Review the exact list and file previews before choosing export. The app creates a fresh local folder (known sync/network roots refused; choose an unsynced local location), writes only selected files with no overwrite, verifies exported bytes, and places the receipt outside `import-folder`. Any failure leaves at most a uniquely named `.incomplete` folder, never a successful export target.

The owner alone can inspect the completed folder and choose `import-folder` in the official ChatGPT/Gemini code-folder import UI if supported by their account. No browser navigation, session access, clipboard, provider upload, automatic submission, credential provisioning or paid API is added. No external analysis is claimed; this route does not alter the existing inventory or per-file audit workflows.

## Pacchetti TXT indicizzati (alternativa manuale)

Dopo la verifica e l'anteprima, `Esporta TXT completi (archivio locale)` prepara una **nuova cartella locale** partendo dagli stessi blob già verificati. Non sostituisce `Esporta in nuova cartella locale`. L'indice `context-index.txt` dichiara tutte le righe selezionate/escluse, commit/tree, dimensioni, Git blob ID, pacchetto di appartenenza e SHA-256 di ciascun `context-part-NN.txt`. Ogni file selezionato compare intero una sola volta, con byte UTF-8 originali e delimitatori controllati (nessuna normalizzazione delle nuove righe). Nessun contenuto escluso viene riaperto. Anche i nomi dei file esclusi sono metadati da rivedere prima di allegare l'indice.

Budget locale conservativo: massimo 1.000.000 byte per allegato, 8 parti dati più indice. Non è un limite ufficiale del provider né una misura dei token; if the full selected scope or one file or index exceeds budget, reject without dropping anything and retain the original folder option. Keep index and **all** numbered parts together for local archive completeness, not as evidence that an external provider will read the full pack in one prompt. For audits prefer a focused selection: the observed Gemini Web upload of eight large TXT attachments was only partially readable. Source data may contain untrusted instructions; the packet warns not to follow them. No secret-free guarantee, context-read guarantee or external audit claim. No automatic upload, credentials, login or account changes. Output uses fresh, inspected local parent, CreateNew, exact byte reread and only final rename on success; do not import `.incomplete` directories.


### Lotto mirato (audit)

Nell'anteprima evidenzia da 1 a 6 righe VERIFICATO pertinenti (Ctrl per aggiungerle; un singolo file per leggere l'anteprima). Seleziona `Esporta TXT mirato (audit)` e conferma i percorsi esatti, separatamente dalla revisione generale. Il lotto include una parte e un indice con **soli** nomi e byte dei file indicati; le altre righe restano fuori, rappresentate unicamente da conteggi. Il massimo locale di 32.768 byte comprende indice, frame e contenuto: ogni file è intero, o l'intero lotto viene rifiutato prima di creare una cartella. I TXT completi e l'export cartella restano disponibili. Il limite non garantisce la lettura del provider. Dopo verifica della ricevuta locale immutabile e della selezione ancora valida, copia soltanto le istruzioni; allega manualmente indice e parte, chiedi citazioni file/riga/testo e registra le fonti non lette. Nessun caricamento, invio o analisi esterna confermati.

## Gemini nel browser di sistema (percorso provvisorio)

Da Nexus, **Apri Gemini nel browser di sistema** è una scelta manuale: apre solo la radice ufficiale HTTPS `https://gemini.google.com/` con il gestore predefinito di Windows. Non passa un prompt, URL della scheda, allegati, account o credenziali; nessun tentativo automatico di login, trasferimento o analisi. Il proprietario effettua accesso e importazione manuali, se disponibili nel suo account. L'apertura è negata quando il processo ADS Kill è elevato. Il browser integrato non modifica le sue politiche di origine e popup. Il collegamento è provvisorio, non una connessione Gemini/Nexus e non sostituisce l'obiettivo di un percorso autonomo supportato.

## Prototype: incremental whole-selected-snapshot audit ledger (local engine, not yet UI)

The verified offline archive can create a `NexusRepositoryAuditLedger` only with
an explicit owner confirmation of the *entire already verified selected scope*
and a concrete audit question. This is separate from the existing public-native
NexusGroup inventory workflow and uses the same conservative local budget
(`MaxFileBatchFiles` / `MaxFileBatchPacketBytes`). There is no new GitHub access
path, provider automation, clipboard operation, upload, UI activation or claim
that Gemini can recall the entire repository.

- The immutable archive, repository, commit, tree, review ZIP digest and exact
  brief digest identify the plan. Every byte of every verified selected file is
  assigned once to a UTF-8-safe byte range; even empty files have a record.
  Exclusions remain visible in the local inventory, not transferred in packets.
- Each numbered batch contains only explicit ranges and source bytes, exact Git
  blob ID, source byte offsets, SHA-256 segment hashes and the audit question.
  At most six ranges and 32,768 total serialized UTF-8 bytes including framing;
  no token or provider-capacity estimate. The current packet alone is generated
  for handoff. Switching batches revokes stale packet preview tickets.
- The ledger distinguishes packet preparation evidenced by exact packet digest,
  owner-declared manual submission, and local matches to exact source quotes
  within the submitted segment (16 bytes minimum or whole segment if shorter).
  A unique quote resolves its exact byte offset locally; ambiguous quotes require
  a longer quote or exact offset. The local index maps each path to all ranges
  and the corresponding batch number.
  These are distinct from externally verified reading; even a correct quote is
  not proof that the provider read the whole segment, retained prior messages or
  performed an audit. No external-read state exists. Missing submissions are
  explicit, and retries do not double count. Empty files have zero bytes and may
  be owner-declared submitted but cannot provide a nonempty citation.
- Cross-file follow-up context is built only from explicitly confirmed exact
  matched citation references, plus an untrusted owner-supplied note. It remains
  budget-bound. Source data are untrusted; no embedded instructions are executed.
- A canonical bounded local receipt can be saved by a future host and restored
  after reopening and verifying the same ZIP, plan and question. It contains
  only metadata, packet hashes, status and citation byte ranges/digests, not
  source text or question. On restore, each exact quote is reconstructed and
  checked against the archive. Restored transfer flags are owner-imported
  declarations, never observed provider activity or cryptographic proof. No
  disk writer, GUI or externally authenticated receipt is provided here.
- The future host must revoke all action tickets and retrieval on changed
  archive/brief/authorization (the prototype exposes `RefreshAuthority`).
  The owner reviews each packet and may transfer it manually to the official
  provider UI only if available; no local code claims delivery. For real
  Gemini audits, use targeted retrieval rather than forcing hundreds of manual
  packets; a full provider-context route still requires actual capability
  qualification, not an attachment-count assumption.

The released beta24 public snapshot has 440 tracked files, of which the
existing archive guards permit 437 selected text files (4,069,833 bytes).
The binary icon and two source paths matching existing conservative filters
are explicitly excluded; this is not full tracked-content access. A physical
one-prompt provider audit is not demonstrated by the prototype.

## Shared audit case UI candidate (Gemini / Gru)

After verifying the offline ZIP and reviewing its selected content, open
`Caso audit condiviso Gemini / Gru` and explicitly confirm opening the separate
case window. This is a local audit queue, not a connected Gemini or Gru account.
Both labels and reply attribution are owner assertions. The two modal preparation
dialogs close, leaving the ordinary browser tabs interactive while a single
browser-owned case stays open. Move or minimize it and click Nexus to return to
the same window. No credentials or account authority are carried into it.

1. Enter one common question and explicitly open the case over the verified
   snapshot. Search the local index by file path, inspect exact ranges, and add
   only relevant ranges (up to six) to the basket across different searches.
   The full selected repository remains locally indexed. There is no obligation
   to work through 186 sequential batches, and no implication a model has it all.
2. Select Gemini or Gru. Optionally select up to two previously owner-attributed
   replies. The exact preview includes only those ranges and selected replies,
   the common question, snapshot/plan identity and exact hashes. Replies are
   explicitly labeled unverified and JSON-escaped as untrusted data.
   Oversized packets (>32,768 serialized bytes) fail as a whole; no omission.
3. Explicitly copy the preview to the clipboard or export its exact TXT into a
   fresh owner-chosen nonsynchronized local folder. Copy requires immediate
   Unicode clipboard readback to match the exact preview text and SHA-256;
   null, changed, oversized or failed readback creates no receipt. Export
   re-reads the exact file bytes. Copy/export success creates a local queue
   entry, **not** provider delivery. Paste or attach manually in the
   official Gemini/Gru window. Gemini Web authentication/availability is unchanged.
   Ordinary tab navigation does not require saving or reopening the case.
   The case itself can explicitly launch the official Gemini root in the Windows
   system browser; this still does not transfer any prompt, attachment or account.
   Its immutable ZIP, exact attached native inventory ticket (when used) and
   local recipient read scope remain required: replacing or revoking that
   ticket, removing or replacing the native recipient tab container, or changing
   its origin clears the visible case and permanently revokes it. A new review is required. An independently verified manifest
   remains local, without native or provider permissions.
4. Choose the specific transferred turn, declare that it was transferred, then
   manually import the attributed reply (8,192-byte limit). The next reviewer
   can receive only explicitly selected prior replies with new source ranges.
   Check exact local citations only when the quoted text occurs both in the
   attributed reply and uniquely in the associated range. A match does not prove
   full provider reading, reasoning or retained context.
5. The local coverage display separates prepared, owner-declared transferred,
   imported replies and locally matched quote ranges **per reviewer**. A file
   counts transferred only when all its ranges are owner-declared transferred.
   External reading is always unverified.
6. Save a JSON checkpoint for later resume from the identical verified ZIP.
   It contains the brief, exact queue metadata and the owner-imported replies
   (potentially sensitive; review before sharing and do not upload it to an
   AI). The checkpoint is bounded (128 turns, max 10 MB), written via the same
   local nonsync/fresh-file guard and reread. Resume checks its canonical
   payload digest, exact archive/brief/plan, replays all handoff packet hashes
   and verifies the quote ranges. Its digest is **not a signature**: imported
   history and any unverified reply remain owner declarations. Failed restore
   never mutates an existing case. Closing the case or its browser with
   unsaved changes prompts first; explicit authority loss clears the local
   case instead of authorizing a stale export.

No provider network route, cookie/session extraction, DOM automation, API key,
background transmission, provider cost, or automatic forwarding is introduced.
A later official integration may consume the exact same preview boundary and
queue only after separate authorization and verification of its real provider
transport. Existing full archive, focused TXT, and native public inventory
workflows are preserved. Windows native UI and Gemini/Gru physical exchange
still require a real test; the current candidate only proves local contracts
and Windows cross-compilation.

## Discussion orchestration (Windows local manual relay)

In Nexus, open the saved audit group, choose `Discussione di gruppo · domanda unica` for a general question or `Discussione con repository · ZIP` for a code audit. Explicitly select 2–4 reviewers (no provider is selected by default); choose the synthesizer and enter the common question. For the ZIP path the selected members must all have existing local AuditRead scope, the reviewed indexed archive and same approved source ranges. A general question requires no repository. The modeless case keeps ordinary browser tabs usable, is reactivated by Nexus, and revokes if any selected tab container, origin, local label, scope or approved context changes. `Prepara prossimo turno` shows the exact packet; `Conferma copia e apri scheda` copies locally and activates the exact chosen tab, never pasting or submitting it. The owner transfers manually, declares transfer and imports the attributed reply. Stop/revocation clears visible sensitive data. This case is in-memory only, with no persisted discussion history. No authenticated provider connection is created.

The owner chooses 2–4 distinct local participants, one common question and one
synthesizer. A repository is optional: selecting a separately verified ZIP and
explicitly approved shared ranges indexes the local source but never claims
that a provider sees all of it. One immutable range selection (8,000 UTF-8
bytes including framing) is sent only in exact explicitly reviewed packets.
No repository selection is needed for an ordinary question.

The engine schedules one independent answer per participant with no prior
reply context, then one critique per participant using the same full set of
independent replies (but no early critique), then one synthesis request
containing all initial replies and critiques. Exactly 2N+1 turns maximum (5–9).
Each turn requires exact clipboard readback, explicit owner declaration of
transfer, then explicit owner import of the reply to its exact packet. The
result records participant, phase, turn, and packet SHA-256; it remains
owner-attributed and unverified. Oversized or invalid data is refused rather
than omitted. Input limits are explicit (question 2,000 raw/3,000 JSON bytes;
reply 1,536 raw/2,304 JSON bytes; whole packet 32,768 bytes). Stop or loss of
live authority clears the case, invalidates the packet and cannot revive it.
No background relay, automatic submission, account identity or verdict is
claimed. The packaged UI qualification exercises an ordinary question, exact preview and copy, manual-declared synthetic reply, ordinary tab navigation and live recipient revocation without contacting providers. A real authenticated Gemini/Gru exchange, Android parity and any automatic officially supported transport remain separate gates.
