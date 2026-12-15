//! Slendy Studio: colors of the interface. A palette overrides single elements of the light or dark
//! look, a theme is a ready palette. Themes travel as plain JSON that is checked field by field,
//! nothing in it is ever run.
use serde::{Deserialize, Serialize};
use std::collections::BTreeMap;
/// Elements the host can paint, in the order of the settings page.
pub const ELEMENTS: [&str; 10] = [
    "background",
    "header",
    "sidebar",
    "surface",
    "address",
    "tab",
    "text",
    "muted",
    "border",
    "selection",
];
pub fn hex(s: &str) -> bool {
    s.len() == 7 && s.starts_with('#') && s.bytes().skip(1).all(|b| b.is_ascii_hexdigit())
}
pub type Palette = BTreeMap<String, String>;
pub fn valid(p: &Palette) -> bool {
    p.iter()
        .all(|(k, v)| ELEMENTS.contains(&k.as_str()) && hex(v))
}
#[derive(Serialize, Deserialize, Default, Debug, PartialEq)]
#[serde(default)]
pub struct Theme {
    pub name: String,
    /// 0 dark, 1 light, 2 like Windows.
    pub theme: usize,
    pub accent: String,
    pub palette: Palette,
}
fn theme(name: &str, look: usize, accent: &str, colors: &[(&str, &str)]) -> Theme {
    Theme {
        name: name.into(),
        theme: look,
        accent: accent.into(),
        palette: colors
            .iter()
            .map(|(k, v)| (k.to_string(), v.to_string()))
            .collect(),
    }
}
pub fn builtin() -> Vec<Theme> {
    vec![
        theme("Slendy Original", 0, "#9278E8", &[]),
        theme(
            "Pure Black",
            0,
            "#B9A6FF",
            &[
                ("background", "#000000"),
                ("header", "#000000"),
                ("sidebar", "#0A0A0C"),
                ("surface", "#111114"),
                ("address", "#0E0E11"),
            ],
        ),
        theme(
            "Graphite",
            0,
            "#8EA4B8",
            &[
                ("background", "#1E2024"),
                ("header", "#17181B"),
                ("sidebar", "#25282D"),
                ("surface", "#2A2D33"),
                ("address", "#24272C"),
            ],
        ),
        theme(
            "Midnight",
            0,
            "#5B8CFF",
            &[
                ("background", "#0D1224"),
                ("header", "#090D1A"),
                ("sidebar", "#121A33"),
                ("surface", "#172040"),
                ("address", "#111934"),
            ],
        ),
        theme(
            "Arctic",
            1,
            "#2F80ED",
            &[
                ("background", "#EEF4FA"),
                ("header", "#E2ECF6"),
                ("sidebar", "#E8F0F8"),
                ("surface", "#FFFFFF"),
                ("text", "#14202E"),
            ],
        ),
        theme(
            "Neon Lime",
            0,
            "#B6F23A",
            &[
                ("background", "#0F120B"),
                ("header", "#0A0C07"),
                ("sidebar", "#151A0E"),
                ("surface", "#1A2011"),
                ("selection", "#B6F23A"),
            ],
        ),
        theme(
            "Crimson",
            0,
            "#FF4D5E",
            &[
                ("background", "#17090C"),
                ("header", "#100608"),
                ("sidebar", "#1F0C10"),
                ("surface", "#261015"),
            ],
        ),
        theme(
            "Ocean",
            0,
            "#2EC4B6",
            &[
                ("background", "#071A21"),
                ("header", "#05131A"),
                ("sidebar", "#0A2430"),
                ("surface", "#0D2B38"),
            ],
        ),
        theme("Light", 1, "#6E56CF", &[]),
        theme("System", 2, "#9278E8", &[]),
    ]
}
fn channel(c: u8) -> f64 {
    let c = f64::from(c) / 255.0;
    if c <= 0.03928 {
        c / 12.92
    } else {
        ((c + 0.055) / 1.055).powf(2.4)
    }
}
fn luminance(s: &str) -> Option<f64> {
    if !hex(s) {
        return None;
    }
    let v = |i: usize| u8::from_str_radix(&s[i..i + 2], 16).ok();
    Some(0.2126 * channel(v(1)?) + 0.7152 * channel(v(3)?) + 0.0722 * channel(v(5)?))
}
/// WCAG contrast ratio, 1 to 21. Text needs at least 4.5.
pub fn contrast(a: &str, b: &str) -> f64 {
    match (luminance(a), luminance(b)) {
        (Some(x), Some(y)) => (x.max(y) + 0.05) / (x.min(y) + 0.05),
        _ => 0.0,
    }
}
/// A theme file: at most 64 KB, a known look, valid colors and known elements only.
pub fn read(text: &str) -> Result<Theme, String> {
    if text.len() > 65_536 {
        return Err("the theme file is too large".into());
    }
    let t: Theme = serde_json::from_str(text).map_err(|e| format!("theme: {e}"))?;
    if t.theme > 2 || !hex(&t.accent) || !valid(&t.palette) {
        return Err("the theme has unknown values".into());
    }
    Ok(t)
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn themes_are_valid_and_readable() {
        let all = builtin();
        assert_eq!(all.len(), 10);
        for t in &all {
            assert!(hex(&t.accent) && valid(&t.palette), "{}", t.name);
            let text = serde_json::to_string(t).unwrap();
            assert_eq!(&read(&text).unwrap(), t);
            // Text on the background of every dark theme stays readable.
            if let Some(bg) = t.palette.get("background") {
                let fg = t.palette.get("text").map_or(
                    if t.theme == 1 { "#202136" } else { "#F4F4F8" },
                    String::as_str,
                );
                assert!(contrast(fg, bg) >= 4.5, "{}", t.name);
            }
        }
    }
    #[test]
    fn contrast_and_bad_files() {
        assert!((contrast("#000000", "#FFFFFF") - 21.0).abs() < 0.01);
        assert!((contrast("#777777", "#777777") - 1.0).abs() < 0.01);
        assert_eq!(contrast("red", "#FFFFFF"), 0.0);
        assert!(
            read(r##"{"theme":0,"accent":"#123456","palette":{"script":"#000000"}}"##).is_err()
        );
        assert!(read(r##"{"theme":5,"accent":"#123456"}"##).is_err());
        assert!(read(r##"{"theme":0,"accent":"javascript:x"}"##).is_err());
        assert!(read(&"x".repeat(70_000)).is_err());
        assert!(read(r##"{"theme":1,"accent":"#123456","palette":{"text":"#101010"}}"##).is_ok());
    }
}
