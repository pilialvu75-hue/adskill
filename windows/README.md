# ADS Kill Windows 0.2.3 Beta 19 (TEST candidate)

Per Windows x64, la candidata mantiene lo stesso Setup per utente, gli stessi
preferiti locali e lo stesso canale «Aggiornamenti ADS Kill». Il browser può
riaprire l'ultima pagina HTTPS idonea chiusa tramite ↶ o Ctrl+Maiusc+T.
Il ripristino tiene un solo indirizzo in memoria: non conserva query di ricerca,
accessi o la cronologia della scheda e non avvia richieste prima del clic.
Quando è disponibile un Setup verificabile, Aggiorna offre **Scarica Setup**, poi **Installa e riapri ADS Kill**. Il download controlla dimensione e SHA-256; l’app li ricontrolla alla conferma, preserva il contrassegno Internet di Windows e lascia a Windows la decisione di eseguire il file. Non viene eseguito automaticamente. **Scarica ZIP portatile** resta separato. Se non c’è un aggiornamento verificabile, puoi comunque usare **Apri pagina del Setup**.
Un normale clic su un indirizzo HTTPS esterno idoneo può proporre la destinazione precisa in una finestra di conferma nativa (No predefinito): solo Sì apre la nuova scheda. Anche un indirizzo YouTube watch con identificatore video pubblico esatto è ammesso; non si salvano le query nei Preferiti. I blocchi per script senza gesto, popup, iframe e redirect restano attivi.
La beta 10 conserva la diagnostica e, dopo una navigazione esplicita, propone solo una destinazione HTTPS pubblica esatta di un reindirizzamento bloccato, con una seconda conferma nativa (No predefinito). Nessuna richiesta al nuovo sito prima del consenso, nessuna catena automatica e nessuna proposta per indirizzi privati o con query. La beta 9 ha confermato sul PC ASUS il blocco del reindirizzamento IANA e l'apertura diretta della destinazione finale; il nuovo consenso della beta 10 resta da collaudare sul dispositivo. La versione visibile nelle impostazioni proviene ora dal binario reale.
La beta 11 conserva l'indirizzo che stai digitando anche se una pagina precedente termina il caricamento nel frattempo. Solo la tua conferma con Invio o Apri naviga verso il nuovo indirizzo; la stellina non viene associata a una pagina non ancora aperta. Verificato con una pagina HTTPS di prova a risposta ritardata in CI; nessun collaudo fisico ASUS della beta 11.
La beta 12 porta Nexus Windows alla parità con Android per i nomi dei partecipanti: ChatGPT è distinto da Dudù, puoi scegliere un nome locale personalizzato, e l’anteprima di inoltro indica la scheda esatta. La chat conserva il nome originario del messaggio; rinomina o rimozione invalidano le anteprime precedenti. Il contenuto viene copiato solo dopo conferma: incollaggio e invio restano manuali. Nessun account, servizio IA o permesso GitHub è collegato automaticamente. Il collaudo fisico ASUS resta da eseguire.
La candidata beta 14 aggiorna la barra degli indirizzi durante la navigazione HTTPS nello stesso documento, anche dopo un clic e un ritorno nella cronologia. Un testo digitato ma non ancora inviato resta intatto anche se coincide con un indirizzo visitato dalla pagina. Comportamento verificato nel collaudo WebView2 a fixture HTTPS chiusa; non implica un nuovo blocco pubblicitario o un collaudo fisico ASUS.
La beta 19 aggiunge a Nexus l'inventario GitHub pubblico a commit immutabile, previa autorizzazione esplicita di repository, destinatario locale e rete di sistema dalla scheda normale. Il percorso UI dell'EXE reale è stato verificato in una fixture HTTPS chiusa: tre sole richieste di metadati (repository, commit, albero), nessun cookie o header di autenticazione, nessun file letto, nessuna copia o invio. L'inventario consente selezione contestuale di lotti locali con contatori distinti per lettura verificata, copia e invio dichiarato dall'utente. Non prova l'accesso a un repository pubblico reale, l'analisi di Gemini o l'intero audit automatico. Il collaudo fisico ASUS resta necessario.
La candidata beta 17 permette di scegliere esplicitamente fino a sei percorsi pubblici GitHub dello stesso repository e commit immutabile. Il piano indica file verificati e non letti, con copertura dell'intero repository sconosciuta; la lettura rimane esplicita per ciascun file e il pacchetto completo (manifest incluso) non supera 32 KiB. La copia richiede conferma; revoca o cambio del destinatario invalidano il piano. I test già qualificati per il comportamento Nexus usano una fixture chiusa, non Gemini reale. Nessun caricamento o invio automatico; non è un audit completo del repository né una nuova integrazione Brave. Il collaudo fisico ASUS resta da eseguire.
Candidata di compatibilità (non ancora distribuita): dal menu del browser protetto,
**Navigazione ordinaria (compatibilità)** apre una finestra della stessa app su un
profilo WebView2 distinto; collegamenti, redirect HTTPS pubblici, moduli e frame
legittimi non richiedono approvazione per dominio. Nexus e le sue letture isolate
restano disponibili esclusivamente nella finestra protetta preesistente. Il profilo
ordinario non importa cookie o credenziali dal profilo protetto. L'accesso Google
in WebView2 resta non supportato e va effettuato nel browser di sistema. Restano
i blocchi per schemi non HTTPS, indirizzi IP/locali riconoscibili, popup automatici,
download e richieste di permessi; TLS non viene alterato. La verifica del nome
di host è sintattica, non una garanzia contro DNS rebinding. Restano HOSTS e
rimozione cosmetica esplicita, senza nuove estensioni DNR o promessa di
blocco pubblicitario universale. Il collaudo di compatibilità è una fixture
chiusa, non AIVEXUS o un accesso reale a un account. La modalità protetta resta
il valore iniziale durante questa qualificazione.

