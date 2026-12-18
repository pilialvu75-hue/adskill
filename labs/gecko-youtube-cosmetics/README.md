# YouTube: established card cosmetics only

Ports the existing .24 desktop/mobile Browse/Search sponsored card CSS, with the same public HTTPS host, standard-port and top-frame limits. It does not change the player, ads inside streams, authentication, verification or requests. The QA fixture serves synthetic DOM locally for intercepted URLs; no request reaches YouTube. This is a render-level test, not a public YouTube or Android playback claim.
