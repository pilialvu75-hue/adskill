# ADS Kill Beta: aggiornamenti firmati

**Ads Kill Beta** usa l’identità dev.aivexus.adskill.beta, un certificato
permanente e release separate. La prima installazione è manuale e si aggiunge
alla precedente app, senza rimuoverla né importarne automaticamente le
preferenze. Usa una sola VPN ADS Kill alla volta.

## Una volta sola, sull’ASUS

1. Unire le PR per il lettore e la diagnostica prima di questa PR. Nel
   repository GitHub creare gli ambienti **android-beta-signing** e
   **android-beta-publication**, limitandoli a main. Configurare le protezioni
   e gli approvatori consentiti secondo le opzioni del repository.
2. In PowerShell, con un JDK e GitHub CLI installati, accedere con gh auth login.
   Nella radice del checkout eseguire ./scripts/setup-android-beta-ota.ps1.
   Aggiungere -CreateNewKey solo per il primo avvio, se non esiste ancora
   la chiave beta. Conservare il file .p12 e la password in luoghi separati;
   non inviarli in chat.
3. In **Actions → ADS Kill - signed Android beta**, avviare da main con
   **publish** disattivato. Lo ZIP è un artefatto Actions e non va
   considerato segreto in un repository pubblico. Il job verifica firma,
   package e codice dell’APK non-debug.
4. Per distribuire il canale, avviare con **publish** attivo. Pubblica una
   pre-release GitHub **pubblica** dopo le verifiche; non sovrascrive una beta.
   Controlla la continuità del certificato e l’incremento di versione e codice.
5. Sul S24 installare la prima **Ads Kill Beta** firmata accanto alla
   versione attuale. Per collaudare un aggiornamento vero, pubblicare poi
   una seconda beta con codice maggiore e lo stesso certificato. Nell’app
   usare **Impostazioni → Controlla nuove beta**, poi confermare download e
   installazione. Verificare che le preferenze della Beta restino presenti.

Il canale originale e i suoi segreti non vengono modificati. La CI verifica
entrambi i pacchetti e il rifiuto di firma, versione o contenuto incompatibili;
non equivale a un aggiornamento fisico sul S24.
