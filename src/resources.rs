//! Windows counters. A shared WebView2 process is counted once per sample.
use serde::Serialize;
use std::{
    collections::{HashMap, HashSet},
    sync::{LazyLock, Mutex},
    time::Instant,
};
#[repr(C)]
#[derive(Default)]
struct MemoryStatus {
    length: u32,
    load: u32,
    total: u64,
    available: u64,
    total_page: u64,
    free_page: u64,
    total_virtual: u64,
    free_virtual: u64,
    extended: u64,
}
#[repr(C)]
#[derive(Default)]
struct Counters {
    cb: u32,
    page_faults: u32,
    peak_ws: usize,
    ws: usize,
    peak_paged: usize,
    paged: usize,
    peak_nonpaged: usize,
    nonpaged: usize,
    pagefile: usize,
    peak_pagefile: usize,
    private: usize,
}
/// GPU engine utilization through PDH, the same counters Task Manager reads.
mod gpu {
    use std::sync::Mutex;
    #[repr(C)]
    struct Item {
        name: *const u16,
        status: u32,
        value: f64,
    }
    type Open = unsafe extern "system" fn(*const u16, usize, *mut isize) -> u32;
    type Add = unsafe extern "system" fn(isize, *const u16, usize, *mut isize) -> u32;
    type Collect = unsafe extern "system" fn(isize) -> u32;
    type Read = unsafe extern "system" fn(isize, u32, *mut u32, *mut u32, *mut Item) -> u32;
    #[link(name = "kernel32")]
    extern "system" {
        fn LoadLibraryExW(name: *const u16, file: usize, flags: u32) -> isize;
        fn GetProcAddress(module: isize, name: *const u8) -> *const ();
    }
    struct Pdh {
        query: isize,
        counter: isize,
        collect: Collect,
        read: Read,
    }
    /// pdh.dll is loaded on the first use, so a hidden widget costs nothing.
    static QUERY: Mutex<Option<Option<Pdh>>> = Mutex::new(None);
    fn wide(s: &str) -> Vec<u16> {
        s.encode_utf16().chain([0]).collect()
    }
    fn open() -> Option<Pdh> {
        const SYSTEM32: u32 = 0x800;
        let path = wide("\\GPU Engine(*)\\Utilization Percentage");
        let (mut query, mut counter) = (0, 0);
        // SAFETY: names are null-terminated, the signatures follow pdh.h, out pointers are valid.
        unsafe {
            let dll = LoadLibraryExW(wide("pdh.dll").as_ptr(), 0, SYSTEM32);
            if dll == 0 {
                return None;
            }
            let find = |name: &[u8]| {
                let f = GetProcAddress(dll, name.as_ptr());
                (!f.is_null()).then_some(f)
            };
            let open: Open = std::mem::transmute(find(b"PdhOpenQueryW\0")?);
            let add: Add = std::mem::transmute(find(b"PdhAddEnglishCounterW\0")?);
            let collect: Collect = std::mem::transmute(find(b"PdhCollectQueryData\0")?);
            let read: Read = std::mem::transmute(find(b"PdhGetFormattedCounterArrayW\0")?);
            if open(std::ptr::null(), 0, &mut query) != 0
                || add(query, path.as_ptr(), 0, &mut counter) != 0
            {
                return None;
            }
            Some(Pdh {
                query,
                counter,
                collect,
                read,
            })
        }
    }
    /// Busiest engine type of the system and of the listed processes, in percent.
    pub fn sample(pids: &std::collections::HashSet<u32>) -> Option<(f64, f64)> {
        const DOUBLE: u32 = 0x200;
        let mut guard = QUERY.lock().unwrap_or_else(|e| e.into_inner());
        let pdh = guard.get_or_insert_with(open).as_ref()?;
        let counter = pdh.counter;
        let (mut size, mut count) = (0, 0);
        // SAFETY: the buffer is 8-byte aligned and as large as PDH asked. Names point into it.
        unsafe {
            if (pdh.collect)(pdh.query) != 0 {
                return None;
            }
            let null = std::ptr::null_mut();
            (pdh.read)(counter, DOUBLE, &mut size, &mut count, null);
            if size == 0 || size > 1 << 24 {
                return None;
            }
            let mut buffer = vec![0u64; size as usize / 8 + 1];
            let items = buffer.as_mut_ptr() as *mut Item;
            if (pdh.read)(counter, DOUBLE, &mut size, &mut count, items) != 0 {
                return None;
            }
            let mut all = std::collections::HashMap::<String, (f64, f64)>::new();
            for item in std::slice::from_raw_parts(items, count as usize) {
                if item.status > 1 || item.value <= 0.0 {
                    continue;
                }
                let mut len = 0;
                while *item.name.add(len) != 0 {
                    len += 1
                }
                let name = String::from_utf16_lossy(std::slice::from_raw_parts(item.name, len));
                let (pid, engine) = parse(&name);
                let total = all.entry(engine.to_owned()).or_default();
                total.0 += item.value;
                if pids.contains(&pid) {
                    total.1 += item.value
                }
            }
            let top =
                |f: fn(&(f64, f64)) -> f64| all.values().map(f).fold(0.0, f64::max).min(100.0);
            Some((top(|v| v.0), top(|v| v.1)))
        }
    }
    /// pid_1234_luid_0x0_0x1_phys_0_eng_3_engtype_3D
    fn parse(name: &str) -> (u32, &str) {
        let pid = name
            .strip_prefix("pid_")
            .and_then(|s| s.split('_').next())
            .and_then(|s| s.parse().ok())
            .unwrap_or(0);
        (pid, name.split("engtype_").nth(1).unwrap_or(""))
    }
    #[test]
    fn instance_names() {
        assert_eq!(
            parse("pid_1234_luid_0x0_0x1_phys_0_eng_3_engtype_3D"),
            (1234, "3D")
        );
        assert_eq!(parse("odd"), (0, ""));
    }
}
#[link(name = "kernel32")]
extern "system" {
    fn OpenProcess(access: u32, inherit: i32, id: u32) -> isize;
    fn CloseHandle(h: isize) -> i32;
    fn CreateToolhelp32Snapshot(flags: u32, id: u32) -> isize;
    fn Process32FirstW(list: isize, entry: *mut ProcessEntry) -> i32;
    fn Process32NextW(list: isize, entry: *mut ProcessEntry) -> i32;
    fn GetProcessTimes(
        h: isize,
        created: *mut u64,
        exit: *mut u64,
        kernel: *mut u64,
        user: *mut u64,
    ) -> i32;
    fn K32GetProcessMemoryInfo(h: isize, info: *mut Counters, size: u32) -> i32;
    fn GlobalMemoryStatusEx(info: *mut MemoryStatus) -> i32;
    fn GetSystemTimes(idle: *mut u64, kernel: *mut u64, user: *mut u64) -> i32;
    fn GetActiveProcessorCount(group: u16) -> u32;
}
#[derive(Default)]
struct Sample {
    when: Option<Instant>,
    processes: HashMap<(u32, u64), u64>,
    idle: u64,
    total: u64,
}
#[derive(Default, Serialize)]
struct Report {
    count: usize,
    missed: usize,
    private: usize,
    working: usize,
    cpu: Option<f64>,
    system_cpu: Option<f64>,
    ram_load: u32,
    ram_used: u64,
    ram_total: u64,
    gpu: Option<f64>,
    system_gpu: Option<f64>,
}
#[repr(C)]
struct ProcessEntry {
    size: u32,
    usage: u32,
    id: u32,
    heap: usize,
    module: u32,
    threads: u32,
    parent: u32,
    priority: i32,
    flags: u32,
    name: [u16; 260],
}
/// Is one of the comma-separated executables running? A name list, no access to the processes.
pub fn playing(names: &str) -> bool {
    let wanted: Vec<String> = names
        .split(',')
        .map(|n| n.trim().to_lowercase())
        .filter(|n| !n.is_empty())
        .map(|n| n.strip_suffix(".exe").map(str::to_owned).unwrap_or(n))
        .collect();
    if wanted.is_empty() {
        return false;
    }
    // SAFETY: the entry is a plain C structure of the declared size, the handle is closed once.
    unsafe {
        let list = CreateToolhelp32Snapshot(2, 0);
        if list == -1 {
            return false;
        }
        let mut entry: ProcessEntry = std::mem::zeroed();
        entry.size = std::mem::size_of::<ProcessEntry>() as u32;
        let mut more = Process32FirstW(list, &mut entry);
        let mut found = false;
        while more != 0 && !found {
            let end = entry.name.iter().position(|c| *c == 0).unwrap_or(260);
            let name = String::from_utf16_lossy(&entry.name[..end]).to_lowercase();
            let name = name.strip_suffix(".exe").unwrap_or(&name);
            found = wanted.iter().any(|w| w == name);
            more = Process32NextW(list, &mut entry);
        }
        CloseHandle(list);
        found
    }
}
#[test]
fn finds_running_process() {
    let own = std::env::current_exe().unwrap();
    let name = own.file_name().unwrap().to_str().unwrap().to_uppercase();
    assert!(playing(&format!("absent-game, {name}")));
    assert!(!playing("absent-game,, "));
    assert!(!playing(""));
}
/// Private MiB of each requested process, zero when it cannot be read.
pub fn memory(ids: &str) -> String {
    let list: Vec<usize> = ids
        .split(',')
        .map(|id| {
            id.parse()
                .ok()
                .and_then(process)
                .map_or(0, |p| p.0.private >> 20)
        })
        .collect();
    serde_json::to_string(&list).unwrap_or_default()
}
static LAST: LazyLock<Mutex<Sample>> = LazyLock::new(Default::default);
fn process(id: u32) -> Option<(Counters, u64, u64)> {
    let mut info = Counters::default();
    let size = std::mem::size_of::<Counters>() as u32;
    info.cb = size;
    let (mut start, mut end, mut kernel, mut user) = (0, 0, 0, 0);
    // SAFETY: handles have query-only permissions, buffers are sized for x64 Windows.
    unsafe {
        let handle = OpenProcess(0x1000, 0, id);
        if handle == 0 {
            return None;
        }
        let ok = K32GetProcessMemoryInfo(handle, &mut info, size) != 0
            && GetProcessTimes(handle, &mut start, &mut end, &mut kernel, &mut user) != 0;
        CloseHandle(handle);
        ok.then_some((info, start, user + kernel))
    }
}
fn fraction(part: u64, total: u64) -> Option<f64> {
    (total > 0).then(|| (100.0 * part as f64 / total as f64).min(100.0))
}
pub fn sample(ids: &str, graphics: bool) -> String {
    let mut last = LAST.lock().unwrap_or_else(|e| e.into_inner());
    let mut current = Sample::default();
    let mut report = Report::default();
    let mut mem = MemoryStatus {
        length: std::mem::size_of::<MemoryStatus>() as u32,
        ..Default::default()
    };
    let (mut kernel, mut user) = (0, 0);
    let cpus;
    // SAFETY: all pointers are valid and live across the synchronous calls.
    unsafe {
        cpus = GetActiveProcessorCount(u16::MAX).max(1);
        if GlobalMemoryStatusEx(&mut mem) != 0 {
            report.ram_load = mem.load;
            report.ram_used = (mem.total - mem.available) >> 20;
            report.ram_total = mem.total >> 20;
        }
        if GetSystemTimes(&mut current.idle, &mut kernel, &mut user) != 0 {
            current.total = kernel + user;
            if last.total != 0 {
                let elapsed = current.total.saturating_sub(last.total);
                report.system_cpu = fraction(
                    elapsed.saturating_sub(current.idle.saturating_sub(last.idle)),
                    elapsed,
                );
            }
        }
    }
    let now = Instant::now();
    let mut ticks = 0;
    let pids: HashSet<u32> = ids
        .split(',')
        .filter_map(|id| id.parse().ok())
        .chain([std::process::id()])
        .collect();
    if let Some((system, own)) = graphics.then(|| gpu::sample(&pids)).flatten() {
        report.gpu = Some(own);
        report.system_gpu = Some(system);
    }
    for id in pids {
        let Some((c, start, used)) = process(id) else {
            report.missed += 1;
            continue;
        };
        report.private += c.private;
        report.working += c.ws;
        report.count += 1;
        if let Some(old) = last.processes.get(&(id, start)) {
            ticks += used.saturating_sub(*old);
        }
        current.processes.insert((id, start), used);
    }
    report.private >>= 20;
    report.working >>= 20;
    if let Some(then) = last.when {
        report.cpu = fraction(
            ticks,
            (now.duration_since(then).as_secs_f64() * 10_000_000.0 * cpus as f64) as u64,
        );
    }
    current.when = Some(now);
    *last = current;
    serde_json::to_string(&report).unwrap_or_default()
}
#[test]
fn self_counted_once() {
    let pid = std::process::id();
    let data: serde_json::Value =
        serde_json::from_str(&sample(&format!("{pid},{pid}"), false)).unwrap();
    assert_eq!(data["count"], 1);
    assert!(data["working"].as_u64().unwrap() > 0);
}
