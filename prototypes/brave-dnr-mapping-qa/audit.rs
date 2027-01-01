//! Offline source-only candidate classifier. Never emits extension rules or list bytes.
use adblock::{Engine,FilterSet,lists::{ParseOptions,ParsedLine,parse_filter},request::Request};
use url::Url;
#[derive(Clone,Debug)]
struct Rule {allow:bool, host:String, path:String, kinds:Vec<String>, domains:Vec<String>, narrowed:bool}
fn dns(s:&str)->bool{
    s.len()<=253&&s.contains('.')&&s.split('.').all(|label|!label.is_empty()&&label.len()<=63&&
      label.as_bytes()[0].is_ascii_alphanumeric()&&label.as_bytes()[label.len()-1].is_ascii_alphanumeric()&&
      label.bytes().all(|b|b.is_ascii_lowercase()||b.is_ascii_digit()||b==b'-'))&&
      s.split('.').last().unwrap().bytes().any(|b|b.is_ascii_lowercase())&&
      !s.ends_with(".localhost")&&!s.ends_with(".local")&&!s.ends_with(".internal")
}
fn candidate(line:&str)->Option<Rule>{
    let (allow,s)=line.strip_prefix("@@").map_or((false,line),|v|(true,v));
    let s=s.strip_prefix("||")?;
    let (pattern,options)=s.split_once('$').unwrap_or((s,""));
    let (host,path)=if let Some(h)=pattern.strip_suffix('^'){(h,"^")}
      else{let pos=pattern.find('/')?;(&pattern[..pos],&pattern[pos..])};
    if !dns(host)||!(path=="^"||path.starts_with('/')&&path.bytes().all(|b|b.is_ascii_alphanumeric()||b"/-._".contains(&b))){return None}
    let mut kinds=vec![];let mut domains=vec![];
    if !options.is_empty(){for o in options.split(','){
        match o {
            "script"|"image"=>{if kinds.contains(&o.to_owned()){return None}kinds.push(o.to_owned());},
            _ if o.starts_with("domain=")&&domains.is_empty()=>{
                for d in o[7..].split('|'){if !dns(d)||domains.contains(&d.to_owned()){return None}domains.push(d.to_owned());}
                if domains.is_empty(){return None}
            },
            _=>return None
        }
    }}
    let narrowed=kinds.is_empty();
    if narrowed{kinds=vec!["script".to_owned(),"image".to_owned()];}
    Some(Rule{allow,host:host.to_owned(),path:path.to_owned(),kinds,domains,narrowed})
}
fn suffix(host:&str,domain:&str)->bool{host==domain||host.strip_suffix(domain).is_some_and(|s|s.ends_with('.'))}
fn canonical(s:&str)->Option<Url>{
    if s.len()>4096||!s.is_ascii(){return None}
    let u=Url::parse(s).ok()?;
    if !matches!(u.scheme(),"http"|"https")||!dns(u.domain()?)||u.port().is_some()||!u.username().is_empty()||u.password().is_some()||u.query().is_some()||u.fragment().is_some()||u.path().contains('%'){return None}
    Some(u)
}
// Independent model of documented DNR conditions, not execution of Chromium DNR.
// Scope: canonical DNS HTTP(S) GET typed script/image, explicit source domain.
// Actual static DNR cannot enforce all these canonical/sensitivity guards.
fn model(r:&Rule,source:&Url,target:&Url,kind:&str)->bool{
    if !r.kinds.iter().any(|x|x==kind)||!suffix(target.domain().unwrap(),&r.host)||
       (!r.domains.is_empty()&&!r.domains.iter().any(|x|suffix(source.domain().unwrap(),x))){return false}
    r.path=="^"||target.path().to_ascii_lowercase().starts_with(&r.path.to_ascii_lowercase())
}
fn engine(text:&str)->Engine{
    let mut set=FilterSet::new(false);set.add_filter_list(text.to_owned(),ParseOptions::default());Engine::new_with_filter_set(set)
}
fn oracle(e:&Engine,s:&Url,t:&Url,k:&str)->(bool,bool){
    let req=Request::new(t.as_str(),s.as_str(),k,"GET").expect("invented URL");
    let r=e.check_network_request_subset(&req,false,true);(r.should_block(),r.exception.is_some())
}
fn corpus(r:&Rule)->Vec<(Url,Url,&'static str)>{
    let base=if r.path=="^"{"/a.js"}else{r.path.as_str()};
    let paths=vec![base.to_owned(),format!("{base}suffix"),base.to_ascii_uppercase(),format!("/outside{base}"),"/neutral".to_owned(),"/".to_owned()];
    let hosts=vec![r.host.clone(),format!("sub.{}",r.host),format!("{}-bad.example.com",r.host),format!("x{}",r.host),format!("{}.evil.example.com",r.host),"unrelated.example.org".into()];
    let mut sources=vec!["reader.example.com".to_owned(),"other.example.org".into(),r.host.clone(),format!("sub.{}",r.host)];
    for d in &r.domains{sources.extend([d.clone(),format!("sub.{d}"),format!("x{d}"),format!("{d}.evil.example.com")]);}
    let mut cases=Vec::new();
    for s in &sources{for h in &hosts{for p in &paths{for protocol in ["http","https"]{for k in ["script","image"]{
       if let (Some(s),Some(t))=(canonical(&format!("https://{s}/chapter")),canonical(&format!("{protocol}://{h}{p}"))){cases.push((s,t,k));}
    }}}}}
    cases
}
fn matches(e:&Engine,r:&Rule,s:&Url,t:&Url,k:&str)->bool{let(b,a)=oracle(e,s,t,k);if r.allow{a}else{b}}
fn assess(line:&str,r:&Rule)->(usize,usize,usize){
    let e=engine(line);let mut good=0;let mut bad=0;let mut positive=0;
    for (s,t,k) in corpus(r){let m=model(r,&s,&t,k);if m{positive+=1;}
        if matches(&e,r,&s,&t,k)==m{good+=1}else{bad+=1}
    }
    (good,bad,positive)
}
fn decision(rs:&[Rule],s:&Url,t:&Url,k:&str)->bool{
    let mut block=false;
    for r in rs{if model(r,s,t,k){if r.allow{return false}else{block=true}}}
    block
}
fn fixture(){
    let lines=["||ads.example.net/script/","@@||ads.example.net/script/essential.js$script","||other.example.net^$image,domain=reader.example.com","@@||other.example.net^$image,domain=sub.reader.example.com"];
    let mut rs=vec![];let mut count=0;
    for line in lines{let r=candidate(line).expect("synthetic grammar");let(g,b,p)=assess(line,&r);assert_eq!(b,0,"synthetic rule mismatch");assert!(g>0&&p>0&&g>p);count+=g;rs.push(r);}
    let e=engine(&lines.join("\n"));let mut combined=0;
    for r in &rs{for (s,t,k) in corpus(r){assert_eq!(decision(&rs,&s,&t,k),oracle(&e,&s,&t,k).0,"synthetic priority/domain collision mismatch");combined+=1;}}
    for line in ["||ads.example.net^$third-party","||127.0.0.1^$script","||localhost^$script","||ads.example.net^$badfilter","||ads.example.net^$script,important","||ads.example.net^$redirect=example.js","||ads.example.net^$removeparam=tracking","||ads.example.net^$media","||ads.example.net^$domain=~example.net","/foo/","/regex[1]/","||ads.example.net/*","||ads.example.net/path?x","@@||ads.example.net^$ghide","reader.example.com##+js(noop)"]{assert!(candidate(line).is_none(),"unsupported grammar admitted");}
    for s in ["https://ads.example.net:444/script/","https://user@ads.example.net/script/","https://ads.example.net/script/%61","https://ads.example.net/script/?x=1","https://ads.example.net./script/","ws://ads.example.net/script/","https://127.0.0.1/script/"]{assert!(canonical(s).is_none(),"outside canonical scope");}
    println!("DNR_MAPPING_SYNTHETIC_PASS individual={count} combined={combined} unsupported_refusal=true canonical_boundary=true");
}
fn source(path:&str){
    use std::io::Read;
    let f=std::fs::File::open(path).expect("verified pin");
    assert_eq!(f.metadata().unwrap().len(),10937);
    let mut bytes=Vec::new();f.take(10938).read_to_end(&mut bytes).unwrap();assert_eq!(bytes.len(),10937);
    let text=std::str::from_utf8(&bytes).unwrap();assert!(text.is_ascii()&&!text.contains('\0')&&text.lines().count()<=10000);
    assert!(text.lines().all(|l|l.len()<=8192));
    let mut network=0;let mut cosmetic=0;let mut refused=0;let mut semantic_refused=0;let mut candidates=vec![];
    let mut tested=0;let mut blocks=0;let mut allows=0;let mut typed=0;let mut narrowed=0;
    for line in text.lines().map(str::trim).filter(|l|!l.is_empty()&&!l.starts_with('!')){
        match parse_filter(line,false,ParseOptions::default()){
            Ok(ParsedLine::Cosmetic(_))=>cosmetic+=1,
            Ok(ParsedLine::Network(_))=>{
                network+=1;
                if let Some(r)=candidate(line){
                    let(g,b,p)=assess(line,&r);tested+=g+b;
                    if b==0&&p>0&&g>p{
                        if r.allow{allows+=1}else{blocks+=1}
                        if r.narrowed{narrowed+=1}else{typed+=1}
                        candidates.push(r);
                    }else{semantic_refused+=1}
                }else{refused+=1}
            },
            _=>panic!("pinned actionable line unaccounted; reject"),
        }
    }
    assert_eq!(network,65);assert_eq!(cosmetic,17);
    assert_eq!(network,refused+semantic_refused+blocks+allows);
    let full=engine(text);let mut comparison=0;let mut false_block=0;let mut missed_block=0;
    for r in &candidates{for(s,t,k)in corpus(r){
        let proposed=decision(&candidates,&s,&t,k);let actual=oracle(&full,&s,&t,k).0;
        if proposed&&!actual{false_block+=1}if !proposed&&actual{missed_block+=1}
        comparison+=1;
    }}
    // Always refuse production: unqualified classes and context boundaries
    // are not representable by this scoped model; no ruleset is emitted.
    println!("DNR_MAPPING_PIN_COUNTS network={network} cosmetic_refused={cosmetic} grammar_refused={refused} semantic_refused={semantic_refused} scoped_candidates={} candidate_blocks={blocks} candidate_allows={allows} explicit_types={typed} narrowed_types={narrowed} fully_qualified_mapping=0 individual_oracle_cases={tested}",candidates.len());
    println!("DNR_MAPPING_FULL_ORACLE scoped_cases={comparison} candidate_false_blocks={false_block} candidate_missed_blocks={missed_block}");
    println!("DNR_MAPPING_PRODUCTION_REFUSED no_output=true unsupported_classes=true browser_context_unqualified=true");
}
fn main(){
    fixture();let args=std::env::args().skip(1).collect::<Vec<_>>();
    match args.as_slice(){[mode] if mode=="--fixture-only"=>{},[mode,path] if mode=="--reviewed-pin"=>source(path),_=>panic!("explicit lab mode required")}
}
