# ADS Kill — Roadmap

Aggiornata il 28 dicembre 2026. Un solo prodotto per piattaforma, aggiornamenti nel canale esistente e priorità ai risultati verificati. Distinguere sempre codice integrato, test automatici, release pubblicata e collaudo sul dispositivo. Nessuna spesa, modifica delle protezioni o divulgazione di dati senza autorizzazione.

## Stato verificato

- **Windows:** [0.2.3 beta16](https://github.com/pilialvu75-hue/adskill/releases/tag/adskill-windows-v0.2.3-beta16), installer e ZIP con digest verificabili. Aggiornamento confermato dall'utente; il collaudo completo su dispositivo resta distinto. Build non Authenticode. Filtro HOSTS, WebView2, preferiti, ripresa e Nexus con invio manuale; batch esplicito, non audit automatico.
- **Android:** [0.1.26 beta22](https://github.com/pilialvu75-hue/adskill/releases/tag/adskill-android-beta-v0.1.26-beta22), APK firmato e receipt OTA. Test di installazione sul dispositivo ancora da confermare. DNS/VPN, Gecko e Classic; preservare firma e aggiornamento in-place.
- **Nexus:** gruppo locale, etichette non autenticate, evidenze selezionate e anteprima/copia esplicite; invio manuale. Test precedenti file pubblici e batch riusciti. Inventario pubblico in main come componente; [PR #276](https://github.com/pilialvu75-hue/adskill/pull/276) ancora in verifica. Ultimo collaudo isolato: errore nella verifica del digest, zero richieste, motore non avviato. Accesso diretto di Gemini all'intero repository non dimostrato.

## P0 — Nexus: audit reale e intuitivo

1. Correggere il blocco del digest mantenendo confronto esatto SHA256 e identità del binario; completare collaudo isolato, regressioni file/batch e prova reale Windows.
2. Primo obiettivo Gemini: selezione esplicita repository/commit, inventario completo, ricerca dei file pertinenti, consultazione controllata, evidenze riferite ai file esatti; evitare copia manuale di un file alla volta. Prima repository pubblici, poi accessi privati esplicitamente autorizzati. Niente trasferimento di login, cookie o token; non aggirare protezioni o restrizioni geografiche. API alternativa opzionale solo gratuita, nessun fallback a pagamento.
3. Solo dopo l'audit Gemini verificato, aggiungere una seconda IA e dialogo tra IA: confronto delle analisi, evidenze, indicazione dei contenuti non verificati, controllo dell'utente su invio e modifiche. Audit in lettura separato da proposta/PR/merge; nessun permesso reale attribuito a un'etichetta locale.

## P1 — browser, sicurezza e pubblicità

- Valutare Brave/filtri compatibili e licenze in ambiente isolato. Brave non integrato e video YouTube senza annunci non dimostrato: prova ripetibile e comparativa, preservando navigazione e riproduzione.
- Android: parità Gecko/Classic, ricerca, preferiti e ripresa, scorrimento/ritorno, menu, barra indirizzi, popup; collaudo su dispositivo con VPN, attivazione/disattivazione, eccezioni e firma OTA. Non eliminare fallback prima della parità reale.
- Windows: installer/schema OTA esistenti, preservare schede e bozze, verifica upgrade beta16→prossima; test fisici HTTPS/navigazione/clipboard e revoche. Non dichiarare una build firmata se non lo è.
- Privacy: Tor/VPN per app solo dove supportati e collaudati; screenshot opt-in ordinario con avviso, contesti protetti mai sbloccati automaticamente; nessun accesso ai dati privati per il filtro. Eseguire regressioni nelle due piattaforme.

## P2 — manutenzione e qualità

- Integrare solo miglioramenti testati nel prodotto unico. Per ogni beta: commit preciso, test e log, pacchetto ufficiale, SHA256, installazione/aggiornamento verificato. Mantenere punti di ripristino senza perdere funzioni. Identificare costi, licenze e limiti prima di nuove dipendenze.
- Audit indipendenti: registrare per ogni osservazione commit, file, gravità, evidenza riproducibile, falso positivo eventuale, correzione, collaudo e stato. Non considerare verificato un suggerimento prima di confrontarlo con il codice. Nessun dato sensibile nei report pubblici.

## Riferimenti

- [README](README.md)
- [Nexus Android](docs/ADS_KILL_NEXUS_LOCAL.md) / [Nexus Windows](docs/ADS_KILL_NEXUS_WINDOWS_LOCAL.md)
- [Benchmark filtri](docs/AD_BLOCKER_BENCHMARK.md) / [parità Gecko](docs/android-gecko-parity.md)
- [OTA Android](docs/ANDROID_BETA_OTA.md) / [firma e aggiornamenti](docs/SIGNING_AND_UPDATES.md)
