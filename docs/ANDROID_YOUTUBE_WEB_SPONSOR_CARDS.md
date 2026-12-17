# ADS Kill Android — schede sponsorizzate su YouTube Web

Testo per note beta: nel browser integrato, ADS Kill prova a nascondere alcune schede sponsorizzate nelle pagine Scopri e Ricerca di YouTube Web. Non blocca gli annunci durante i video, non interviene sul player e non modifica l’app YouTube, Chrome o Samsung Internet. La funzione è separata dall’opzione Filtro ManhuaPlus.

## Perimetro

- Solo host HTTPS esatti `youtube.com`, `www.youtube.com`, `m.youtube.com`, frame principale e porta HTTPS predefinita.
- Due identificatori di elementi sponsorizzati documentati da [osservazioni pubbliche desktop](https://github.com/uBlockOrigin/uAssets/issues/20268) e [mobile](https://github.com/froggeric/DNS-blocklists/blob/main/NoYouTubeAds). I nomi degli elementi sono l’unico elemento ripreso: non importiamo liste, codice, richieste o script esterni. CSS originale e limitato alle aree Browse/Search. Nessuna ricerca per parola «Sponsored», nessuna regola sui contenitori generici, sulle raccomandazioni o sugli Shorts.
- Non modifica la navigazione, le richieste di rete, le impostazioni del player o il comportamento di altre app. Il contenuto sponsorizzato può essere comunque scaricato dal sito. Modifiche del sito possono rendere il filtro inefficace; alcune schede possono lasciare uno spazio vuoto. Non equivale a YouTube Premium.
- Test sintetico: host/porta/frame, idempotenza e perimetro dei selettori. Collaudo fisico da fare: ricerca e pagina iniziale, video normale con controlli e navigazione, elenco Shorts, tab aperto dopo cambio host e controllo ManhuaPlus con il filtro attivo/disattivo. Non stiamo dichiarando un collaudo fisico riuscito.
