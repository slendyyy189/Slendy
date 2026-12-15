//! Where the parts of the window stand and how large they are. The owner changes it in the
//! interface editor; later a whole layout can travel as a file between people.
use serde::{Deserialize, Serialize};
/// Pages of the settings window, in the order the owner arranged them.
pub const SECTIONS: [&str; 9] = [
    "look",
    "layout",
    "browsing",
    "speed",
    "privacy",
    "keys",
    "extensions",
    "logins",
    "import",
];
#[derive(Clone, Serialize, Deserialize, PartialEq, Debug)]
#[serde(default)]
pub struct Layout {
    /// 0 above the page, 1 below it.
    pub toolbar: u8,
    /// 0 left, 1 right.
    pub sidebar: u8,
    /// Size of the whole interface, percent.
    pub scale: u16,
    /// Size of the signs, percent.
    pub icons: u16,
    /// Rounding of panels and buttons, pixels.
    pub radius: u16,
    /// Size of the tiles on the home page, pixels.
    pub tile: u16,
    pub motion: bool,
    pub clock: bool,
    pub logo: bool,
    pub search: bool,
    pub tiles: bool,
    pub order: Vec<String>,
}
impl Default for Layout {
    fn default() -> Self {
        Self {
            toolbar: 0,
            sidebar: 0,
            scale: 100,
            icons: 100,
            radius: 14,
            tile: 86,
            motion: true,
            clock: true,
            logo: true,
            search: true,
            tiles: true,
            order: SECTIONS.iter().map(|s| s.to_string()).collect(),
        }
    }
}
impl Layout {
    pub fn valid(&self) -> bool {
        self.toolbar < 2
            && self.sidebar < 2
            && (75..=150).contains(&self.scale)
            && (70..=160).contains(&self.icons)
            && self.radius <= 24
            && (60..=140).contains(&self.tile)
            && self.order.len() == SECTIONS.len()
            && SECTIONS.iter().all(|s| self.order.iter().any(|o| o == s))
    }
    /// One value of the editor. Numbers come in `n`, switches flip.
    pub fn set(&mut self, key: &str, n: u32) -> Result<(), &'static str> {
        let mut next = self.clone();
        let small = |n: u32| u16::try_from(n).map_err(|_| "Out of range");
        match key {
            "toolbar" => next.toolbar = n.min(255) as u8,
            "sidebar" => next.sidebar = n.min(255) as u8,
            "scale" => next.scale = small(n)?,
            "icons" => next.icons = small(n)?,
            "radius" => next.radius = small(n)?,
            "tile" => next.tile = small(n)?,
            "motion" => next.motion = !next.motion,
            "clock" => next.clock = !next.clock,
            "logo" => next.logo = !next.logo,
            "search" => next.search = !next.search,
            "tiles" => next.tiles = !next.tiles,
            "reset" => next = Layout::default(),
            _ => return Err("Unknown layout setting"),
        }
        if !next.valid() {
            return Err("Out of range");
        }
        *self = next;
        Ok(())
    }
    /// A new order of the settings pages, names joined by commas. Every page exactly once.
    pub fn arrange(&mut self, list: &str) -> Result<(), &'static str> {
        let mut next = self.clone();
        next.order = list.split(',').map(|s| s.trim().to_string()).collect();
        if !next.valid() {
            return Err("Unknown order");
        }
        *self = next;
        Ok(())
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn editor_values_stay_in_range() {
        let mut l = Layout::default();
        assert!(l.valid());
        l.set("toolbar", 1).unwrap();
        l.set("sidebar", 1).unwrap();
        l.set("scale", 125).unwrap();
        assert_eq!((l.toolbar, l.sidebar, l.scale), (1, 1, 125));
        assert!(l.set("toolbar", 2).is_err());
        assert!(l.set("scale", 300).is_err());
        assert!(l.set("scale", 70_000).is_err());
        assert!(l.set("radius", 25).is_err());
        assert_eq!(l.scale, 125);
        l.set("clock", 0).unwrap();
        assert!(!l.clock);
        assert!(l.set("script", 0).is_err());
        l.set("reset", 0).unwrap();
        assert_eq!(l, Layout::default());
    }
    #[test]
    fn settings_pages_can_be_arranged() {
        let mut l = Layout::default();
        l.arrange("privacy,look,layout,browsing,speed,keys,extensions,logins,import")
            .unwrap();
        assert_eq!(l.order[0], "privacy");
        assert!(l.arrange("privacy,look").is_err());
        assert!(l
            .arrange("privacy,privacy,layout,browsing,speed,keys,extensions,logins,import")
            .is_err());
        assert!(l
            .arrange("evil,look,layout,browsing,speed,keys,extensions,logins,import")
            .is_err());
        assert_eq!(l.order[0], "privacy");
    }
}
