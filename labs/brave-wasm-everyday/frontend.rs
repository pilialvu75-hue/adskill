use adblock::{Engine, FilterSet, lists::{ParseOptions, RuleTypes}, request::Request};
use std::cell::RefCell;

include!("everyday_rules.rs");
const MAX: usize = 4096;
thread_local! {
    static ENGINE: RefCell<Option<Engine>> = const { RefCell::new(None) };
    static BUFFER: RefCell<[u8; MAX * 2]> = const { RefCell::new([0; MAX * 2]) };
}
#[unsafe(no_mangle)]
pub extern "C" fn start() -> i32 {
    ENGINE.with_borrow_mut(|slot| {
        if slot.is_none() {
            let mut filters = FilterSet::new(false);
            filters.add_filter_list(EVERYDAY_RULES.to_owned(), ParseOptions { rule_types: RuleTypes::NetworkOnly, ..Default::default() });
            *slot = Some(Engine::new_with_filter_set(filters));
        }
        1
    })
}
#[unsafe(no_mangle)]
pub extern "C" fn buffer() -> *mut u8 { BUFFER.with_borrow_mut(|b| b.as_mut_ptr()) }
#[unsafe(no_mangle)]
pub extern "C" fn decide(t: usize, s: usize) -> i32 {
    if t == 0 || s == 0 || t > MAX || s > MAX { return -1; }
    BUFFER.with_borrow_mut(|b| {
        let ans = ENGINE.with_borrow(|engine| {
            let Some(engine) = engine.as_ref() else { return -1; };
            let (Ok(target), Ok(source)) = (std::str::from_utf8(&b[..t]),std::str::from_utf8(&b[MAX..MAX+s])) else { return -1; };
            if [target,source].iter().any(|v| !v.starts_with("https://")
                || v.contains(['?','#']) || v.bytes().any(|c| c.is_ascii_control())) { return -1; }
            match Request::new(target,source,"image","GET") {
                Ok(req) => i32::from(engine.check_network_request(&req).should_block()),
                Err(_) => -1,
            }
        });
        b.fill(0);
        ans
    })
}