La compilazione CI non costituisce pubblicazione.

Portable standalone Windows 11 x64 app migrated from the old `Ai-orchestrator-riserva` repository. Does not depend on AIVEXUS to build or run. This is still **the old 30-domain HOSTS filter**, not the announced full VPN. The separate `browser_adblock/` branch contains a different Chromium request/cosmetic filter, not bundled into this executable yet.

## Installazione su Windows 11 x64

Il file `AdsKill-Windows-v0.2.3-beta19-win-x64-Setup.exe` installa lo stesso ADS Kill per il solo utente corrente e crea i collegamenti sul desktop e nel menu Start. Il nuovo Setup, se individua la versione installata aperta, propone di chiuderla normalmente prima di sostituirla. Dopo un’installazione riuscita, lascia selezionato «Apri ADS Kill» e scegli «Fine» per aprire la versione appena installata. Il Setup silenzioso o avviato come amministratore non apre il browser. Gli aggiornamenti tramite Setup usano la stessa cartella; una copia portatile aperta o estratta dallo ZIP non viene chiusa o eliminata automaticamente. Preferiti e profilo rimangono in `%LOCALAPPDATA%\AdsKill`; il Setup non cambia il filtro HOSTS e non richiede privilegi amministrativi. La beta non installa aggiornamenti automaticamente. Se Windows blocca un file privo di firma Authenticode, non disattivare le protezioni.

L’icona Windows riprende risorse e colori dal launcher Android; per rigenerarla usa `python windows/installer/make-brand-icon.py` con CairoSVG.

## What's new

### 0.2.2 — siti salvati in ADS Kill

- **Siti salvati** riprende la funzione di conservare pagine HTTPS: salva, copia o rimuove l’indirizzo della pagina, non solo la home, dalla stessa app Windows. Gli indirizzi home già salvati restano disponibili. Nessuna sincronizzazione, cronologia o apertura automatica. I nuovi indirizzi devono avere un percorso semplice e non possono contenere credenziali, parametri, frammenti, porte non standard o percorsi di accesso noti.
- Restano il filtro HOSTS esistente e **Controlla aggiornamenti**. **Navigazione HTTPS** apre WebView2 nella stessa app senza privilegi amministrativi. Solo HOSTS chiede UAC; il processo del timer Ricompensa resta attivo per ripristinare il blocco dopo 60 secondi. I nuovi backup sono sotto la cartella di sistema drivers/etc/AdsKill-backups, quelli vecchi non sono spostati. Navigazione da barra, solo HTTPS e stesso sito, niente popup, estensioni, download, Google Password Manager, Brave o Tor. AIVEXUS con Cloudflare Access non funziona nel browser interno di questa candidata: il passaggio a un’altra origine non è autorizzato; usare il browser di sistema separatamente. L’EXE resta non firmato. L'installazione è manuale e il canale Windows non cambia.


### 0.2.1 — verificare se il blocco raggiunge davvero il programma

