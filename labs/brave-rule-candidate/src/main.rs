use adblock::{Engine,FilterSet,lists::{ParseOptions,RuleTypes}, request::Request};
use std::{time::Instant,hint::black_box};

fn main() {
    let parse_start=Instant::now();
    let mut set=FilterSet::new(false);
    for path in ["easylist.txt","easyprivacy.txt"] {
        let options=ParseOptions {rule_types:RuleTypes::NetworkOnly,..Default::default()};
        set.add_filter_list(std::fs::read_to_string(path).expect("reviewed rules as local input"),options);
    }
    let elapsed_parse=parse_start.elapsed();
    let build_start=Instant::now();
    let engine=Engine::new_with_filter_set(set);
    let elapsed_build=build_start.elapsed();
    let cases=[
        ("ads", "https://ad.doubleclick.net/pagead/ad", "script", true),
        ("tracker","https://www.google-analytics.com/analytics.js","script",true),
        ("neutral","https://media.example.org/ordinary.png","image",false),
    ];
    let mut requests=vec![];
    for (name,target,kind,expect) in cases {
        let request=Request::new(target,"https://news.example/front",kind,"GET").unwrap();
        let decision=engine.check_network_request(&request).should_block();
        println!("{} matched={}",name,decision);
        assert_eq!(decision,expect,"unexpected decision for {}",name);
        requests.push(request);
    }
    let start=Instant::now();
    for _ in 0..100_000 {
        for request in &requests {
            black_box(engine.check_network_request(black_box(request)).should_block());
        }
    }
    println!("parse_ms={} build_ms={} per_match_ns={} host_only",elapsed_parse.as_millis(),elapsed_build.as_millis(),start.elapsed().as_nanos()/300_000);
}
