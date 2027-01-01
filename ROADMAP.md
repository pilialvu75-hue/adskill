# ADS Kill — Roadmap

Aggiornata il 28 dicembre 2026. Un solo prodotto per piattaforma, aggiornamenti nel canale esistente e priorità ai risultati verificati. Distinguere sempre codice integrato, test automatici, release pubblicata e collaudo sul dispositivo. Nessuna spesa, modifica delle protezioni o divulgazione di dati senza autorizzazione.

## Visione e decisioni (28 dicembre 2026)

- **Visione:** ADS Kill deve essere una versione migliorata di Brave per pubblicità e funzionalità, integrando il meglio di Tor (canale, rete, protezioni). Brave e Tor sono open source: riutilizzare il loro codice dove licenze e architettura lo consentono. In seguito, prendere anche il meglio da altre applicazioni per anonimato, pubblicità, protezioni e antitracciamento; prima finire come si deve l'integrazione di Brave e Tor, già iniziata ma ancora in alto mare.
- **Motore:** su Android restare su Gecko (motore di Firefox, base di Tor Browser) prendendo da Brave liste, regole e pannello Scudi, senza mantenere un fork di Chromium. Multipiattaforma con nucleo condiviso (filtro, Tor, protocollo Nexus) e interfaccia nativa per piattaforma; iOS usa il motore imposto da Apple.
- **Protezione ovunque, gradualmente:** le protezioni (Tor, blocco pubblicità, futuri miglioramenti) devono funzionare sia dentro il browser sia per tutto il telefono/PC come una VPN. Su Android esiste una sola VPN alla volta: blocco DNS e Tor devono vivere nello stesso tunnel. Se una parte è troppo difficile, resta in roadmap e ci si arriva gradualmente.
- **Nexus:** gruppo come un gruppo WhatsApp dentro il browser proprietario: l'utente crea il gruppo, sceglie i partecipanti e può disattivarne uno in qualsiasi momento; messaggi, file e allegati arrivano a ogni partecipante. Il regista porta le risposte delle singole IA nella pagina gruppo e viceversa, presentandole alle IA come contenuti inoltrati esplicitamente dall'utente, con l'autore reale (utente o IA) indicato nel messaggio e conservato nel registro Nexus. Nexus si occupa dell'interazione tra IA e repository. La modifica di un repository si attiva solo su decisione dell'utente, scegliendo chi può farla, con conferma sul diff.
- **Automazione regolabile:** il più automatico possibile, ma il livello lo sceglie l'utente (per esempio 99% automatico o solo 10%), gruppo per gruppo. Con IA web gratuite (ChatGPT, Gemini) niente rischi di ban account: Nexus prepara, copia e importa; l'utente verifica e preme personalmente l'invio, senza invii automatici né attribuzioni ingannevoli. Automazione spinta solo con modelli locali o API dell'utente. Budget zero: nessuna API a pagamento.
- **Idee approvate:** pannello Scudi per sito; liste di blocco serie e aggiornabili, riutilizzando gli aggiornamenti delle liste di Brave se licenze e formato lo consentono; contenitori separati per contesto (personale, lavoro, banca, anonimo); modelli di gruppo Nexus con salvataggio e riapertura del gruppo; registro del gruppo esportabile.

## Stato verificato