- Il testo principale ora dice **Regole HOSTS installate**, non promette di bloccare ogni pubblicità.
- Nuovo pulsante **Verifica regole HOSTS e DNS**: su richiesta controlla 4 domini campione nelle righe HOSTS e nella risoluzione DNS di Windows, distinguendo bloccati, non bloccati e non verificabili. Non raccoglie né invia dati a ADS Kill; le risoluzioni DNS possono contattare il resolver configurato nel sistema.
- Attenzione a **WeWard dentro WEmulDroid o un altro emulatore Android**: il sistema virtuale può ignorare il file HOSTS di Windows (cfr. [Android Emulator DNS docs](https://developer.android.com/studio/run/emulator-networking-dns)). Anche un test DNS Windows PASS non verifica né il traffico Android emulato né gli annunci dentro un browser con risoluzione differente.
- Per testare WeWard nell'emulatore serve un filtro **nel sistema Android** e una verifica reale della VPN Android. Non è garantito che ADS Kill Android possa coesistere con le impostazioni VPN dell'emulatore.
- **Video premiati**: un blocco efficace può impedire il riconoscimento della visualizzazione e il pagamento dei Wards. Non promettiamo di bloccare il video e contemporaneamente ottenere la ricompensa. Il pulsante Ricompensa 60 s sospende intenzionalmente le regole HOSTS di Windows.
- Continuiamo a bloccare soltanto i 30 domini espliciti: nuove liste richiedono misure di sicurezza, protezione da falsi positivi e collaudo, non sostituzioni indiscriminate del file HOSTS.


- At application launch, check **public GitHub releases under pilialvu75-hue/adskill** automatically for a newer Windows release.
- Buttons **Controlla aggiornamenti** and **Scarica ZIP portatile**. A download happens *only* after the user confirms it.
- Only accept a correctly named `adskill-windows-vX.Y.Z[-betaN]` release and matching `AdsKill-Windows-vX.Y.Z[-betaN]-win-x64.zip` asset from the expected GitHub repository.
- Require SHA-256 `digest` advertised in GitHub's release asset API; verify the downloaded archive before finalizing it under `%LOCALAPPDATA%\AdsKill\updates`. On a failed checksum, delete the partial file.
- Open the download folder. **The beta does not automatically install or execute downloaded unsigned EXE files**. You must close Ads Kill, extract the ZIP, replace the portable app folder and reopen it.
- The updater does not collect telemetry or browsing data; it contacts GitHub's public releases API on startup (GitHub may see the network IP as with any web request).
- HOSTS marker and original backups are preserved. New backups use the protected system directory. The dedicated fixed HOSTS commands prompt for UAC; the browser is never elevated.

## How to test

1. After beta 7 is actually published, use **Aggiorna → Scarica Setup → Installa e riapri ADS Kill** from beta 6; alternatively use the exact official Setup link. The ZIP is only a portable compatibility alternative.
2. Confirm ordinary Setup actions and allow the installer to close the installed old app normally. **Do not disable Windows Defender or Smart App Control**.
3. Premi **Verifica regole HOSTS e DNS** per verificare la risoluzione Windows e annotare il risultato. In caso di WeWard in emulatore, non equiparare il test HOSTS di Windows al blocco all'interno dell'emulatore.\n4. At launch the app queries GitHub for new beta releases; if none is newer it should report none, then click **Controlla aggiornamenti** to test manually. The first beta tests the *checking infrastructure*; future beta releases test actual download and version comparison.
4. Test **Attiva blocco** then **Disattiva blocco**. HOSTS should be returned to its prior contents except for external changes.
5. Use the `browser_adblock` extension separately if testing website banners, since this app still filters only 30 exact DNS names.

**Neither this app nor the browser prototype bypasses sites' legal age verification.** The experimental Privacy & Age branch is parked; focus is ad blocking.

## Limitations and recovery

- No VPN, HTTPS interception, automatic silent installation or built-in YouTube pre/mid-roll removal.
- Binary unsigned; no warranty of being installable when Windows Smart App Control blocks it. Do not weaken OS security.
- If the app cannot disable HOSTS rules, run Notepad as administrator, open `C:\Windows\System32\drivers\etc\hosts`, delete only entries between `# ADS-KILL BEGIN v1` and `# ADS-KILL END v1`, and flush DNS with `ipconfig /flushdns`. Backups at `C:\ProgramData\AdsKill\backups`.
- Windows 8.1 is not supported (.NET 10).

## Build

```powershell
dotnet run --project windows/AdsKill.Windows.Tests/AdsKill.Windows.Tests.csproj -c Release
dotnet publish windows/AdsKill.Windows/AdsKill.Windows.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
```

La beta 7 introduce AIVEXUS Nexus: gruppo locale da un massimo di quattro schede, etichette scelte dall'utente, messaggi ed evidenze in memoria, lettura completa, promemoria di intenti repository revocabili e copia esplicita con anteprima. Le identità non sono verificate e non sono attivi collegamenti o invii automatici. Nessun dato del gruppo viene salvato.
