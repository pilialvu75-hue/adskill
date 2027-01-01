//! Lab only. Pinned upstream FULL parse; no browser, FFI, resources or executable output.
use adblock::{Engine,FilterSet,lists::{ParseOptions,ParsedLine,parse_filter},request::Request,resources::{ResourceStorageBackend,ResourceImpl}};
use std::{sync::{Arc,Mutex,atomic::{AtomicUsize,AtomicBool,Ordering}},panic::{catch_unwind,AssertUnwindSafe},time::Instant};
use url::Url;

const MAX_TOTAL:usize=512*1024;
const MAX_LINES:usize=10_000;
const DEFAULT_LINE:usize=4096;
const REVIEWED_COSMETIC_LINE:usize=8192;
#[derive(Clone,Copy,Debug,PartialEq,Eq)]
enum Profile { Generic, ReviewedBravePin }
#[derive(Debug,PartialEq,Eq)]
enum InputRefusal { TotalSize,LineCount,Nul,LineLimit,LongNonCosmetic,SourceCount,Read,Utf8 }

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
fn preflight(text:&str,profile:Profile)->Result<(),InputRefusal>{
    if text.is_empty() || text.len()>MAX_TOTAL{return Err(InputRefusal::TotalSize);}
    if text.lines().count()>MAX_LINES{return Err(InputRefusal::LineCount);}
    let hard=if profile==Profile::ReviewedBravePin {REVIEWED_COSMETIC_LINE}else{DEFAULT_LINE};
    // Bound the ENTIRE input before any upstream parse, including the diagnostic classifier.
    for raw in text.lines(){
        if raw.contains('\0'){return Err(InputRefusal::Nul);}
        if raw.len()>hard{return Err(InputRefusal::LineLimit);}
    }
    for raw in text.lines().filter(|x|x.len()>DEFAULT_LINE){
        // Only a reviewed source's ASCII cosmetic line may exceed the original 4KiB.
        // Network, unknown/directive, control/Unicode and parse failures never get this allowance.
        if !raw.is_ascii() || raw.bytes().any(|b|b.is_ascii_control()) ||
           !matches!(parse_filter(raw.trim(),false,ParseOptions::default()),Ok(ParsedLine::Cosmetic(_))) {
            return Err(InputRefusal::LongNonCosmetic);
        }
    }
    Ok(())
}
fn audit(text:&str)->Result<(Counts,Option<Full>),InputRefusal>{
    audit_profile(text,Profile::Generic)
}
fn audit_profile(text:&str,profile:Profile)->Result<(Counts,Option<Full>),InputRefusal>{
    preflight(text,profile)?;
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
    if info.source_info.len()!=1{return Err(InputRefusal::SourceCount);}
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
fn verify_last_good(last:&Full){
    check(last,SRC,"https://ads.example.net/banner.png","image",Decision::BlockAd);
    check(last,SRC,"https://ads.example.net/essential.png","image",Decision::Allow);
    assert_eq!(last.decide(SRC,"https://ads.example.net/banner.png","image",true,false,true),Decision::DenyProtection);
}
fn long_cosmetic(len:usize)->String{
    let suffix="##+js(noop)";
    let tail=".example.com";
    let mut out=String::new();let mut i=0;
    while len-suffix.len()-out.len()>45 {
        out.push_str(&format!("d{i:04}.example.com,"));i+=1;
    }
    let label_len=len-suffix.len()-out.len()-tail.len();
    assert!((1..=63).contains(&label_len));
    out.push_str(&"x".repeat(label_len));out.push_str(tail);out.push_str(suffix);
    assert_eq!(out.len(),len);out
}
fn boundary_fixture(){
    let (_,last)=audit(FIX).unwrap();let last=last.unwrap();verify_last_good(&last);
    let start=Instant::now();
    for len in [4363,8192]{
        let text=format!("{FIX}{}\n",long_cosmetic(len));
        assert!(matches!(audit(&text),Err(InputRefusal::LineLimit)));
        let tick=Instant::now();
        let(c,e)=audit_profile(&text,Profile::ReviewedBravePin).unwrap();
        assert_eq!((c.network,c.cosmetic,c.errors,c.directives,c.builder_risk,c.unaccounted),(21,4,0,0,0,0));
        let e=e.expect("bounded long cosmetic candidate");
        verify_last_good(&e);
        println!("LONG_COSMETIC_FIXTURE bytes={len} network={} cosmetic={} compile_us={} serialized_bytes={}",c.network,c.cosmetic,tick.elapsed().as_micros(),e.engine.lock().unwrap().serialize().len());
    }
    let text=format!("{FIX}{}\n",long_cosmetic(8193));
    assert!(matches!(audit_profile(&text,Profile::ReviewedBravePin),Err(InputRefusal::LineLimit)));
    let network=format!("{FIX}||ads.example.net/{}$script\n","a".repeat(4100));
    assert!(matches!(audit_profile(&network,Profile::ReviewedBravePin),Err(InputRefusal::LongNonCosmetic)));
    let directive=format!("{FIX}!#include {}\n","a".repeat(4100));
    assert!(matches!(audit_profile(&directive,Profile::ReviewedBravePin),Err(InputRefusal::LongNonCosmetic)));
    let nul=format!("{FIX}\0");
    assert!(matches!(audit_profile(&nul,Profile::ReviewedBravePin),Err(InputRefusal::Nul)));
    let count_over="!\n".repeat(MAX_LINES+1);
    assert!(matches!(audit_profile(&count_over,Profile::ReviewedBravePin),Err(InputRefusal::LineCount)));
    let count_exact=format!("{FIX}{}","!\n".repeat(MAX_LINES-FIX.lines().count()));
    let(c,e)=audit_profile(&count_exact,Profile::ReviewedBravePin).unwrap();assert_eq!(c.network,21);verify_last_good(&e.unwrap());
    let mut total=FIX.to_owned();
    while total.len()<MAX_TOTAL{
        let remaining=MAX_TOTAL-total.len();
        if remaining==1{total.push('\n');break;}
        let size=remaining.min(DEFAULT_LINE);
        total.push('!');total.push_str(&"x".repeat(size-2));total.push('\n');
    }
    assert_eq!(total.len(),MAX_TOTAL);
    let(c,e)=audit_profile(&total,Profile::ReviewedBravePin).unwrap();assert_eq!(c.network,21);verify_last_good(&e.unwrap());
    total.push('\n');
    assert!(matches!(audit_profile(&total,Profile::ReviewedBravePin),Err(InputRefusal::TotalSize)));
    // A long cosmetic line does not excuse a separate unsupported class or directive.
    for bad in ["||ads.example.net^$notrecognized","!#include source.txt","$to=com","@@$to=~com"]{
        let text=format!("{FIX}{}\n{bad}\n",long_cosmetic(4363));
        let(c,e)=audit_profile(&text,Profile::ReviewedBravePin).unwrap();
        assert!(e.is_none()&&(c.errors+c.directives+c.builder_risk+c.unaccounted)>0);
    }
    verify_last_good(&last);
    println!("LONG_COSMETIC_BOUNDARY_PASS generic4096 reviewed8192 reject8193 exact_total={MAX_TOTAL} exact_lines={MAX_LINES} typed_refusal_no_activation last_good_unchanged elapsed_us={}",start.elapsed().as_micros());
}
fn read_pin_file(path:&str)->Result<String,InputRefusal>{
    use std::io::Read;
    let f=std::fs::File::open(path).map_err(|_|InputRefusal::Read)?;
    if f.metadata().map_err(|_|InputRefusal::Read)?.len()>MAX_TOTAL as u64{return Err(InputRefusal::TotalSize);}
    let mut bytes=Vec::new();
    f.take((MAX_TOTAL+1) as u64).read_to_end(&mut bytes).map_err(|_|InputRefusal::Read)?;
    if bytes.len()>MAX_TOTAL{return Err(InputRefusal::TotalSize);}
    String::from_utf8(bytes).map_err(|_|InputRefusal::Utf8)
}
fn main(){
    fixture();
    boundary_fixture();
    let mut args=std::env::args().skip(1);
    let mode=args.next().expect("--fixture-only or --reviewed-brave-pin PATH");
    if mode=="--fixture-only"{return;}
    assert_eq!(mode,"--reviewed-brave-pin","explicit reviewed-source policy required");
    let file=args.next().expect("verified pin path");
    assert!(args.next().is_none(),"unexpected arguments");
    // This profile is a lab-only explicit caller authority, not a production trust root.
    // The future one-shot runner must independently verify the exact source pin before invocation.
    let (_,last_good)=audit(FIX).unwrap();let last_good=last_good.expect("synthetic last good");
    verify_last_good(&last_good);
    let text=match read_pin_file(&file){
      Ok(t)=>t,Err(reason)=>{println!("FULL_SOURCE_TYPED_REFUSAL {reason:?}");verify_last_good(&last_good);println!("FULL_SOURCE_INDEPENDENT_SYNTHETIC_LAST_GOOD_UNCHANGED");return;}
    };
    let start=Instant::now();
    let (c,full)=match audit_profile(&text,Profile::ReviewedBravePin){
      Ok(a)=>a,Err(reason)=>{println!("FULL_SOURCE_TYPED_REFUSAL {reason:?}");verify_last_good(&last_good);println!("FULL_SOURCE_INDEPENDENT_SYNTHETIC_LAST_GOOD_UNCHANGED");return;}
    };
    let micros=start.elapsed().as_micros();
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
    verify_last_good(&last_good);
    println!("FULL_SOURCE_INDEPENDENT_SYNTHETIC_LAST_GOOD_UNCHANGED");
}
