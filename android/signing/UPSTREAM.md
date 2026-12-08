# AIVEXUS original Android package checks

`verify_apk.py` and `test_verify_apk.py` are unchanged copies from
[AIVEXUS Starter Pack, commit 2672a3d](https://github.com/pilialvu75-hue/AI-Orchestrator-Module-Library/tree/2672a3d0f7720b0e280ca79a0667e56a19f3ec5d/starter-kits/aivexus/signing).
Tests run on pull requests without signing keys. The normal branch-only signing
stage uses the validator to check identity, increasing version code, absence of
debug flag and the explicit owner-confirmed ADS Kill SHA-256 certificate.
Nothing generates or replaces a signing key. The standalone beta pipeline does
not adopt the upstream stable-only public manifest publisher.
