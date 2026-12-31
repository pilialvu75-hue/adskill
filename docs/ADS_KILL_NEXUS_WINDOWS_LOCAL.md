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
