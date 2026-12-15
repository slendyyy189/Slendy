use crate::navigation::safe;
use serde::{Deserialize, Serialize};
use std::collections::BTreeMap;
#[derive(Clone, Serialize, Deserialize)]
#[serde(default)]
pub struct Preferences {
    pub lazy: bool,
    pub adjacent: bool,
    pub foreground: bool,
    pub wheel: bool,
    pub bar: bool,
    /// Since 0.4.0 the bookmarks bar is shown. Set once, later the choice belongs to the user.
    pub bar_known: bool,
    pub home_button: bool,
    pub homepage: String,
    pub suggestions: bool,
    /// Typed words go to the chosen search engine while the user types.
    pub online: bool,
    pub autofill: bool,
    pub swipes: bool,
    pub gestures: bool,
    pub ask_download: bool,
    pub keep_last: bool,
    pub minimal: bool,
    /// Unload tabs after a long sleep when the page has no edited forms, sound or permissions.
    pub unload: bool,
    /// Draw the window itself through the GPU. Web pages always use the engine's own GPU process.
    pub gpu_window: bool,
    pub extensions: bool,
    pub fresh: bool,
    pub lists: bool,
    /// Open http:// links over HTTPS when the site has it, the engine falls back to http otherwise.
    pub https_first: bool,
    pub downloads: String,
    pub scales: BTreeMap<String, u16>,
}
impl Default for Preferences {
    fn default() -> Self {
        Self {
            lazy: true,
            adjacent: true,
            foreground: false,
            wheel: true,
            bar: false,
            bar_known: false,
            home_button: false,
            homepage: String::new(),
            suggestions: true,
            online: true,
            autofill: false,
            swipes: true,
            gestures: false,
            ask_download: false,
            keep_last: false,
            minimal: false,
            unload: true,
            gpu_window: false,
            extensions: false,
            fresh: false,
            lists: true,
            https_first: true,
            downloads: String::new(),
            scales: BTreeMap::new(),
        }
    }
}
impl Preferences {
    pub fn toggle(&mut self, flag: &str) -> Result<(), &'static str> {
        let v = match flag {
            "lazy" => &mut self.lazy,
            "adjacent" => &mut self.adjacent,
            "foreground" => &mut self.foreground,
            "wheel" => &mut self.wheel,
            "bar" => &mut self.bar,
            "home_button" => &mut self.home_button,
            "suggestions" => &mut self.suggestions,
            "online" => &mut self.online,
            "autofill" => &mut self.autofill,
            "swipes" => &mut self.swipes,
            "gestures" => &mut self.gestures,
            "ask_download" => &mut self.ask_download,
            "keep_last" => &mut self.keep_last,
            "minimal" => &mut self.minimal,
            "unload" => &mut self.unload,
            "gpu_window" => &mut self.gpu_window,
            "extensions" => &mut self.extensions,
            "fresh" => &mut self.fresh,
            "lists" => &mut self.lists,
            "https_first" => &mut self.https_first,
            _ => return Err("Unknown setting"),
        };
        *v = !*v;
        Ok(())
    }
    pub fn scale(&self, url: &str) -> u16 {
        safe(url)
            .and_then(|u| self.scales.get(&u.origin().ascii_serialization()).copied())
            .unwrap_or(100)
            .clamp(25, 500)
    }
    pub fn zoom(&mut self, url: &str, direction: &str) -> Result<(), &'static str> {
        const STEPS: [u16; 17] = [
            25, 33, 50, 67, 75, 80, 90, 100, 110, 125, 150, 175, 200, 250, 300, 400, 500,
        ];
        let Some(u) = safe(url) else { return Ok(()) };
        let origin = u.origin().ascii_serialization();
        let old = self.scale(url);
        let new = match direction {
            "zoomIn" => STEPS.into_iter().find(|n| *n > old).unwrap_or(500),
            "zoomOut" => STEPS.into_iter().rev().find(|n| *n < old).unwrap_or(25),
            "zoomReset" => 100,
            _ => return Err("Invalid zoom"),
        };
        if new == 100 {
            self.scales.remove(&origin);
        } else {
            self.scales.insert(origin, new);
        }
        Ok(())
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn scales_are_per_origin() {
        let mut p = Preferences::default();
        for _ in 0..30 {
            p.zoom("https://example.com/a", "zoomIn").unwrap()
        }
        assert_eq!(p.scale("https://example.com/b"), 500);
        assert_eq!(p.scale("http://example.com/"), 100);
        p.zoom("https://example.com/", "zoomReset").unwrap();
        assert!(p.scales.is_empty());
    }
    #[test]
    fn old_sessions_gain_defaults() {
        let s: crate::model::State = serde_json::from_str("{}").unwrap();
        assert!(s.preferences.lazy);
        assert!(!s.preferences.foreground);
    }
}
