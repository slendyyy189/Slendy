//! Browser accelerators. Use normalized, culture-independent WPF key names.
use std::collections::{BTreeMap, HashSet};
pub type Bindings = BTreeMap<String, String>;
pub const STANDARD: [(&str, &str); 55] = [
    ("interface", "Ctrl+Shift+F2"),
    ("open", "Ctrl+O"),
    ("new", "Ctrl+T"),
    ("close", "Ctrl+W"),
    ("restore", "Ctrl+Shift+T"),
    ("next", "Ctrl+Tab"),
    ("previous", "Ctrl+Shift+Tab"),
    ("address", "Ctrl+L"),
    ("find", "Ctrl+F"),
    ("bookmark", "Ctrl+D"),
    ("history", "Ctrl+H"),
    ("downloads", "Ctrl+J"),
    ("window", "Ctrl+N"),
    ("private", "Ctrl+Shift+N"),
    ("reload", "Ctrl+R"),
    ("refresh", "Ctrl+Shift+R"),
    ("fullscreen", "F11"),
    ("devtools", "F12"),
    ("back", "Alt+Left"),
    ("forward", "Alt+Right"),
    ("print", "Ctrl+P"),
    ("tabs", "Ctrl+Shift+A"),
    ("duplicate", "Ctrl+Shift+K"),
    ("mute", "Ctrl+M"),
    ("home", "Alt+Home"),
    ("settings", "Alt+P"),
    ("menu", "Alt+F"),
    ("favorites", "Ctrl+Shift+O"),
    ("bar", "Ctrl+Shift+B"),
    ("bookmarkAll", "Ctrl+Shift+D"),
    ("moveLeft", "Ctrl+Shift+PageUp"),
    ("moveRight", "Ctrl+Shift+PageDown"),
    ("resources", "Shift+Esc"),
    ("save", "Ctrl+S"),
    ("stop", "Esc"),
    ("zoomIn", "Ctrl+Plus"),
    ("zoomOut", "Ctrl+Minus"),
    ("zoomReset", "Ctrl+0"),
    ("findNext", "Ctrl+G"),
    ("findPrevious", "Ctrl+Shift+G"),
    ("closeWindow", "Ctrl+Shift+W"),
    ("privacy", "Ctrl+Shift+Delete"),
    ("sidebar", "Ctrl+Shift+S"),
    ("search", "Ctrl+K"),
    ("split", "Ctrl+Shift+E"),
    ("pip", "Ctrl+Shift+U"),
    ("tab1", "Ctrl+1"),
    ("tab2", "Ctrl+2"),
    ("tab3", "Ctrl+3"),
    ("tab4", "Ctrl+4"),
    ("tab5", "Ctrl+5"),
    ("tab6", "Ctrl+6"),
    ("tab7", "Ctrl+7"),
    ("tab8", "Ctrl+8"),
    ("tab9", "Ctrl+9"),
];
pub fn normalize(raw: &str) -> Option<String> {
    let mut ctrl = false;
    let mut shift = false;
    let mut alt = false;
    let mut key = None;
    for part in raw.split('+').map(str::trim) {
        let token = part.to_ascii_lowercase();
        match token.as_str() {
            "ctrl" if !ctrl => ctrl = true,
            "shift" if !shift => shift = true,
            "alt" if !alt => alt = true,
            _ if key.is_some() => return None,
            "esc" | "escape" => key = Some("Esc".into()),
            "pageup" | "pgup" => key = Some("PageUp".into()),
            "pagedown" | "pgdn" => key = Some("PageDown".into()),
            "home" => key = Some("Home".into()),
            "delete" | "del" => key = Some("Delete".into()),
            "plus" => key = Some("Plus".into()),
            "minus" => key = Some("Minus".into()),
            d if d.len() == 1 && d.as_bytes()[0].is_ascii_digit() => key = Some(d.into()),
            "tab" => key = Some(String::from("Tab")),
            "left" => key = Some(String::from("Left")),
            "right" => key = Some(String::from("Right")),
            k if k.len() == 1 && k.as_bytes()[0].is_ascii_alphabetic() => {
                key = Some(k.to_ascii_uppercase())
            }
            k if k
                .strip_prefix('f')
                .and_then(|n| n.parse::<u8>().ok())
                .is_some_and(|n| (1..=12).contains(&n)) =>
            {
                key = Some(k.to_ascii_uppercase())
            }
            _ => return None,
        }
    }
    let k = key?;
    if k != "Esc"
        && (ctrl && alt || !ctrl && !alt && !k.starts_with('F') || k == "F" && !ctrl && !alt)
    {
        return None;
    }
    let chord = format!(
        "{}{}{}{}",
        if ctrl { "Ctrl+" } else { "" },
        if shift { "Shift+" } else { "" },
        if alt { "Alt+" } else { "" },
        k
    );
    if matches!(
        chord.as_str(),
        "Alt+F4"
            | "Alt+Tab"
            | "Shift+Alt+Tab"
            | "Ctrl+C"
            | "Ctrl+V"
            | "Ctrl+X"
            | "Ctrl+A"
            | "Ctrl+Z"
            | "Ctrl+Y"
    ) {
        return None;
    }
    Some(chord)
}
const ALIASES: &[(&str, &str)] = &[
    ("Ctrl+F4", "close"),
    ("Ctrl+PageUp", "previous"),
    ("Ctrl+PageDown", "next"),
    ("F5", "reload"),
    ("Ctrl+F5", "refresh"),
    ("Shift+F5", "refresh"),
    ("Ctrl+Shift+I", "devtools"),
    ("F3", "findNext"),
    ("Shift+F3", "findPrevious"),
    ("Alt+D", "address"),
    ("F6", "address"),
    ("Ctrl+E", "search"),
    ("Alt+E", "menu"),
    ("Ctrl+Shift+P", "private"),
    ("Ctrl+Shift+Plus", "zoomIn"),
];
/// Chord for a native key event. Empty when the key cannot be a browser command,
/// so ordinary typing never reaches the command table.
pub fn chord(key: &str, ctrl: bool, shift: bool, alt: bool) -> String {
    let function = key
        .strip_prefix('F')
        .and_then(|n| n.parse::<u8>().ok())
        .is_some_and(|n| (1..=12).contains(&n));
    if !ctrl && !alt && !function && key != "Escape" {
        return String::new();
    }
    let name = match key {
        "OemPlus" | "Add" => "Plus",
        "OemMinus" | "Subtract" => "Minus",
        "Escape" => "Esc",
        "Prior" => "PageUp",
        "Next" => "PageDown",
        k => k
            .strip_prefix("NumPad")
            .or_else(|| k.strip_prefix('D').filter(|d| d.len() == 1))
            .filter(|d| d.len() == 1 && d.as_bytes()[0].is_ascii_digit())
            .unwrap_or(k),
    };
    format!(
        "{}{}{}{name}",
        if ctrl { "Ctrl+" } else { "" },
        if shift { "Shift+" } else { "" },
        if alt { "Alt+" } else { "" },
    )
}
#[test]
fn native_keys() {
    for (key, ctrl, shift, alt, want) in [
        ("D1", true, false, false, "Ctrl+1"),
        ("NumPad9", true, false, false, "Ctrl+9"),
        ("D", true, true, false, "Ctrl+Shift+D"),
        ("OemPlus", true, false, false, "Ctrl+Plus"),
        ("Next", true, false, false, "Ctrl+PageDown"),
        ("Escape", false, false, false, "Esc"),
        ("F5", false, false, false, "F5"),
        ("Left", false, false, true, "Alt+Left"),
        ("A", false, true, false, ""),
        ("F13", false, false, false, ""),
    ] {
        assert_eq!(chord(key, ctrl, shift, alt), want);
    }
}
pub fn lookup<'a>(map: &'a Bindings, chord: &str) -> &'a str {
    if let Some((name, _)) = map.iter().find(|(_, value)| *value == chord) {
        return name;
    }
    ALIASES
        .iter()
        .find(|(k, _)| *k == chord)
        .map(|(_, cmd)| *cmd)
        .unwrap_or("")
}
/// Keep chords assigned by the user. An empty binding denotes an unassigned new command.
pub fn upgrade(map: &mut Bindings) {
    for (name, key) in STANDARD {
        if !map.contains_key(name) {
            let free = !map.values().any(|k| k == key);
            map.insert(name.into(), if free { key.into() } else { String::new() });
        }
    }
}
pub fn defaults() -> Bindings {
    STANDARD
        .iter()
        .map(|(name, chord)| (name.to_string(), chord.to_string()))
        .collect()
}
pub fn validate(bindings: &Bindings) -> bool {
    let mut claimed = HashSet::new();
    STANDARD.iter().all(|(name, _)| {
        bindings.get(*name).is_some_and(|chord| {
            chord.is_empty() || (normalize(chord).as_ref() == Some(chord) && claimed.insert(chord))
        })
    }) && bindings.len() == STANDARD.len()
}
pub fn assign(bindings: &mut Bindings, name: &str, raw: &str) -> Result<(), &'static str> {
    let chord = normalize(raw).ok_or("Ctrl / Shift / Alt + A–Z, Tab, Left, Right, F1–F12")?;
    if !bindings.contains_key(name) {
        return Err("Unknown command");
    }
    if bindings.iter().any(|(cmd, k)| k == &chord && cmd != name) {
        return Err("Комбинация занята / Already assigned / Bereits belegt");
    }
    bindings.insert(name.to_owned(), chord);
    Ok(())
}
#[test]
fn defaults_are_unique() {
    let mut map = defaults();
    assert!(validate(&map));
    assert!(assign(&mut map, "new", "ctrl + W").is_err());
    assert_eq!(map["new"], "Ctrl+T");
    assign(&mut map, "new", " shift + CTRL + j ").unwrap();
    assert_eq!(map["new"], "Ctrl+Shift+J");
    assert!(validate(&map));
}
#[test]
fn migrate_existing_chords() {
    let mut map = defaults();
    map.remove("mute");
    map.insert("new".into(), "Ctrl+M".into());
    upgrade(&mut map);
    assert!(validate(&map));
    assert_eq!(lookup(&map, "Ctrl+M"), "new");
    assert_eq!(lookup(&map, "Ctrl+F4"), "close");
    assert_eq!(lookup(&map, "Ctrl+9"), "tab9");
    assert_eq!(lookup(&map, "Ctrl+PageDown"), "next");
}
#[test]
fn reject_reserved() {
    for key in [
        "f",
        "T",
        "Ctrl+C",
        "Alt+F4",
        "Alt+Tab",
        "Ctrl+Ctrl+T",
        "F13",
        "Ctrl+V",
        "Shift+Tab",
    ] {
        assert_eq!(normalize(key), None)
    }
}
