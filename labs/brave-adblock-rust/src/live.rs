//! Candidate API between a trusted browser adapter and the Brave matcher.
//! A bare Android WebResourceRequest does not satisfy this contract.
use adblock::{Engine, FilterSet, lists::{ParseOptions, RuleTypes}, request::Request};
use std::sync::mpsc::{self, SyncSender};
use std::time::{Duration, Instant};

const CAPACITY: usize = 8;
const DEADLINE: Duration = Duration::from_millis(5);
const MAX_URL_BYTES: usize = 4096;
const MAX_RULE_BYTES: usize = 2 * 1024 * 1024;

#[derive(Clone, Copy, Debug)]
pub enum Resource { Script, Image, Style }
impl Resource {
    fn resource_type(self) -> &'static str { match self {
        Self::Script => "script", Self::Image => "image", Self::Style => "stylesheet"
    }}
}

/// Only construct these after verifying renderer provenance, resource kind,
/// GET without a redirect, and that both URLs are public/non-authentication.
/// Front-end guesses from URL extensions, web content, current tab or Referer
/// are explicitly not a trusted source. URLs are kept in process, never logged.
pub struct PublicSubresource<'a> {
    pub target_https: &'a str,
    pub source_https: &'a str,
    pub kind: Resource,
}

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Outcome { Block, Pass, Unavailable }
struct Job {
    target: String,
    source: String,
    resource: Resource,
    deadline: Instant,
    reply: SyncSender<Outcome>,
}

pub struct Matcher(SyncSender<Job>);
impl Matcher {
    /// Start off the UI thread after loading a bounded, reviewed ruleset.
    /// No remote fetching, cosmetic rules, scriptlets or redirect execution.
    /// Dropping the owner closes the channel and releases the Engine on its
    /// only owning thread. No worker handle, raw pointers or globals are shared.
    pub fn start(rules: String) -> std::io::Result<Self> {
        if rules.is_empty() || rules.len() > MAX_RULE_BYTES {
            return Err(std::io::Error::new(std::io::ErrorKind::InvalidInput, "rule bytes"));
        }
        let (send, receive) = mpsc::sync_channel::<Job>(CAPACITY);
        std::thread::Builder::new().name("adskill-brave-matcher".into()).spawn(move || {
            let mut list = FilterSet::new(false);
            list.add_filter_list(rules, ParseOptions {
                rule_types: RuleTypes::NetworkOnly, ..ParseOptions::default()
            });
            let engine = Engine::new_with_filter_set(list);
            while let Ok(job) = receive.recv() {
                if Instant::now() >= job.deadline { continue; }
                let decision = match Request::new(&job.target, &job.source,
                                                   job.resource.resource_type(), "GET") {
                    Ok(request) if engine.check_network_request(&request).should_block() => Outcome::Block,
                    Ok(_) => Outcome::Pass,
                    Err(_) => Outcome::Unavailable,
                };
                if Instant::now() < job.deadline { let _ = job.reply.try_send(decision); }
            }
        })?;
        Ok(Self(send))
    }

    /// Any missing/late decision keeps the existing browser policy unchanged.
    pub fn evaluate(&self, resource: PublicSubresource<'_>) -> Outcome {
        self.within(resource, DEADLINE)
    }

    fn within(&self, resource: PublicSubresource<'_>, budget: Duration) -> Outcome {
        let start = Instant::now();
        for url in [resource.target_https, resource.source_https] {
            if !url.starts_with("https://") || url.len() > MAX_URL_BYTES
                || url.bytes().any(|b| b.is_ascii_control()) {
                return Outcome::Unavailable;
            }
        }
        let deadline = start + budget;
        let (reply, result) = mpsc::sync_channel(1);
        let job = Job { target: resource.target_https.to_owned(), source: resource.source_https.to_owned(),
                        resource: resource.kind, deadline, reply };
        if Instant::now() >= deadline || self.0.try_send(job).is_err() { return Outcome::Unavailable; }
        match result.recv_timeout(deadline.saturating_duration_since(Instant::now())) {
            Ok(answer) if Instant::now() < deadline => answer,
            _ => Outcome::Unavailable,
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    fn fixture(target: &str, kind: Resource) -> PublicSubresource<'_> {
        PublicSubresource { target_https: target, source_https: "https://news.example/", kind }
    }

    #[test]
    fn actual_brave_rule_blocks_script_but_not_exception_or_image() {
        let matcher = Matcher::start(super::super::RULES.to_owned()).unwrap();
        let budget = Duration::from_secs(3);
        assert_eq!(matcher.within(fixture("https://collector.test/pixel.js", Resource::Script), budget), Outcome::Block);
        assert_eq!(matcher.within(fixture("https://collector.test/allowed.js", Resource::Script), budget), Outcome::Pass);
        assert_eq!(matcher.within(fixture("https://collector.test/pixel.js", Resource::Image), budget), Outcome::Pass);
    }

    #[test]
    fn insufficient_or_bad_input_keeps_the_existing_policy() {
        let (send, receiver) = mpsc::sync_channel(CAPACITY);
        let matcher = Matcher(send);
        let request = || fixture("https://collector.test/pixel.js", Resource::Script);
        assert_eq!(matcher.within(request(), Duration::ZERO), Outcome::Unavailable);
        assert!(receiver.try_recv().is_err());
        assert_eq!(matcher.evaluate(fixture("http://collector.test/pixel.js", Resource::Script)), Outcome::Unavailable);
        assert!(receiver.try_recv().is_err());
        drop(receiver);
        assert_eq!(matcher.evaluate(request()), Outcome::Unavailable);
        assert!(Matcher::start("".into()).is_err());
    }
}
