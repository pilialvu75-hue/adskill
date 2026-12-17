# ADS Kill Android — Copia link senza tracciamento

Nel Browser protetto, apri **Menu → Pagina e zoom → Copia link senza tracciamento**. È una copia manuale: il browser non modifica la pagina, i suoi cookie, né i link già salvati. Non inoltra automaticamente il link e non rilegge gli appunti. Sui livelli Android che offrono l’anteprima degli appunti, la copia è contrassegnata come sensibile per non mostrarne il contenuto in chiaro; non rende gli appunti privati.

Rimuove dalla copia solo alcuni parametri noti di campagna/pubblicità (`utm_source`, `utm_medium`, `utm_campaign`, `utm_content`, `utm_term`, `utm_id`, `gclid`, `dclid`, `fbclid`, `msclkid`). Gli altri parametri, il percorso e l’ancora restano invariati. L’opzione è disabilitata quando l’indirizzo non è ancora visibile/confermato o presenta marcatori tipici di autenticazione o firma: non è un rilevatore infallibile dei segreti, quindi controlla comunque il link prima di condividerlo.

È un passo nella direzione del [filtraggio dei parametri di Brave](https://brave.com/privacy-updates/5-grab-bag/), non l’equivalente della pulizia automatica durante la navigazione. Non sostituisce la pagina Web, non tocca Cloudflare Access e non introduce codice o liste esterne. Riferimento per [l’anteprima degli appunti Android](https://developer.android.com/privacy-and-security/risks/secure-clipboard-handling).
