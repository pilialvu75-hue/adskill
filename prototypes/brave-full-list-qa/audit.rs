//! Lab only. Pinned upstream FULL parse; no browser, FFI, resources or executable output.
use adblock::{Engine,FilterSet,lists::{ParseOptions,ParsedLine,parse_filter},request::Request,resources::{ResourceStorageBackend,ResourceImpl}};
use std::{sync::{Arc,Mutex,atomic::{AtomicUsize,AtomicBool,Ordering}},panic::{catch_unwind,AssertUnwindSafe},time::Instant};
use url::Url;

const SRC:&str="https://reader.example.com/chapter";
const FIX:&str=r#"||ads.example.net^$third-party,image
@@||ads.example.net/essential.png$image
||first.example.com^$first-party,image
||onlythird.example.net^$third-party,script
||domain.example.net^$script,domain=reader.example.com
||important.example.net^$image,important
@@||important.example.net^$image
||redirect.example.net^$script,redirect=unavailable.js
||both.example.net^$script
||both.example.net^$script,redirect-rule=missing.js
||cancelredirect.example.net^$script
||cancelredirect.example.net^$script,redirect-rule=missing.js
@@||cancelredirect.example.net^$script,redirect-rule=missing.js
||query.example.net^$xmlhttprequest
||query.example.net^$removeparam=tracking
||frame.example.net^$subdocument
||frame.example.net^$csp=script-src 'none'
||cancel.example.net^$script
||cancel.example.net^$script,badfilter
||auth.example.net^$image,important
||media.example.net^$media,important
reader.example.com##.ad
reader.example.com##+js(noop)
reader.example.com#@#.ad
"#;
#[derive(Debug,PartialEq,Eq,Clone,Copy)]
enum Decision {Allow,BlockAd,DenyProtection}
#[derive(Debug,Default)]
struct Counts {network:u32,cosmetic:u32,errors:u32,directives:u32,builder_risk:u32,unaccounted:u32}
struct NoResources(Arc<AtomicUsize>);
impl ResourceStorageBackend for NoResources {
    fn get_resource(&self,_ident:&str)->Option<ResourceImpl>{
        self.0.fetch_add(1,Ordering::Relaxed);
        None
    }
}
struct Full {engine:Mutex<Engine>,lookups:Arc<AtomicUsize>,invalidated:AtomicBool}
fn audit(text:&str)->Result<(Counts,Option<Full>),&'static str>{
    if text.is_empty() || text.len()>512*1024 || text.lines().count()>10_000 ||
       text.lines().any(|s|s.len()>4096 || s.contains('\0')) {return Err("bounded input");}
    let mut set=FilterSet::new(false);
    let options=ParseOptions::default(); // RuleTypes::All; permission mask zero
    let mut c=Counts::default();
    let mut expected=0u32;
    for raw in text.lines() {
        let line=raw.trim();
        if line.starts_with("!#"){c.directives+=1;}
        if !line.is_empty() && !line.starts_with('!') &&
           !(line.starts_with('#') && line[1..].starts_with(char::is_whitespace)) &&
           !matches!(line,"[Adblock Plus]"|"[Adblock Plus 2.0]") {expected+=1;}
        // Builder skips certain unindexable $to= rules without reporting parse_error.
        // Conservatively reject ALL to= forms until precise retention proof exists.
        if let Ok(ParsedLine::Network(n))=parse_filter(line,false,options) {
            if n.opt_to_domains.is_some() || n.opt_not_to_domains.is_some(){c.builder_risk+=1;}
        }
    }
    set.add_filter_list(text.to_owned(),options);
    let mut engine=Engine::new_with_filter_set(set);
    let info=engine.get_debug_info();
    if info.source_info.len()!=1{return Err("source count");}
    let src=&info.source_info[0];c.network=src.network_filter_count;c.cosmetic=src.cosmetic_filter_count;c.errors=src.parse_error;
    c.unaccounted=expected.abs_diff(c.network+c.cosmetic+c.errors);
    if c.errors!=0 || c.directives!=0 || c.builder_risk!=0 || c.unaccounted!=0 || c.network==0 {
        return Ok((c,None));
    }
    let lookups=Arc::new(AtomicUsize::new(0));
    engine.use_resource_storage(NoResources(Arc::clone(&lookups)));
    Ok((c,Some(Full{engine:Mutex::new(engine),lookups,invalidated:AtomicBool::new(false)})))
}
fn sensitive(s:&str)->bool{
    s.to_ascii_lowercase().split(['/', '.', '_', '-']).any(|v|matches!(v,
      "auth"|"authenticate"|"authentication"|"authorize"|"account"|"accounts"|"login"|"logout"|"signin"|"signout"|"signup"|"oauth"|"oauth2"|"oidc"|"sso"|"saml"|"session"|"callback"|"token"|"password"|"signature"|"credential"|"secret"|"payment"|"checkout"|"consent"|"captcha"|"privacy"|"subscribe"|"subscription"|"paywall"|"license"|"licence"|"drm"|"widevine"|"admin"|"settings"|"error"|"warning"|"cookie"|"access"|"code"))
}
fn public_https(s:&str)->Option<Url>{
    if s.len()>4096 || !s.starts_with("https://") || s.bytes().any(|b|b.is_ascii_control()||b==b'\\'||b==b' ') {return None;}
    let u=Url::parse(s).ok()?;let d=u.domain()?;
    if !d.contains('.') || [".localhost",".local",".onion",".internal",".home.arpa"].iter().any(|v|d.ends_with(v))
      || u.port().is_some() || !u.username().is_empty() || u.password().is_some() ||
       u.query().is_some() || u.fragment().is_some() || u.path().contains('%') || sensitive(d)||sensitive(u.path()) {return None;}
    Some(u)
}
impl Full {
    fn decide(&self,source:&str,target:&str,kind:&str,get:bool,admitted:bool,attributed:bool)->Decision{
        if !admitted{return Decision::DenyProtection;}
        if !attributed || !get || !matches!(kind,"image"|"script"|"stylesheet"|"font"|"xmlhttprequest"|"subdocument") {
            return Decision::Allow;
        }
        let Some(s)=public_https(source) else{return Decision::Allow;};
        let Some(t)=public_https(target) else{return Decision::Allow;};
        // Known typed request contexts only. First-party is conservatively
        // out of scope, although the full raw engine preserves first-party rules.
        let Ok(req)=Request::new(t.as_str(),s.as_str(),kind,"GET") else{return Decision::Allow;};
        if !req.is_https || !req.is_supported || !req.is_third_party{return Decision::Allow;}
        // Fail open for contention/reentrant call or poison. No blocking on a lock.
        let Ok(engine)=self.engine.try_lock() else{return Decision::Allow;};
        if self.invalidated.load(Ordering::Relaxed){return Decision::Allow;}
        match catch_unwind(AssertUnwindSafe(||{
            self.lookups.store(0,Ordering::Relaxed);
            let result=engine.check_network_request(&req);
            // A missing upstream redirect resource can still produce should_block=true.
            // Every effective resource lookup is observed even if backend returns None.
            if self.lookups.load(Ordering::Relaxed)>0 || result.redirect.is_some() || result.rewritten_url.is_some() {
                return Decision::Allow;
            }
            if kind=="subdocument" && engine.get_csp_directives(&req).is_some(){return Decision::Allow;}
            if result.should_block(){Decision::BlockAd}else{Decision::Allow}
        })){Ok(d)=>d,Err(_)=>{self.invalidated.store(true,Ordering::Relaxed);Decision::Allow}}
    }
}
fn check(f:&Full,source:&str,target:&str,kind:&str,want:Decision){
    assert_eq!(f.decide(source,target,kind,true,true,true),want,"fixture context={kind} source={source} target={target}");
}
fn raw(engine:&Engine,source:&str,target:&str,kind:&str)->bool{
    engine.check_network_request(&Request::new(target,source,kind,"GET").unwrap()).should_block()
}
fn fixture(){
    let (c,f)=audit(FIX).unwrap();assert_eq!(c.errors,0);assert_eq!(c.cosmetic,3);
    let f=f.expect("full fixture admitted");
    use Decision::*;
    for (s,t,k,want) in [
      (SRC,"https://ads.example.net/banner.png","image",BlockAd),
      (SRC,"https://ads.example.net/essential.png","image",Allow),
      (SRC,"https://ads.example.net/script.js","script",Allow),
      (SRC,"https://first.example.com/banner.png","image",Allow),
      ("https://first.example.net/page","https://first.example.com/banner.png","image",Allow),
      (SRC,"https://onlythird.example.net/a.js","script",BlockAd),
      ("https://other.example.com/page","https://domain.example.net/a.js","script",Allow),
      (SRC,"https://domain.example.net/a.js","script",BlockAd),
      (SRC,"https://important.example.net/a.png","image",BlockAd),
      (SRC,"https://redirect.example.net/a.js","script",Allow),
      (SRC,"https://both.example.net/a.js","script",Allow),
      (SRC,"https://cancelredirect.example.net/a.js","script",Allow),
      (SRC,"https://query.example.net/a.js","xmlhttprequest",BlockAd),
      (SRC,"https://query.example.net/a.js?tracking=abc","xmlhttprequest",Allow),
      (SRC,"https://frame.example.net/embed","subdocument",Allow),
      (SRC,"https://cancel.example.net/a.js","script",Allow),
      (SRC,"https://auth.example.net/login","image",Allow),
      (SRC,"https://media.example.net/movie.mp4","media",Allow),
      (SRC,"https://ads.example.net/banner.png","document",Allow),
      (SRC,"https://ads.example.net/banner.png","unknown",Allow),
      (SRC,"https://content.example.org/chapter.jpg","image",Allow)
    ]{check(&f,s,t,k,want);}
    assert_eq!(f.decide(SRC,"https://ads.example.net/banner.png","image",true,false,true),DenyProtection);
    assert_eq!(f.decide(SRC,"https://ads.example.net/banner.png","image",true,true,false),Allow);
    assert_eq!(f.decide(SRC,"https://ads.example.net/banner.png","image",false,true,true),Allow);
    {
      let engine=f.engine.lock().unwrap();
      assert!(raw(&engine,SRC,"https://first.example.com/banner.png","image"));
      assert!(!raw(&engine,SRC,"https://ads.example.net/essential.png","image"));
      let req=Request::new("https://redirect.example.net/a.js",SRC,"script","GET").unwrap();
      f.lookups.store(0,Ordering::Relaxed);
      let result=engine.check_network_request(&req);
      assert!(result.should_block()&&result.redirect.is_none()&&f.lookups.load(Ordering::Relaxed)>0);
      let req=Request::new("https://cancelredirect.example.net/a.js",SRC,"script","GET").unwrap();
      f.lookups.store(0,Ordering::Relaxed);
      let canceled=engine.check_network_request(&req);
      assert!(!canceled.should_block()&&canceled.exception.is_some()&&f.lookups.load(Ordering::Relaxed)==0,"upstream redirect exception cancels block and resource");
      let req=Request::new("https://query.example.net/a.js?tracking=abc",SRC,"xmlhttprequest","GET").unwrap();
      assert!(engine.check_network_request(&req).rewritten_url.is_some());
      // Simulated reentrant/concurrent call cannot consume previous lookup state.
      assert_eq!(f.decide(SRC,"https://ads.example.net/banner.png","image",true,true,true),Allow);
    }
    for bad in ["||ads.example.net^$notrecognized","!#include source.txt","x","$to=com","@@$to=~com"]{
        let text=format!("{FIX}\n{bad}\n");let(c,f)=audit(&text).unwrap();
        assert!(f.is_none(),"unqualified class accepted: {c:?}");
    }
    println!("FULL_FIXTURE_PASS {:?}",c);
}
fn main(){
    fixture();
    let file=std::env::args().nth(1).expect("verified pin path or --fixture-only");
    if file=="--fixture-only"{return;}
    let text=std::fs::read_to_string(file).unwrap();
    // Keep an independent already-qualified synthetic engine alive throughout source audit.
    let (_,last_good)=audit(FIX).unwrap();let last_good=last_good.expect("synthetic last good");
    check(&last_good,SRC,"https://ads.example.net/banner.png","image",Decision::BlockAd);
    let mut classified=[0u32;3];
    for line in text.lines(){
      use adblock::lists::FilterParseError;
      match parse_filter(line,false,ParseOptions::default()){
        Err(FilterParseError::Network(_))=>classified[0]+=1,
        Err(FilterParseError::Cosmetic(_))=>classified[1]+=1,
        Err(FilterParseError::Unsupported)=>classified[2]+=1,
        _=>{}
      }
    }
    println!("FULL_SOURCE_ERROR_CLASSES network={} cosmetic={} unsupported={}",classified[0],classified[1],classified[2]);
    let start=Instant::now();
    let (c,full)=audit(&text).unwrap();
    let micros=start.elapsed().as_micros();
    println!("FULL_SOURCE_PARSE network={} cosmetic={} errors={} directives={} builder_risk={} unaccounted={} compile_us={micros}",c.network,c.cosmetic,c.errors,c.directives,c.builder_risk,c.unaccounted);
    // The particular pinned source is a reviewed lab input, not a production list.
    // If any source class is opaque/unaccounted, never offer its decisions.
    if let Some(full)=full {
        use Decision::*;
        check(&full,SRC,"https://joviallysafely.com/script/a.js","script",BlockAd);
        check(&full,SRC,"https://optimizely.com/js/a.js","script",Allow);
        check(&full,SRC,"https://optimizely.com/js/login","script",Allow);
        check(&full,SRC,"https://assetscdn-wchat.freshchat.com/static/assets/movie.mp4","media",Allow);
        check(&full,SRC,"https://content.example.org/chapter.jpg","image",Allow);
        check(&full,SRC,"https://secure.statcounter.com/counter/script.js","script",Allow);
        {
          let e=full.engine.lock().unwrap();
          let req=Request::new("https://secure.statcounter.com/counter/script.js",SRC,"script","GET").unwrap();
          assert!(e.check_network_request_subset(&req,false,true).exception.is_some(),"actual source exception recognized");
        }
        let mut times=Vec::with_capacity(20_000);
        let mut count=0;
        for i in 0..20_000{
            let target=if i%2==0 {"https://joviallysafely.com/script/a.js"}else{"https://optimizely.com/js/a.js"};
            let t=Instant::now();
            let d=std::hint::black_box(full.decide(SRC,target,"script",true,true,true));
            times.push(t.elapsed().as_nanos());
            if d==BlockAd{count+=1;}
        }
        times.sort_unstable();assert_eq!(count,10_000);
        println!("FULL_SOURCE_LAB_METRIC queries=20000 block={count} p50_ns={} p95_ns={} serialized_bytes={}",times[10_000],times[19_000], full.engine.lock().unwrap().serialize().len());
        println!("FULL_SOURCE_LAB_MATCH_ONLY_ADMITTED");
    } else {
        println!("FULL_SOURCE_BLOCKED_UNACCOUNTED_OR_UNSUPPORTED");
    }
    check(&last_good,SRC,"https://ads.example.net/banner.png","image",Decision::BlockAd);
    check(&last_good,SRC,"https://ads.example.net/essential.png","image",Decision::Allow);
    assert_eq!(last_good.decide(SRC,"https://ads.example.net/banner.png","image",true,false,true),Decision::DenyProtection);
    println!("FULL_SOURCE_INDEPENDENT_SYNTHETIC_LAST_GOOD_UNCHANGED");
}