- **Windows:** [0.2.3 beta16](https://github.com/pilialvu75-hue/adskill/releases/tag/adskill-windows-v0.2.3-beta16), installer e ZIP con digest verificabili. Aggiornamento confermato dall'utente; il collaudo completo su dispositivo resta distinto. Build non Authenticode. Filtro HOSTS, WebView2, preferiti, ripresa e Nexus con invio manuale; batch esplicito, non audit automatico.
- **Android:** [0.1.26 beta22](https://github.com/pilialvu75-hue/adskill/releases/tag/adskill-android-beta-v0.1.26-beta22), APK firmato e receipt OTA. Test di installazione sul dispositivo ancora da confermare. DNS/VPN, Gecko e Classic; preservare firma e aggiornamento in-place.
- **Nexus:** gruppo locale, etichette non autenticate, evidenze selezionate e anteprima/copia esplicite; invio manuale. Test precedenti file pubblici e batch riusciti. Inventario pubblico in main come componente: [PR #276](https://github.com/pilialvu75-hue/adskill/pull/276) integrata dopo il collaudo isolato [Windows packaged QA](https://github.com/pilialvu75-hue/adskill/actions/runs/52281534119) e la [verifica installer](https://github.com/pilialvu75-hue/adskill/actions/runs/52281534128) superati. Non costituisce una prova fisica ASUS o di accesso diretto di Gemini all'intero repository.

## P0 — Nexus: audit reale e intuitivo

1. Il blocco digest del collaudo isolato è risolto (#276). Preservare confronto SHA256 e identità del binario, verificare regressioni file/batch e prova reale Windows. Valutare il delta residuo della [bozza #271](https://github.com/pilialvu75-hue/adskill/pull/271) su main aggiornato: consegna manuale di un link pubblico verificato, non audit automatico; non reintegrare alla cieca le parti sovrapposte a #276.
2. Primo obiettivo Gemini: selezione esplicita repository/commit, inventario completo, ricerca dei file pertinenti, consultazione controllata, evidenze riferite ai file esatti; evitare copia manuale di un file alla volta. Prima repository pubblici, poi accessi privati esplicitamente autorizzati. Niente trasferimento di login, cookie o token; non aggirare protezioni o restrizioni geografiche. API alternativa opzionale solo gratuita, nessun fallback a pagamento.
3. Solo dopo l'audit Gemini verificato, aggiungere una seconda IA e dialogo tra IA: confronto delle analisi, evidenze, indicazione dei contenuti non verificati, controllo dell'utente su invio e modifiche. Audit in lettura separato da proposta/PR/merge; nessun permesso reale attribuito a un'etichetta locale.
4. Regista Nexus: risposte delle singole IA nella pagina gruppo e messaggi del gruppo alle singole IA, inoltrati esplicitamente dall'utente con autore reale (utente o IA) sempre riconoscibile nel messaggio e nel registro; partecipanti disattivabili in qualsiasi momento; allegati e informazioni di analisi recapitati a ogni partecipante autorizzato.
5. Automazione regolabile dall'utente (10–99%) per gruppo, senza rischi di ban: con IA web gratuite l'invio resta manuale; modelli di gruppo (audit, studio, media) con salvataggio/riapertura del gruppo e registro esportabile. Blocchi noti da risolvere: limite messaggi 2.000 caratteri e filtro segreti che rifiuta l'intero testo invece di oscurare il valore.

## P1 — browser, sicurezza e pubblicità

- Valutare Brave/filtri compatibili e licenze in ambiente isolato. Brave non integrato e video YouTube senza annunci non dimostrato: prova ripetibile e comparativa, preservando navigazione e riproduzione.
- Android: parità Gecko/Classic, ricerca, preferiti e ripresa, scorrimento/ritorno, menu, barra indirizzi, popup; collaudo su dispositivo con VPN, attivazione/disattivazione, eccezioni e firma OTA. Non eliminare fallback prima della parità reale.
- Windows: installer/schema OTA esistenti, preservare schede e bozze, verifica upgrade beta16→prossima; test fisici HTTPS/navigazione/clipboard e revoche. Non dichiarare una build firmata se non lo è.
- Privacy: Tor/VPN per app solo dove supportati e collaudati; screenshot opt-in ordinario con avviso, contesti protetti mai sbloccati automaticamente; nessun accesso ai dati privati per il filtro. Eseguire regressioni nelle due piattaforme.
- Pannello Scudi per sito con protezioni attive di default; liste di blocco serie e aggiornabili (aggiornamenti delle liste Brave se licenze/formato lo consentono), filtro cosmetico per i riquadri pubblicitari fissi durante lo scorrimento; contenitori separati per contesto.
- Protezione per tutto il dispositivo: tunnel unico Android con blocco DNS e Tor insieme (una sola VPN alla volta), poi equivalente Windows; dichiarare sempre cosa è protetto e cosa no.

## P2 — manutenzione e qualità

- CI: [PR #281](https://github.com/pilialvu75-hue/adskill/pull/281) integrata in `main` (`a4107f2`): limitati i trigger dei dry storici Android beta17–21 al rispettivo workflow; 5/5 dry del candidato superati. Nessuna prova del nuovo comportamento dei trigger su una modifica Android ordinaria in `main` ancora verificata. Firma, pubblicazione, OTA e codice prodotto invariati.
- Integrare solo miglioramenti testati nel prodotto unico. Per ogni beta: commit preciso, test e log, pacchetto ufficiale, SHA256, installazione/aggiornamento verificato. Mantenere punti di ripristino senza perdere funzioni. Identificare costi, licenze e limiti prima di nuove dipendenze.
- Audit indipendenti: registrare per ogni osservazione commit, file, gravità, evidenza riproducibile, falso positivo eventuale, correzione, collaudo e stato. Non considerare verificato un suggerimento prima di confrontarlo con il codice. Nessun dato sensibile nei report pubblici.

## P3 — estensioni e traduzione dei fumetti (dopo la stabilizzazione)

- **Traduci fumetto**: pulsante opzionale durante la lettura, su richiesta dell'utente. Riconoscere il testo nelle nuvolette delle immagini (OCR), tradurlo nella lingua scelta e visualizzarlo senza modificare il file originale. Alternare originale/traduzione, rispettare ordine delle vignette e riquadri; prevedere annullamento e segnalazione del testo non riconosciuto.
- Preferire elaborazione locale leggera, progressiva e cancellabile. Nessuna trasmissione di immagini o contenuti a un provider esterno senza scelta esplicita; niente traduzioni in background, spese o carico permanente. Qualificare Android e Windows su fumetti di prova autorizzati, con misure di qualità, RAM e latenza. Non aggirare protezioni del sito o diritti di accesso.
- **Decisione 1 gennaio 2027:** protezione Brave nativa come priorità dove compatibile. Gestore generale delle estensioni, non limitato a uBlock: ricerca nelle fonti ufficiali, installazione, attivazione/disattivazione, aggiornamento e rimozione, con manifest e permessi leggibili e scelta esplicita dell'utente. Su Android qualificare le WebExtensions Firefox firmate tramite le API GeckoView; su Windows qualificare le estensioni Chromium/MV3 tramite le API effettivamente supportate da WebView2. Non simulare la compatibilità con tutte le estensioni: dichiarare i limiti, rifiutare firme non valide o permessi non supportati, separare i contesti sensibili e verificare revoca, aggiornamento e rollback.
- uBlock Origin (Firefox) o variante Chromium resta una futura estensione opzionale, separata e con permessi verificati. Non attivare contemporaneamente filtri concorrenti; estensioni aggiuntive disattivate nel canale Tor e isolate da account e Nexus. Nessun caricamento di estensioni esterne non autorizzato; non dichiarare compatibilità prima dei collaudi reali.

## Riferimenti

- [README](README.md)
- [Nexus Android](docs/ADS_KILL_NEXUS_LOCAL.md) / [Nexus Windows](docs/ADS_KILL_NEXUS_WINDOWS_LOCAL.md)
- [Benchmark filtri](docs/AD_BLOCKER_BENCHMARK.md) / [parità Gecko](docs/android-gecko-parity.md)
- [OTA Android](docs/ANDROID_BETA_OTA.md) / [firma e aggiornamenti](docs/SIGNING_AND_UPDATES.md)
