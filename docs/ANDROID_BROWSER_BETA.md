# ADS Kill Android: browser protetto e aggiornamento Beta

## Funzioni e limiti

- Barra indirizzi e ricerca, fino a otto schede, comandi indietro/avanti, zoom, preferiti, cronologia locale solo se attivata. La cronologia non registra i parametri delle query.
- **Schede → Ripristino schede normali:** se attivo, ricorda solo le home HTTPS delle schede ordinarie e il loro ordine, non le pagine esatte, le sessioni di accesso o Tor. Nessun caricamento al riavvio finché non tocchi **Riapri sito**.
- **Download:** per allegati HTTPS dello stesso sito, **Scarica questo file** richiede conferma e consente di scegliere dove salvare. Niente apertura automatica, cookie o reindirizzamenti. Limite 32 MiB; non supporta download da Tor, pagine di accesso o link con parametri.
- **Pagina e zoom → Barra indirizzi in basso/in alto:** cambia la posizione di ricerca, selettore schede e menu. La preferenza resta locale; i comandi di navigazione e le schede aperte non cambiano.
- Navigazione interna HTTPS: un nuovo dominio non viene aperto automaticamente. Il blocco DNS/VPN, il filtro per pagina e le eccezioni locali restano distinti.
- **Protezione pagina → Protezione anti-tracciamento:** intercetta alcuni collettori noti di terze parti; è possibile mettere in pausa solo questo filtro per il sito corrente. Tra questi, il filtro intercetta l'invio HTTPS POST al percorso di raccolta documentato di Microsoft Clarity, senza bloccare l'intero dominio. Non è Brave Shields e non blocca tutti i tracker.
- **YouTube Web:** riconosce due tipi di schede sponsorizzate di ricerca o navigazione del sito Web. La copia ripulita rimuove anche `si` dai link pubblici ai video, senza cambiare la pagina, il punto di partenza o la playlist. Non tocca il player, non blocca annunci nei video e non protegge l’app YouTube.
- **Tor → Lettore Tor integrato:** usa Tor nello stesso ADS Kill senza installare un’altra app. Legge pagine HTTPS e onion v3 in solo testo. Il lettore non importa schede, cookie, password o cronologia dal browser ordinario. Tor Browser ufficiale rimane una scelta distinta e facoltativa; non è richiesto per il lettore.
- **Pagina e zoom → Trova nella pagina:** cerca nel testo della scheda approvata, con precedente/successivo. La ricerca non cambia l’indirizzo e si chiude cambiando scheda o pagina; il testo cercato non viene salvato.
- **Pagina e zoom → Copia link senza tracciamento:** ripulisce soltanto la copia da alcuni parametri di marketing noti, senza modificare la pagina. I parametri estranei restano e i link con chiavi di autenticazione o firma riconosciute non vengono copiati tramite questa azione.
- **Continua in ADS Kill:** un reindirizzamento HTTPS di accesso può proseguire nella stessa scheda dopo la verifica e la conferma del dominio e della porta. Il permesso scade e non si estende agli altri siti; i passaggi successivi imprevisti rimangono bloccati. Gli script dell'app non operano sui moduli mentre il flusso è protetto. L'opzione esterna AIVEXUS rimane un ripiego. I provider che non consentono il browser incorporato possono rifiutare ancora l’accesso.
- **Pagina e zoom → Password e compilazione automatica:** attiva su richiesta il servizio Autofill selezionato in Android nelle pagine HTTPS approvate. ADS Kill non raccoglie né conserva password; decide il gestore se proporre salva o compila. La prova in emulatore usa esclusivamente credenziali e gestore di test: Google Password Manager e l’accesso reale AIVEXUS vanno collaudati sul Galaxy.

Non è stata introdotta la compatibilità con le estensioni Firefox, Brave Shields o l’equivalenza con Tor Browser, né una nuova versione Windows. Per le differenze su YouTube vedi [i limiti del filtro delle schede](ANDROID_YOUTUBE_WEB_SPONSOR_CARDS.md).

## Collaudo della candidata Android

- Sul Galaxy (modalità gesti e, se possibile, tre pulsanti), provare la barra in basso con la tastiera aperta, cambiare scheda, verificare che la scelta persista e tornare alla barra in alto.
- Aprire un link HTTPS dal sistema e verificare che ADS Kill compaia nel selettore. Su AIVEXUS, verificare il flusso di accesso nella stessa scheda, senza cambiare i permessi né testare con credenziali reali nell'automazione.
- Verificare che un video YouTube Web e la sua playlist partano normalmente. Controllare che la copia pulita mantenga il tempo del video. Il controllo non equivale a bloccare la pubblicità nel player.
- Senza Tor Browser installato, provare **Tor → Lettore Tor integrato** con HTTPS e .onion di prova; tornare alle schede e verificare che la visita Tor non sia in cronologia.
- Provare due schede normali, chiudere e riaprire, verificare che rimangano inattive fino a **Riapri sito**. Provare un allegato innocuo, prima annullando e poi salvandolo e confrontando il contenuto. I test automatizzati Android non sostituiscono il salvataggio reale sul Galaxy.

## Firma e pubblicazione

- Pacchetto **`dev.aivexus.adskill.beta`**. App Standard e compilazioni debug restano separate.
- La richiesta di firma di `main` conserva **`publish: false`**: produce un artefatto in Actions e non cambia **Aggiorna**.
- La pubblicazione usa il flusso autorizzato **ADS Kill - signed Android beta** su `main` con `publish=true`. Verificare che l’APK pubblico e quello precedente abbiano la stessa firma e che il nuovo `versionCode` sia maggiore; confrontare il file pubblico con il suo receipt.
- Collaudo fisico da separare dalla CI: aggiornare sul Galaxy senza disinstallare, verificare preferiti e cronologia, accesso privato nel browser esterno, copia ripulita, prima apertura Tor e ritorno all’app, avvio/arresto della VPN. Non usare dati o credenziali reali per le prove automatiche.

### Android default-browser candidate (not released)

The operating system can offer ADS Kill in its browser picker. It is never made
the default automatically. The entry accepts ordinary HTTPS links only, keeps
the WebView activity private, and does not import untrusted app extras or
permission grants. HTTP links remain blocked under the existing HTTPS-only
policy; Tor addresses are not sent to ordinary browsing from this entry.
The explicit external sign-in fallback must not hand the link back to ADS Kill
if ADS Kill is itself the Android default. This is separate from Brave filtering
and Tor, and does not change the OTA version or enable new protections.
