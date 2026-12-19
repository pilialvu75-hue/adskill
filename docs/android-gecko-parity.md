# Android: gaps to close before a single-engine experience

Baseline: public .26 beta5 (33), `5079aa9455773fd36521a75f22debcc39ac3835f`. This is a source inventory, not a decision to remove compatibility, move bookmarks, or change the default.

| Classic user-facing command | Gecko at the baseline | Migration decision |
| --- | --- | --- |
| Find in page | Missing | Native SessionFinder here; ordinary current document only. |
| Hide a box, remembered rules, legacy site-specific auto-hide | Missing | No broad migration. #177 proves only explicit activeTab mechanics on a fixed fictional fixture, not safe classification on ordinary sites. Keep Classic fallback until a defensible scope exists; don't promise universal removal. |
| Address bar at top/bottom | Gecko has a fixed top address bar | Independent layout/accessibility work. |
| Save an exact page / save copied HTTPS link | Gecko menu saves a site origin; favorites can open existing eligible HTTPS page paths | Compare both save paths before changing shared storage. |
| Restore ordinary tabs | Gecko offers one explicit recently closed safe tab, not a persistent equivalents list | Preserve privacy exclusions; separate work. |
| Per-site tracker switch | Classic exact endpoint policy; Gecko Mozilla Standard opt-in per tab | Different scope and algorithms; neither is Brave Shields. |
| Hand off to external Tor Browser | Classic actions present; Gecko exposes the integrated text reader | Treat external handoff separately; do not transfer protected or current address data by default. |
| Password/autofill | Both expose Android provider opt-in, through different UI | No password storage/import change, retain default-off. |

Tab overview, history, shared Favorites, zoom, clean link and the integrated text reader exist in Gecko; this inventory does not say they have identical behavior. The user-facing defaults, security boundaries and engine fallback stay unchanged by the Find addition.
