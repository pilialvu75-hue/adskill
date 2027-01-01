//! Invented source-only collision proof; no network, extension or rule output.
use adblock::{Engine,FilterSet,lists::ParseOptions,request::Request};
use url::Url;
fn engine(text:&str)->Engine{
    let mut set=FilterSet::new(false);set.add_filter_list(text.to_owned(),ParseOptions::default());Engine::new_with_filter_set(set)
}
fn block(e:&Engine,s:&str,t:&str,k:&str)->bool{
    let r=Request::new(t,s,k,"GET").expect("invented request");
    e.check_network_request_subset(&r,false,true).should_block()
}
fn suffix(a:&str,b:&str)->bool{a==b||a.strip_suffix(b).is_some_and(|s|s.ends_with('.'))}
fn overlap(a:&str,b:&str)->bool{suffix(a,b)||suffix(b,a)}
fn dns(s:&str)->bool{
    s.len()<=253&&s.contains('.')&&s.split('.').all(|label|!label.is_empty()&&label.len()<=63&&
      label.as_bytes()[0].is_ascii_alphanumeric()&&label.as_bytes()[label.len()-1].is_ascii_alphanumeric()&&
      label.bytes().all(|b|b.is_ascii_lowercase()||b.is_ascii_digit()||b==b'-'))&&
      s.split('.').last().unwrap().bytes().any(|b|b.is_ascii_lowercase())&&
      !s.ends_with(".localhost")&&!s.ends_with(".local")&&!s.ends_with(".internal")
}
// This is an over-approximate target HOST envelope, never a rule translation.
// Only an exact DNS hostname anchor terminated by separator or literal slash
// qualifies. All remaining path/options are ignored conservatively *for exclusion*.
// Malformed/control, wildcard host, IP/localhost or unanchored input refuses all.
fn envelope(line:&str)->Option<&str>{
    if line.len()>4096||!line.is_ascii()||line.bytes().any(|b|b.is_ascii_control()){return None}
    let s=line.strip_prefix("@@").unwrap_or(line).strip_prefix("||")?;
    let i=s.find(['^','/'])?;
    let host=&s[..i];
    if !dns(host){return None}
    Some(host)
}
#[derive(Debug,PartialEq,Eq)]
enum Partition<'a>{RejectAll,Excluded(Vec<&'a str>),Neutral(Vec<&'a str>)}
fn assess<'a>(candidates:&[&'a str],omitted:&[&str])->Partition<'a>{
    let Some(bounds)=omitted.iter().map(|line|envelope(line)).collect::<Option<Vec<_>>>() else{return Partition::RejectAll};
    if candidates.iter().any(|d|!dns(d)){return Partition::RejectAll}
    let excluded:Vec<_>=candidates.iter().copied().filter(|d|bounds.iter().any(|b|overlap(d,b))).collect();
    if excluded.is_empty(){Partition::Neutral(candidates.to_vec())}else{Partition::Excluded(excluded)}
}
fn main(){
    let b="||app.example.com/api/ads/";
    let independent="||ads.example.net/script/";
    let omitted="@@||example.com^$image,stylesheet,first-party";
    let partial=engine(&format!("{b}\n{independent}"));
    let full=engine(&format!("{b}\n{independent}\n{omitted}"));
    let conservative=engine(independent);
    let mut cases=0;let mut overblock=0;let mut corrected_overblock=0;let mut withheld=0;
    for s in ["reader.example.org","other.example.org","app.example.com","sub.app.example.com"] {
        for h in ["app.example.com","sub.app.example.com","app.example.com-bad.example.org","xapp.example.com","app.example.com.evil.example.org","unrelated.example.net"]{
            for p in ["/api/ads/","/api/ads/suffix","/API/ADS/","/outside/api/ads/","/neutral","/"]{
                for proto in ["http","https"]{for kind in ["script","image"]{
                    let source=format!("https://{s}/chapter");let target=format!("{proto}://{h}{p}");
                    // Same canonical URL normalization as #371, no access.
                    let source=Url::parse(&source).unwrap();let target=Url::parse(&target).unwrap();
                    let a=block(&full,source.as_str(),target.as_str(),kind);
                    let n=block(&partial,source.as_str(),target.as_str(),kind);
                    let c=block(&conservative,source.as_str(),target.as_str(),kind);
                    if n&&!a{overblock+=1;}if c&&!a{corrected_overblock+=1;}if a&&!c{withheld+=1;}cases+=1;
                }}
            }
        }
    }
    assert_eq!(cases,576);assert_eq!(overblock,24);assert_eq!(corrected_overblock,0);assert!(withheld>0);
    // Whole partition (not merely image or first-party subset) is excluded.
    assert_eq!(assess(&["app.example.com","ads.example.net"],&[omitted]),Partition::Excluded(vec!["app.example.com"]));
    assert_eq!(assess(&["example.com"],&["@@||deep.app.example.com/path$script"]),Partition::Excluded(vec!["example.com"]));
    assert_eq!(assess(&["ads.example.net"],&[omitted]),Partition::Neutral(vec!["ads.example.net"]));
    assert_eq!(assess(&["app.example.com"],&["@@||xapp.example.com^$script"]),Partition::Neutral(vec!["app.example.com"]));
    // Neutral means host-envelope disjoint only; not globally safe/proven.
    // Unknown scope and unsupported IP/local/wildcard never admitted.
    for uncertain in ["@@/api/ads/","@@*example.com^","@@||*.example.com^$first-party","@@||127.0.0.1^$domain=example.com","@@||[::1]^$script","@@||localhost^$script","@@$first-party","@@||example.com$first-party","@@||example.com*^","@@||foo.example.com\n^","$removeparam=tracking"]{
        assert_eq!(assess(&["ads.example.net"],&[uncertain]),Partition::RejectAll);
    }
    // A party modifier with a provable host envelope still excludes the whole
    // overlapping candidate; it is not interpreted as a compatible DNR rule.
    assert_eq!(assess(&["app.example.com"],&["@@||example.com^$third-party"]),Partition::Excluded(vec!["app.example.com"]));
    assert_eq!(assess(&["app.example.com"],&["||example.com^$badfilter"]),Partition::Excluded(vec!["app.example.com"]));
    assert_eq!(assess(&["app.example.com"],&["||example.com/path$redirect=example.js"]),Partition::Excluded(vec!["app.example.com"]));
    // Independently invented disjoint block still works in all three engines.
    for s in ["https://reader.example.org/","https://ads.example.net/"]{
        for k in ["image","script"]{
            let t="https://ads.example.net/script/a.js";
            assert!(block(&full,s,t,k));assert!(block(&partial,s,t,k));assert!(block(&conservative,s,t,k));
        }
    }
    println!("DNR_PARTITION_SYNTHETIC_PASS cases={cases} projected_false_blocks={overblock} excluded_partition_false_blocks={corrected_overblock} withheld_original_blocks={withheld} disjoint_positive=4");
    println!("DNR_PARTITION_FAIL_CLOSED_PASS unknown_wildcard_ip_local_unanchored_party=true host_overlap_parent_child=true badfilter_transform_overlap=true");
    println!("DNR_PARTITION_GLOBAL_ADMISSION_REFUSED");
}
