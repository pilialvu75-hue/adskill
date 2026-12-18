# Fixture-free .26 packaging checkpoint

This draft packages the exact locally built Brave WASM asset alongside the normal
ARM64 application surface, under an explicit inventory-only identity and debug
signature. Existing installable package and OTA are unchanged, including the
published .25. The WASM asset is intentionally unreferenced by runtime code.
No fixtures, temporary CA, diagnostic extension or shadow/cancel instrumentation
may enter the APK.

This is a product-shaped packaging checkpoint, not a usable Brave feature.
The ordinary Gecko runtime still lacks an authoritative request-lifecycle
property on arbitrary page, app-background and process transitions. The closed
laboratory proves narrower cases but uses a closed fixture marker to contain
that limitation. Do not remove the boundary by activating the asset, changing
release identity, or substituting a domain-only rule. Promotion needs a
separate reviewed patch preserving lifecycle, grant, revocation and current
session/document checks; existing Mozilla ETP is independent.
