//! Where the parts of the window stand and how large they are. The owner changes it in the
//! interface editor; later a whole layout can travel as a file between people.
use serde::{Deserialize, Serialize};
const COMMANDS: &[&str] = &[
    "back",
    "forward",
    "reload",
    "home",
    "address",
    "bookmark",
    "downloads",
    "extensions",
    "profile",
    "menu",
    "rail",
    "start",
    "favorites",
    "history",
    "files",
    "settings",
];
const HOME: &[&str] = &["clock", "logo", "search", "tiles"];
const ADDRESS: &[&str] = &[
    "connection",
    "field",
    "zoomBadge",
    "store",
    "fillLogin",
    "go",
];
const HEADER: &[&str] = &[
    "brand", "sidebar", "tabstrip", "findtab", "minimize", "maximize", "close",
];
const MENU: &[&str] = &[
    "new",
    "window",
    "private",
    "open",
    "zoom",
    "history",
    "downloads",
    "favorites",
    "tabs",
    "extensions",
    "logins",
    "import",
    "find",
    "print",
    "save",
    "pip",
    "split",
    "devtools",
    "resources",
    "notes",
    "settings",
    "closeWindow",
    "update",
];
fn names(ids: &[&str]) -> Vec<String> {
    ids.iter().map(|s| s.to_string()).collect()
}
fn complete(order: &[String], ids: &[&str]) -> bool {
    order.len() == ids.len() && ids.iter().all(|id| order.iter().any(|v| v == id))
}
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
    pub custom: String,
    pub commands: Vec<String>,
    pub widgets: Vec<String>,
    pub alignments: [u8; 4],
    pub header: Vec<String>,
    pub address: Vec<String>,
    pub menu: Vec<String>,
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
            custom: String::new(),
            commands: names(COMMANDS),
            widgets: names(HOME),
            alignments: [1; 4],
            header: names(HEADER),
            address: names(ADDRESS),
            menu: names(MENU),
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
            && complete(&self.commands, COMMANDS)
            && self.commands.iter().position(|v| v == "address")
                < self.commands.iter().position(|v| v == "rail")
            && complete(&self.widgets, HOME)
            && complete(&self.header, HEADER)
            && complete(&self.address, ADDRESS)
            && complete(&self.menu, MENU)
            && self.alignments.iter().all(|v| *v <= 2)
            && SECTIONS.iter().all(|s| self.order.iter().any(|o| o == s))
    }
    pub fn move_item(
        &mut self,
        group: &str,
        item: &str,
        destination: usize,
    ) -> Result<(), &'static str> {
        let mut next = self.clone();
        let order = match group {
            "commands" => &mut next.commands,
            "widgets" => &mut next.widgets,
            "header" => &mut next.header,
            "address" => &mut next.address,
            "menu" => &mut next.menu,
            "sections" => &mut next.order,
            _ => return Err("Unknown group"),
        };
        let index = order.iter().position(|v| v == item).ok_or("Unknown item")?;
        if destination >= order.len() {
            return Err("Unknown slot");
        }
        let value = order.remove(index);
        order.insert(destination, value);
        if !next.valid() {
            return Err("Invalid placement");
        }
        *self = next;
        Ok(())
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
            value if value.starts_with("align:") => {
                let i = HOME
                    .iter()
                    .position(|v| *v == &value[6..])
                    .ok_or("Unknown widget")?;
                next.alignments[i] = u8::try_from(n).map_err(|_| "Out of range")?;
            }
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
/// Decode profiles without touching the live model. Reject unknown schema versions
/// before the native host reads the component map or any of its local sources.
pub fn validate_import(raw: &str) -> Result<String, String> {
    let bad = "Invalid layout".to_string();
    if raw.len() > 524288 || !raw.contains("\"custom\"") {
        return Err(bad);
    }
    let next: Layout = serde_json::from_str(raw).map_err(|_| bad.clone())?;
    if !next.valid() || next.custom.len() > 262144 {
        return Err(bad);
    }
    let custom: serde_json::Value = serde_json::from_str(&next.custom).map_err(|_| bad.clone())?;
    if custom["version"].as_u64() != Some(1)
        || !custom["parts"].as_object().is_some_and(|p| p.len() <= 100)
    {
        return Err(bad);
    }
    serde_json::to_string(&next).map_err(|_| bad)
}

#[test]
fn studio_profiles_validate_before_application() {
    let mut profile = Layout {
        custom: r#"{"version":1,"parts":{}}"#.into(),
        ..Layout::default()
    };
    let check = |v: &Layout| validate_import(&serde_json::to_string(v).unwrap()).is_ok();
    assert!(check(&profile));
    profile.custom = r#"{"version":99,"parts":{}}"#.into();
    assert!(!check(&profile));
    profile.custom = r#"{"version":1,"parts":{}}"#.into();
    profile.commands.clear();
    assert!(!check(&profile));
    assert!(validate_import("{}").is_err());
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn slots_survive_legacy_profiles_and_restart() {
        let mut layout: Layout = serde_json::from_str(r#"{"icons":125}"#).unwrap();
        assert!(layout.valid());
        layout.move_item("commands", "menu", 14).unwrap();
        layout.move_item("widgets", "logo", 0).unwrap();
        layout.set("align:logo", 2).unwrap();
        let before = layout.clone();
        assert!(layout.move_item("commands", "address", 12).is_err());
        assert!(layout.set("align:logo", 3).is_err());
        assert_eq!(before, layout);
        assert_eq!(
            layout,
            serde_json::from_str(&serde_json::to_string(&layout).unwrap()).unwrap()
        );
    }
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
