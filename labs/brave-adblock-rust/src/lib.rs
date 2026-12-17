#![cfg_attr(feature = "single-thread", doc = r#"
Strict Engine trait boundaries. Each block must fail independently.

```compile_fail
fn assert_send<T: Send>() {}
assert_send::<adblock::Engine>();
```
```compile_fail
fn assert_sync<T: Sync>() {}
assert_sync::<adblock::Engine>();
```
"#)]

use adblock::{
    Engine, FilterSet,
    lists::{ParseOptions, RuleTypes},
    request::Request,
};

const RULES: &str = concat!(
    "||collector.test^$third-party,script\n",
    "@@||collector.test/allowed.js$third-party,script\n",
);

struct Case {
    target: &'static str,
    source: &'static str,
    kind: &'static str,
    should_block: bool,
    has_exception: bool,
}

const CASES: &[Case] = &[
    Case { target: "https://collector.test/pixel.js",
        source: "https://news.example/front", kind: "script", should_block: true,
        has_exception: false },
    Case { target: "https://collector.test/allowed.js",
        source: "https://news.example/front", kind: "script", should_block: false,
        has_exception: true },
    Case { target: "https://collector.test/pixel.js",
        source: "https://static.collector.test/article", kind: "script", should_block: false,
        has_exception: false },
    Case { target: "https://collector.test/pixel.js",
        source: "https://news.example/front", kind: "image", should_block: false,
        has_exception: false },
    Case { target: "https://collector.test/pixel.js",
        source: "https://news.example/front", kind: "document", should_block: false,
        has_exception: false },
    Case { target: "https://collector.test.lookalike.example/pixel.js",
        source: "https://news.example/front", kind: "script", should_block: false,
        has_exception: false },
    Case { target: "https://static.example/site.js",
        source: "https://news.example/front", kind: "script", should_block: false,
        has_exception: false },
];

fn make_engine() -> Engine {
    let mut set = FilterSet::new(false);
    set.add_filter_list(RULES.to_owned(), ParseOptions {
        rule_types: RuleTypes::NetworkOnly,
        ..ParseOptions::default()
    });
    Engine::new_with_filter_set(set)
}

fn make_requests() -> Vec<Request> {
    CASES.iter().map(|case|
        Request::new(case.target, case.source, case.kind, "GET")
            .expect("reserved synthetic HTTPS URL must parse")
    ).collect()
}

fn check_cases(engine: &Engine, requests: &[Request]) -> usize {
    for (case, request) in CASES.iter().zip(requests) {
        let result = engine.check_network_request(request);
        assert_eq!(result.should_block(), case.should_block, "{}", case.target);
        assert_eq!(result.exception.is_some(), case.has_exception, "{}", case.target);
    }
    CASES.len()
}

pub fn verify_and_measure() -> (usize, u32, std::time::Duration) {
    use std::{hint::black_box, time::Instant};

    let engine = make_engine();
    let requests = make_requests();
    let cases = check_cases(&engine, &requests);
    // Warm decision calls only: excludes URL parsing, engine construction and any
    // Android work. Print as a coarse observation, not a threshold or prediction.
    let start = Instant::now();
    let iterations = 40_000u32;
    let mut blocked = 0u32;
    for _ in 0..iterations {
        for request in &requests {
            blocked += u32::from(black_box(engine.check_network_request(
                black_box(request))).should_block());
        }
    }
    let elapsed = start.elapsed();
    assert_eq!(blocked, iterations);
    (cases, iterations * cases as u32, elapsed)
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn synthetic_third_party_cases() {
        assert_eq!(check_cases(&make_engine(), &make_requests()), 7);
    }
}


// This build is a closed synthetic probe. No pointers, URLs, external resources,
// callbacks or JNI cross this C ABI. Exit 0 means success, 1 means failure.
#[unsafe(no_mangle)]
pub extern "C" fn adskill_brave_synthetic_probe() -> i32 {
    let checked = std::panic::catch_unwind(run_thread_policy);
    if matches!(checked, Ok(true)) { 0 } else { 1 }
}

#[cfg(feature = "single-thread")]
fn run_thread_policy() -> bool {
    // Construct, use and drop the !Send/!Sync Engine inside its owner thread.
    // The test transfers only its outcome. No callback queue is implemented.
    std::thread::spawn(|| check_cases(&make_engine(), &make_requests()) == 7)
        .join().unwrap_or(false)
}

#[cfg(not(feature = "single-thread"))]
fn run_thread_policy() -> bool {
    fn assert_send_and_sync<T: Send + Sync>() {}
    assert_send_and_sync::<Engine>();
    let engine = make_engine();
    std::thread::scope(|scope| {
        let a = scope.spawn(|| check_cases(&engine, &make_requests()));
        let b = scope.spawn(|| check_cases(&engine, &make_requests()));
        [a, b].into_iter().map(|t| t.join().unwrap_or(0)).sum::<usize>() == 14
    })
}

#[test]
fn exported_thread_policy_entry_point() {
    assert_eq!(adskill_brave_synthetic_probe(), 0);
}

#[cfg(feature = "single-thread")]
pub mod bounded;

pub mod live;
