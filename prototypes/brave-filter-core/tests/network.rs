use aivexus_brave_filter_prototype::{FilterCore,Decision,Resource,adskill_filter_new,adskill_filter_decide,adskill_filter_free};
use std::ptr;

const LIST:&str="! synthetic, original AIVEXUS fixture
||ads.example.net^$third-party,image,script,subdocument
@@||ads.example.net/essential.png$third-party,image
||tracker.example.net^$third-party,script,domain=reader.example.com
||ads.reader.example.com^$image
";
const READER:&str="https://reader.example.com/read/954";
const AD:&str="https://ads.example.net/banner.png";
fn core()->FilterCore{FilterCore::compile(LIST,"").expect("synthetic filters")}
#[test]
fn upstream_real_network_matching_and_exception(){
    let c=core();assert_eq!(c.rule_count(),4);
    for kind in [Resource::Image,Resource::Script,Resource::Subdocument] {
        assert_eq!(c.decide(READER,AD,Some(kind),true,true),Decision::BlockAd);
    }
    assert_eq!(c.decide(READER,"https://ads.example.net/essential.png",Some(Resource::Image),true,true),Decision::Allow);
    assert_eq!(c.decide(READER,"https://ads.example.net/essential.png",Some(Resource::Script),true,true),Decision::BlockAd);
    assert_eq!(c.decide(READER,"https://tracker.example.net/a.js",Some(Resource::Script),true,true),Decision::BlockAd);
    assert_eq!(c.decide("https://news.example.com/", "https://tracker.example.net/a.js",Some(Resource::Script),true,true),Decision::Allow);
    assert_eq!(c.decide(READER,"https://notads.example.net/banner.png",Some(Resource::Image),true,true),Decision::Allow);
    assert_eq!(c.decide(READER,"https://ads.example.net.other.example.org/banner.png",Some(Resource::Image),true,true),Decision::Allow);
    assert_eq!(c.decide(READER,"https://ads.reader.example.com/banner.png",Some(Resource::Image),true,true),Decision::Allow);
    assert_eq!(c.decide(READER,AD,Some(Resource::Stylesheet),true,true),Decision::Allow);
}
#[test]
fn protection_gate_is_not_an_ad_exception(){
    let c=FilterCore::compile(LIST,"https://reader.example.com").unwrap();
    assert_eq!(c.decide(READER,AD,Some(Resource::Image),true,true),Decision::Allow);
    assert_eq!(c.decide(READER,AD,Some(Resource::Image),true,false),Decision::DenyProtection);
    assert_eq!(c.decide("https://news.example.com/",AD,Some(Resource::Image),true,true),Decision::BlockAd);
    assert_eq!(c.decide("https://reader.example.com.other.example.org/",AD,Some(Resource::Image),true,true),Decision::BlockAd);
    for bad in ["https://reader.example.com/", "https://reader.example.com/read", "https://reader.example.com/?auth=1",
        "https://user@reader.example.com", "http://reader.example.com", "https://127.0.0.1"]{
        assert!(FilterCore::compile(LIST,bad).is_err(),"invalid exact-origin entry");
    }
}
#[test]
fn unsupported_or_sensitive_input_is_ad_fail_open(){
    let c=core();
    for target in ["https://ads.example.net/login", "https://ads.example.net/consent/frame",
        "https://ads.example.net/error", "https://ads.example.net/license",
        "https://ads.example.net/banner.png?token=private","https://ads.example.net/banner.png?signature=private",
        "https://ads.example.net/%6cogin","https://user@ads.example.net/banner.png", "http://ads.example.net/banner.png",
        "https://ads.example.net:444/banner.png", "https://127.0.0.1/banner.png","not a URL"] {
        assert_eq!(c.decide(READER,target,Some(Resource::Image),true,true),Decision::Allow,"sensitive or invalid ad input");
    }
    for source in ["https://reader.example.com/login","https://reader.example.com/read?query=private","https://accounts.example.com/"] {
        assert_eq!(c.decide(source,AD,Some(Resource::Image),true,true),Decision::Allow);
    }
    assert_eq!(c.decide(READER,AD,None,true,true),Decision::Allow,"main document/media/unknown type not admitted");
    assert_eq!(c.decide(READER,AD,Some(Resource::Image),false,true),Decision::Allow,"non-GET not admitted");
    assert_eq!(c.decide("bad","bad",None,false,false),Decision::DenyProtection);
}
#[test]
fn corrupt_or_unsupported_candidate_does_not_replace_last_good(){
    let old=core();
    for bad in ["","! only comment","||host.example.net^$redirect=example","||host.example.net^$removeparam=x",
        "||host.example.net^$csp=default-src","host.example.net##.banner","!#include https://invalid.example/list",
        "||host.example.net^$important","||host.example.net^$unsupported", "/regex/"]{
        assert!(FilterCore::compile(bad,"").is_err(),"rejected candidate");
    }
    assert_eq!(old.decide(READER,AD,Some(Resource::Image),true,true),Decision::BlockAd);
}
#[test]
fn bounded_native_facade_keeps_protection_priority(){
    unsafe{
        let core=adskill_filter_new(LIST.as_ptr(),LIST.len(),ptr::null(),0);
        assert!(!core.is_null());
        let d=adskill_filter_decide(core,READER.as_ptr(),READER.len(),AD.as_ptr(),AD.len(),1,1,1);
        assert_eq!(d,Decision::BlockAd as u8);
        assert_eq!(adskill_filter_decide(ptr::null(),ptr::null(),usize::MAX,ptr::null(),usize::MAX,0,0,0),Decision::DenyProtection as u8);
        assert_eq!(adskill_filter_decide(ptr::null(),ptr::null(),0,ptr::null(),0,1,1,1),Decision::Allow as u8);
        assert_eq!(adskill_filter_decide(core,ptr::null(),1,AD.as_ptr(),AD.len(),1,1,1),Decision::Allow as u8);
        assert_eq!(adskill_filter_decide(core,READER.as_ptr(),usize::MAX,AD.as_ptr(),AD.len(),1,1,1),Decision::Allow as u8);
        assert_eq!(adskill_filter_decide(core,READER.as_ptr(),READER.len(),AD.as_ptr(),AD.len(),99,1,1),Decision::Allow as u8);
        let invalid=[0xffu8];assert!(adskill_filter_new(invalid.as_ptr(),1,ptr::null(),0).is_null());
        assert!(adskill_filter_new(ptr::null(),usize::MAX,ptr::null(),0).is_null());
        adskill_filter_free(core);adskill_filter_free(ptr::null_mut());
    }
}
#[test]
fn one_engine_can_be_shared_without_per_tab_copy(){
    fn assert_send_sync<T:Send+Sync>(){}
    assert_send_sync::<FilterCore>();
    let shared=std::sync::Arc::new(core());
    let a=shared.clone();let b=shared.clone();
    let t1=std::thread::spawn(move||a.decide(READER,AD,Some(Resource::Image),true,true));
    let t2=std::thread::spawn(move||b.decide(READER,AD,Some(Resource::Font),true,true));
    assert_eq!(t1.join().unwrap(),Decision::BlockAd);assert_eq!(t2.join().unwrap(),Decision::Allow);
}
