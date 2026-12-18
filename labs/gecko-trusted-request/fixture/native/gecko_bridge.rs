// Experiment only. Static, reviewed fixture rules; this module does not load
// a remote filter list or run scriptlets/redirect substitutions.
use std::{ffi::{CStr, c_char}, sync::OnceLock};
use crate::live::{Matcher, Outcome, PublicSubresource, Resource};

// Only the fixture Java executor owns this engine; the Everyday matcher below is untouched.
// As in the original, the engine never crosses thread boundaries. Removing the second
// dispatch removes scheduling jitter while preserving exact pre/post acceptance checks.
thread_local! {
    static FIXTURE_ENGINE: std::cell::OnceCell<adblock::Engine> = const { std::cell::OnceCell::new() };
}
static EVERYDAY_MATCHER: OnceLock<Matcher> = OnceLock::new();
// Project-authored projection of exact collectors already reviewed in BrowserTrackerShield.
const EVERYDAY_RULES: &str = concat!(
    "|https://www.google-analytics.com/collect|$image,third-party\n",
    "|https://region1.google-analytics.com/collect|$image,third-party\n",
    "|https://google-analytics.com/collect|$image,third-party\n",
    "|https://ssl.google-analytics.com/collect|$image,third-party\n",
    "|https://bat.bing.com/action/0|$image,third-party\n",
);
const RULES: &str = concat!(
    "|https://localhost:18444/denied.js|$script\n",
    "|https://localhost:18444/denied-exception.js|$script\n",
    "@@|https://localhost:18444/denied-exception.js|$script\n",
);

#[unsafe(no_mangle)]
pub extern "C" fn adskill_gecko_start() -> i32 {
    std::panic::catch_unwind(|| FIXTURE_ENGINE.with(|owner| {
        owner.get_or_init(|| {
            use adblock::lists::{ParseOptions, RuleTypes};
            let mut list = adblock::FilterSet::new(false);
            list.add_filter_list(RULES.to_owned(), ParseOptions {rule_types:RuleTypes::NetworkOnly, ..ParseOptions::default()});
            adblock::Engine::new_with_filter_set(list)
        });
        1
    })).unwrap_or(-1)
}

#[unsafe(no_mangle)]
pub extern "C" fn adskill_gecko_start_everyday() -> i32 { start(&EVERYDAY_MATCHER, EVERYDAY_RULES) }

fn start(slot: &OnceLock<Matcher>, rules: &str) -> i32 {
    std::panic::catch_unwind(|| {
        if slot.get().is_some() { return 1; }
        match Matcher::start(rules.to_owned()) {
            Ok(matcher) => { let _ = slot.set(matcher); 1 }
            Err(_) => -1,
        }
    }).unwrap_or(-1)
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn adskill_gecko_match(target: *const c_char, source: *const c_char, kind: i32) -> i32 {
    let limit = std::time::Instant::now() + std::time::Duration::from_millis(5);
    std::panic::catch_unwind(|| {
        if target.is_null() || source.is_null() { return -1; }
        let (Ok(t), Ok(s)) = (unsafe { CStr::from_ptr(target) }.to_str(),
            unsafe { CStr::from_ptr(source) }.to_str()) else { return -1; };
        if [t,s].into_iter().any(|url| !url.starts_with("https://") || url.len() > 4096 ||
            url.bytes().any(|b| b.is_ascii_control())) || std::time::Instant::now() >= limit { return -1; }
        let mode = match kind {0=>"script",1=>"image",2=>"stylesheet",_=>return -1};
        FIXTURE_ENGINE.with(|owner| {
            let Some(engine) = owner.get() else { return -1; };
            let Ok(req) = adblock::request::Request::new(t,s,mode,"GET") else { return -1; };
            let block = engine.check_network_request(&req).should_block();
            if std::time::Instant::now() >= limit { -1 } else if block { 1 } else { 0 }
        })
    }).unwrap_or(-1)
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn adskill_gecko_match_everyday(target: *const c_char, source: *const c_char, kind: i32) -> i32 {
    if kind != 1 { return -1; }
    evaluate(&EVERYDAY_MATCHER, target, source, kind)
}

fn evaluate(slot: &OnceLock<Matcher>, target: *const c_char, source: *const c_char, kind: i32) -> i32 {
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
        let Some(matcher) = slot.get() else { return -1; };
        match matcher.evaluate(PublicSubresource { target_https, source_https, kind: resource }) {
            Outcome::Unavailable => -1, Outcome::Pass => 0, Outcome::Block => 1,
        }
    }).unwrap_or(-1)
}

#[cfg(test)]
mod every_day_tests {
    use super::*;
    use std::{ffi::CString, thread::sleep, time::Duration};
    fn check(target: &str, source: &str, kind: i32) -> i32 {
        let target = CString::new(target).unwrap();
        let source = CString::new(source).unwrap();
        unsafe { adskill_gecko_match_everyday(target.as_ptr(), source.as_ptr(), kind) }
    }
    #[test]
    fn project_authored_rules_filter_only_known_cross_site_images() {
        assert_eq!(adskill_gecko_start_everyday(), 1);
        let target = "https://www.google-analytics.com/collect";
        let source = "https://www.mozilla.org/inside/";
        let mut result = -1;
        for _ in 0..50 {
            result = check(target, source, 1);
            if result >= 0 { break; }
            sleep(Duration::from_millis(10));
        }
        assert_eq!(result, 1);
        assert_eq!(check("https://bat.bing.com/action/0", source, 1), 1);
        assert_eq!(check("https://www.google-analytics.com/collect/extra", source, 1), 0);
        assert_eq!(check(target, "https://analytics.google-analytics.com/home", 1), 0);
        assert_eq!(check(target, source, 0), -1);
        assert_eq!(check("https://localhost:18444/denied.js", source, 1), 0);
        println!("PASS project-authored Brave native rules: two collector families, same-site and near-path pass");
    }
}
