# Explicit panel picker in the ordinary Gecko tab

In this candidate the browser has a single entry: the bottom toolbar button “Hide a panel”. It never switches to Classic, touches Tor, lowers tracking protection, downloads scripts, or creates persistent rules.

Only a native action on the current committed ordinary Gecko document enables the bundled extension. The picker asks for activeTab and scripting, has no host permissions and only injects the bundled script into the top frame. The user picks one eligible floating, marked advertisement or app promotion, inspects its outline, then explicitly confirms. Hiding uses in-document visibility only; it is reversed on pagehide, and Restore is also available on the current page. No arbitrary element selector, no iframe editing, no paywall or consent bypass, and no subresource/media changes. A site may render its promotion in a form that is not eligible. No claim about BFM's banner or video ads.

`node android/qa/tests/explicit-cosmetic.test.cjs` exercises the exact packaged source with a DOM/action fixture. The separate closed-network Android 15 job uses the normal launcher and bottom toolbar to open the picker and verify confirmation and restoration against a synthetic banner while preserving the consent and media elements. The test does not use a production site or Galaxy hardware.
