#[cfg(feature = "single-thread")]
fn main() { adskill_brave_host_probe::bounded::run(); }

#[cfg(not(feature = "single-thread"))]
fn main() { panic!("use the default strict single-thread feature"); }
