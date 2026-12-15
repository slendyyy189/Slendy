//! Download display and local metadata. WebView2 owns the transfer and provenance marks.
use serde::{Deserialize, Serialize};
use std::collections::HashMap;
use std::sync::{LazyLock, Mutex};
use std::time::{Duration, Instant};
#[derive(Clone, Serialize, Deserialize, Default)]
pub struct Completed {
    pub filename: String,
    pub bytes: u64,
    pub when: String,
}
/// Deliberately omit the request URL (signed links can contain private parameters).
pub fn remember(list: &mut Vec<Completed>, file: &str, bytes: &str, date: &str) {
    let Some(name) = file.rsplit(['\\', '/']).next() else {
        return;
    };
    if name.is_empty() {
        return;
    }
    list.insert(
        0,
        Completed {
            filename: name.chars().filter(|c| !c.is_control()).take(255).collect(),
            bytes: bytes.parse().unwrap_or_default(),
            when: date.to_owned(),
        },
    );
    list.truncate(100);
}
struct Rate {
    when: Instant,
    bytes: u64,
}
static RATES: LazyLock<Mutex<HashMap<u32, Rate>>> = LazyLock::new(Default::default);
fn speed(delta: Duration, prev: u64, now: u64) -> Option<u64> {
    if delta.as_millis() < 200 || now <= prev {
        return None;
    }
    Some(((now - prev) as f64 / delta.as_secs_f64()).round() as u64)
}
pub fn units(n: u64) -> String {
    const MIB: u64 = 1024 * 1024;
    if n < MIB / 1024 {
        return format!("{n} B");
    }
    if n < MIB {
        return format!("{:.1} KiB", n as f64 / 1024.);
    }
    if n < 1024 * MIB {
        return format!("{:.1} MiB", n as f64 / MIB as f64);
    }
    format!("{:.2} GiB", n as f64 / (MIB * 1024) as f64)
}
pub fn progress(id: u32, got: &str, all: &str, active: bool) -> String {
    let now = Instant::now();
    let mut rates = RATES.lock().unwrap_or_else(|e| e.into_inner());
    let bytes = got.parse::<u64>().unwrap_or_default();
    let total = all.parse::<u64>().ok().filter(|t| *t > 0 && *t >= bytes);
    let mut text = units(bytes);
    if let Some(size) = total {
        text.push_str(&format!(
            " / {}    {:.0}%",
            units(size),
            100. * bytes as f64 / size as f64
        ));
    }
    let previous = rates.remove(&id);
    if active {
        rates.insert(id, Rate { when: now, bytes });
        if let Some(prev) = previous {
            if let Some(per_sec) =
                speed(now.duration_since(prev.when), prev.bytes, bytes).filter(|n| *n > 0)
            {
                text.push_str(&format!("    {}/s", units(per_sec)));
                if let Some(t) = total {
                    let seconds = (t - bytes).div_ceil(per_sec);
                    text.push_str(&format!("    ~{}:{:02}", seconds / 60, seconds % 60));
                }
            }
        }
    }
    text
}
#[test]
fn no_guessed_totals() {
    assert_eq!(progress(1, "22", "-1", false), "22 B");
    assert_eq!(
        progress(2, "2048", "4096", false),
        "2.0 KiB / 4.0 KiB    50%"
    );
    assert_eq!(speed(Duration::from_secs(2), 25, 125), Some(50));
    assert_eq!(speed(Duration::from_secs(1), 200, 20), None);
}
#[test]
fn minimal_log() {
    let mut list = Vec::new();
    for n in 0..110 {
        remember(
            &mut list,
            &format!(r"C:\Users\profile\Downloads\file{n}.txt"),
            "1024",
            "now",
        )
    }
    assert_eq!(list.len(), 100);
    assert_eq!(list[0].filename, "file109.txt");
}
