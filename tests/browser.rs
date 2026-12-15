use slendy::{model::*, navigation::*};
#[test]
fn addresses() {
    for (source, want) in [
        ("пример.рф", "https://xn--e1afmkfd.xn--p1ai/"),
        ("localhost:9000", "http://localhost:9000/"),
        ("127.0.0.1:8080", "http://127.0.0.1:8080/"),
        ("a b&c", "https://www.google.com/search?q=a+b%26c"),
        ("example.com", "https://example.com/"),
        ("bbc.co.uk/news", "https://bbc.co.uk/news"),
        ("8.8.8.8", "https://8.8.8.8/"),
        ("172.20.0.4", "http://172.20.0.4/"),
        ("router:8080", "http://router:8080/"),
        ("[::1]:3000", "http://[::1]:3000/"),
        ("3.14", "https://www.google.com/search?q=3.14"),
        ("node.js", "https://www.google.com/search?q=node.js"),
        ("Program.cs", "https://www.google.com/search?q=Program.cs"),
    ] {
        assert_eq!(resolve(source, "Google").unwrap(), want)
    }
}
#[test]
fn denied() {
    for s in [
        "javascript:alert(1)",
        "data:text/html,test",
        "file:///c:/",
        "https://name:p@example.com",
        "ftp://test.com",
    ] {
        assert!(resolve(s, "Google").is_none())
    }
}
#[test]
fn engines() {
    for (name, _) in ENGINES {
        assert!(resolve("a b", name).unwrap().contains("a+b"))
    }
    assert!(resolve("a b", "https://a.com/?q={q}").is_some())
}
#[test]
fn rules() {
    for (req, want) in [
        ("https://a.doubleclick.net/img", true),
        ("https://notdoubleclick.net/", false),
        ("https://doubleclick.net.example/", false),
    ] {
        assert_eq!(blocked(req, "site", 1, &[], &[]), want);
        assert!(!blocked(req, "site", 1, &[], &["site".into()]))
    }
}
#[test]
fn transitions() {
    let mut s = State::default();
    for (op, id) in [
        ("space", 2),
        ("duplicate", 2),
        ("pin", 2),
        ("others", 3),
        ("move", 3),
        ("close", 2),
        ("restore", 0),
        ("removeSpace", 2),
        ("next", 1),
    ] {
        s.apply(op, id, "0", "", "").unwrap();
        assert!(s.valid())
    }
}
#[test]
fn privacy() {
    let mut s = State {
        private: true,
        ..State::default()
    };
    s.apply("visit", 1, "https://a.com", "a", "").unwrap();
    s.apply("close", 1, "", "", "").unwrap();
    assert!(s.closed.is_empty() && s.history.is_empty())
}
#[test]
fn modes() {
    let mut s = State::default();
    for (i, m) in [1800, 600, 120].into_iter().enumerate() {
        s.mode = i;
        assert_eq!(s.delay(false), m);
        assert_eq!(s.delay(true), 10)
    }
}
#[test]
fn migration() {
    let s: State = serde_json::from_str(r#"{"mode":2}"#).unwrap();
    assert!(s.valid());
    assert_eq!(s.mode, 2)
}
#[test]
fn steps_outlive_the_page() {
    let mut s = State::default();
    let mut run = |op: &str, a: &str| {
        s.apply(op, 1, a, "", "").unwrap();
        let t = s.trails.get(&1).cloned().unwrap_or_default();
        (s.active().url.clone(), t.back, t.ahead)
    };
    let (one, two) = ("https://one.example/", "https://two.example/");
    run("branch", "");
    run("source", one);
    // The engine moved on to a second page and reported it.
    run("source", two);
    run(
        "trail",
        &format!(r#"{{"back":["","{one}","javascript:alert(1)"],"ahead":[]}}"#),
    );
    assert_eq!(
        run("walk", "back"),
        (one.into(), vec!["".into()], vec![two.into()])
    );
    assert_eq!(
        run("walk", "back"),
        ("".into(), vec![], vec![one.into(), two.into()])
    );
    assert_eq!(run("walk", "back").0, "", "there is nothing before home");
    assert_eq!(run("walk", "ahead").0, one);
    // Closing keeps the steps for the restored tab, a cleared journal removes them.
    s.apply("close", 1, "", "", "").unwrap();
    assert!(!s.trails.contains_key(&1));
    s.apply("restore", 0, "", "", "").unwrap();
    let id = s.current;
    assert_eq!(s.trails[&id].ahead, [two]);
    let saved = serde_json::to_string(&s).unwrap();
    assert!(serde_json::from_str::<State>(&saved).unwrap().trails[&id].ahead == [two]);
    s.apply("clear", 0, "", "", "").unwrap();
    assert!(s.trails.is_empty());
}
#[test]
fn documents_of_this_computer() {
    let open = |s: &str| resolve(s, "Google").unwrap_or_default();
    assert_eq!(
        open("C:\\My files\\Отчёт 1.HTML"),
        "file:///C:/My%20files/%D0%9E%D1%82%D1%87%D1%91%D1%82%201.HTML"
    );
    assert_eq!(open("file:///C:/a.pdf#page=2"), "file:///C:/a.pdf#page=2");
    for s in [
        "\\\\server\\share\\a.html",
        "file://server/share/a.html",
        "file:////server/share/a.html",
        "C:\\tools\\run.exe",
        "C:\\a.html:hidden.html",
        "file:///C:/run.bat",
        "file:///C:/folder/",
    ] {
        assert!(!open(s).starts_with("file:"), "{s}");
    }
    let mut s = State::default();
    s.apply("new", 0, "C:\\a b.pdf", "", "").unwrap();
    assert!(s.valid());
    let id = s.current;
    s.apply("source", id, "file:///C:/a%20b.pdf", "", "")
        .unwrap();
    assert_eq!(s.active().title, "a b.pdf");
    s.apply("visit", id, "file:///C:/a%20b.pdf", "a", "")
        .unwrap();
    assert!(s.history.is_empty(), "files stay out of the journal");
    assert!(s
        .apply("background", id, "file:///C:/a.pdf", "", "")
        .is_err());
}
#[test]
fn settings_take_addresses_and_not_words() {
    let mut s = State::default();
    s.apply("homepage", 0, "example.com", "", "").unwrap();
    assert_eq!(s.preferences.homepage, "https://example.com/");
    // A plain word used to become a search, and its block rule stopped the search engine itself.
    for op in ["homepage", "rule", "except"] {
        assert!(s.apply(op, 0, "advert", "", "").is_err(), "{op}");
    }
    assert!(s.apply("tile", 99, "Name", "some words", "").is_err());
    s.apply("rule", 0, "ads.example.com", "", "").unwrap();
    assert_eq!(s.rules, ["ads.example.com"]);
    assert!(s
        .apply("engine", 0, "http://example.com/?q={q}", "", "")
        .is_err());
}
#[test]
fn blocker_lists_switched_on_once() {
    let mut s: State =
        serde_json::from_str(r#"{"protection":1,"preferences":{"lists":false}}"#).unwrap();
    s.upgrade();
    assert!(s.preferences.lists);
    s.preferences.lists = false;
    s.upgrade();
    assert!(!s.preferences.lists, "a later choice is kept");
    let mut off: State =
        serde_json::from_str(r#"{"protection":0,"preferences":{"lists":false}}"#).unwrap();
    off.upgrade();
    assert!(!off.preferences.lists);
    assert!(State::default().preferences.lists);
}
#[test]
fn sidebar_becomes_adaptive_once() {
    let mut s: State = serde_json::from_str(r#"{"side":0}"#).unwrap();
    s.upgrade();
    assert_eq!(s.side, 3);
    s.apply("sidemode", 0, "", "", "").unwrap();
    s.upgrade();
    assert_eq!(s.side, 0, "a later choice is kept");
    let mut v: State = serde_json::from_str(r#"{"side":0,"vertical":true}"#).unwrap();
    v.upgrade();
    assert_eq!(v.side, 0, "vertical tabs live in the full sidebar");
    s.apply("side", 0, "", "", "").unwrap();
    assert_eq!(s.side, 1);
    let _ = s.apply("sidemode", 4, "", "", "");
    assert_eq!(s.side, 1);
}
#[test]
fn studio_paints_and_applies_themes() {
    let mut s = State::default();
    s.apply("paint", 0, "header", "#112233", "").unwrap();
    assert_eq!(s.palette["header"], "#112233");
    assert!(s.apply("paint", 0, "header", "url(x)", "").is_err());
    assert!(s.apply("paint", 0, "script", "#112233", "").is_err());
    s.apply("paint", 0, "header", "", "").unwrap();
    assert!(s.palette.is_empty());
    s.apply("studio", 0, "Arctic", "", "").unwrap();
    assert_eq!(s.theme, 1);
    assert!(s.palette.contains_key("background"));
    s.apply(
        "studio",
        0,
        r##"{"theme":0,"accent":"#ABCDEF","palette":{"text":"#FFFFFF"}}"##,
        "",
        "",
    )
    .unwrap();
    assert_eq!(
        (s.theme, s.accent.as_str(), s.palette.len()),
        (0, "#ABCDEF", 1)
    );
    assert!(s.valid());
}
#[test]
fn choosing_a_wallpaper_turns_the_saving_switch_off() {
    let mut s = State::default();
    s.apply("pref", 0, "minimal", "", "").unwrap();
    assert!(s.preferences.minimal);
    s.apply("wall", 0, "off", "", "").unwrap();
    assert!(s.preferences.minimal);
    s.apply("wall", 0, "night", "", "").unwrap();
    assert!(!s.preferences.minimal);
}

#[test]
fn the_window_layout_is_changed_through_the_model() {
    let mut s = State::default();
    s.apply("layout", 1, "toolbar", "", "").unwrap();
    s.apply("layout", 1, "sidebar", "", "").unwrap();
    s.apply("layout", 120, "scale", "", "").unwrap();
    assert_eq!(
        (s.layout.toolbar, s.layout.sidebar, s.layout.scale),
        (1, 1, 120)
    );
    assert!(s.apply("layout", 400, "scale", "", "").is_err());
    let tabs: Vec<u32> = s.tabs.iter().map(|t| t.id).collect();
    s.apply(
        "sections",
        0,
        "privacy,look,layout,browsing,speed,keys,extensions,logins,import",
        "",
        "",
    )
    .unwrap();
    assert_eq!(s.layout.order[0], "privacy");
    assert_eq!(s.tabs.iter().map(|t| t.id).collect::<Vec<_>>(), tabs);
    assert!(s.apply("sections", 0, "privacy,privacy", "", "").is_err());
    s.apply("layout", 0, "reset", "", "").unwrap();
    assert_eq!(s.layout.toolbar, 0);
}
