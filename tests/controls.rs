use slendy::model::State;
#[test]
fn background_without_focus_or_history() {
    let mut s = State::default();
    s.apply("new", 0, "", "", "").unwrap();
    s.apply("background", 1, "https://rust-lang.org/", "Rust", "")
        .unwrap();
    assert_eq!(s.current, 2);
    assert_eq!(s.tabs[1].title, "Rust");
    assert!(s.history.is_empty());
    assert!(s
        .apply("background", 1, "javascript:alert(1)", "", "")
        .is_err());
    s.apply("number", 2, "", "", "").unwrap();
    assert_eq!(s.current, 3);
    s.apply("shiftTab", 0, "", "", "").unwrap();
    assert_eq!(s.tabs[0].id, 3);
    s.apply("number", 9, "", "", "").unwrap();
    assert_eq!(s.current, 2);
    assert!(s.valid());
}
#[test]
fn bulk_bookmark_only_current_space() {
    let mut s = State::default();
    s.apply("new", 0, "https://a.com", "", "").unwrap();
    s.apply("duplicate", 2, "", "", "").unwrap();
    s.apply("space", 1, "", "", "").unwrap();
    s.apply("new", 0, "https://b.com", "", "").unwrap();
    s.apply("space", 0, "", "", "").unwrap();
    s.apply("bookmarkAll", 0, "folder", "", "").unwrap();
    assert_eq!(s.favorites.len(), 1);
    assert_eq!(s.favorites[0].url, "https://a.com/");
}
#[test]
fn close_neighbour_after_drag() {
    let mut s = State::default();
    for _ in 0..3 {
        s.apply("new", 0, "", "", "").unwrap()
    }
    s.apply("order", 4, "1", "", "").unwrap();
    s.apply("close", 4, "", "", "").unwrap();
    assert_eq!(s.current, 1);
}
#[test]
fn restore_returns_to_place() {
    let mut s = State::default();
    for url in ["https://a.com", "https://b.com", "https://c.com"] {
        s.apply("new", 0, url, "", "").unwrap();
    }
    s.apply("scroll", 3, "640", "", "").unwrap();
    s.apply("close", 3, "", "", "").unwrap();
    s.apply("space", 1, "", "", "").unwrap();
    s.apply("restore", 0, "", "", "").unwrap();
    assert_eq!(s.space, 0);
    assert_eq!(s.tabs[2].url, "https://b.com/");
    assert_eq!(s.tabs[2].scroll, 640);
    assert_eq!(s.current, s.tabs[2].id);
    s.apply("source", s.current, "https://d.com", "", "")
        .unwrap();
    assert_eq!(s.tabs[2].scroll, 0);
    assert!(s.valid());
}
#[test]
fn groups_stay_together_and_vanish() {
    let mut s = State::default();
    for _ in 0..4 {
        s.apply("new", 0, "", "", "").unwrap()
    }
    s.apply("group", 2, "Work", "", "").unwrap();
    s.apply("group", 5, "Work", "", "").unwrap();
    let order: Vec<_> = s.tabs.iter().map(|t| t.id).collect();
    assert_eq!(order, [1, 2, 5, 3, 4]);
    assert!(s.groups.contains_key("Work"));
    s.apply("groupFold", 0, "Work", "", "").unwrap();
    assert_ne!(s.active().group, "Work");
    for _ in 0..6 {
        s.apply("next", 0, "", "", "").unwrap();
        assert_ne!(s.active().group, "Work");
    }
    s.apply("switch", 2, "", "", "").unwrap();
    assert!(!s.groups["Work"].folded);
    assert!(s.apply("groupColor", 0, "Work", "red", "").is_err());
    s.apply("groupClose", 0, "Work", "", "").unwrap();
    assert!(s.groups.is_empty() && s.tabs.len() == 3 && s.valid());
}
#[test]
fn history_counts_periods_and_retention() {
    let mut s = State::default();
    for _ in 0..3 {
        s.apply("visit", 1, "https://a.com", "A", "").unwrap();
    }
    s.apply("visit", 1, "https://b.com", "B", "").unwrap();
    assert_eq!((s.history.len(), s.history[1].visits), (2, 3));
    s.history[1].at -= 10 * 86400;
    let hour = (slendy::model::now() - 3600).to_string();
    s.apply("period", 0, &hour, "", "").unwrap();
    assert_eq!(s.history.len(), 1);
    s.apply("retention", 7, "", "", "").unwrap();
    assert!(s.history.is_empty());
}
#[test]
fn window_bounds_are_checked() {
    let mut s = State::default();
    s.apply("bounds", 0, "10,-5,1200,800,1", "", "").unwrap();
    assert!(s.apply("bounds", 0, "10,x,1200,800,1", "", "").is_err());
    assert_eq!(s.bounds, "10,-5,1200,800,1");
    assert!(s.apply("accent", 0, "purple!", "", "").is_err());
}
