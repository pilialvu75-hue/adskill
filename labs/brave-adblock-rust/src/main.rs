fn main() {
    let (cases, iterations, elapsed) = adskill_brave_host_probe::verify_and_measure();
    println!("cases={cases} warm_network_checks={iterations} elapsed_ms={:.3}",
        elapsed.as_secs_f64() * 1_000.0);
}
