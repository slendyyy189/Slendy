use std::net::Ipv4Addr;
use url::Url;

pub const ENGINES: [(&str, &str); 7] = [
    ("Google", "https://www.google.com/search?q="),
    ("Bing", "https://www.bing.com/search?q="),
    ("DuckDuckGo", "https://duckduckgo.com/?q="),
    ("Brave", "https://search.brave.com/search?q="),
    ("Яндекс", "https://yandex.ru/search/?text="),
    ("Yahoo", "https://search.yahoo.com/search?p="),
    ("Ecosia", "https://www.ecosia.org/search?q="),
];

pub fn safe(s: &str) -> Option<Url> {
    let u = Url::parse(s).ok()?;
    (matches!(u.scheme(), "http" | "https")
        && u.host().is_some()
        && u.username().is_empty()
        && u.password().is_none())
    .then_some(u)
}
/// Documents that Windows hands over. Programs, scripts and folders are not among them.
pub const DOCUMENTS: [&str; 15] = [
    "htm", "html", "shtml", "xht", "xhtml", "mht", "mhtml", "svg", "pdf", "webp", "png", "jpg",
    "jpeg", "gif", "txt",
];
/// A document on a drive of this computer. Network paths would send the Windows sign-in to a server.
pub fn local(s: &str) -> Option<Url> {
    let drive = |p: &str| {
        let b = p.as_bytes();
        b.len() > 3 && b[0].is_ascii_alphabetic() && b[1] == b':' && matches!(b[2], b'\\' | b'/')
    };
    let mut u = if drive(s) {
        Url::from_file_path(s.replace('/', "\\")).ok()?
    } else if s
        .get(..8)
        .is_some_and(|p| p.eq_ignore_ascii_case("file:///"))
    {
        Url::parse(s).ok()?
    } else {
        return None;
    };
    let path = u.to_file_path().ok()?;
    let fine = u.scheme() == "file"
        && u.host().is_none()
        && drive(path.to_str()?)
        // A second colon names a hidden stream of a file.
        && path.to_str()?.matches(':').count() == 1
        && path
            .extension()
            .and_then(|e| e.to_str())
            .is_some_and(|e| DOCUMENTS.contains(&e.to_lowercase().as_str()));
    u.set_query(None);
    fine.then_some(u)
}
/// Everything a tab may show.
pub fn page(s: &str) -> Option<Url> {
    safe(s).or_else(|| local(s)).or_else(|| extension(s))
}
/// A page of an installed extension: its popup or options open in an ordinary tab.
pub fn extension(s: &str) -> Option<Url> {
    let u = Url::parse(s).ok()?;
    let id = u.host_str()?;
    (u.scheme() == "chrome-extension"
        && id.len() == 32
        && id.bytes().all(|b| (b'a'..=b'p').contains(&b)))
    .then_some(u)
}
/// A title for a page that has not told its own yet.
pub fn label(s: &str) -> String {
    local(s)
        .and_then(|u| u.to_file_path().ok())
        .and_then(|p| Some(p.file_name()?.to_str()?.to_owned()))
        .unwrap_or_else(|| host(s))
}
pub fn host(s: &str) -> String {
    safe(s)
        .and_then(|u| u.host_str().map(str::to_owned))
        .unwrap_or_default()
}
/// "example.com" and "8.8.8.8" are addresses, "3.14" and "node.js" are searches.
fn plausible(name: &str) -> bool {
    if name.parse::<Ipv4Addr>().is_ok() {
        return true;
    }
    if name.ends_with(|c: char| c.is_ascii_digit()) || name.ends_with('.') {
        return false;
    }
    addr::parse_domain_name(&name.to_lowercase())
        .is_ok_and(|d| d.has_known_suffix() && d.root().is_some())
}
pub fn resolve(input: &str, engine: &str) -> Option<String> {
    let s = input.trim();
    if s.is_empty() || s.len() > 8192 || s.chars().any(char::is_control) {
        return None;
    }
    if let Some(u) = local(s).or_else(|| extension(s)) {
        return Some(u.into());
    }
    let first = s.split(['/', '?', '#']).next()?;
    if !s.contains(char::is_whitespace) {
        let h = first.split(':').next()?;
        let single = !h.is_empty() && !h.contains('.') && first.contains(':');
        let local = h == "localhost"
            || h.ends_with(".localhost")
            || h.ends_with(".local")
            || h.ends_with(".test")
            || first.starts_with("[")
            || single
            || h.parse::<Ipv4Addr>()
                .is_ok_and(|ip| ip.is_loopback() || ip.is_private() || ip.is_link_local());
        if s.contains("://")
            || s.to_lowercase().starts_with("https:")
            || s.to_lowercase().starts_with("http:")
        {
            return safe(s).map(Into::into);
        }
        if first.contains(':')
            && !first.starts_with('[')
            && first.rsplit(':').next()?.parse::<u16>().is_err()
        {
            return None;
        }
        if local || (first.contains('.') && (s.len() > first.len() || plausible(h))) {
            let scheme = if local { "http" } else { "https" };
            return safe(&format!("{scheme}://{s}")).map(Into::into);
        }
    }
    if s.contains("://") && !s.starts_with("http") {
        return None;
    }
    if s.starts_with("http://") || s.starts_with("https://") {
        return safe(s).map(Into::into);
    }
    if let Some((prefix, _)) = s.split_once(':') {
        if !prefix.contains(' ')
            && ["data", "file", "javascript", "vbscript", "blob"]
                .contains(&prefix.to_lowercase().as_str())
        {
            return None;
        }
    }
    let q: String = url::form_urlencoded::byte_serialize(s.as_bytes()).collect();
    let target = match ENGINES.iter().find(|x| x.0 == engine) {
        Some((_, base)) => format!("{base}{q}"),
        None if engine.starts_with("https://") && engine.contains("{q}") => {
            engine.replace("{q}", &q)
        }
        _ => return None,
    };
    safe(&target).map(Into::into)
}

pub const STANDARD: &[&str] = &[
    "doubleclick.net",
    "googlesyndication.com",
    "googleadservices.com",
    "google-analytics.com",
    "adservice.google.com",
    "ads.twitter.com",
    "scorecardresearch.com",
    "hotjar.com",
    "adnxs.com",
    "taboola.com",
    "outbrain.com",
    "clarity.ms",
    "mc.yandex.ru",
];
pub const STRICT: &[&str] = &[
    "googletagmanager.com",
    "connect.facebook.net",
    "segment.io",
    "amplitude.com",
    "mixpanel.com",
    "criteo.com",
    "quantserve.com",
];
pub fn blocked(req: &str, site: &str, level: u8, extra: &[String], exceptions: &[String]) -> bool {
    if level == 0 || exceptions.iter().any(|e| e == site) {
        return false;
    }
    let name = host(req);
    let matches = |d: &str| name == d || name.strip_suffix(d).is_some_and(|p| p.ends_with('.'));
    STANDARD.iter().any(|d| matches(d))
        || (level == 2 && STRICT.iter().any(|d| matches(d)))
        || extra.iter().any(|d| matches(d))
}
#[test]
fn extension_pages_open_in_tabs() {
    let id = "beemdfgopcnmohhopmphfiehienpbdgb";
    let url = format!("chrome-extension://{id}/popup.html");
    assert_eq!(resolve(&url, "").as_deref(), Some(url.as_str()));
    assert!(page(&url).is_some());
    assert!(extension("chrome-extension://short/x.html").is_none());
    assert!(extension("chrome-extension://zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz/x").is_none());
    assert!(extension("chrome://settings").is_none());
}
