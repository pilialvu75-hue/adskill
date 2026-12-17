//! Fixed input indices into the synthetic fixture; no URLs cross this bridge.
use std::{
    sync::mpsc::{self, Receiver, SyncSender, TrySendError},
    thread::{self, JoinHandle},
    time::{Duration, Instant},
};
use super::{CASES, make_engine, make_requests};

#[derive(Debug, Copy, Clone, PartialEq, Eq)]
enum Decision { MatchBlock, MatchAllow, FallbackBusy, FallbackLate, FallbackUnavailable, FallbackUnknown }
type Message = (usize, Instant, SyncSender<Decision>);
const CAPACITY: usize = 8;
const DEADLINE: Duration = Duration::from_millis(5);

struct Worker {
    sender: SyncSender<Message>,
    handle: JoinHandle<()>,
}
impl Worker {
    fn start() -> (Self, Receiver<()>) {
        let (sender, inbox) = mpsc::sync_channel::<Message>(CAPACITY);
        let (ready_send, ready) = mpsc::sync_channel(1);
        let handle = thread::spawn(move || {
            // The upstream !Send/!Sync Engine and prebuilt requests never leave this thread.
            let engine = make_engine();
            let requests = make_requests();
            if ready_send.send(()).is_err() { return; }
            for (index, deadline, answer) in inbox {
                if Instant::now() >= deadline { continue; }
                let decision = if engine.check_network_request(&requests[index]).should_block() {
                    Decision::MatchBlock
                } else {
                    Decision::MatchAllow
                };
                if Instant::now() < deadline {
                    // Must not block the worker, even if the caller is gone.
                    let _ = answer.try_send(decision);
                }
            }
        });
        (Self { sender, handle }, ready)
    }
    fn stop(self) {
        let Self { sender, handle } = self;
        drop(sender);
        let _ = handle.join();
    }
}

fn evaluate(sender: Option<&SyncSender<Message>>, index: usize, budget: Duration) -> Decision {
    if index >= CASES.len() { return Decision::FallbackUnknown; }
    let Some(sender) = sender else { return Decision::FallbackUnavailable; };
    let deadline = Instant::now() + budget;
    let (answer, response) = mpsc::sync_channel(1);
    match sender.try_send((index, deadline, answer)) {
        Err(TrySendError::Full(_)) => Decision::FallbackBusy,
        Err(TrySendError::Disconnected(_)) => Decision::FallbackUnavailable,
        Ok(()) => match response.recv_timeout(deadline.saturating_duration_since(Instant::now())) {
            Ok(decision) if Instant::now() < deadline => decision,
            // A stale request can also close its reply channel without a result.
            _ if Instant::now() >= deadline => Decision::FallbackLate,
            Err(mpsc::RecvTimeoutError::Disconnected) => Decision::FallbackUnavailable,
            _ => Decision::FallbackLate,
        },
    }
}

fn exercise_fallbacks() {
    let (send, held) = mpsc::sync_channel(CAPACITY);
    let expired = evaluate(Some(&send), 0, Duration::ZERO);
    assert_eq!(expired, Decision::FallbackLate);
    assert_eq!(evaluate(Some(&send), usize::MAX, DEADLINE), Decision::FallbackUnknown);
    // Keep the receiver live without processing so saturation is deterministic.
    for _ in 1..CAPACITY {
        let (answer, _) = mpsc::sync_channel(1);
        send.try_send((0, Instant::now(), answer)).unwrap();
    }
    assert_eq!(evaluate(Some(&send), 0, DEADLINE), Decision::FallbackBusy);
    drop(held);
    assert_eq!(evaluate(Some(&send), 0, DEADLINE), Decision::FallbackUnavailable);
    assert_eq!(evaluate(None, 0, DEADLINE), Decision::FallbackUnavailable);
}

fn pss_kib() -> Option<u64> {
    let contents = std::fs::read_to_string("/proc/self/smaps_rollup").ok()?;
    contents.lines().find(|line| line.starts_with("Pss:"))?.split_whitespace().nth(1)?.parse().ok()
}

pub fn run() {
    const CALLERS: usize = 4;
    const EACH: usize = 800;
    exercise_fallbacks();
    let before = pss_kib();
    let start = Instant::now();
    let (worker, ready) = Worker::start();
    ready.recv_timeout(Duration::from_secs(2)).expect("fixture engine ready");
    let cold = start.elapsed();
    let ready_pss = pss_kib();
    for (index, fixture) in CASES.iter().enumerate() {
        assert_eq!(evaluate(Some(&worker.sender), index, Duration::from_secs(1)),
            if fixture.should_block { Decision::MatchBlock } else { Decision::MatchAllow });
    }
    let gate = std::sync::Barrier::new(CALLERS + 1);
    let (mut samples, busy, late) = thread::scope(|scope| {
        let mut jobs = Vec::new();
        for caller in 0..CALLERS {
            let sender = &worker.sender;
            let gate = &gate;
            jobs.push(scope.spawn(move || {
                let mut samples = Vec::with_capacity(EACH);
                let mut busy = 0;
                let mut late = 0;
                gate.wait();
                for i in 0..EACH {
                    let ix = (i + caller) % CASES.len();
                    let t = Instant::now();
                    let d = evaluate(Some(sender), ix, DEADLINE);
                    samples.push(t.elapsed().as_nanos());
                    match d {
                        Decision::MatchBlock => assert!(CASES[ix].should_block),
                        Decision::MatchAllow => assert!(!CASES[ix].should_block),
                        Decision::FallbackBusy => busy += 1,
                        Decision::FallbackLate => late += 1,
                        _ => panic!("worker unavailable during active run: {d:?}"),
                    }
                }
                (samples, busy, late)
            }));
        }
        gate.wait();
        let mut all = Vec::with_capacity(CALLERS * EACH);
        let mut busy = 0;
        let mut late = 0;
        for job in jobs {
            let (mut s, b, l) = job.join().unwrap();
            all.append(&mut s);
            busy += b;
            late += l;
        }
        (all, busy, late)
    });
    let steady = pss_kib();
    let retained = worker.sender.clone();
    drop(retained); // Closing does not block behind a retained sender.
    worker.stop();
    let stopped = pss_kib();
    samples.sort_unstable();
    let us = |percent: usize| samples[(samples.len() * percent).div_ceil(100) - 1] as f64 / 1000.0;
    println!("fixed_cases={} calls={} matched={} busy={} late={} queue_cap={} deadline_ms={}",
        CASES.len(), samples.len(), samples.len() - busy - late, busy, late, CAPACITY, DEADLINE.as_millis());
    println!("init_to_ready_us={} round_trip_us_p50={:.2} p95={:.2} p99={:.2} max={:.2}",
        cold.as_micros(), us(50), us(95), us(99), us(100));
    println!("PSS_KiB process_before={before:?} worker_ready={ready_pss:?} post_load={steady:?} post_shutdown={stopped:?}");
    println!("PASS explicit unavailable, timeout, saturation, unknown input; shutdown joined");
}

#[test]
fn fallback_outcomes_do_not_create_a_match() { exercise_fallbacks(); }
