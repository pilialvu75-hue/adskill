# Correzioni 2026-12-28 — beta23 (0.1.26-beta23, versionCode 51)

Documento di stato per la tornata di correzioni avviata il 2026-12-28 a partire
dall'analisi completa del codice (riferimenti P0/P1 qui sotto sono quelli
dell'analisi). La nuova beta è **beta23: `versionName 0.1.26-beta23`,
`versionCode 51`** (beta22 era 50 / 0.1.26-beta22).

Punto di ripristino, creato prima di qualsiasi correzione:

- branch: `punto-ripristino/pre-correzioni-2026-12-28`
- commit: `771e129a38b8e399c8ad6d951b5631769eb96d75` (l'esatta `main` precedente)

## Stato dei lavori

Le correzioni sono preparate su branch di fix e integrate tramite pull
request verso `main`; nulla è pubblicato finché la PR non è mergiata e non
viene eseguito un workflow di firma/pubblicazione. Il nuovo workflow
`.github/workflows/ads-kill-beta23-test.yml` è solo di test/qualificazione:
permessi `contents: read`, nessun secret, nessuna pubblicazione; produce due
artifact temporanei (30 giorni), descritti sotto in "Come testare la beta23".

**Blocco noto (2026-12-28):** l'integrazione GitHub usata per preparare
questa PR non ha il permesso di scrivere file in `.github/workflows/`
(GitHub risponde `403 Resource not accessible by integration`), quindi il
workflow beta23 **non è ancora nel repository**: va aggiunto dal
proprietario (interfaccia web GitHub o concessione del permesso
"workflows" all'app) usando il file preparato insieme a questa PR, con
esatto percorso `.github/workflows/ads-kill-beta23-test.yml`. Finché non
viene aggiunto, gli artifact beta23 descritti sotto non vengono prodotti;
restano attivi i workflow esistenti sulle pull request.

Nota sulle due toolchain Android esistenti, che il nuovo workflow rispetta
con due job separati invece di forzarne una sola:

- senza `-PadskillDirectArm64`: AGP 8.7.3 (`android/build.gradle`),
  `compileSdk 35`, JDK 17 + Gradle 8.10.2 (come `ads-kill-android.yml`);
- con `-PadskillDirectArm64=true`: AGP 9.4.0 (`android/settings.gradle`),
  `compileSdk 37.2`, JDK 25 + Gradle 9.6.0, build-tools 36.0.0,
  NDK 28.2.13676358 (come `ads-kill-beta26b22-generic-dry.yml`).

AGP 8.7.3 non è supportato su JDK 25/Gradle 9, quindi test unitari e
`assembleDebug` girano sul primo percorso e la release direct sul secondo.
Unificare la toolchain resta un lavoro rimandato (vedi sotto).

## Fix inclusi in questa tornata

Elenco dei fix previsti/integrati in questa serie di correzioni (lo stato
effettivo di ciascun pezzo va verificato nella PR che lo contiene):

- **DNS anti-spoofing (P0-1)**: socket UDP connesso all'upstream
  (`connect()` filtra mittente indirizzo/porta a livello kernel) e verifica
  che la sezione question (nome e qtype) della risposta corrisponda alla
  query; risposte non corrispondenti scartate.
- **Cache DNS (P1-2)**: cache delle risposte con TTL, per non ripetere la
  stessa query upstream a ogni richiesta.
- **SERVFAIL esplicito (P1-2)**: in caso di fallimento upstream viene
  restituita una risposta SERVFAIL immediata invece del silenzio (che
  lasciava il resolver Android in attesa del proprio timeout).
- **Contatori DNS (P1-1)**: contatori in memoria invece di scrittura
  `SharedPreferences` + broadcast a ogni query; persistenza/notifica
  diradate.
- **BlockRules (P1-3, parte)**: struttura di confronto più scalabile
  (insieme di suffissi con risalita dei label) al posto del confronto
  lineare, a parità di lista attuale.
- **Versionamento parametrizzato (P0-4)**: `android/app/build.gradle` accetta
  `-PadskillVersionCode` e `-PadskillVersionName` (obbligatorie insieme,
  validate: intero positivo ≤ 2100000000; nome non vuoto con soli caratteri
  `[A-Za-z0-9._+-]`). Se presenti hanno precedenza sulla catena di flag
  beta, sia in `defaultConfig` (quindi anche `assembleDebug` senza direct
  produce la versione richiesta) sia nell'override della variante direct
  release. Se assenti, il comportamento è identico a prima per ogni
  combinazione di flag: i workflow esistenti non cambiano comportamento e
  la cascata di validazione dei flag beta resta attiva.
  Esempio beta23:
  `-PadskillVersionCode=51 -PadskillVersionName=0.1.26-beta23`.
- **Windows HOSTS / HttpClient (P2)**: niente rilettura completa del file
  HOSTS ogni secondo sul thread UI (controllo di modifica prima della
  lettura) e `HttpClient` condiviso invece di uno nuovo per operazione.
- **Nuovo workflow di test beta23 (P0-2/P1-6, primo passo)**:
  `.github/workflows/ads-kill-beta23-test.yml`, trigger su pull request
  (path `android/**`, `windows/**`, il workflow stesso) e
  `workflow_dispatch`; `permissions: contents: read`; concurrency con
  cancellazione; test standalone puri in `android/tests/` (incluso il nuovo
  `DnsHardeningTest` per anti-spoofing/SERVFAIL/cache/BlockRules),
  `testDebugUnitTest`,
  `assembleDebug` beta23, `assembleRelease` direct non firmata con verifica
  badging/ABI/zipalign, e test Windows esistenti
  (`dotnet run --project windows/AdsKill.Windows.Tests/AdsKill.Windows.Tests.csproj -c Release`,
  come nei workflow Windows attuali).

Attenzione, gap noto: `android/signing/check_single_feed_beta2.sh` non ha un
caso `26-beta23` (si ferma a beta22 e per input sconosciuti esce con codice
64). Il nuovo workflow replica inline i controlli generici (badging, ABI,
non-debuggable, zipalign), ma prima di usare i workflow di firma/pubblicazione
per beta23 va aggiunto il caso beta23 (code 51, version 0.1.26-beta23) in
quello script, verificando anche i controlli specifici per versione che
contiene.

## Fix rimandati, con motivo

- **Duplicazione a tre varianti Android / product flavor veri (P0-3)**:
  `src/main`, `src/directOverlay`, `src/everydayCandidate` restano come sono.
  È il debito più profondo ma richiede settimane e test su device; farlo
  insieme ai fix DNS renderebbe la PR non revisionabile e il rollback
  rischioso.
- **Riduzione dei 120 workflow (P0-2)**: questa tornata aggiunge un workflow
  pulito ma non ne cancella nessuno. La riduzione va fatta con un workflow
  riutilizzabile (`workflow_call`) parametrizzato e cancellazioni in lotti
  verificati, non insieme ai fix funzionali: i workflow vecchi sono anche
  l'unica documentazione eseguibile dei percorsi di firma delle beta
  precedenti.
- **Decomposizione dei file monolitici UI (P1-4)**: ProtectedBrowserActivity,
  EverydayBrowser, BrowserForm ecc. restano monolitici. Refactoring UI senza
  copertura strumentata adeguata è ad alto rischio di regressione silenziosa.
- **LICENSE**: da scegliere da Roberto (è una decisione del proprietario, non
  tecnica). Finché manca, restano anche da sistemare le attribuzioni per
  GeckoView (MPL) e Tor prima di una distribuzione più ampia.
- **Firma Windows / Authenticode**: richiede acquisto e gestione di un
  certificato (OV/EV) e custodia della chiave; SmartScreen continuerà a
  penalizzare l'EXE non firmato nel frattempo.
- **Lista di blocco esterna aggiornata (P1-3, parte)**: la lista resta quella
  interna al repo. Una lista esterna seria richiede un meccanismo di
  aggiornamento firmato/verificato (come l'updater) e una scelta di fonte e
  licenza della lista: da progettare a parte, non da improvvisare.
- **Gradle wrapper, lockfile, R8/minify (P1-5, P1-7)**: non verificabili in
  questo ambiente (niente Java/Gradle locali per provare wrapper e lockfile;
  R8 richiede regole keep per GeckoView/Tor e regression test sui flussi
  VPN/updater/autofill su device). Da fare con build locali/CI dedicate.
  Resta anche la doppia toolchain AGP 8.7.3/9.4.0 a seconda del flag direct.
- **Pin delle GitHub Action per SHA completo (P1-6)**: le action restano
  pinnate per tag (`actions/checkout@v4` ecc.), come in tutto il repo, anche
  nel nuovo workflow. Il pin per SHA va fatto repo-wide, con Dependabot per
  gli aggiornamenti, verificando gli SHA reali: inventarli per un solo file
  non migliorerebbe la sicurezza e rischierebbe di rompere la CI.

## Come testare la beta23

1. Apri la pull request (o lancia manualmente il workflow
   **"ADS Kill 0.1.26-beta23 test"** da Actions → workflow → *Run workflow*).
2. A run conclusa, nella pagina della run su GitHub Actions, sezione
   **Artifacts** in fondo, scarica gli artifact (zip, conservati 30 giorni):
   - `AdsKill-0.1.26-beta23-debug-test` →
     `AdsKill-0.1.26-beta23-debug-test.apk`
   - `AdsKill-0.1.26-beta23-release-unsigned` →
     `AdsKill-0.1.26-beta23-release-unsigned.apk`
3. Differenza fondamentale tra i due APK:
   - **Debug (`-debug-test`)**: package `dev.aivexus.adskill.beta`,
     versionCode 51, firmato con la chiave **debug** di Android.
     Installabile per test manuali. Ma **non aggiorna** un'installazione
     esistente firmata con chiave diversa (es. la beta firmata con la chiave
     dedicata): Android rifiuta l'aggiornamento per firma incompatibile.
     Per installarlo sopra una beta firmata bisogna prima disinstallare
     quella (fermando la VPN), **perdendo i dati dell'app** (siti salvati,
     preferenze). Non usarlo per provare il percorso di aggiornamento OTA.
   - **Release unsigned (`-release-unsigned`)**: build direct release
     completa (GeckoView/Tor, 4 ABI) ma **senza firma**: **non è
     installabile**. Serve solo a qualificazione: verificare che la release
     compili, e che badging (package/versionCode/versionName), ABI e
     allineamento siano quelli attesi. La beta23 installabile/aggiornabile
     via OTA richiede il percorso di firma con la chiave dedicata, fuori da
     questo workflow.

## Aggiornamento dal pulsante Aggiorna dell'app (OTA)

**Allo stato attuale no**: la beta23 non è aggiornabile dal pulsante
Aggiorna. L'updater (`UpdateClient`/`UpdateChannel`) cerca un tag
`adskill-android-beta-v<versione>` più nuovo dell'installato e una release
pubblicata con asset esatto `AdsKill-Android-Beta-v<versione>-signed.apk`
(digest SHA-256 GitHub, dimensione entro 120 MB), firmato con lo stesso
certificato dell'installazione e versionCode superiore. Oggi non esiste né
tag né release beta23, e l'APK debug di test è esplicitamente escluso
dall'aggiornamento in-place.

Passi esatti che mancano, in ordine:

1. CI verde e test manuali sulla beta23, poi merge della PR in `main`
   (decisione del proprietario).
2. Il proprietario aggiunge `.github/workflows/ads-kill-beta23-test.yml`
   (copia pronta in `docs/ads-kill-beta23-test.workflow.yml`) per gli
   artifact di test, e i workflow di firma/pubblicazione beta23 analoghi a
   quelli beta22 (sign + publish), incluso il caso `26-beta23` in
   `android/signing/check_single_feed_beta2.sh`.
3. QA di upgrade beta22 → beta23 (analoga a `upgrade-qa` beta22).
4. Firma con la chiave dedicata esistente (stesso certificato della
   beta22), package `dev.aivexus.adskill.beta`, versionCode 51,
   versionName `0.1.26-beta23`, build non debuggable.
5. Pubblicazione release (prerelease, non bozza) con tag
   `adskill-android-beta-v0.1.26-beta23` e asset
   `AdsKill-Android-Beta-v0.1.26-beta23-signed.apk` più ricevuta
   `ads-kill-ota-receipt.json`, verificando SHA-256 e certificato come nel
   workflow di pubblicazione beta22.
6. Solo dopo la pubblicazione il pulsante Aggiorna della beta22 installata
   troverà e installerà la beta23 in-place, conservando i dati.

## Procedura di rollback

Punto di ripristino: branch `punto-ripristino/pre-correzioni-2026-12-28`,
commit `771e129a38b8e399c8ad6d951b5631769eb96d75`. Prima di usarlo, verifica
che punti ancora lì:

```bash
git fetch origin
git rev-parse origin/punto-ripristino/pre-correzioni-2026-12-28
# atteso: 771e129a38b8e399c8ad6d951b5631769eb96d75
```

### Se la PR non è stata mergiata

`main` non è mai stata toccata: non c'è niente da ripristinare.

1. Chiudi la PR senza merge (GitHub UI, oppure `gh pr close <numero>`).
2. Cancella il branch di fix (GitHub UI, oppure
   `gh pr close <numero> --delete-branch`, o
   `git push origin --delete <branch-fix>`).
3. Se avevi installato l'APK debug beta23 su un device di test, disinstallalo
   (vedi nota su versionCode qui sotto).

### Se la PR è stata mergiata

Via preferita, **revert** (storia preservata, nessun force-push):

```bash
git fetch origin
git checkout main
git pull --ff-only
# merge commit della PR:
git revert -m 1 <sha-del-merge-commit>
# se invece la PR è stata squash-mergiata, revert del singolo commit:
# git revert <sha-del-commit-squash>
git push origin main
```

Se `main` è protetta, fai il revert su un branch e mergialo con una PR di
rollback. In caso di conflitti nel revert (commit successivi sugli stessi
file), risolvili a mano verificando che il risultato coincida con il punto di
ripristino per i file interessati:
`git diff origin/punto-ripristino/pre-correzioni-2026-12-28 -- <path>`.

Via drastica, **reset di `main` al punto di ripristino**: solo con decisione
esplicita di Roberto, perché riscrive la storia pubblicata (force-push),
rompe cloni e PR aperte basate sulla `main` attuale e può essere bloccata
dalla branch protection. Se decisa:

```bash
git fetch origin
# 1) conserva comunque la main attuale su un branch di backup
git branch backup/main-pre-rollback-2026-12-28 origin/main
git push origin backup/main-pre-rollback-2026-12-28
# 2) reset al punto di ripristino e force-push con lease
git checkout main
git reset --hard 771e129a38b8e399c8ad6d951b5631769eb96d75
git push --force-with-lease origin main
```

Dopo un reset, chiunque abbia un clone deve riallinearsi
(`git fetch origin && git reset --hard origin/main` sul proprio branch
locale di `main`) e le PR aperte vanno ricontrollate/ribasate.

### Nota su versionCode 51 e downgrade OTA

Android e l'updater OTA non installano un APK con `versionCode` inferiore a
quello già installato. Quindi:

- Se beta23 (51) è stata distribuita/installata, tornare indietro via OTA
  con un APK 50 (beta22) **non funziona**: il rollback del codice va
  ripubblicato con un `versionCode` **superiore a 51** (es. 52), oppure
  l'utente deve disinstallare e reinstallare, perdendo i dati.
- Il `versionCode` 51 non va riusato per un APK con contenuto diverso una
  volta distribuito: stessa versione, contenuto diverso confonde updater e
  verifiche di integrità. Ogni nuova distribuzione deve avere un
  `versionCode` nuovo e crescente.
- Il rollback del solo codice sorgente (revert/reset qui sopra) non
  "disinstalla" niente dai device: riguarda solo il repository.
