// Experiment only. Static, reviewed fixture rules; this module does not load
// a remote filter list or run scriptlets/redirect substitutions.
use std::{ffi::{CStr, c_char}, sync::OnceLock};
use crate::live::{Matcher, Outcome, PublicSubresource, Resource};

static MATCHER: OnceLock<Matcher> = OnceLock::new();
const RULES: &str = concat!(
    "|https://localhost:18444/denied.js|$script\n",
    "|https://localhost:18444/denied-exception.js|$script\n",
    "@@|https://localhost:18444/denied-exception.js|$script\n",
);

#[unsafe(no_mangle)]
pub extern "C" fn adskill_gecko_start() -> i32 {
    std::panic::catch_unwind(|| {
        if MATCHER.get().is_some() { return 1; }
        match Matcher::start(RULES.to_owned()) {
            Ok(matcher) => { let _ = MATCHER.set(matcher); 1 }
            Err(_) => -1,
        }
    }).unwrap_or(-1)
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn adskill_gecko_match(target: *const c_char, source: *const c_char, kind: i32) -> i32 {
    std::panic::catch_unwind(|| {
        if target.is_null() || source.is_null() { return -1; }
        // The JNI shim owns both checked, NUL-terminated strings until return.
        let (Ok(target_https), Ok(source_https)) = (
            unsafe { CStr::from_ptr(target) }.to_str(),
            unsafe { CStr::from_ptr(source) }.to_str(),
        ) else { return -1; };
        let resource = match kind {
            0 => Resource::Script, 1 => Resource::Image, 2 => Resource::Style, _ => return -1,
        };
        let Some(matcher) = MATCHER.get() else { return -1; };
        match matcher.evaluate(PublicSubresource { target_https, source_https, kind: resource }) {
            Outcome::Unavailable => -1, Outcome::Pass => 0, Outcome::Block => 1,
        }
    }).unwrap_or(-1)
}
