# Draft: an update path for the complete one-file Android APK

This branch is not a release, not signed, and does not change Aggiorna on any
installed device. It leaves version codes and release workflows unchanged.

The published 0.1.24 beta checks only the legacy namespace and rejects an APK
over 120 MiB. A measured compressed ARM64 engine APK was already over that
limit, and the compressed three-ABI test APK was 308,711,338 bytes.

This client prototype reads a second nonoverlapping tag prefix in the **Beta**
package only. A compatible user would receive one self-contained APK chosen
for the phone's preferred supported ABI. No split APK, second browser or extra
engine download is proposed. Standard and legacy assets retain their existing
name and size ceiling; engine assets have a separate tested size bound.
All expect an exact release URL, digest, size, versionName, increasing
installed versionCode, package identity and existing single signing certificate.
The engine package must contain both Gecko and Tor native libraries for the
chosen ABI. The ZIP entry check is an additional guard, not a replacement
for Android's installer and package signing.

A legacy small bridge release would need explicit authorization and separate
release validation. It would have to remain visible to .24 even after the
new engine tag exists. Versions and signatures must be tested with actual
signed artifacts: .24 < bridge < engine. The directly downloadable completed
engine APK can be one install; from unchanged .24, Aggiorna would require a
bridge install then the full APK. This branch does not implement any GitHub
publication, sign operation, or runtime engine/browser integration.
