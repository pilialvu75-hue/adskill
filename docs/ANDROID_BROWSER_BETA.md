# ADS Kill Android: browser protetto e aggiornamento Beta

## Funzioni e limiti

- Barra indirizzi e ricerca, fino a otto schede, comandi indietro/avanti, zoom, preferiti, cronologia locale solo se attivata. Le schede non si ripristinano dopo la chiusura dell’app. La cronologia non registra i parametri delle query.
- Navigazione interna HTTPS: un nuovo dominio non viene aperto automaticamente. Il blocco DNS/VPN, il filtro per pagina e le eccezioni locali restano distinti.
- **Protezione pagina → Protezione anti-tracciamento:** intercetta alcuni collettori noti di terze parti; è possibile mettere in pausa solo questo filtro per il sito corrente. Non è Brave Shields e non blocca tutti i tracker.
- **YouTube Web:** riconosce due tipi di schede sponsorizzate di ricerca o navigazione del sito Web. Non tocca il player, non blocca annunci nei video e non protegge l’app YouTube.
- **Schede → Nuovo indirizzo in Tor Browser:** conferma un indirizzo HTTPS, senza query o frammento, e aprilo nell’app Tor Browser ufficiale se già installata. ADS Kill non visita l’indirizzo. **Pagina e zoom → Apri in Tor Browser** apre una pagina già vista: la visita precedente non passa retroattivamente da Tor. ADS Kill non contiene Tor.
- **Pagina e zoom → Copia link senza tracciamento:** ripulisce soltanto la copia da alcuni parametri di marketing noti, senza modificare la pagina. I parametri estranei restano e i link con chiavi di autenticazione o firma riconosciute non vengono copiati tramite questa azione.
- **Accedi ad AIVEXUS nel browser:** se il sito privato richiede il consueto passaggio al suo Cloudflare Access, il browser protetto mostra un pulsante per riaprire l’indirizzo AIVEXUS nel browser predefinito. Il login e l’eventuale salvataggio della password avvengono lì. ADS Kill non riceve password o sessioni del browser esterno; non sono state modificate le regole del sito. La presenza di questa funzione non dimostra l’autenticazione di un account reale.

Non è stata introdotta la compatibilità con le estensioni Firefox, l’integrazione nativa Brave o Tor, né una nuova versione Windows. Per le differenze su YouTube vedi [i limiti del filtro delle schede](ANDROID_YOUTUBE_WEB_SPONSOR_CARDS.md).

## Firma e pubblicazione

- Pacchetto **`dev.aivexus.adskill.beta`**. App Standard e compilazioni debug restano separate.
- La richiesta di firma di `main` conserva **`publish: false`**: produce un artefatto in Actions e non cambia **Aggiorna**.
- La pubblicazione usa il flusso autorizzato **ADS Kill - signed Android beta** su `main` con `publish=true`. Verificare che l’APK pubblico e quello precedente abbiano la stessa firma e che il nuovo `versionCode` sia maggiore; confrontare il file pubblico con il suo receipt.
- Collaudo fisico da separare dalla CI: aggiornare sul Galaxy senza disinstallare, verificare preferiti e cronologia, accesso privato nel browser esterno, copia ripulita, prima apertura Tor e ritorno all’app, avvio/arresto della VPN. Non usare dati o credenziali reali per le prove automatiche.
