use aivexus_brave_filter_prototype::{FilterCore,Decision,Resource};
use std::{hint::black_box,time::Instant};

fn rss_kib()->Option<u64>{
    let s=std::fs::read_to_string("/proc/self/status").ok()?;
    let line=s.lines().find(|line|line.starts_with("VmRSS:"))?;
    line.split_whitespace().nth(1)?.parse().ok()
}
fn main(){
    const N:usize=1000;
    const QUERIES:usize=20_000;
    let before=rss_kib();
    let rules=(0..N).map(|i|format!("||ads{i}.example.net^$third-party,image")).collect::<Vec<_>>().join("\n");
    let start=Instant::now();
    let engine=FilterCore::compile(&rules,"").expect("synthetic metric corpus");
    let load_ms=start.elapsed().as_secs_f64()*1000.0;
    let compiled_rss=rss_kib();
    let cached=engine.serialized_bytes();
    let targets=(0..N*2).map(|i|format!("https://ads{i}.example.net/banner.png")).collect::<Vec<_>>();
    let mut samples=Vec::with_capacity(QUERIES);
    let mut matched=0;
    for i in 0..QUERIES {
        let start=Instant::now();
        let decision=black_box(engine.decide("https://reader.example.com/read/954",&targets[i%targets.len()],Some(Resource::Image),true,true));
        samples.push(start.elapsed().as_nanos());
        if decision==Decision::BlockAd{matched+=1;}
    }
    assert_eq!(engine.rule_count(),N);assert_eq!(matched,QUERIES/2);
    samples.sort_unstable();
    println!("SYNTHETIC_METRIC rules={} queries={} matched={} compile_ms={:.3} p50_ns={} p95_ns={} serialized_bytes={} rss_before_kib={:?} rss_compiled_kib={:?} rss_end_kib={:?}",
        N,QUERIES,matched,load_ms,samples[QUERIES/2],samples[QUERIES*95/100],cached,before,compiled_rss,rss_kib());
}
