use crate::model::State;
/// The runtime adapter supplies transient flags for the candidate controller.
/// A discard requires prior explicit consent for that tab.
pub const VISIBLE: u32 = 1;
pub const AUDIO: u32 = 2;
pub const LOADING: u32 = 4;
pub const PERMISSION_OR_DOWNLOAD: u32 = 8;
pub const SUSPENDED: u32 = 16;
pub const GAME_DETECTED: u32 = 32;
pub const DIRTY: u32 = 64;
/// An open WebSocket, EventSource or WebRTC connection: chats, friend lists, online status.
/// Suspending the page would close its WebSockets for good.
pub const CONNECTED: u32 = 128;
pub const DISQUALIFIED: u32 =
    VISIBLE | AUDIO | LOADING | PERMISSION_OR_DOWNLOAD | SUSPENDED | DIRTY | CONNECTED;
pub fn action(s: &State, id: u32, flags: u32, age: u32, manual: bool) -> &'static str {
    let Some(tab) = s.tabs.iter().find(|t| t.id == id) else {
        return "missing";
    };
    if id == s.current || flags & VISIBLE != 0 {
        return "visible";
    }
    if tab.keep || tab.pin || s.awake.contains(&crate::navigation::host(&tab.url)) {
        return "pinned";
    }
    if (tab.discard || s.preferences.unload)
        && !manual
        && flags & (DISQUALIFIED & !SUSPENDED) == 0
        && flags & SUSPENDED != 0
        && age >= discard_delay(s, flags)
    {
        return "discard";
    }
    if flags & DISQUALIFIED != 0 {
        return "busy";
    }
    if manual || age >= s.delay(flags & GAME_DETECTED != 0) {
        "sleep"
    } else {
        "wait"
    }
}
/// One decision pass over all hidden tabs: "id:flags:age;..." in, "id:action;..." out.
/// The least recently used tabs go first, and memory pressure unloads at most three per pass,
/// so the next measurement can show whether more is needed.
pub fn sweep(s: &State, list: &str, pressure: bool) -> String {
    let mut tabs: Vec<(u32, u32, u32)> = list
        .split(';')
        .filter_map(|row| {
            let mut n = row.split(':').map(|v| v.parse::<u32>().ok());
            Some((n.next()??, n.next()??, n.next()??))
        })
        .collect();
    tabs.sort_by_key(|t| std::cmp::Reverse(t.2));
    let mut quota = 3;
    let mut out = String::new();
    for (id, flags, age) in tabs {
        let flags = if pressure {
            flags | GAME_DETECTED
        } else {
            flags
        };
        let verdict = action(s, id, flags, age, false);
        if verdict == "discard" && pressure {
            if quota == 0 {
                continue;
            }
            quota -= 1;
        }
        if matches!(verdict, "sleep" | "discard") {
            out.push_str(&format!("{id}:{verdict};"));
        }
    }
    out
}
fn discard_delay(s: &State, flags: u32) -> u32 {
    if s.gaming || flags & GAME_DETECTED != 0 {
        return 180;
    }
    let multiplier = [4, 3, 2][s.mode];
    s.delay(false).saturating_mul(multiplier).max(120)
}
#[test]
fn discard_is_explicit() {
    let mut s = State::default();
    s.preferences.unload = false;
    s.apply("new", 0, "", "", "").unwrap();
    assert_eq!(action(&s, 1, SUSPENDED, 99999, false), "busy");
    s.apply("discard", 1, "", "", "").unwrap();
    assert_eq!(action(&s, 1, SUSPENDED, 1800, false), "discard");
    assert_eq!(action(&s, 1, SUSPENDED | AUDIO, 1800, false), "busy");
    assert_eq!(action(&s, 1, SUSPENDED | DIRTY, 1800, false), "busy");
    assert_eq!(action(&s, 1, SUSPENDED | CONNECTED, 1800, false), "busy");
    assert_eq!(action(&s, 1, SUSPENDED, 1799, false), "busy");
}
#[test]
fn exemptions_win_even_when_gaming() {
    let mut s = State::default();
    s.apply("new", 0, "", "", "").unwrap();
    for flag in [
        VISIBLE,
        AUDIO,
        LOADING,
        PERMISSION_OR_DOWNLOAD,
        SUSPENDED,
        DIRTY,
        CONNECTED,
    ] {
        assert_ne!(action(&s, 1, flag | GAME_DETECTED, 3600, false), "sleep");
        assert_ne!(action(&s, 1, flag, 3600, true), "sleep")
    }
    assert_eq!(action(&s, 1, 0, 599, false), "wait");
    assert_eq!(action(&s, 1, 0, 600, false), "sleep");
    assert_eq!(action(&s, 1, GAME_DETECTED, 10, false), "sleep");
    s.tabs[0].pin = true;
    assert_eq!(action(&s, 1, 0, 9999, true), "pinned");
}

#[test]
fn pressure_unloads_oldest_first() {
    let mut s = State::default();
    for _ in 0..6 {
        s.apply("new", 0, "", "", "").unwrap();
    }
    s.tabs[1].pin = true;
    let list = "1:16:400;2:16:900;3:16:800;4:16:700;5:80:600;6:0:5;7:16:999";
    assert_eq!(sweep(&s, list, true), "3:discard;4:discard;1:discard;");
    assert_eq!(sweep(&s, list, false), "");
    assert_eq!(sweep(&s, "1:0:700;junk;3:x:1", false), "1:sleep;");
}

#[test]
fn awake_sites_and_never() {
    let mut s = State::default();
    s.apply("new", 0, "https://www.faceit.com/ru", "", "")
        .unwrap();
    s.apply("new", 0, "", "", "").unwrap();
    let id = s.tabs.iter().find(|t| t.url.contains("faceit")).unwrap().id;
    assert_eq!(action(&s, id, SUSPENDED, 99999, false), "discard");
    s.apply("awake", 0, "https://www.faceit.com/ru/home", "", "")
        .unwrap();
    assert_eq!(action(&s, id, SUSPENDED, 99999, false), "pinned");
    s.apply("awake", 0, "https://www.faceit.com/", "", "")
        .unwrap();
    assert!(s.awake.is_empty());
    s.apply("timer", 0, "", "", "").unwrap();
    assert_eq!(action(&s, id, 0, 86400, false), "wait");
    assert!(s.valid());
}
