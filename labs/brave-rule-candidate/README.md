# ADS Kill Brave network rule data qualification (host only)

The engine, lists, and browser are separate parts. This lab checks only the
pinned Brave adblock-rust 0.13.7 network matcher with two real list snapshots
and three offline request strings. It does not activate filtering in ADS Kill,
ship filter lists, download resources from matching hosts, execute scriptlets,
rewrite URLs, enable cosmetic filtering, or test real YouTube playback.

| List | Upstream source | Version | Source commit |
| --- | --- | --- | --- |
| EasyList | https://easylist.to/easylist/easylist.txt | 202612171829 | ec76cb2d72aa1ef6674cd4a44e0b188808350747 |
| EasyPrivacy | https://easylist.to/easylist/easyprivacy.txt | 202612171836 | 62499e56b7b9e0151431d60d4c62a69aceba4bc1 |

Attribution: The EasyList authors (https://easylist.to/). See the [upstream
licensing page](https://easylist.to/pages/licence.html) for the licensing choices
and separately licensed material. Brave adblock-rust is [MPL
2.0](https://github.com/brave/adblock-rust/blob/master/LICENSE). No list
content is redistributed in this lab; any future packaging needs provenance
and license review for the exact snapshot and rule sources.

Place the exact snapshots in this directory as local inputs. The public URLs
above are rolling: do not skip hash verification when the bytes change. Use a
new reviewed manifest to qualify a different snapshot.

```sh
sha256sum -c rules.sha256
cargo run --locked --release
```

Measured with Rust 1.94.0 on Linux x86_64, three separate processes:
an advertising request and a tracking request matched, a neutral request
did not. Snapshot size: 3,701,439 bytes total. Load/parse plus engine
initialization ranged 88–120 ms. These are host observations from a tiny
fixed-request fixture, not Android or S24 performance results.

Before app activation, qualify ARM64, memory and cold startup using real rules;
verify sensitive navigation, sign-in, downloads, opened tabs and YouTube
playback with protection active and per-site pause. Do not equate this with
Brave Shields or blocking in-video YouTube ads.
