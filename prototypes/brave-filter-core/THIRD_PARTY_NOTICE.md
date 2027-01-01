# Third-party notices (offline prototype, no distribution)

Original AIVEXUS façade, C header, tests and synthetic rules in this directory were written for this prototype. They do not copy upstream matcher implementation and this experiment does not establish any new license for the rest of the AIVEXUS repository.

- **adblock-rust**, Brave Software and contributors, crate 0.14.0, Git commit `e164df59a751c48e598aad5dd55f31dc5235c144`. Declared MPL-2.0. Source and license: https://github.com/brave/adblock-rust/tree/e164df59a751c48e598aad5dd55f31dc5235c144 ; exact upstream license text is retained in `third-party/adblock-rust-MPL-2.0.txt` for identification. MPL text applies to that upstream dependency, not an automatic relicensing of original AIVEXUS code.
- **url**, version 2.5.9, Servo/rust-url contributors; declared MIT OR Apache-2.0 in the upstream package metadata: https://docs.rs/crate/url/2.5.9/source/Cargo.toml ; sources https://github.com/servo/rust-url.
- Crate dependency source resolution must be locked by Cargo. The CI package/license inventory records exact transitive dependency declarations. Full review of source/license files and distribution obligations is **pending**; no compiled library is released, integrated or distributed.
- No Brave list, EasyList, EasyPrivacy, uAssets, scriptlet, resource bundle, component key or executable is redistributed by this prototype. Synthetic rules are original fixture data. Filter list licensing/version/hash must be separately recorded before any inclusion.
