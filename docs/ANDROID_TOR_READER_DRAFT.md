# Lettore Tor integrato (bozza Android, non pubblicato)

Il menu **Tor → Lettore Tor integrato** può avviare un motore Tor
dentro l'APK senza Tor Browser/Orbot. Non apre la scheda normale. Il primo ingresso non
avvia la rete finché non viene premuto **Apri tramite Tor**; ogni richiesta chiude il
servizio al termine e la vista si pulisce quando esce dallo schermo.

Prima versione: solo pagine di testo e HTML statico (mostrato come testo semplice),
HTTPS e indirizzi onion v3, senza credenziali, query, cookie, referrer, link automatici,
immagini, player, redirect o contatti locali. Gli unici socket Java verso destinazioni
sono sessioni al SOCKS locale verificato tramite il canale di controllo di Tor.
Al SOCKS si passa il nome, non un indirizzo risolto dal telefono. HTTPS verifica
certificato e nome; un errore chiude la richiesta senza passare alla rete ordinaria.
Il nuovo schermo e il servizio non sono esportati e usano un processo separato,
senza WebView. Tor conserva i normali dati tecnici di bootstrap nel proprio spazio
privato; il lettore non conserva gli indirizzi in cronologia e non importa schede.

Non è il browser Tor ufficiale. Non promette anonimato, anti-impronta o equivalenza
con il browser Tor; chi deve aprire siti interattivi conserva il canale ufficiale
separato. Non è una VPN per tutte le app.

Dipendenza fissata: Guardian Project Tor for Android 0.4.9.18.1 (Maven Central);
vedi il [progetto upstream e la relativa licenza](https://github.com/guardianproject/tor-android/tree/0.4.9.18.1).
L’APK include i testi di attribuzione di Guardian Project, Tor e dipendenze in `assets/third_party/tor`; il workflow confronta le copie nell’APK con i file sorgente. Prima della distribuzione verificare
dimensione e ABI arm64/16 KiB, almeno un bootstrap e una visita HTTPS/.onion reali
da app con emulatori e Galaxy, prove di arresto per perdita di SOCKS e verifica
del percorso rete/DNS fuori dalla sessione. I test sintetici usano soltanto un
SOCKS locale di prova e non dimostrano un circuito Tor reale o l'anonimato.

L'AAR pubblicato richiede SDK di compilazione 37.2 e contiene bytecode Java 24.
Il ramo di prova aggiorna AGP/Gradle/JDK per i soli workflow PR di collaudo, senza
alzare target/minimum SDK dell'app né toccare il canale di distribuzione. L'AAR
scaricato da Maven Central aveva SHA-256
`85083f2e4dcffdda46849b10cda81cbfaf7e484fb0fad3c23b91ee5f7c9ab061`.

## Candidata 0.1.25-beta1

Il lettore fa parte di ADS Kill Beta (stesso pacchetto della .24, versionCode 27), non richiede l’APK separato Tor Test. Il canale `Aggiorna` non cambia dal solo draft. Prove reali del lettore su Android 15 emulato: [HTTPS](https://github.com/pilialvu75-hue/adskill/actions/runs/50086192744) e [sito .onion ufficiale](https://github.com/pilialvu75-hue/adskill/actions/runs/50089619960), senza app Tor esterna; non valgono come verifica sul Galaxy. La firma stabile deve essere verificata nel workflow protetto prima della consegna di un aggiornamento sovrapponibile. Brave Shields e il blocco pubblicità in-video non sono inclusi.
