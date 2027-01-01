//! Original AIVEXUS offline façade around the upstream Brave Rust matcher.
//! This is an experiment, not an installed browser service. No network I/O,
//! requests, cookies, headers, DOM, scriptlets or arbitrary resources are used.
use adblock::{Engine,FilterSet,lists::{ParseOptions,RuleTypes},request::Request};
use std::{collections::HashSet,panic::{catch_unwind,AssertUnwindSafe},ptr,slice,str};
use url::Url;

const MAX_LIST_BYTES:usize=512*1024;
const MAX_RULES:usize=10_000;
const MAX_URL_BYTES:usize=4096;
const MAX_ALLOWLIST_BYTES:usize=16*1024;
const MAX_ALLOWLIST:usize=64;

#[repr(u8)]
#[derive(Clone,Copy,Debug,PartialEq,Eq)]
pub enum Decision {Allow=0,BlockAd=1,DenyProtection=2}
#[repr(u8)]
#[derive(Clone,Copy,Debug,PartialEq,Eq)]
pub enum Resource {Image=1,Script=2,Stylesheet=3,Font=4,Xhr=5,Subdocument=6}
impl Resource {
    fn from_wire(value:u8)->Option<Self>{
        Some(match value {1=>Self::Image,2=>Self::Script,3=>Self::Stylesheet,4=>Self::Font,5=>Self::Xhr,6=>Self::Subdocument,_=>return None})
    }
    fn upstream(self)->&'static str {
        match self {Self::Image=>"image",Self::Script=>"script",Self::Stylesheet=>"stylesheet",Self::Font=>"font",Self::Xhr=>"xmlhttprequest",Self::Subdocument=>"subdocument"}
    }
}

pub struct FilterCore { engine:Engine, allow_origins:HashSet<String>, rule_count:usize }

fn dns_label(value:&str)->bool {
    !value.is_empty() && value.len()<=63 && !value.starts_with('-') && !value.ends_with('-')
      && value.bytes().all(|c|c.is_ascii_alphanumeric()||c==b'-')
}
fn dns_name(value:&str)->bool {
    value.len()<=253 && value.contains('.') && value.split('.').all(dns_label)
}
fn sensitive_item(value:&str)->bool {
    matches!(value.to_ascii_lowercase().as_str(),
        "account"|"accounts"|"auth"|"authenticate"|"authentication"|"authorize"|"callback"|"login"|"logout"|
        "signin"|"signout"|"signup"|"oauth"|"oauth2"|"oidc"|"sso"|"saml"|"session"|"token"|"password"|"signature"|"credential"|"secret"|"access"|"code"|
        "payment"|"checkout"|"consent"|"cookie"|"captcha"|"privacy"|"subscribe"|"subscription"|"paywall"|
        "license"|"licence"|"drm"|"widevine"|"admin"|"settings"|"error"|"warning")
}
fn public_https(raw:&str)->Option<Url>{
    if raw.is_empty() || raw.len()>MAX_URL_BYTES || !raw.starts_with("https://")
        || raw.bytes().any(|b|b.is_ascii_control()||b==b'\\'||b==b' ') {return None;}
    let url=Url::parse(raw).ok()?;
    let domain=url.domain()?;
    if url.scheme()!="https" || !url.username().is_empty() || url.password().is_some()
        || url.port().is_some() || !dns_name(domain) ||
        [".localhost",".local",".onion",".internal",".home.arpa"].iter().any(|suffix|domain.ends_with(suffix))
        || domain.split('.').any(sensitive_item) || url.path().contains('%')
        || url.path().split(['/', '.', '_', '-']).any(sensitive_item)
        || url.query_pairs().any(|(key,_)|key.split(['.', '_', '-']).any(sensitive_item)) ||
        url.fragment().is_some(){return None;}
    Some(url)
}

