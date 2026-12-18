# .25 direct ARM64 tester path (draft)

This supplements, not replaces, Aggiorna. The branch does not change versionName/versionCode (0.1.25-beta1 / 27) or OTA tag discovery. Keep the existing .24 as the latest generic public install. No sign-request file edit and no public tag or generic asset. .dailyqa, debug and ARM32/x86_64 are not deliverable here.

After separately agreed review/merger to main, only the protected manual sign-only workflow can request use of the existing beta signing environment. Enter the exact reviewed main SHA. The job compares exact official .24 receipt, signing certificate and versionCode; the direct file has a distinctive ARM64-only name. It does not have permissions or steps for a release. Download the Actions artifact into an authorized session and share the **APK**, not ZIP/Actions URL, privately through an approved delivery. Carry the receipt separately for verification. Check exact .24→.25 install-over with QA #86 before treating it as device-validated; never ask the user to uninstall.

This is the currently verified feature subset, not the complete .25 plan. After actual delivery, continue remaining scope in .26.
