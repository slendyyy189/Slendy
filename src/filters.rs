//! Network and cosmetic filtering. The built-in domain list costs nothing when idle: the host
//! registers those domains as engine-side URI filters. Subscriptions use Brave's adblock-rust.
use crate::navigation::{host, STANDARD, STRICT};
use adblock::{lists::ParseOptions, request::Request, Engine, FilterSet};
use std::{
    fs,
    path::Path,
    sync::{LazyLock, RwLock},
};
static ENGINE: RwLock<Option<Engine>> = RwLock::new(None);
/// A copy of the user's choices, so request checks never wait for the session lock.
#[derive(Default, Clone, PartialEq)]
pub struct Rules {
    pub level: u8,
    pub own: Vec<String>,
    pub exceptions: Vec<String>,
}
/// Tests share the process-wide rules, so they take turns.
#[cfg(test)]
pub static TURN: std::sync::Mutex<()> = std::sync::Mutex::new(());
static RULES: LazyLock<RwLock<Rules>> = LazyLock::new(Default::default);
pub fn configure(level: u8, own: &[String], exceptions: &[String]) {
    let mut r = RULES.write().unwrap_or_else(|e| e.into_inner());
    if r.level != level || r.own != own || r.exceptions != exceptions {
        *r = Rules {
            level,
            own: own.to_vec(),
            exceptions: exceptions.to_vec(),
        };
    }
}
/// Domains the host has to watch when no subscription is loaded.
pub fn domains(level: u8, own: &[String]) -> Vec<String> {
    let strict: &[&str] = if level == 2 { STRICT } else { &[] };
    let builtin: &[&str] = if level == 0 { &[] } else { STANDARD };
    let mut all: Vec<String> = builtin
        .iter()
        .chain(strict)
        .map(|d| d.to_string())
        .collect();
    if level > 0 {
        all.extend(own.iter().cloned());
    }
    all.sort();
    all.dedup();
    all
}
/// WebView2 resource contexts translated to filter-list request types.
fn kind(context: i32) -> &'static str {
    match context {
        1 => "sub_frame",
        2 => "stylesheet",
        3 => "image",
        4 | 9 => "media",
        5 => "font",
        6 => "script",
        7 | 8 | 10 => "xmlhttprequest",
        11 => "websocket",
        14 => "ping",
        15 => "csp_report",
        _ => "other",
    }
}
pub fn verdict(url: &str, page: &str, context: i32) -> bool {
    let rules = RULES.read().unwrap_or_else(|e| e.into_inner());
    if rules.level == 0 {
        return false;
    }
    let site = host(page);
    if rules.exceptions.contains(&site) {
        return false;
    }
    if crate::navigation::blocked(url, &site, rules.level, &rules.own, &[]) {
        return true;
    }
    drop(rules);
    let engine = ENGINE.read().unwrap_or_else(|e| e.into_inner());
    let Some(engine) = engine.as_ref() else {
        return false;
    };
    Request::new(url, page, kind(context), "")
        .is_ok_and(|r| engine.check_network_request(&r).should_block())
}
/// One rule per selector: an unsupported selector must not disable the others.
pub fn cosmetic(page: &str) -> String {
    let rules = RULES.read().unwrap_or_else(|e| e.into_inner());
    if rules.level == 0 || rules.exceptions.contains(&host(page)) {
        return String::new();
    }
    drop(rules);
    let engine = ENGINE.read().unwrap_or_else(|e| e.into_inner());
    let Some(engine) = engine.as_ref() else {
        return String::new();
    };
    let mut list: Vec<_> = engine
        .url_cosmetic_resources(page)
        .hide_selectors
        .into_iter()
        .filter(|s| !s.contains(['{', '}', '<']) && !s.contains("/*"))
        .collect();
    list.sort();
    let mut css = String::new();
    for s in list {
        if css.len() > 400_000 {
            break;
        }
        css.push_str(&s);
        css.push_str("{display:none!important}\n");
    }
    css
}
/// Generic rules such as `##.adsbygoogle` hide elements on every site. They are looked up for the
/// classes and ids the page really uses, as Brave does, instead of one huge style sheet.
pub fn generic(page: &str, classes: &str, ids: &str) -> String {
    let rules = RULES.read().unwrap_or_else(|e| e.into_inner());
    if rules.level == 0 || rules.exceptions.contains(&host(page)) {
        return String::new();
    }
    drop(rules);
    let engine = ENGINE.read().unwrap_or_else(|e| e.into_inner());
    let Some(engine) = engine.as_ref() else {
        return String::new();
    };
    let resources = engine.url_cosmetic_resources(page);
    if resources.generichide {
        return String::new();
    }
    let mut list = engine.hidden_class_id_selectors(
        classes.split_whitespace().take(4000),
        ids.split_whitespace().take(4000),
        &resources.exceptions,
    );
    list.retain(|s| !s.contains(['{', '}', '<']) && !s.contains("/*"));
    list.sort();
    list.dedup();
    let mut css = String::new();
    for s in list {
        if css.len() > 200_000 {
            break;
        }
        css.push_str(&s);
        css.push_str("{display:none!important}\n");
    }
    css
}
fn lists(dir: &Path) -> Vec<std::path::PathBuf> {
    let mut all: Vec<_> = fs::read_dir(dir)
        .into_iter()
        .flatten()
        .flatten()
        .map(|f| f.path())
        .filter(|p| p.extension().is_some_and(|e| e == "txt"))
        .collect();
    all.sort();
    all
}
/// Runs on a worker thread. The compiled engine is cached beside the lists. The strict level
/// adds the lists of the `strict` folder, which may hide more and break more.
pub fn load(root: &str, strict: bool) -> Result<String, String> {
    let dir = Path::new(root);
    let mut files = lists(dir);
    if strict {
        files.extend(lists(&dir.join("strict")));
    }
    let Some(changed) = files
        .iter()
        .filter_map(|f| f.metadata().ok()?.modified().ok())
        .max()
    else {
        unload();
        return Ok("0".into());
    };
    let version = concat!("engine-", env!("CARGO_PKG_VERSION"));
    let cache = dir.join(format!(
        "{version}{}.dat",
        if strict { "-strict" } else { "" }
    ));
    // Caches of older versions are 7 MB each and are never read again.
    for f in fs::read_dir(dir).into_iter().flatten().flatten() {
        let name = f.file_name().to_string_lossy().into_owned();
        if name.starts_with("engine-") && name.ends_with(".dat") && !name.starts_with(version) {
            let _ = fs::remove_file(f.path());
        }
    }
    let fresh = fs::metadata(&cache)
        .and_then(|m| m.modified())
        .is_ok_and(|t| t >= changed);
    if fresh {
        let mut engine = Engine::new_with_filter_set(FilterSet::new(false));
        if let Ok(data) = fs::read(&cache) {
            if engine.deserialize(&data).is_ok() {
                *ENGINE.write().unwrap_or_else(|e| e.into_inner()) = Some(engine);
                return Ok(files.len().to_string());
            }
        }
    }
    let mut set = FilterSet::new(false);
    for path in &files {
        let text = fs::read(path).map_err(|e| e.to_string())?;
        set.add_filter_list(
            String::from_utf8_lossy(&text).into_owned(),
            ParseOptions::default(),
        );
    }
    let engine = Engine::new_with_filter_set(set);
    let tmp = dir.join("engine.tmp");
    if fs::write(&tmp, engine.serialize()).is_ok() {
        let _ = fs::rename(&tmp, &cache);
    }
    *ENGINE.write().unwrap_or_else(|e| e.into_inner()) = Some(engine);
    Ok(files.len().to_string())
}
pub fn unload() {
    *ENGINE.write().unwrap_or_else(|e| e.into_inner()) = None;
}
/// Accept only text that looks like a filter list, never an error page.
pub fn plausible(text: &str) -> bool {
    let head: String = text.chars().take(400).collect::<String>().to_lowercase();
    text.len() > 1000
        && !head.contains("<html")
        && !head.contains("<!doctype")
        && (head.contains("[adblock") || head.contains("! title") || head.contains("||"))
}
#[cfg(test)]
mod tests {
    use super::*;
    // The engine and rules are process-wide, so one test walks the whole life cycle.
    #[test]
    fn subscription_life_cycle() {
        let _turn = TURN.lock().unwrap_or_else(|e| e.into_inner());
        let dir = std::env::temp_dir().join(format!("slendy-filters-{}", std::process::id()));
        fs::create_dir_all(&dir).unwrap();
        let root = dir.to_str().unwrap();
        configure(1, &["own.example".into()], &["allowed.example".into()]);
        assert_eq!(load(root, false).unwrap(), "0");
        assert!(verdict(
            "https://a.doubleclick.net/x.js",
            "https://news.example/",
            6
        ));
        assert!(!verdict(
            "https://banner.example/ad.js",
            "https://news.example/",
            6
        ));
        fs::write(
            dir.join("easylist.txt"),
            "[Adblock Plus 2.0]\n! Title: T\n||banner.example^$third-party\n@@||banner.example/ok.js\n/adframe.$subdocument\nnews.example##.ad-box\nnews.example##.x{}y\n##.adsbygoogle\n###top-ad\nquiet.example#@#.adsbygoogle\n",
        )
        .unwrap();
        for expected in ["1", "1"] {
            assert_eq!(load(root, false).unwrap(), expected);
            assert!(verdict(
                "https://banner.example/ad.js",
                "https://news.example/",
                6
            ));
            assert!(!verdict(
                "https://banner.example/ok.js",
                "https://news.example/",
                6
            ));
            assert!(!verdict(
                "https://banner.example/ad.js",
                "https://banner.example/",
                6
            ));
            assert!(verdict(
                "https://cdn.example/adframe.html",
                "https://news.example/",
                1
            ));
            assert!(!verdict(
                "https://cdn.example/adframe.html",
                "https://news.example/",
                3
            ));
            assert!(!verdict(
                "https://banner.example/ad.js",
                "https://allowed.example/",
                6
            ));
            assert_eq!(
                cosmetic("https://news.example/a"),
                ".ad-box{display:none!important}\n"
            );
            assert_eq!(cosmetic("https://other.example/"), "");
            assert_eq!(
                generic("https://other.example/", "card adsbygoogle", "top-ad main"),
                "#top-ad{display:none!important}\n.adsbygoogle{display:none!important}\n"
            );
            assert_eq!(generic("https://quiet.example/", "adsbygoogle", ""), "");
            assert_eq!(generic("https://allowed.example/", "adsbygoogle", ""), "");
            unload();
        }
        // Strict lists count only on the strict level, with their own cache.
        fs::create_dir_all(dir.join("strict")).unwrap();
        fs::write(dir.join("strict").join("annoy.txt"), "||cookies.example^\n").unwrap();
        assert_eq!(load(root, false).unwrap(), "1");
        assert!(!verdict(
            "https://cookies.example/c.js",
            "https://news.example/",
            6
        ));
        assert_eq!(load(root, true).unwrap(), "2");
        assert!(verdict(
            "https://cookies.example/c.js",
            "https://news.example/",
            6
        ));
        assert!(dir
            .join(concat!("engine-", env!("CARGO_PKG_VERSION"), "-strict.dat"))
            .exists());
        assert!(dir
            .join(concat!("engine-", env!("CARGO_PKG_VERSION"), ".dat"))
            .exists());
        unload();
        assert!(verdict("https://own.example/a", "https://news.example/", 3));
        configure(0, &[], &[]);
        assert!(!verdict(
            "https://a.doubleclick.net/x.js",
            "https://news.example/",
            6
        ));
        fs::remove_dir_all(dir).unwrap();
    }
    #[test]
    fn watch_list_follows_level() {
        assert!(domains(0, &["x.com".into()]).is_empty());
        assert!(domains(2, &[]).len() > domains(1, &[]).len());
        assert!(domains(1, &["x.com".into()]).contains(&"x.com".to_string()));
        assert!(!plausible("<!DOCTYPE html>"));
    }
}
