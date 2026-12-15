//! Address suggestions. Open tabs, bookmarks and history are searched on this computer. Popular
//! searches come from the chosen search engine, `request` decides what may be sent to it.
use crate::model::{Link, State};
use crate::navigation::{resolve, ENGINES};
use serde::Serialize;
#[derive(Serialize, Debug, PartialEq)]
pub struct Hit {
    pub kind: &'static str,
    pub id: u32,
    pub title: String,
    pub url: String,
}
#[derive(Serialize, Debug)]
pub struct Answer {
    /// Completion for the address field, only for an unambiguous host prefix.
    pub fill: String,
    pub hits: Vec<Hit>,
}
fn bare(url: &str) -> &str {
    let s = url.split_once("://").map_or(url, |x| x.1);
    s.strip_prefix("www.").unwrap_or(s)
}
/// Zero means no match. Every word of the query has to be present.
fn score(words: &[&str], title: &str, url: &str) -> u32 {
    let (title, url) = (title.to_lowercase(), url.to_lowercase());
    let address = bare(&url);
    let mut total = 0;
    for w in words {
        total += if address.starts_with(w) {
            100
        } else if title.starts_with(w) || title.contains(&format!(" {w}")) {
            60
        } else if address
            .split(['/', '.', '-', '?'])
            .any(|p| p.starts_with(w))
        {
            45
        } else if title.contains(w) || address.contains(w) {
            20
        } else {
            return 0;
        };
    }
    total / words.len().max(1) as u32
}
pub fn rank(s: &State, history: &[Link], query: &str) -> Answer {
    let q = query.trim().to_lowercase();
    let words: Vec<_> = q.split_whitespace().collect();
    let mut found: Vec<(u32, Hit)> = Vec::new();
    if words.is_empty() {
        return Answer {
            fill: String::new(),
            hits: vec![],
        };
    }
    for t in &s.tabs {
        if t.id == s.current || t.url.is_empty() {
            continue;
        }
        let n = score(&words, &t.title, &t.url);
        if n > 0 {
            found.push((
                n + 12,
                Hit {
                    kind: "tab",
                    id: t.id,
                    title: t.title.clone(),
                    url: t.url.clone(),
                },
            ));
        }
    }
    let mut add = |l: &Link, kind: &'static str, bonus: u32| {
        let n = score(&words, &l.title, &l.url);
        if n > 0 {
            let n = n + bonus + l.visits.min(20) * 2;
            if let Some(old) = found.iter_mut().find(|(_, h)| h.url == l.url) {
                old.0 = old.0.max(n);
                return;
            }
            found.push((
                n,
                Hit {
                    kind,
                    id: 0,
                    title: l.title.clone(),
                    url: l.url.clone(),
                },
            ));
        }
    };
    s.favorites.iter().for_each(|l| add(l, "star", 15));
    history.iter().enumerate().for_each(|(i, l)| {
        add(l, "history", 15u32.saturating_sub(i as u32 / 20));
    });
    found.sort_by(|a, b| b.0.cmp(&a.0).then(a.1.url.len().cmp(&b.1.url.len())));
    found.truncate(7);
    let fill = if words.len() == 1 && !q.contains(['/', ':']) {
        found
            .iter()
            .filter_map(|(_, h)| bare(&h.url).split('/').next())
            .find(|h| h.starts_with(&q) && h.len() > q.len())
            .unwrap_or_default()
            .to_owned()
    } else {
        String::new()
    };
    Answer {
        fill,
        hits: found.into_iter().map(|x| x.1).collect(),
    }
}
/// Services of the engines themselves. Typed words never go to another company than the search would.
const SERVICES: [(&str, &str); 6] = [
    (
        "Google",
        "https://suggestqueries.google.com/complete/search?client=firefox&ie=utf-8&oe=utf-8&hl={l}&q=",
    ),
    ("Bing", "https://api.bing.com/osjson.aspx?query="),
    ("DuckDuckGo", "https://duckduckgo.com/ac/?type=list&q="),
    ("Brave", "https://search.brave.com/api/suggest?q="),
    ("Яндекс", "https://suggest.yandex.ru/suggest-ff.cgi?part="),
    (
        "Yahoo",
        "https://ff.search.yahoo.com/gossip?output=fxjson&command=",
    ),
];
/// Where to ask for popular searches, or None when the text has to stay here: addresses, mail
/// addresses, long numbers, pasted text and everything in a private window.
pub fn request(s: &State, query: &str, lang: &str) -> Option<String> {
    let q = query.trim();
    let size = q.chars().count();
    let word = !q.contains(char::is_whitespace);
    let digits = q.chars().filter(char::is_ascii_digit).count();
    if s.private
        || !s.preferences.suggestions
        || !s.preferences.online
        || !(2..=80).contains(&size)
        || q.contains(['@', '\\'])
        || q.contains("://")
        || digits > 7
        || word && (q.contains(['/', ':', '=', '?', '#']) || size > 40)
    {
        return None;
    }
    let base = ENGINES.iter().find(|e| e.0 == s.engine)?.1;
    if !resolve(q, &s.engine)?.starts_with(base) {
        return None;
    }
    let service = SERVICES.iter().find(|e| e.0 == s.engine)?.1;
    let lang = if matches!(lang, "en" | "de") {
        lang
    } else {
        "ru"
    };
    let text: String = url::form_urlencoded::byte_serialize(q.as_bytes()).collect();
    Some(format!("{}{text}", service.replace("{l}", lang)))
}
/// The common answer of these services: `["typed",["first","second"],…]`.
pub fn popular(answer: &str, query: &str) -> Vec<String> {
    let q = query.trim().to_lowercase();
    let mut seen = std::collections::HashSet::from([q]);
    let Ok(serde_json::Value::Array(all)) = serde_json::from_str(answer) else {
        return vec![];
    };
    let list = all.get(1).and_then(|v| v.as_array());
    list.into_iter()
        .flatten()
        .filter_map(|v| v.as_str())
        .map(str::trim)
        .filter(|t| !t.is_empty() && t.chars().count() <= 120 && !t.chars().any(char::is_control))
        .filter(|t| seen.insert(t.to_lowercase()))
        .take(8)
        .map(str::to_owned)
        .collect()
}
#[derive(Serialize)]
pub struct Page<'a> {
    pub total: usize,
    pub items: Vec<&'a Link>,
}
/// The history panel asks for the rows it shows, not for the whole journal.
pub fn journal<'a>(s: &'a State, query: &str, offset: usize, limit: usize) -> Page<'a> {
    let q = query.to_lowercase();
    let words: Vec<_> = q.split_whitespace().collect();
    let all: Vec<_> = s
        .history
        .iter()
        .filter(|l| {
            words.is_empty() || {
                let text = format!("{} {}", l.title, l.url).to_lowercase();
                words.iter().all(|w| text.contains(w))
            }
        })
        .collect();
    Page {
        total: all.len(),
        items: all.into_iter().skip(offset).take(limit.min(500)).collect(),
    }
}
#[test]
fn ranking_prefers_hosts_and_habits() {
    let mut s = State::default();
    for (url, title, visits) in [
        ("https://example.org/rust", "Notes on rust", 1),
        ("https://www.rust-lang.org/", "Rust", 9),
        ("https://rustic.example/", "Other", 1),
    ] {
        s.history.push(Link {
            url: url.into(),
            title: title.into(),
            visits,
            ..Link::default()
        });
    }
    let a = rank(&s, &s.history, "rus");
    assert_eq!(a.hits[0].url, "https://www.rust-lang.org/");
    assert_eq!(a.hits.len(), 3);
    assert_eq!(a.fill, "rust-lang.org");
    assert_eq!(rank(&s, &s.history, "notes rust").hits.len(), 1);
    assert!(rank(&s, &s.history, "notes absent").hits.is_empty());
    assert!(rank(&s, &s.history, "  ").hits.is_empty());
    let page = journal(&s, "rust", 1, 1);
    assert_eq!((page.total, page.items.len()), (3, 1));
}
#[test]
fn only_searches_leave_the_computer() {
    let mut s = State::default();
    let ask = |s: &State, q: &str| request(s, q, "ru");
    assert!(ask(&s, "как заработать").unwrap().ends_with(
        "hl=ru&q=%D0%BA%D0%B0%D0%BA+%D0%B7%D0%B0%D1%80%D0%B0%D0%B1%D0%BE%D1%82%D0%B0%D1%82%D1%8C"
    ));
    for q in [
        "a",
        "example.com",
        "https://example.com/x y",
        "router:8080",
        "name@example.com",
        "4111 1111 1111 1111",
        "C:\\Users\\a.html",
        "/reset?token=abc",
        "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGH",
    ] {
        assert_eq!(ask(&s, q), None, "{q}");
    }
    for (name, _) in SERVICES {
        s.engine = name.into();
        assert!(ask(&s, "two words").unwrap().ends_with("=two+words"));
    }
    for name in ["Ecosia", "https://a.com/?q={q}"] {
        s.engine = name.into();
        assert_eq!(ask(&s, "two words"), None);
    }
    s.engine = "Google".into();
    s.preferences.online = false;
    assert_eq!(ask(&s, "two words"), None);
    s.preferences.online = true;
    s.private = true;
    assert_eq!(ask(&s, "two words"), None);
}
#[test]
fn foreign_answers_are_read_with_care() {
    let text = r#"["cat",["Cat","cats","cats",7,"bad\u0007bell",""," cat food "],[],{"x":1}]"#;
    assert_eq!(popular(text, "cat"), ["cats", "cat food"]);
    for text in [
        "",
        "<html>",
        "[]",
        r#"["cat"]"#,
        r#"{"a":1}"#,
        r#"["cat","cats"]"#,
    ] {
        assert!(popular(text, "cat").is_empty());
    }
}
