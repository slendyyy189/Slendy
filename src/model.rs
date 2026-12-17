use crate::navigation::*;
use serde::{Deserialize, Serialize};
use std::collections::{BTreeMap, VecDeque};
#[derive(Clone, Default, Serialize, Deserialize, Debug)]
#[serde(default)]
pub struct Tab {
    pub id: u32,
    pub space: usize,
    pub url: String,
    pub title: String,
    pub pin: bool,
    pub keep: bool,
    pub discard: bool,
    pub mute: bool,
    pub group: String,
    /// Vertical page offset, restored after the tab is unloaded or the browser restarts.
    #[serde(skip_serializing_if = "zero")]
    pub scroll: u32,
    /// Steps of a closed tab, kept with it until it is restored.
    #[serde(skip)]
    pub trail: Trail,
    /// Former position, only meaningful while the tab is in the closed list.
    #[serde(skip)]
    pub slot: usize,
}
/// Pages before and after the current one. The engine forgets them when a page is unloaded or the
/// browser closes. An empty address is the home page.
#[derive(Clone, Default, Serialize, Deserialize, Debug, PartialEq)]
#[serde(default)]
pub struct Trail {
    pub back: Vec<String>,
    pub ahead: Vec<String>,
}
impl Trail {
    const LIMIT: usize = 25;
    fn trim(mut self) -> Self {
        let fine = |u: &String| u.is_empty() || (u.len() <= 4096 && page(u).is_some());
        self.back.retain(fine);
        self.ahead.retain(fine);
        let extra = self.back.len().saturating_sub(Self::LIMIT);
        self.back.drain(..extra);
        self.ahead.truncate(Self::LIMIT);
        self
    }
}
fn zero(n: &u32) -> bool {
    *n == 0
}
fn old(n: &u64) -> bool {
    *n == 0
}
#[derive(Clone, Default, Serialize, Deserialize, Debug, PartialEq)]
#[serde(default)]
pub struct Group {
    pub color: String,
    pub folded: bool,
}
const PALETTE: [&str; 7] = [
    "#9278E8", "#5388EE", "#32ADC5", "#49BD7D", "#E79955", "#E04B53", "#DF4D9C",
];
pub fn now() -> u64 {
    std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .map_or(0, |d| d.as_secs())
}
#[derive(Clone, Default, Serialize, Deserialize)]
#[serde(default)]
pub struct Link {
    pub url: String,
    pub title: String,
    pub stamp: String,
    /// Last visit, seconds since 1970. Zero for bookmarks and records of older versions.
    #[serde(skip_serializing_if = "old")]
    pub at: u64,
    #[serde(skip_serializing_if = "zero")]
    pub visits: u32,
}
/// What the window needs. Large collections travel only when a command could change them.
#[derive(Serialize)]
pub struct View<'a> {
    #[serde(skip_serializing_if = "Option::is_none")]
    preferences: Option<&'a crate::preferences::Preferences>,
    #[serde(skip_serializing_if = "Option::is_none")]
    keys: Option<&'a crate::shortcuts::Bindings>,
    #[serde(skip_serializing_if = "Option::is_none")]
    completed: Option<&'a [crate::downloads::Completed]>,
    #[serde(skip_serializing_if = "Option::is_none")]
    favorites: Option<&'a [Link]>,
    #[serde(skip_serializing_if = "Option::is_none")]
    tiles: Option<&'a [Link]>,
    #[serde(skip_serializing_if = "Option::is_none")]
    rules: Option<&'a [String]>,
    #[serde(skip_serializing_if = "Option::is_none")]
    exceptions: Option<&'a [String]>,
    awake: Option<&'a [String]>,
    #[serde(skip_serializing_if = "Option::is_none")]
    palette: Option<&'a crate::studio::Palette>,
    #[serde(skip_serializing_if = "Option::is_none")]
    layout: Option<&'a crate::layout::Layout>,
    #[serde(skip_serializing_if = "Option::is_none")]
    notes: Option<&'a str>,
    next: u32,
    current: u32,
    space: usize,
    spaces: &'a [String],
    tabs: &'a [Tab],
    groups: &'a BTreeMap<String, Group>,
    engine: &'a str,
    mode: usize,
    gaming: bool,
    vertical: bool,
    side: usize,
    theme: usize,
    density: usize,
    accent: &'a str,
    wallpaper: &'a str,
    opacity: u32,
    blur: u32,
    brightness: u32,
    protection: u8,
    timers: &'a [u32; 3],
    games: &'a str,
    lang: &'a str,
    nohistory: bool,
    budget: u32,
    bounds: &'a str,
    retention: u32,
    closed: usize,
}
/// Commands that only touch tabs and scalars. Anything else refreshes every section.
pub fn light(op: &str) -> bool {
    matches!(
        op,
        "visit"
            | "source"
            | "scroll"
            | "trail"
            | "branch"
            | "walk"
            | "switch"
            | "new"
            | "next"
            | "number"
            | "close"
            | "others"
            | "right"
            | "restore"
            | "duplicate"
            | "background"
            | "foreground"
            | "popup"
            | "home"
            | "download"
            | "shiftTab"
            | "order"
            | "pin"
            | "mute"
            | "keep"
            | "discard"
            | "group"
            | "groupColor"
            | "groupFold"
            | "groupClose"
            | "space"
            | "move"
            | "bounds"
            | "side"
            | "sidemode"
    )
}
#[derive(Clone, Serialize, Deserialize)]
#[serde(default)]
pub struct State {
    pub preferences: crate::preferences::Preferences,
    pub version: u32,
    pub next: u32,
    pub current: u32,
    pub space: usize,
    pub spaces: Vec<String>,
    pub tabs: Vec<Tab>,
    pub favorites: Vec<Link>,
    pub history: Vec<Link>,
    pub tiles: Vec<Link>,
    pub engine: String,
    pub mode: usize,
    pub gaming: bool,
    pub vertical: bool,
    pub side: usize,
    pub theme: usize,
    pub density: usize,
    pub accent: String,
    pub wallpaper: String,
    pub opacity: u32,
    pub blur: u32,
    pub brightness: u32,
    pub protection: u8,
    pub rules: Vec<String>,
    pub exceptions: Vec<String>,
    pub timers: [u32; 3],
    /// One-time changes of 0.6.0 already applied: 1 filter subscriptions on, 2 adaptive sidebar.
    /// Older profiles read 0.
    #[serde(default)]
    pub upgraded: u32,
    /// Sites whose tabs never sleep and are never unloaded, by host.
    #[serde(default)]
    pub awake: Vec<String>,
    /// Slendy Studio: colors of single interface elements over the light or dark look.
    #[serde(default)]
    pub palette: crate::studio::Palette,
    /// Places and sizes of the parts of the window.
    #[serde(default)]
    pub layout: crate::layout::Layout,
    pub games: String,
    pub lang: String,
    pub notes: String,
    pub keys: crate::shortcuts::Bindings,
    pub nohistory: bool,
    pub budget: u32,
    pub completed: Vec<crate::downloads::Completed>,
    pub groups: BTreeMap<String, Group>,
    /// Window placement: x,y,width,height,maximized. Empty until the first close.
    pub bounds: String,
    /// Days to keep history, zero keeps it until the record limit.
    pub retention: u32,
    /// Steps of every tab, by its number. Not a part of the window snapshot.
    pub trails: BTreeMap<u32, Trail>,
    #[serde(skip)]
    pub closed: VecDeque<Tab>,
    #[serde(skip)]
    pub private: bool,
}
fn color(s: &str) -> bool {
    s.len() == 7 && s.starts_with('#') && s.bytes().skip(1).all(|b| b.is_ascii_hexdigit())
}
impl Default for State {
    fn default() -> Self {
        let tiles = [
            ("Google", "google.com"),
            ("YouTube", "youtube.com"),
            ("Twitch", "twitch.tv"),
            ("Discord", "discord.com"),
            ("GitHub", "github.com"),
            ("ChatGPT", "chatgpt.com"),
            ("Steam", "store.steampowered.com"),
        ]
        .into_iter()
        .map(|(name, site)| Link {
            title: name.into(),
            url: format!("https://{site}/"),
            ..Link::default()
        })
        .collect();
        Self {
            version: 1,
            preferences: Default::default(),
            next: 2,
            current: 1,
            space: 0,
            spaces: ["Основное", "Работа", "Игры", "Учёба"]
                .map(String::from)
                .to_vec(),
            tabs: vec![Tab {
                id: 1,
                ..Tab::default()
            }],
            tiles,
            engine: "Google".into(),
            mode: 1,
            gaming: false,
            vertical: false,
            side: 1,
            theme: 0,
            density: 1,
            accent: "#D69875".into(),
            wallpaper: "basalt.jpg".into(),
            opacity: 80,
            blur: 0,
            brightness: 85,
            protection: 1,
            rules: vec![],
            exceptions: vec![],
            timers: [30, 10, 2],
            upgraded: 2,
            awake: vec![],
            palette: Default::default(),
            layout: Default::default(),
            games: String::new(),
            lang: String::new(),
            notes: String::new(),
            keys: crate::shortcuts::defaults(),
            nohistory: false,
            budget: 0,
            completed: vec![],
            history: vec![],
            favorites: vec![],
            groups: BTreeMap::new(),
            bounds: String::new(),
            retention: 0,
            trails: BTreeMap::new(),
            closed: VecDeque::new(),
            private: false,
        }
    }
}
impl State {
    /// Before 0.6.0 the blocker used only a short built-in domain list unless the subscriptions were
    /// switched on, so "on" blocked almost nothing: profiles with the blocker on get the lists.
    /// The wide sidebar took room from every site: the default one becomes adaptive.
    pub fn upgrade(&mut self) {
        if self.upgraded < 1 && self.protection > 0 {
            self.preferences.lists = true;
        }
        if self.upgraded < 2 && self.side == 0 && !self.vertical {
            self.side = 3;
        }
        self.upgraded = self.upgraded.max(2);
        // A layout from another version keeps its sizes, a list of pages it does not know is renewed.
        if !self.layout.valid() {
            let order = crate::layout::Layout::default().order;
            self.layout.order = order;
            if !self.layout.valid() {
                self.layout = Default::default();
            }
        }
    }
    pub fn valid(&self) -> bool {
        self.version == 1
            && crate::shortcuts::validate(&self.keys)
            && self.timers.iter().all(|n| *n <= 1440)
            && self
                .tiles
                .iter()
                .all(|l| !l.title.is_empty() && safe(&l.url).is_some())
            && self
                .tabs
                .iter()
                .map(|t| t.id)
                .collect::<std::collections::HashSet<_>>()
                .len()
                == self.tabs.len()
            && self.spaces.get(self.space).is_some()
            && self
                .tabs
                .iter()
                .any(|t| t.id == self.current && t.space == self.space)
            && self.tabs.iter().all(|t| {
                t.id < self.next
                    && t.space < self.spaces.len()
                    && (t.url.is_empty() || page(&t.url).is_some())
            })
            && self.mode < 3
            && self.side < 4
            && self.density < 3
            && self.theme < 3
            && color(&self.accent)
            && self.opacity <= 100
            && self.brightness <= 100
            && self.blur <= 60
            && self.groups.values().all(|g| color(&g.color))
            && crate::studio::valid(&self.palette)
            && self.layout.valid()
    }
    /// Windows of one profile own their tabs, everything else is common.
    pub fn adopt(&mut self, from: &State) {
        self.preferences = from.preferences.clone();
        self.favorites = from.favorites.clone();
        self.tiles = from.tiles.clone();
        self.keys = from.keys.clone();
        self.rules = from.rules.clone();
        self.exceptions = from.exceptions.clone();
        self.completed = from.completed.clone();
        self.engine = from.engine.clone();
        self.accent = from.accent.clone();
        self.wallpaper = from.wallpaper.clone();
        self.games = from.games.clone();
        self.lang = from.lang.clone();
        self.notes = from.notes.clone();
        self.timers = from.timers;
        self.awake = from.awake.clone();
        self.palette = from.palette.clone();
        self.layout = from.layout.clone();
        self.mode = from.mode;
        self.gaming = from.gaming;
        self.theme = from.theme;
        self.density = from.density;
        self.opacity = from.opacity;
        self.blur = from.blur;
        self.brightness = from.brightness;
        self.protection = from.protection;
        self.nohistory = from.nohistory;
        self.budget = from.budget;
        self.retention = from.retention;
    }
    /// A further window of the same profile. Its tabs live until it is closed.
    pub fn sibling(&self) -> State {
        let mut s = State {
            private: self.private,
            ..State::default()
        };
        s.adopt(self);
        s
    }
    pub fn record(&mut self, url: &str, title: &str, stamp: &str) {
        if self.private || self.nohistory {
            return;
        }
        let Some(u) = safe(url).map(String::from) else {
            return;
        };
        let seen = self.history.iter().position(|l| l.url == u);
        let visits = seen.map_or(0, |i| self.history.remove(i).visits.max(1)) + 1;
        let title = if title.is_empty() {
            host(&u)
        } else {
            title.chars().take(180).collect()
        };
        self.history.insert(
            0,
            Link {
                url: u,
                title,
                stamp: stamp.into(),
                at: now(),
                visits,
            },
        );
        self.history.truncate(5000)
    }
    /// Records of another browser. Known ones stay as they are. Returns how many are new.
    pub fn receive(&mut self, from: crate::migrate::Bundle) -> [usize; 2] {
        let known = |v: &[Link]| -> std::collections::HashSet<String> {
            v.iter().map(|l| l.url.clone()).collect()
        };
        let (marks, mut seen) = (self.favorites.len(), known(&self.favorites));
        for l in from.bookmarks {
            if seen.insert(l.url.clone()) {
                self.favorites.push(l)
            }
        }
        let visits = self.history.len();
        if !self.private && !self.nohistory {
            let seen = known(&self.history);
            let new = from.history.into_iter().filter(|l| !seen.contains(&l.url));
            self.history.extend(new);
            self.history.sort_by_key(|l| std::cmp::Reverse(l.at));
            self.history.truncate(5000);
            self.expire()
        }
        [
            self.favorites.len() - marks,
            self.history.len().saturating_sub(visits),
        ]
    }
    pub fn view(&self, full: bool) -> View<'_> {
        View {
            preferences: full.then_some(&self.preferences),
            keys: full.then_some(&self.keys),
            completed: full.then_some(&self.completed),
            favorites: full.then_some(&self.favorites),
            tiles: full.then_some(&self.tiles),
            rules: full.then_some(&self.rules),
            exceptions: full.then_some(&self.exceptions),
            awake: full.then_some(&self.awake),
            palette: full.then_some(&self.palette),
            layout: full.then_some(&self.layout),
            notes: full.then_some(&self.notes),
            next: self.next,
            current: self.current,
            space: self.space,
            spaces: &self.spaces,
            tabs: &self.tabs,
            groups: &self.groups,
            engine: &self.engine,
            mode: self.mode,
            gaming: self.gaming,
            vertical: self.vertical,
            side: self.side,
            theme: self.theme,
            density: self.density,
            accent: &self.accent,
            wallpaper: &self.wallpaper,
            opacity: self.opacity,
            blur: self.blur,
            brightness: self.brightness,
            protection: self.protection,
            timers: &self.timers,
            games: &self.games,
            lang: &self.lang,
            nohistory: self.nohistory,
            budget: self.budget,
            bounds: &self.bounds,
            retention: self.retention,
            closed: self.closed.len(),
        }
    }
    /// Called once at startup: expired history, fresh-start preference.
    pub fn begin(&mut self) {
        self.expire();
        if !self.preferences.bar_known {
            self.preferences.bar_known = true;
            self.preferences.bar = true
        }
        if self.preferences.fresh {
            self.tabs.retain(|t| t.pin);
            self.space = 0;
            self.add(Tab::default());
        }
        self.tidy()
    }
    fn expire(&mut self) {
        if self.retention > 0 {
            let edge = now().saturating_sub(self.retention as u64 * 86400);
            self.history.retain(|l| l.at == 0 || l.at >= edge);
        }
    }
    /// Groups exist only while a tab uses them. Their members stay next to each other.
    fn tidy(&mut self) {
        let tabs = &self.tabs;
        self.trails
            .retain(|id, t| *t != Trail::default() && tabs.iter().any(|x| x.id == *id));
        self.groups
            .retain(|name, _| tabs.iter().any(|t| &t.group == name));
        for t in &self.tabs {
            if !t.group.is_empty() && !self.groups.contains_key(&t.group) {
                let used = self.groups.len();
                self.groups.insert(
                    t.group.clone(),
                    Group {
                        color: PALETTE[used % PALETTE.len()].into(),
                        folded: false,
                    },
                );
            }
        }
        if let Some(t) = self.tabs.iter().find(|t| t.id == self.current) {
            if let Some(g) = self.groups.get_mut(&t.group) {
                g.folded = false
            }
        }
    }
    fn hidden(&self, t: &Tab) -> bool {
        t.id != self.current && self.groups.get(&t.group).is_some_and(|g| g.folded)
    }
    pub fn active(&self) -> &Tab {
        self.tabs.iter().find(|t| t.id == self.current).unwrap()
    }
    fn add(&mut self, mut t: Tab) {
        t.id = self.next;
        self.next += 1;
        t.space = self.space;
        self.current = t.id;
        self.tabs.push(t)
    }
    fn select_space(&mut self, n: usize) {
        if n >= self.spaces.len() {
            return;
        }
        self.space = n;
        if let Some(t) = self.tabs.iter().find(|t| t.space == n) {
            self.current = t.id
        } else {
            self.add(Tab::default())
        }
    }
    fn recover(&mut self) {
        if !self
            .tabs
            .iter()
            .any(|t| t.id == self.current && t.space == self.space)
        {
            self.select_space(self.space)
        }
    }
    fn close(&mut self, id: u32) {
        if let Some(i) = self.tabs.iter().position(|t| t.id == id) {
            let mut t = self.tabs.remove(i);
            if !self.private && !t.url.is_empty() {
                t.slot = i;
                t.trail = self.trails.remove(&id).unwrap_or_default();
                self.closed.push_back(t);
                if self.closed.len() > 32 {
                    self.closed.pop_front();
                }
            }
            if self.current == id {
                self.current = self.tabs[i..]
                    .iter()
                    .chain(self.tabs[..i].iter().rev())
                    .find(|x| x.space == self.space)
                    .map(|t| t.id)
                    .unwrap_or(0)
            }
            self.recover();
        }
    }
    pub fn delay(&self, auto: bool) -> u32 {
        if auto || self.gaming {
            10
        } else if self.timers[self.mode] == 0 {
            // "Never": only the memory budget may still unload a tab.
            u32::MAX
        } else {
            self.timers[self.mode] * 60
        }
    }
    pub fn apply(
        &mut self,
        op: &str,
        id: u32,
        a: &str,
        b: &str,
        c: &str,
    ) -> Result<(), &'static str> {
        self.command(op, id, a, b, c)?;
        self.tidy();
        Ok(())
    }
    fn command(
        &mut self,
        op: &str,
        id: u32,
        a: &str,
        b: &str,
        c: &str,
    ) -> Result<(), &'static str> {
        let n = id as usize;
        let pos = self.tabs.iter().position(|t| t.id == id);
        let bad = "Недопустимый адрес или параметр";
        match op {
            "pref" => self.preferences.toggle(a)?,
            "zoom" => self.preferences.zoom(
                &self.tabs.iter().find(|t| t.id == self.current).unwrap().url,
                a,
            )?,
            "homepage" => {
                self.preferences.homepage = if a.is_empty() {
                    String::new()
                } else {
                    // No engine: words are not an address.
                    resolve(a, "").ok_or(bad)?
                }
            }
            "downloadDir" => self.preferences.downloads = a.into(),
            "background" | "foreground" => {
                let url = safe(a).ok_or(bad)?;
                let parent = pos.unwrap_or_else(|| {
                    self.tabs.iter().position(|t| t.id == self.current).unwrap()
                });
                let space = self.tabs[parent].space;
                let title = if b.is_empty() {
                    host(url.as_ref())
                } else {
                    b.chars().take(180).collect()
                };
                let t = Tab {
                    id: self.next,
                    space,
                    title,
                    url: url.into(),
                    ..Tab::default()
                };
                self.next += 1;
                if op == "foreground" {
                    self.current = t.id;
                    self.space = space
                }
                let at = if self.preferences.adjacent {
                    (parent + 1).max(self.tabs.iter().take_while(|t| t.pin).count())
                } else {
                    self.tabs.len()
                };
                self.tabs.insert(at, t);
            }
            "number" => {
                let mut visible = self
                    .tabs
                    .iter()
                    .filter(|t| t.space == self.space && !self.hidden(t));
                if let Some(t) = if n == 9 {
                    visible.next_back()
                } else {
                    visible.nth(n.saturating_sub(1))
                } {
                    self.current = t.id
                }
            }
            "shiftTab" => {
                let at = self.tabs.iter().position(|t| t.id == self.current).unwrap();
                let eligible = |t: &Tab| t.space == self.space && t.pin == self.tabs[at].pin;
                let j = if n == 0 {
                    self.tabs[..at].iter().rposition(eligible)
                } else {
                    self.tabs[at + 1..]
                        .iter()
                        .position(eligible)
                        .map(|i| i + at + 1)
                };
                if let Some(j) = j {
                    self.tabs.swap(at, j)
                }
            }
            "bookmarkAll" => {
                for t in self
                    .tabs
                    .iter()
                    .filter(|t| t.space == self.space && !t.url.is_empty())
                {
                    if !self.favorites.iter().any(|l| l.url == t.url) {
                        self.favorites.push(Link {
                            title: t.title.clone(),
                            url: t.url.clone(),
                            stamp: a.into(),
                            ..Link::default()
                        })
                    }
                }
            }
            "home" => {
                let url = self.preferences.homepage.clone();
                if let Some(i) = pos {
                    self.tabs[i].title = label(&url);
                    self.tabs[i].url = url;
                }
            }
            "new" => self.add(Tab {
                url: if a.is_empty() {
                    String::new()
                } else {
                    resolve(a, &self.engine).ok_or(bad)?
                },
                ..Tab::default()
            }),
            "switch" => {
                if let Some(i) = pos {
                    self.current = id;
                    self.space = self.tabs[i].space
                }
            }
            "next" => {
                let v: Vec<_> = self
                    .tabs
                    .iter()
                    .filter(|t| t.space == self.space && !self.hidden(t))
                    .map(|t| t.id)
                    .collect();
                let i = v.iter().position(|t| *t == self.current).unwrap();
                self.current = v[(i + if n == 0 { 1 } else { v.len() - 1 }) % v.len()]
            }
            "close" => self.close(id),
            "others" | "right" => {
                if let Some(i) = pos {
                    let ids: Vec<_> = self
                        .tabs
                        .iter()
                        .enumerate()
                        .filter(|(j, t)| {
                            t.space == self.space && !t.pin && *j != i && (op == "others" || *j > i)
                        })
                        .map(|(_, t)| t.id)
                        .collect();
                    for x in ids {
                        self.close(x)
                    }
                }
            }
            "restore" => {
                if let Some(mut t) = self.closed.pop_back() {
                    t.space = t.space.min(self.spaces.len() - 1);
                    t.id = self.next;
                    self.next += 1;
                    self.space = t.space;
                    self.current = t.id;
                    self.trails.insert(t.id, std::mem::take(&mut t.trail));
                    let at = t.slot.min(self.tabs.len());
                    self.tabs.insert(at, t);
                    self.tabs.sort_by_key(|x| !x.pin)
                }
            }
            "duplicate" => {
                if let Some(i) = pos {
                    let mut t = self.tabs[i].clone();
                    t.id = self.next;
                    self.next += 1;
                    self.current = t.id;
                    self.space = t.space;
                    if let Some(trail) = self.trails.get(&id).cloned() {
                        self.trails.insert(t.id, trail);
                    }
                    self.tabs.insert(i + 1, t)
                }
            }
            "move" => {
                if let Some(i) = pos {
                    let j: usize = a.parse().map_err(|_| bad)?;
                    if j < self.spaces.len() {
                        self.tabs[i].space = j;
                        self.recover()
                    }
                }
            }
            "order" => {
                if let Some(i) = pos {
                    if let Some(j) = self.tabs.iter().position(|t| t.id.to_string() == a) {
                        let t = self.tabs.remove(i);
                        self.tabs.insert(j, t)
                    }
                }
            }
            "pin" | "discard" | "keep" | "mute" | "group" => {
                if let Some(i) = pos {
                    let t = &mut self.tabs[i];
                    match op {
                        "pin" => t.pin = !t.pin,
                        "discard" => t.discard = !t.discard,
                        "keep" => t.keep = !t.keep,
                        "mute" => t.mute = !t.mute,
                        _ => {
                            t.group = a.trim().chars().take(40).collect();
                            let moved = self.tabs.remove(i);
                            let at = (self.tabs.iter())
                                .rposition(|x| {
                                    !moved.group.is_empty()
                                        && x.group == moved.group
                                        && x.space == moved.space
                                })
                                .map_or(i, |last| last + 1);
                            self.tabs.insert(at, moved)
                        }
                    }
                    self.tabs.sort_by_key(|x| !x.pin)
                }
            }
            "groupColor" if color(b) => {
                if let Some(g) = self.groups.get_mut(a) {
                    g.color = b.into()
                }
            }
            "groupFold" => {
                let inside = self.active().group == a;
                if let Some(g) = self.groups.get_mut(a) {
                    g.folded = !g.folded;
                    if g.folded && inside {
                        let spare = self
                            .tabs
                            .iter()
                            .find(|t| t.space == self.space && t.group != a)
                            .map(|t| t.id);
                        match spare {
                            Some(id) => self.current = id,
                            None => self.add(Tab::default()),
                        }
                    }
                }
            }
            "groupClose" => {
                let ids: Vec<_> = self
                    .tabs
                    .iter()
                    .filter(|t| t.group == a && !a.is_empty() && t.space == self.space)
                    .map(|t| t.id)
                    .collect();
                ids.into_iter().for_each(|id| self.close(id))
            }
            "scroll" => {
                if let Some(i) = pos {
                    self.tabs[i].scroll = a.parse().unwrap_or(0)
                }
            }
            // The engine reports the steps it knows. Without a journal they are not written down.
            "trail" if pos.is_some() => {
                if !self.nohistory {
                    let trail: Trail = serde_json::from_str(a).map_err(|_| bad)?;
                    self.trails.insert(id, trail.trim());
                }
            }
            // A new address in a tab without a live page: the old one becomes a step back.
            "branch" => {
                if let Some(i) = pos {
                    let url = self.tabs[i].url.clone();
                    let trail = self.trails.entry(id).or_default();
                    trail.ahead.clear();
                    if trail.back.last() != Some(&url) && (url.is_empty() || !self.nohistory) {
                        trail.back.push(url)
                    }
                    *trail = std::mem::take(trail).trim();
                }
            }
            "walk" => {
                if let (Some(i), Some(trail)) = (pos, self.trails.get_mut(&id)) {
                    let next = if a == "ahead" {
                        (!trail.ahead.is_empty()).then(|| trail.ahead.remove(0))
                    } else {
                        trail.back.pop()
                    };
                    if let Some(url) = next {
                        let t = &mut self.tabs[i];
                        t.title = label(&url);
                        t.scroll = 0;
                        let left = std::mem::replace(&mut t.url, url);
                        if a == "ahead" {
                            trail.back.push(left)
                        } else {
                            trail.ahead.insert(0, left)
                        }
                        *trail = std::mem::take(trail).trim();
                    }
                }
            }
            "bounds" => {
                let v: Vec<_> = a.split(',').map(str::parse::<i32>).collect();
                if v.len() != 5 || v.iter().any(Result::is_err) {
                    return Err(bad);
                }
                self.bounds = a.into()
            }
            "retention" if id <= 3650 => {
                self.retention = id;
                self.expire()
            }
            // Older records have no time, so they leave together with the whole journal only.
            "period" => {
                let since: u64 = a.parse().map_err(|_| bad)?;
                self.history.retain(|l| l.at < since);
                self.trails.clear()
            }
            "download" => {
                if let Some(i) = pos {
                    self.trails.remove(&id);
                    self.tabs[i].url.clear();
                    self.tabs[i].title.clear();
                }
            }
            "visit" | "source" => {
                if let Some(i) = pos {
                    let u = page(a).ok_or(bad)?.to_string();
                    let t = &mut self.tabs[i];
                    if t.url != u {
                        t.scroll = 0
                    }
                    t.url = u.clone();
                    t.title = if b.is_empty() {
                        label(&u)
                    } else {
                        b.chars().take(180).collect()
                    };
                    let title = t.title.clone();
                    if op == "visit" {
                        self.record(&u, b, c)
                    } else if !b.is_empty() {
                        // Pages often set the final title after loading.
                        if let Some(l) = self.history.first_mut().filter(|l| l.url == u) {
                            l.title = title
                        }
                    }
                }
            }
            "popup" => {
                let space = pos.map_or(self.space, |i| self.tabs[i].space);
                let t = Tab {
                    id: self.next,
                    space,
                    url: safe(a).map(String::from).unwrap_or_default(),
                    ..Tab::default()
                };
                self.next += 1;
                self.current = t.id;
                self.space = space;
                let at = pos.map_or(self.tabs.len(), |i| i + 1);
                self.tabs.insert(at, t);
                self.tabs.sort_by_key(|x| !x.pin)
            }
            "space" => self.select_space(n),
            "create" if !a.trim().is_empty() => {
                self.spaces.push(a.into());
                self.select_space(self.spaces.len() - 1)
            }
            "rename" if !a.trim().is_empty() && n < self.spaces.len() => self.spaces[n] = a.into(),
            "removeSpace" if n > 0 && n < self.spaces.len() => {
                self.spaces.remove(n);
                for t in &mut self.tabs {
                    if t.space == n {
                        t.space = 0
                    } else if t.space > n {
                        t.space -= 1
                    }
                }
                self.select_space(0)
            }
            "bookmark" => {
                let t = self.active().clone();
                if t.url.is_empty() {
                    return Ok(());
                }
                if self.favorites.iter().any(|l| l.url == t.url) {
                    self.favorites.retain(|l| l.url != t.url)
                } else {
                    self.favorites.insert(
                        0,
                        Link {
                            url: t.url,
                            title: t.title,
                            ..Link::default()
                        },
                    )
                }
            }
            "complete" => {
                if !self.private {
                    crate::downloads::remember(&mut self.completed, a, b, c)
                }
            }
            "clearDownloads" => self.completed.clear(),
            "bind" => crate::shortcuts::assign(&mut self.keys, a, b)?,
            "resetKeys" => self.keys = crate::shortcuts::defaults(),
            "nohistory" => {
                self.nohistory = !self.nohistory;
                if self.nohistory {
                    self.trails.clear()
                }
            }
            "budget" if id == 0 || (256..=65536).contains(&id) => self.budget = id,
            "sort" => self
                .favorites
                .sort_by_key(|l| (l.stamp.to_lowercase(), l.title.to_lowercase())),
            "forget" => {
                self.history.retain(|l| l.url != a);
                for t in self.trails.values_mut() {
                    t.back.retain(|u| u != a);
                    t.ahead.retain(|u| u != a)
                }
            }
            "clear" => {
                self.history.clear();
                self.trails.clear()
            }
            "unstar" => self.favorites.retain(|l| l.url != a),
            "tile" | "favorite" if !a.is_empty() => {
                let u = resolve(b, "").ok_or(bad)?;
                let l = Link {
                    url: u,
                    title: a.into(),
                    stamp: c.into(),
                    ..Link::default()
                };
                let list = if op == "tile" {
                    &mut self.tiles
                } else {
                    &mut self.favorites
                };
                if n < list.len() {
                    list[n] = l
                } else {
                    list.push(l)
                }
            }
            "deleteTile" if n < self.tiles.len() => {
                self.tiles.remove(n);
            }
            "left" if n > 0 && n < self.tiles.len() => self.tiles.swap(n, n - 1),
            "moveTile" if n < self.tiles.len() => {
                let to: usize = a.parse().map_err(|_| bad)?;
                if to >= self.tiles.len() {
                    return Err(bad);
                }
                let tile = self.tiles.remove(n);
                self.tiles.insert(to, tile);
            }
            "engine" if resolve("test", a).is_some() => self.engine = a.into(),
            "gaming" => self.gaming = !self.gaming,
            "games"
                if a.split(',').all(|item| {
                    item.len() < 150
                        && !item.contains(['\\', '/', ':', '*', '?', '"', '<', '>', '|'])
                }) =>
            {
                self.games = a.into()
            }
            "notes" => self.notes = a.into(),
            "vertical" => {
                self.vertical = !self.vertical;
                if self.vertical {
                    self.side = 0
                }
            }
            "side" => self.side = (self.side + 1) % 4,
            "sidemode" if n < 4 => self.side = n,
            "mode" if n < 3 => self.mode = n,
            "timer" if id <= 1440 => self.timers[self.mode] = id,
            "paint" if crate::studio::ELEMENTS.contains(&a) => {
                if b.is_empty() {
                    self.palette.remove(a);
                } else if crate::studio::hex(b) {
                    self.palette.insert(a.into(), b.to_uppercase());
                } else {
                    return Err(bad);
                }
            }
            "layout" => self.layout.set(a, id).map_err(|_| bad)?,
            "interface" => {
                let next: crate::layout::Layout = serde_json::from_str(a).map_err(|_| bad)?;
                if !next.valid() || next.custom.len() > 262144 {
                    return Err(bad);
                }
                self.layout = next;
            }
            "sections" => self.layout.arrange(a).map_err(|_| bad)?,
            "moveLayoutItem" => self.layout.move_item(a, b, id as usize).map_err(|_| bad)?,
            "studio" => {
                let t = if a.trim_start().starts_with('{') {
                    crate::studio::read(a).map_err(|_| bad)?
                } else {
                    crate::studio::builtin()
                        .into_iter()
                        .find(|t| t.name == a)
                        .ok_or(bad)?
                };
                self.theme = t.theme;
                self.accent = t.accent;
                self.palette = t.palette;
            }
            "awake" => {
                let site = host(a);
                if site.is_empty() {
                    return Err(bad);
                }
                if let Some(i) = self.awake.iter().position(|h| *h == site) {
                    self.awake.remove(i);
                } else {
                    self.awake.push(site);
                    self.awake.sort();
                }
            }
            "theme" if n < 3 => self.theme = n,
            "density" if n < 3 => self.density = n,
            "accent" if color(a) => self.accent = a.into(),
            "wall" => {
                // Choosing a picture means the owner wants to see it: the saving switch gives way.
                self.wallpaper = a.into();
                if a != "off" {
                    self.preferences.minimal = false;
                }
            }
            "lang" => self.lang = a.into(),
            "opacity" if id <= 100 => self.opacity = id,
            "brightness" if id <= 100 => self.brightness = id,
            "blur" if id <= 60 => self.blur = id,
            "protect" if n < 3 => self.protection = id as u8,
            "except" | "rule" => {
                let d = host(&resolve(a, "").ok_or(bad)?);
                if d.is_empty() {
                    return Err(bad);
                }
                let list = if op == "except" {
                    &mut self.exceptions
                } else {
                    &mut self.rules
                };
                if list.contains(&d) {
                    list.retain(|v| v != &d)
                } else {
                    list.push(d)
                }
            }
            _ => return Err(bad),
        }
        Ok(())
    }
}
