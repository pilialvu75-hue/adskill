// Laboratory-only Rust entry point. The Java bridge accepts fixed test cases,
// not raw web URLs; this is not a production JNI ABI.
use std::sync::OnceLock;
use crate::live::{Matcher, Outcome, PublicSubresource, Resource};

static MATCHER: OnceLock<Matcher> = OnceLock::new();
const RULES: &str = concat!(
    "|https://localhost:18444/denied.js|$script\n",
    "|https://localhost:18444/denied-exception.js|$script\n",
    "@@|https://localhost:18444/denied-exception.js|$script\n",
);

#[unsafe(no_mangle)]
pub extern "C" fn adskill_gecko_match(test_case: i32) -> i32 {
    std::panic::catch_unwind(|| {
        if test_case == 0 {
            return if let Some(_) = MATCHER.get() { 1 } else {
                match Matcher::start(RULES.to_owned()) {
                    Ok(matcher) => { let _ = MATCHER.set(matcher); 1 }
                    Err(_) => -1,
                }
            };
        }
        let Some(matcher) = MATCHER.get() else { return -1; };
        let target_https = match test_case {
            1 => "https://localhost:18444/denied.js",
            2 => "https://localhost:18444/denied-exception.js",
            _ => return -1,
        };
        match matcher.evaluate(PublicSubresource {
            target_https, source_https: "https://localhost:18443/page", kind: Resource::Script,
        }) {
            Outcome::Unavailable => -1,
            Outcome::Pass => 0,
            Outcome::Block => 1,
        }
    }).unwrap_or(-1)
}
