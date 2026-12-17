mod bookmarks;
pub mod crx;
mod downloads;
pub mod extensions;
pub mod filters;
mod gaming;
pub mod layout;
mod locale;
mod migrate;
pub mod model;
pub mod navigation;
mod policy;
pub mod preferences;
pub mod resources;
mod shortcuts;
mod sqlite;
mod storage;
pub mod studio;
mod suggest;
mod vault;
use model::State;
use std::{
    collections::BTreeMap,
    slice, str,
    sync::{Arc, Mutex, MutexGuard},
};
type Shared = Arc<Mutex<State>>;
/// The first window is the persistent session. Others borrow its settings, bookmarks and history.
struct Session {
    main: Shared,
    others: BTreeMap<u32, Shared>,
    store: Arc<storage::Store>,
}
static APP: Mutex<Option<Session>> = Mutex::new(None);
fn json<T: serde::Serialize>(value: &T) -> Result<String, String> {
    serde_json::to_string(value).map_err(|e| e.to_string())
}
fn lock<T>(m: &Mutex<T>) -> MutexGuard<'_, T> {
    m.lock().unwrap_or_else(|e| e.into_inner())
}
/// Commands that change the visit journal, which only the first window owns.
fn journal_op(op: &str) -> bool {
    matches!(op, "clear" | "forget" | "period" | "retention")
}
fn call(args: Vec<String>) -> Result<String, String> {
    let arg = |i: usize| args.get(i).map(String::as_str).unwrap_or("");
    let (op, id, a, b, c) = (
        arg(0),
        arg(1).parse::<u32>().unwrap_or_default(),
        arg(2),
        arg(3),
        arg(4),
    );
    let window = arg(5).parse::<u32>().unwrap_or_default();
    // Work that does not touch the session, some of it runs on worker threads of the host.
    match op {
        "filters" => return filters::load(a, b == "strict"),
        "unfilter" => {
            filters::unload();
            return Ok(String::new());
        }
        "plausible" => return Ok(u8::from(filters::plausible(a)).to_string()),
        "cosmetic" if b.is_empty() && c.is_empty() => return Ok(filters::cosmetic(a)),
        "cosmetic" => return Ok(filters::generic(a, b, c)),
        "catalog" => return Ok(locale::catalog(a)),
        "themes" => return json(&studio::builtin()),
        "contrast" => return Ok(format!("{:.2}", studio::contrast(a, b))),
        "extension" => return json(&extensions::read(a, b)?),
        "extensionImport" => return extensions::import(a, b),
        "extensionRemember" => return extensions::remember(a, b).map(|_| String::new()),
        "extensionForget" => return extensions::forget(a, b).map(|_| String::new()),
        "extensionFolders" => return json(&extensions::folders(a)),
        "storeInstall" => return crx::install(a, b, c),
        "storePage" => return Ok(crx::store_page(a)),
        "storeAddress" => return crx::download_address(a, b),
        "storeOrigin" => return Ok(crx::origin(a)),
        "chord" => {
            let chord = shortcuts::chord(a, b.contains('c'), b.contains('s'), b.contains('a'));
            return Ok(shortcuts::normalize(&chord).unwrap_or_default());
        }
        "popular" => return json(&suggest::popular(a, b)),
        "measure" => return Ok(resources::sample(a, id == 1)),
        "memory" => return Ok(resources::memory(a)),
        "playing" => return Ok(u8::from(resources::playing(a)).to_string()),
        "progress" => return Ok(downloads::progress(id, a, b, c == "1")),
        "sources" => return json(&migrate::sources()),
        "vault" => return json(&vault::list(a)?),
        "vaultFor" => return json(&vault::matching(a, b)?),
        "vaultTake" => return json(&vault::take(a, id)?),
        "vaultImport" => return json(&vault::import(a, b)?),
        "vaultNames" => return json(&vault::names(a, migrate::names(b)?)?),
        "vaultName" => return json(&vault::names(a, vec![b.into()])?),
        "vaultForget" => return vault::forget(a, id).map(|_| String::new()),
        "vaultClear" => return vault::clear(a).map(|_| String::new()),
        "recentMatches" => return gaming::recent(a),
        "validateLayout" => return layout::validate_import(a),
        "defaultLayout" => return json(&layout::Layout::default()),
        "init" => {
            let (main, store) = storage::Store::open(a, id == 1)?;
            {
                let mut s = lock(&main);
                s.private = id == 1;
                s.begin();
            }
            *lock(&APP) = Some(Session {
                main,
                others: BTreeMap::new(),
                store: Arc::new(store),
            });
        }
        _ => {}
    }
    // Foreign files are read before the session is locked.
    let bundle = match op {
        "migrate" => Some(migrate::read(a, b, c)?),
        _ => None,
    };
    if op == "icons" {
        let (mut marks, mut others) = (vec![], vec![]);
        {
            let app = lock(&APP);
            let app = app.as_ref().ok_or("Init")?;
            for s in std::iter::once(&app.main).chain(app.others.values()) {
                let s = lock(s);
                let urls = |v: &[model::Link]| v.iter().map(|l| l.url.clone()).collect::<Vec<_>>();
                marks.extend(urls(&s.favorites));
                others.extend(urls(&s.history));
                others.extend(urls(&s.tiles));
                others.extend(s.tabs.iter().map(|t| t.url.clone()));
            }
        }
        return Ok(migrate::tidy(a, b, &marks, &others).to_string());
    }
    let (main, own, store) = {
        let mut app = lock(&APP);
        let app = app.as_mut().ok_or("Init")?;
        if op == "leave" {
            app.others.remove(&window);
            return Ok(String::new());
        }
        let own = if window == 0 {
            None
        } else {
            let main = &app.main;
            let fresh = || Arc::new(Mutex::new(lock(main).sibling()));
            Some(app.others.entry(window).or_insert_with(fresh).clone())
        };
        (app.main.clone(), own, app.store.clone())
    };
    if op == "flush" {
        let Some(done) = store.barrier()? else {
            return Ok(String::new());
        };
        let error = done.recv().map_err(|e| e.to_string())?;
        return if error.is_empty() {
            Ok(error)
        } else {
            Err(error)
        };
    }
    // Lock order is fixed: the first window, then the caller.
    let mut first = lock(&main);
    let mut second = own.as_ref().map(|s| lock(s));
    if let Some(bundle) = bundle {
        let locked = usize::from(bundle.locked);
        let [marks, visits] = first.receive(bundle);
        if let Some(s) = second.as_deref_mut() {
            s.adopt(&first)
        }
        store.save(false)?;
        return json(&[marks, visits, locked]);
    }
    match op {
        "history" => {
            return json(&suggest::journal(
                &first,
                a,
                b.parse().unwrap_or(0),
                c.parse().unwrap_or(50),
            ))
        }
        "suggest" => {
            let s = second.as_deref().unwrap_or(&first);
            return json(&suggest::rank(s, &first.history, a));
        }
        "asking" => {
            let s = second.as_deref().unwrap_or(&first);
            return Ok(suggest::request(s, a, b).unwrap_or_default());
        }
        _ => {}
    }
    if let Some(s) = second.as_deref_mut() {
        if !model::light(op) {
            s.adopt(&first)
        }
    }
    let s = second.as_deref_mut().unwrap_or(&mut first);
    match op {
        "init" | "state" => {}
        "resolve" => {
            return navigation::resolve(a, &s.engine)
                .ok_or("Проверьте адрес. Разрешены HTTP и HTTPS.".into())
        }
        "scale" => return Ok(s.preferences.scale(a).to_string()),
        "shortcut" => {
            let chord = shortcuts::chord(a, b.contains('c'), b.contains('s'), b.contains('a'));
            return Ok(shortcuts::lookup(&s.keys, &chord).into());
        }
        "policy" => {
            return Ok(policy::action(
                s,
                id,
                a.parse().unwrap_or(u32::MAX),
                b.parse().unwrap_or(0),
                c == "manual",
            )
            .into())
        }
        "sweep" => return Ok(policy::sweep(s, a, id == 1)),
        "delay" => return Ok(s.delay(id == 1).to_string()),
        "domains" => return json(&filters::domains(s.protection, &s.rules)),
        "export" => return Ok(bookmarks::export(&s.favorites)),
        "import" => {
            let n = bookmarks::import(a, &mut s.favorites)?;
            if let Some(s) = second.as_deref() {
                first.adopt(s)
            }
            store.save(false)?;
            return Ok(n.to_string());
        }
        "steps" => return json(&s.trails.get(&id).cloned().unwrap_or_default()),
        "closed" => return json(&s.closed.iter().rev().take(12).collect::<Vec<_>>()),
        _ => {
            s.apply(op, id, a, b, c)?;
            if let Some(s) = second.as_deref() {
                if !model::light(op) {
                    first.adopt(s)
                }
                if op == "visit" {
                    first.record(a, b, c)
                }
                if journal_op(op) {
                    first.apply(op, id, a, b, c)?
                }
            }
            store.save(journal_op(op) || op == "clearDownloads")?
        }
    }
    let s = second.as_deref().unwrap_or(&first);
    if !model::light(op) {
        filters::configure(s.protection, &s.rules, &s.exceptions);
    }
    json(&s.view(!model::light(op)))
}
fn reply(text: String, len: *mut usize) -> *mut u8 {
    let bytes = text.into_bytes().into_boxed_slice();
    // SAFETY: dispatch checked that len is not null.
    unsafe { *len = bytes.len() };
    Box::into_raw(bytes) as *mut u8
}
/// # Safety
/// Caller supplies a readable UTF-8 buffer of `len` bytes and a writable `out`. The reply has
/// `*out` bytes, starts with '!' for an error and must be passed to `release` once.
#[no_mangle]
pub unsafe extern "C" fn dispatch(p: *const u8, len: usize, out: *mut usize) -> *mut u8 {
    if out.is_null() {
        return std::ptr::null_mut();
    }
    let text = std::panic::catch_unwind(|| {
        if p.is_null() || len > 8388608 {
            return Err("Input".to_string());
        }
        let bytes = unsafe { slice::from_raw_parts(p, len) };
        let args = serde_json::from_slice(bytes).map_err(|e| e.to_string())?;
        call(args)
    })
    .unwrap_or_else(|_| Err("Internal".into()))
    .unwrap_or_else(|e| format!("!{e}"));
    reply(text, out)
}
/// # Safety
/// `p` and `len` must come from one live result of `dispatch`.
#[no_mangle]
pub unsafe extern "C" fn release(p: *mut u8, len: usize) {
    if !p.is_null() {
        drop(unsafe { Box::from_raw(std::ptr::slice_from_raw_parts_mut(p, len)) })
    }
}
/// Request filter. No JSON and no session lock: it runs for network requests of a loading page.
/// # Safety
/// Both pointers must be readable for the given number of bytes.
#[no_mangle]
pub unsafe extern "C" fn verdict(
    url: *const u8,
    url_len: usize,
    page: *const u8,
    page_len: usize,
    context: i32,
) -> i32 {
    if url.is_null() || page.is_null() || url_len > 1 << 20 || page_len > 1 << 20 {
        return 0;
    }
    std::panic::catch_unwind(|| {
        let (url, page) = unsafe {
            (
                slice::from_raw_parts(url, url_len),
                slice::from_raw_parts(page, page_len),
            )
        };
        match (str::from_utf8(url), str::from_utf8(page)) {
            (Ok(url), Ok(page)) => filters::verdict(url, page, context) as i32,
            _ => 0,
        }
    })
    .unwrap_or(0)
}
#[test]
fn ffi_roundtrip() {
    let _turn = lock(&filters::TURN);
    let ask = |args: &[&str]| unsafe {
        let data = serde_json::to_vec(args).unwrap();
        let mut n = 0;
        let p = dispatch(data.as_ptr(), data.len(), &mut n);
        let text = str::from_utf8(slice::from_raw_parts(p, n))
            .unwrap()
            .to_owned();
        release(p, n);
        text
    };
    assert!(ask(&["init", "1", ""]).contains("\"favorites\""));
    let response: serde_json::Value = serde_json::from_str(&ask(&["new", "0", ""])).unwrap();
    for key in ["favorites", "palette", "layout"] {
        assert!(response.get(key).is_none());
    }
    assert!(ask(&["theme", "1"]).contains("\"favorites\""));
    assert!(ask(&["nonsense"]).starts_with('!'));
    // A second window has its own tabs, common bookmarks and a common journal.
    let other = |op: &str, a: &str, b: &str| ask(&[op, "1", a, b, "", "7"]);
    assert_eq!(
        other("new", "https://two.example", "")
            .matches("\"id\":")
            .count(),
        2
    );
    assert_eq!(ask(&["state"]).matches("\"id\":").count(), 2);
    other("visit", "https://two.example", "Second");
    ask(&["accent", "0", "#112233"]);
    assert!(other("favorite", "Star", "https://star.example").contains("#112233"));
    assert!(ask(&["state"]).contains("star.example"));
    assert!(
        ask(&["history", "0", "two"]).contains("\"total\":0"),
        "private sessions keep no journal"
    );
    assert_eq!(other("leave", "", ""), "");
    assert_eq!(ask(&["flush"]), "");
    unsafe { assert!(dispatch(std::ptr::null(), 0, std::ptr::null_mut()).is_null()) }
}
