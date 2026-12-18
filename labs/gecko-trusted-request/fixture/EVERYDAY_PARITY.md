# Internal Everyday Gecko parity checkpoint

Baseline inspected: Android .24 tag `adskill-android-beta-v0.1.24-beta1`,
`ProtectedBrowserActivity.java`. This is a QA branch; WebView remains the
product default. No APK is publishable from this branch.

- Integrated to qualify: HTTPS address/search, tab selection and close, Back/Forward/Reload, visible title/address, exact-origin opt-in tracker pixels, saved HTTPS homes and ephemeral origin-only history, bounded anonymous same-origin TXT/PDF attachments, isolated Tor reader entry. The real daily browser does not yet expose normal Android Autofill the way .24 WebView does; the current Gecko proof is an isolated synthetic Android provider.
- .24 actions still missing or narrower in Everyday: per-page zoom in/out; clean-copy tracking control; rescue/consent for difficult site redirects and .24 AIVEXUS authentication; normal credential provider controls; save full page and save copied links / reopen complete non-login URLs (only canonical HTTPS homes here); signaled browser history choice persists in .24 but this candidate is deliberately per-tab RAM only; visual element picker, remembered cosmetic rules, and ManhuaPlus specific banner filter; official Tor Browser external handoff choices (the candidate offers the isolated embedded text reader; this is not equivalent to Tor Browser). 
- Do not infer YouTube in-video blocking, playback compatibility, general extension support, or device/Galaxy sign-off from the above.
- Small measurable next parity slice: port Zoom + clean-copy as per-tab current-page actions. Verify zoom affects the active Gecko document and changing tab doesn't leak zoom; verify copied cleaned links preserve playback/list/position and clean only known tracking keys, without changing navigation or sending URLs to other apps. Retain original copy behavior for noneligible URLs.
- Packaging compression is a separate measurement: do not weaken reproducibility or ABI/updater identification to reduce one APK's size.