// Deliberately narrow input admission for the *synthetic* first corpus.
// The actual matching, exception and source-domain behavior is Brave's code.
// No regex syntax, cosmetic rules, includes, executable/redirect/CSP effects,
// unsupported actions or ambiguous modifiers are loaded in this prototype.
fn accepted_rule(rule:&str)->bool{
    if rule.len()>1024 || !rule.is_ascii() || rule.bytes().any(|c|c.is_ascii_control()||c==b' ')
        || rule.contains('#') || rule.contains('\\'){return false;}
    let Some(rest)=rule.strip_prefix("@@||").or_else(||rule.strip_prefix("||")) else{return false;};
    let (pattern,options)=rest.split_once('$').unwrap_or((rest,""));
    let host_end=pattern.find(['^','/','*','|']).unwrap_or(pattern.len());
    if !dns_name(&pattern[..host_end]) || pattern[host_end..].bytes().any(|c|
        !(c.is_ascii_alphanumeric() || b"/^*|._-?=&%".contains(&c))){return false;}
    if options.is_empty(){return true;}
    options.split(',').all(|opt|{
        if let Some(domains)=opt.strip_prefix("domain=") {
            !domains.is_empty() && domains.split('|').all(|d|dns_name(d.strip_prefix('~').unwrap_or(d)))
        } else {
            matches!(opt,"third-party"|"~third-party"|"image"|"script"|"stylesheet"|"font"|"xmlhttprequest"|"subdocument"|
                "~image"|"~script"|"~stylesheet"|"~font"|"~xmlhttprequest"|"~subdocument"|"match-case")
        }
    })
}
impl FilterCore {
    pub fn compile(rules:&str,allowlist:&str)->Result<Self,&'static str>{
        if rules.is_empty()||rules.len()>MAX_LIST_BYTES||allowlist.len()>MAX_ALLOWLIST_BYTES{return Err("size");}
        let mut lines=Vec::new();
        for raw in rules.lines(){
            let line=raw.trim();
            if line.is_empty(){continue;}
            if line.starts_with("!#"){return Err("directive");}
            if line.starts_with('!'){continue;}
            if !accepted_rule(line)||lines.len()>=MAX_RULES{return Err("unsupported_rule");}
            lines.push(line);
        }
        if lines.is_empty(){return Err("empty");}
        let count=lines.len();
        let mut allow_origins=HashSet::new();
        for raw in allowlist.lines(){
            if raw.is_empty(){continue;}
            let url=public_https(raw).ok_or("allowlist_origin")?;
            if url.path()!="/"||url.query().is_some()||url.origin().ascii_serialization()!=raw||
                allow_origins.len()>=MAX_ALLOWLIST||!allow_origins.insert(raw.to_owned()){return Err("allowlist_origin");}
        }
        let mut set=FilterSet::new(false);
        set.add_filter_list(lines.join("\n"),ParseOptions{rule_types:RuleTypes::NetworkOnly,..ParseOptions::default()});
        let engine=Engine::new_with_filter_set(set);
        // Upstream intentionally ignores parser errors. Reject a partial list
        // rather than silently "updating" to fewer rules. Debug disabled; only
        // aggregate counters are inspected and never raw rules.
        let info=engine.get_debug_info();
        if info.source_info.len()!=1 || info.source_info[0].parse_error!=0 ||
            info.source_info[0].cosmetic_filter_count!=0||info.source_info[0].network_filter_count as usize!=count {
            return Err("engine_parse");
        }
        Ok(Self{engine,allow_origins,rule_count:count})
    }
    pub fn rule_count(&self)->usize{self.rule_count}
    // Local metric only. Never accept serialized engine bytes from upstream.
    pub fn serialized_bytes(&self)->usize{self.engine.serialize().len()}

    /// The caller's existing browser admission must execute first. An
    /// allowlist or unavailable ad matcher cannot grant a denied document.
    /// This prototype only evaluates GET, HTTPS, third-party known resource
    /// kinds, never main documents/media or same-party requests.
    pub fn decide(&self,source:&str,target:&str,resource:Option<Resource>,get:bool,browser_admitted:bool)->Decision{
        if !browser_admitted{return Decision::DenyProtection;}
        let Some(resource)=resource else{return Decision::Allow;};
        if !get{return Decision::Allow;}
        let Some(source_url)=public_https(source) else{return Decision::Allow;};
        let Some(target_url)=public_https(target) else{return Decision::Allow;};
        if source_url.query().is_some() || self.allow_origins.contains(&source_url.origin().ascii_serialization()){
            return Decision::Allow;
        }
        let Ok(request)=Request::new(target_url.as_str(),source_url.as_str(),resource.upstream(),"GET")
            else{return Decision::Allow;};
        if !request.is_supported||!request.is_https||!request.is_third_party{return Decision::Allow;}
        let result=self.engine.check_network_request(&request);
        if result.redirect.is_some()||result.rewritten_url.is_some(){return Decision::Allow;}
        if result.should_block(){Decision::BlockAd}else{Decision::Allow}
    }
}

// Bounded, original prototype ABI. No C string scan, no borrowed output or
// retained caller memory. Callers must supply valid readable buffers for
// their stated length and a live, exclusively-owned handle for destruction.
// This is NOT a sandbox for invalid native pointers.
unsafe fn utf8<'a>(p:*const u8,len:usize,max:usize)->Option<&'a str>{
    if len>max{return None;}
    if len==0{return Some("");}
    if p.is_null(){return None;}
    str::from_utf8(unsafe{slice::from_raw_parts(p,len)}).ok()
}
#[unsafe(no_mangle)]
pub unsafe extern "C" fn adskill_filter_new(rules:*const u8,rules_len:usize,allow:*const u8,allow_len:usize)->*mut FilterCore{
    catch_unwind(AssertUnwindSafe(||{
        let rules=unsafe{utf8(rules,rules_len,MAX_LIST_BYTES)}?;
        let allow=unsafe{utf8(allow,allow_len,MAX_ALLOWLIST_BYTES)}?;
        Some(Box::into_raw(Box::new(FilterCore::compile(rules,allow).ok()?)))
    })).ok().flatten().unwrap_or(ptr::null_mut())
}
#[unsafe(no_mangle)]
pub unsafe extern "C" fn adskill_filter_decide(core:*const FilterCore,
    source:*const u8,source_len:usize,target:*const u8,target_len:usize,
    resource:u8,get:u8,browser_admitted:u8)->u8{
    // Do not dereference any pointers for a denied admission.
    if browser_admitted!=1{return Decision::DenyProtection as u8;}
    let decision=catch_unwind(AssertUnwindSafe(||{
        let Some(core)= (unsafe{core.as_ref()}) else{return Decision::Allow;};
        let Some(source)= (unsafe{utf8(source,source_len,MAX_URL_BYTES)}) else{return Decision::Allow;};
        let Some(target)= (unsafe{utf8(target,target_len,MAX_URL_BYTES)}) else{return Decision::Allow;};
        core.decide(source,target,Resource::from_wire(resource),get==1,true)
    })).unwrap_or(Decision::Allow);
    decision as u8
}
#[unsafe(no_mangle)]
pub unsafe extern "C" fn adskill_filter_free(core:*mut FilterCore){
    if !core.is_null(){drop(unsafe{Box::from_raw(core)});}
}
