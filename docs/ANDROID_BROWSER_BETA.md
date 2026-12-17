# Android Beta 0.1.18: browser protetto

Il candidato **0.1.18-beta1** (versionCode **20**) aggiunge ricerca dalla barra
indirizzi, navigazione indietro/avanti, fino a otto schede create dall'utente,
salvataggio della pagina nei preferiti e cronologia locale, disattivata finché
non viene scelta esplicitamente. La cronologia esclude i parametri della query;
apertura e chiusura delle schede non eliminano i preferiti o la cronologia.

Ogni scheda conserva la sua pagina e l'origine HTTPS ammessa nella sessione
del browser. I popup non aprono schede, le richieste da un dominio diverso
sono confermabili solo quando arrivano da un gesto diretto in primo piano e
non si trasferiscono da una scheda all'altra. Le schede non si ripristinano
automaticamente dopo la ricreazione dell'Activity o l'uscita dall'app.

Nessuna nuova architettura del filtro VPN DNS Android, nessuna modifica al
programma Windows e nessun nuovo blocco garantito degli annunci video YouTube.
Brave, GeckoView, Tor ed estensioni non fanno parte di questa beta.

## Firma, canale e collaudo

- Pacchetto **`dev.aivexus.adskill.beta`**, provider **`dev.aivexus.adskill.beta.updates`**.
- Ultima base firmata pubblicata: `adskill-android-beta-v0.1.17-beta1`, code 19.
- La richiesta di firma sul ramo `main` imposta **`publish: false`**. Produce
  solo un artefatto in Actions e non cambia ciò che appare in **Aggiorna**.
- Prima della consegna, verificare l'APK precedente e quello nuovo con il
  medesimo certificato, e che il nuovo code sia maggiore. Tenere separati
  pacchetto firmato del canale Beta, app Standard e compilazioni debug.
- Dopo il collaudo, la pubblicazione avviene solo tramite avvio manuale
  autorizzato di **ADS Kill - signed Android beta** su `main` con
  `publish=true`. Ricontrollare tag **`adskill-android-beta-v0.1.18-beta1`**,
  receipt e asset **`AdsKill-Android-Beta-v0.1.18-beta1-signed.apk`**.
- Collaudo fisico da fare: aggiornare sul Galaxy S24 dall'edizione Beta
  firmata senza disinstallare, verificare preferiti esistenti, aprire/cambiare
  schede, provare un popup e avviare/arrestare la VPN. La compilazione debug
  in CI non dimostra l'installazione sul Galaxy.

## Protezione anti-tracciamento del browser (candidato, non rilascio)

Il pulsante **Protezione pagina** apre anche una scheda con il numero di richieste
a collettori noti che ADS Kill ha intercettato per il sito nella scheda corrente.
Questo filtro locale aggiuntivo verifica solo alcuni endpoint documentati di terze
parti, senza importare elenchi, script o codice da altri progetti. Non modifica
indirizzi visitati, HTTPS, cookie di terze parti, DNS/VPN o il filtro ManhuaPlus.
Per compatibilità si può mettere in pausa solo il filtro aggiuntivo per l'origine
corrente e riattivarlo da lì. L'eccezione resta sul telefono e non vale altrove.
Non vengono salvati gli indirizzi delle richieste intercettate. Il conteggio
non stima né tutte le richieste né le informazioni sottratte a ogni servizio.
Non è Brave Shields, non garantisce l'assenza di annunci video e non protegge
un'altra app.

Endpoint di riferimento: [Google Analytics Measurement Protocol](https://developers.google.com/analytics/devguides/collection/protocol/ga4/reference),
[Microsoft Universal Event Tracking](https://learn.microsoft.com/advertising/guides/universal-event-tracking).
