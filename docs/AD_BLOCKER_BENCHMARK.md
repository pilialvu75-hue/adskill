# Confronto: ADS Kill, filtri web e DNS

Rassegna estesa per Android, browser desktop e rete, non un elenco di ogni app
esistente. Le voci sotto sono riferimenti tecnici, non risultati di prove
comparative sul Galaxy S24 FE. Non importiamo codice o liste di terzi.

| Livello | Progetti | Da confrontare in ADS Kill |
|---|---|---|
| Browser con filtro | [Brave Shields](https://brave.com/shields/), [Firefox Focus](https://www.mozilla.org/firefox/browsers/mobile/focus/), [Samsung Internet](https://developer.samsung.com/browser/android/overview.html) | Richieste, protezione durante la navigazione, limiti distinti da quelli della VPN. |
| Estensioni | [uBlock Origin](https://github.com/gorhill/uBlock), [uBlock Origin Lite](https://github.com/uBlockOrigin/uBOL-home), [AdGuard Browser Extension](https://github.com/AdguardTeam/AdguardBrowserExtension), [Adblock Plus](https://adblockplus.org/), [Ghostery](https://www.ghostery.com/) | Nascondere contenitori pubblicitari che sopravvivono al blocco di rete; eccezioni semplici, regole conservative. |
| Sul telefono | [AdAway](https://adaway.org/), [RethinkDNS](https://github.com/celzero/rethink-app), [Blokada](https://github.com/blokadaorg/blokada), [TrackerControl](https://github.com/TrackerControl/tracker-control-android), [personalDNSfilter](https://f-droid.org/packages/dnsfilter.android/), [AdGuard Android](https://adguard.com/en/adguard-android/overview.html) | Stato verificabile, regole DNS ben separate dal filtro browser, gestione locale e corretta delle eccezioni. |
| DNS di rete | [Pi-hole](https://pi-hole.net/), [AdGuard Home](https://github.com/AdguardTeam/AdGuardHome), [NextDNS](https://nextdns.io/), [Control D](https://docs.controld.com/docs/filters) | Liste ed eccezioni al livello del dominio. Non provano nulla sul video inserito in una pagina o sul suo DOM. |

## Cosa implementa questa beta

La schermata facoltativa **Navigazione protetta** usa Android WebView come
lettore web leggero, senza scaricare un motore e senza cambiare la VPN.
Non modifica Chrome, Samsung Internet, il browser predefinito o la app YouTube.
Blocca le nuove finestre, limita i passaggi tra origini HTTPS, filtra risorse
dei domini pubblicitari già noti e rifiuta l'accesso a file e contenuti locali.
L'opzione **Nascondi un riquadro** permette di scegliere un elemento flottante
o un iframe senza attivare il suo link e senza nascondere le vignette normali.
Sul dominio ManhuaPlus cerca anche il marchio Dadanews nelle etichette dentro
riquadri flottanti. Se il marchio è dentro un iframe non accessibile, rimane
disponibile la selezione manuale. Non vengono caricati filtri o script remoti.

## Prova S24 FE

1. Aprire `https://manhuaplus.com/manga/tales-of-demons-and-gods01/chapter-530-1/`
   nella navigazione protetta. Scorrere le vignette, premere **Capitolo successivo**.
2. Verificare che non si aprano finestre pubblicitarie e che un salto a un
   dominio diverso non avvenga senza un'azione esplicita. Se resta un riquadro
   sopra le vignette, usare **Nascondi un riquadro** e verificare che immagini
   e scorrimento funzionino ancora. Ripetere dopo ricarica.
3. Il collaudo di YouTube web resta separato: verificare stesso video nella
   stessa regione, pre-roll/mid-roll, pausa e ricerca, e non segnare PASS
   semplicemente perché una riproduzione non ha ricevuto un annuncio.
   [Brave descrive le proprie correzioni specifiche per YouTube web](https://brave.com/whats-new/android-youtube-improvements/).
   Questo lettore non implementa quei correttivi e non modifica YouTube ufficiale.
4. Per un filtro browser più ampio, valutare un'integrazione nativa
   [GeckoView e WebExtensions](https://firefox-source-docs.mozilla.org/mobile/android/geckoview/consumer/web-extensions.html)
   o un motore con regole compatibili, verificando dimensioni, licenze e aggiornamenti.
