//! Bookmarks, history and site icons of other browsers on this computer. Passwords are not here: their
//! owners keep them encrypted, so they come as a file that the user exports, see vault.rs.
use crate::{model::Link, navigation::safe, sqlite::Copy};
use serde::Serialize;
use serde_json::Value;
use std::{
    collections::{HashMap, HashSet},
    fs,
    path::{Path, PathBuf},
};
const MOST: usize = 5000;
#[derive(Serialize, Debug, PartialEq)]
pub struct Source {
    pub name: String,
    pub path: String,
    pub bookmarks: usize,
}
#[derive(Default)]
pub struct Bundle {
    pub bookmarks: Vec<Link>,
    pub history: Vec<Link>,
    pub icons: usize,
    /// A running browser keeps some of its files for itself.
    pub locked: bool,
}
/// Name, whether the data lies in the roaming folder, path.
const CHROMIUM: [(&str, bool, &str); 8] = [
    ("Opera GX", true, "Opera Software/Opera GX Stable"),
    ("Opera", true, "Opera Software/Opera Stable"),
    ("Chrome", false, "Google/Chrome/User Data"),
    ("Edge", false, "Microsoft/Edge/User Data"),
    ("Яндекс Браузер", false, "Yandex/YandexBrowser/User Data"),
    ("Brave", false, "BraveSoftware/Brave-Browser/User Data"),
    ("Vivaldi", false, "Vivaldi/User Data"),
    ("Chromium", false, "Chromium/User Data"),
];
pub fn sources() -> Vec<Source> {
    let folder = |name| PathBuf::from(std::env::var_os(name).unwrap_or_default());
    find(&folder("APPDATA"), &folder("LOCALAPPDATA"))
}
fn find(roaming: &Path, local: &Path) -> Vec<Source> {
    let mut all = Vec::new();
    let mut add = |name: &str, folders: Vec<PathBuf>| {
        let many = folders.len() > 1;
        for path in folders {
            let part = path.file_name().unwrap_or_default().to_string_lossy();
            all.push(Source {
                name: if many {
                    format!("{name} · {part}")
                } else {
                    name.into()
                },
                bookmarks: bookmarks(&path).map_or(0, |b| b.len()),
                path: path.to_string_lossy().into_owned(),
            })
        }
    };
    let inside = |root: &Path| {
        let mut v: Vec<_> = fs::read_dir(root)
            .into_iter()
            .flatten()
            .flatten()
            .map(|e| e.path())
            .collect();
        v.push(root.into());
        v.sort();
        v
    };
    for (name, roams, path) in CHROMIUM {
        let root = if roams { roaming } else { local }.join(path);
        let mut v = inside(&root);
        v.retain(|p| {
            !p.ends_with("System Profile")
                && !p.ends_with("Guest Profile")
                && (p.join("Bookmarks").is_file() || p.join("History").is_file())
        });
        add(name, v)
    }
    let mut v = inside(&roaming.join("Mozilla/Firefox/Profiles"));
    v.retain(|p| p.join("places.sqlite").is_file());
    add("Firefox", v);
    all
}
fn link(url: &str, title: &str) -> Option<Link> {
    if url.len() > 8192 {
        return None;
    }
    let url: String = safe(url)?.into();
    let title = title.trim();
    Some(Link {
        title: if title.is_empty() {
            url.chars().take(200).collect()
        } else {
            title.chars().take(200).collect()
        },
        url,
        ..Link::default()
    })
}
fn part(name: &str) -> String {
    match name {
        "speedDial" | "Speed Dial" | "Speed Dials" => "Экспресс-панель".into(),
        "unsorted" => "Другие закладки".into(),
        _ => name.replace('/', "∕").trim().chars().take(80).collect(),
    }
}
fn walk(node: &Value, path: &str, out: &mut Vec<Link>, depth: usize) {
    if depth > 20 || out.len() >= MOST {
        return;
    }
    let text = |key: &str| node.get(key).and_then(Value::as_str).unwrap_or("");
    if text("type") == "url" {
        out.extend(link(text("url"), text("name")).map(|l| Link {
            stamp: path.into(),
            ..l
        }));
        return;
    }
    for child in node
        .get("children")
        .and_then(Value::as_array)
        .into_iter()
        .flatten()
    {
        let name = part(child.get("name").and_then(Value::as_str).unwrap_or(""));
        let folder = child.get("children").is_some() && !name.is_empty();
        let next = match (folder, path) {
            (false, _) => path.into(),
            (true, "") => name,
            (true, _) => format!("{path}/{name}"),
        };
        walk(child, &next, out, depth + 1)
    }
}
fn bookmarks(folder: &Path) -> Result<Vec<Link>, String> {
    if folder.join("places.sqlite").is_file() {
        return firefox_bookmarks(folder);
    }
    let Ok(data) = fs::read(folder.join("Bookmarks")) else {
        return Ok(vec![]);
    };
    let data: Value = serde_json::from_slice(&data).map_err(|e| e.to_string())?;
    let mut out = Vec::new();
    let Some(roots) = data.get("roots").and_then(Value::as_object) else {
        return Ok(out);
    };
    // The bar goes first and without a folder: it stands below the address again.
    if let Some(bar) = roots.get("bookmark_bar") {
        walk(bar, "", &mut out, 0)
    }
    for (key, root) in roots.iter().filter(|(k, _)| *k != "bookmark_bar") {
        if key == "custom_root" {
            // Opera: speed dials and other named collections.
            for (name, node) in root.as_object().into_iter().flatten() {
                if name != "trash" && node.is_object() {
                    let title = node.get("name").and_then(Value::as_str).unwrap_or("");
                    let own = matches!(name.as_str(), "speedDial" | "unsorted");
                    let title = part(if own || title.is_empty() { name } else { title });
                    walk(node, &title, &mut out, 0)
                }
            }
        } else if root.is_object() {
            let title = root.get("name").and_then(Value::as_str).unwrap_or(key);
            walk(root, &part(title), &mut out, 0)
        }
    }
    Ok(out)
}
fn firefox_bookmarks(folder: &Path) -> Result<Vec<Link>, String> {
    let db = Copy::open(&folder.join("places.sqlite"))?;
    let mut folders = HashMap::new();
    db.query(
        "SELECT id,parent,title,guid FROM moz_bookmarks WHERE type=2",
        |r| {
            folders.insert(r.number(0), (r.number(1), part(&r.text(2)), r.text(3)));
        },
    )?;
    let mut out = Vec::new();
    db.query(
        "SELECT p.url,b.title,b.parent FROM moz_bookmarks b JOIN moz_places p ON p.id=b.fk \
         WHERE b.type=1 ORDER BY b.parent,b.position LIMIT 5000",
        |r| {
            let mut path = Vec::new();
            let mut at = r.number(2);
            while let Some((up, name, guid)) = folders.get(&at) {
                if guid == "toolbar_____" || guid == "root________" || path.len() > 10 {
                    break;
                }
                path.push(if guid.ends_with("_____") {
                    "Другие закладки".into()
                } else {
                    name.clone()
                });
                at = *up
            }
            path.reverse();
            out.extend(link(&r.text(0), &r.text(1)).map(|l| Link {
                stamp: path.join("/"),
                ..l
            }))
        },
    )?;
    Ok(out)
}
fn history(folder: &Path) -> Result<Vec<Link>, String> {
    let fox = folder.join("places.sqlite");
    let (file, sql, shift) = if fox.is_file() {
        (
            fox,
            "SELECT url,title,last_visit_date,visit_count FROM moz_places WHERE last_visit_date>0 \
             AND hidden=0 ORDER BY last_visit_date DESC LIMIT 5000",
            0,
        )
    } else {
        (
            folder.join("History"),
            "SELECT url,title,last_visit_time,visit_count FROM urls WHERE last_visit_time>0 \
             AND hidden=0 ORDER BY last_visit_time DESC LIMIT 5000",
            // Chromium counts from 1601.
            11_644_473_600,
        )
    };
    if !file.is_file() {
        return Ok(vec![]);
    }
    let mut out = Vec::new();
    Copy::open(&file)?.query(sql, |r| {
        out.extend(link(&r.text(0), &r.text(1)).map(|l| Link {
            at: (r.number(2) / 1_000_000 - shift).max(0) as u64,
            visits: r.number(3).clamp(1, 1_000_000) as u32,
            ..l
        }))
    })?;
    Ok(out)
}
/// Mail addresses and logins that the user typed into forms, the most used first. Fields of passwords,
/// cards and codes are never taken.
pub fn names(path: &str) -> Result<Vec<String>, String> {
    let folder = Path::new(path);
    let fox = folder.join("formhistory.sqlite");
    let (file, sql) = if fox.is_file() {
        (
            fox,
            "SELECT fieldname,value FROM moz_formhistory ORDER BY timesUsed DESC LIMIT 5000",
        )
    } else {
        (
            folder.join("Web Data"),
            "SELECT name,value FROM autofill ORDER BY count DESC LIMIT 5000",
        )
    };
    let mut out: Vec<String> = Vec::new();
    if file.is_file() {
        Copy::open(&file)?.query(sql, |r| {
            let (field, value) = (r.text(0).to_lowercase(), r.text(1).trim().to_string());
            if out.len() < 30 && login(&field, &value) && !out.contains(&value) {
                out.push(value)
            }
        })?
    }
    Ok(out)
}
fn login(field: &str, value: &str) -> bool {
    let has = |words: &[&str]| words.iter().any(|w| field.contains(w));
    if has(&[
        "pass", "pwd", "card", "cvc", "cvv", "code", "otp", "token", "search",
    ]) || value.contains(char::is_whitespace)
        || !(3..=100).contains(&value.chars().count())
    {
        return false;
    }
    let mail = value.split_once('@').is_some_and(|(name, host)| {
        !name.is_empty() && !host.contains('@') && host.trim_matches('.').contains('.')
    });
    mail || has(&["user", "login", "nick", "identifier"])
}
/// The name of an icon file. The window builds the same one, see Icons.cs.
pub fn site(url: &str) -> Option<String> {
    let url = safe(url)?;
    let host = url.host_str()?;
    let mut name = host.strip_prefix("www.").unwrap_or(host).to_string();
    if let Some(port) = url.port() {
        name += &format!("_{port}")
    }
    Some(
        name.chars()
            .map(|c| match c {
                'a'..='z' | '0'..='9' | '.' | '-' | '_' => c,
                _ => '_',
            })
            .collect(),
    )
}
fn icons(folder: &Path, wanted: HashSet<String>, into: &Path) -> Result<usize, String> {
    let file = folder.join("Favicons");
    if !file.is_file() || wanted.is_empty() {
        return Ok(0);
    }
    let mut best: HashMap<String, (i64, Vec<u8>)> = HashMap::new();
    Copy::open(&file)?.query(
        "SELECT m.page_url,b.width,b.image_data FROM icon_mapping m JOIN favicon_bitmaps b \
         ON b.icon_id=m.icon_id WHERE length(b.image_data) BETWEEN 60 AND 200000",
        |r| {
            let data = r.bytes(2);
            let Some(name) = site(&r.text(0)).filter(|n| wanted.contains(n)) else {
                return;
            };
            // 32 pixels are drawn, so the nearest size wins.
            let far = (r.number(1) - 32).abs();
            if data.starts_with(b"\x89PNG") && best.get(&name).is_none_or(|b| far < b.0) {
                best.insert(name, (far, data.to_vec()));
            }
        },
    )?;
    fs::create_dir_all(into).map_err(|e| e.to_string())?;
    let mut count = 0;
    for (name, (_, data)) in best {
        let path = into.join(name + ".png");
        if !path.exists() && fs::write(path, data).is_ok() {
            count += 1
        }
    }
    Ok(count)
}
/// Icons stay only for sites that are still in bookmarks, tabs or the journal. Bookmarks without an icon
/// get one from the engine's own collection.
pub fn tidy(icon_folder: &str, engine: &str, bookmarks: &[String], others: &[String]) -> usize {
    let dir = Path::new(icon_folder);
    let marks: HashSet<_> = bookmarks.iter().filter_map(|u| site(u)).collect();
    let keep: HashSet<_> = others.iter().filter_map(|u| site(u)).collect();
    for file in fs::read_dir(dir).into_iter().flatten().flatten() {
        let path = file.path();
        let name = path.file_stem().unwrap_or_default().to_string_lossy();
        if path.extension().is_some_and(|e| e == "png")
            && !marks.contains(&*name)
            && !keep.contains(&*name)
        {
            let _ = fs::remove_file(&path);
        }
    }
    let wanted = marks
        .into_iter()
        .filter(|n| !dir.join(format!("{n}.png")).exists())
        .collect();
    icons(Path::new(engine), wanted, dir).unwrap_or(0)
}
/// `parts`: b takes bookmarks, h takes history. Icons of the taken sites come along.
pub fn read(path: &str, parts: &str, icon_folder: &str) -> Result<Bundle, String> {
    let folder = Path::new(path);
    let mut b = Bundle::default();
    if parts.contains('b') {
        b.bookmarks = bookmarks(folder)?
    }
    if parts.contains('h') {
        match history(folder) {
            Ok(h) => b.history = h,
            Err(_) => b.locked = true,
        }
    }
    let wanted = b
        .bookmarks
        .iter()
        .chain(b.history.iter().take(1000))
        .filter_map(|l| site(&l.url))
        .collect();
    // Pictures are an extra, the records are already here.
    match icons(folder, wanted, Path::new(icon_folder)) {
        Ok(n) => b.icons = n,
        Err(_) => b.locked = true,
    }
    Ok(b)
}
#[cfg(test)]
mod tests {
    use super::*;
    use crate::{model::State, sqlite::build};
    fn folder(name: &str) -> PathBuf {
        std::env::temp_dir().join(format!("slendy-{name}-{}", std::process::id()))
    }
    #[test]
    fn opera_profile() {
        let root = folder("opera");
        let own = root.join("Opera Software/Opera GX Stable/Default");
        fs::create_dir_all(&own).unwrap();
        fs::write(
            own.join("Bookmarks"),
            r#"{"roots":{"bookmark_bar":{"type":"folder","name":"Bar","children":[
            {"type":"url","name":"One","url":"https://one.example/"},
            {"type":"url","name":"Bad","url":"javascript:alert(1)"},
            {"type":"folder","name":"A/B","children":[{"type":"url","name":"","url":"https://two.example/"}]}]},
            "custom_root":{"speedDial":{"type":"folder","name":"x","children":[
            {"type":"url","name":"Three","url":"https://www.three.example/"}]},
            "trash":{"type":"folder","children":[{"type":"url","name":"T","url":"https://trash.example/"}]}}}}"#,
        )
        .unwrap();
        build(
            &own.join("History"),
            &[
                "CREATE TABLE urls(url,title,last_visit_time,visit_count,hidden)",
                "INSERT INTO urls VALUES('https://old.example/','Old',13300000000000000,3,0)",
                "INSERT INTO urls VALUES('https://new.example/','New',13400000000000000,2,0)",
                "INSERT INTO urls VALUES('chrome://settings/','No',13400000000000000,2,0)",
            ],
        );
        let png = format!("x'89504E47{}'", "00".repeat(90));
        build(
            &own.join("Favicons"),
            &[
                "CREATE TABLE icon_mapping(page_url,icon_id)",
                "CREATE TABLE favicon_bitmaps(icon_id,width,image_data)",
                "INSERT INTO icon_mapping VALUES('https://three.example/x',1)",
                &format!("INSERT INTO favicon_bitmaps VALUES(1,16,{png})"),
                &format!("INSERT INTO favicon_bitmaps VALUES(1,32,{png})"),
            ],
        );
        let found = find(&root, &root);
        assert_eq!(found.len(), 1);
        assert_eq!((&*found[0].name, found[0].bookmarks), ("Opera GX", 3));
        let icons = root.join("Icons");
        let b = read(&found[0].path, "bh", icons.to_str().unwrap()).unwrap();
        let marks: Vec<_> = b.bookmarks.iter().map(|l| (&*l.title, &*l.stamp)).collect();
        assert_eq!(
            marks,
            [
                ("One", ""),
                ("https://two.example/", "A∕B"),
                ("Three", "Экспресс-панель")
            ]
        );
        assert_eq!(b.history.len(), 2);
        assert_eq!(b.history[0].at, 1_755_526_400);
        assert_eq!(b.icons, 1);
        assert!(icons.join("three.example.png").is_file());
        let have = vec!["https://three.example/".to_string()];
        let dir = icons.to_str().unwrap();
        assert_eq!(tidy(dir, &found[0].path, &have, &[]), 0);
        assert!(icons.join("three.example.png").is_file());
        tidy(dir, "", &[], &[]);
        assert!(!icons.join("three.example.png").is_file());
        assert_eq!(tidy(dir, &found[0].path, &have, &[]), 1);
        // Twice the same import adds nothing, the newest visits stay first.
        let mut s = State::default();
        s.record("https://old.example/", "Old", "");
        s.record("https://now.example/", "Now", "");
        assert_eq!(s.receive(b), [3, 1]);
        let again = read(&found[0].path, "bh", icons.to_str().unwrap()).unwrap();
        assert_eq!(s.receive(again), [0, 0]);
        assert_eq!(s.history[0].url, "https://now.example/");
        assert_eq!(s.history[2].url, "https://new.example/");
        // A history that cannot be read does not cost the bookmarks.
        fs::write(own.join("History"), "not a database at all").unwrap();
        let b = read(&found[0].path, "bh", icons.to_str().unwrap()).unwrap();
        assert_eq!((b.bookmarks.len(), b.history.len(), b.locked), (3, 0, true));
        fs::remove_dir_all(root).unwrap()
    }
    #[test]
    fn names_of_forms() {
        let root = folder("forms");
        fs::create_dir_all(&root).unwrap();
        let path = root.to_str().unwrap();
        assert!(names(path).unwrap().is_empty());
        build(
            &root.join("Web Data"),
            &[
                "PRAGMA encoding='UTF-16le'",
                "CREATE TABLE autofill(name,value,count)",
                "INSERT INTO autofill VALUES('q','cats and dogs',90)",
                "INSERT INTO autofill VALUES('username','tester',2)",
                "INSERT INTO autofill VALUES('contact','me@example.com',5)",
                "INSERT INTO autofill VALUES('email','me@example.com',3)",
                "INSERT INTO autofill VALUES('login_code','123456',9)",
                "INSERT INTO autofill VALUES('userpass','secret',9)",
                "INSERT INTO autofill VALUES('city','Berlin',9)",
            ],
        );
        assert_eq!(names(path).unwrap(), ["me@example.com", "tester"]);
        fs::remove_dir_all(root).unwrap()
    }
    #[test]
    fn firefox_profile() {
        let root = folder("fox");
        let own = root.join("Mozilla/Firefox/Profiles/a.default");
        fs::create_dir_all(&own).unwrap();
        build(
            &own.join("places.sqlite"),
            &[
                "CREATE TABLE moz_places(id,url,title,last_visit_date,visit_count,hidden)",
                "CREATE TABLE moz_bookmarks(id,type,fk,parent,position,title,guid)",
                "INSERT INTO moz_places VALUES(1,'https://one.example/','One',1700000000000000,4,0)",
                "INSERT INTO moz_bookmarks VALUES(1,2,NULL,0,0,'','root________')",
                "INSERT INTO moz_bookmarks VALUES(2,2,NULL,1,0,'toolbar','toolbar_____')",
                "INSERT INTO moz_bookmarks VALUES(3,2,NULL,2,0,'Work','abc')",
                "INSERT INTO moz_bookmarks VALUES(4,1,1,3,0,'Site','def')",
            ],
        );
        let found = find(&root, &root);
        assert_eq!(found[0].name, "Firefox");
        let b = read(&found[0].path, "bh", root.to_str().unwrap()).unwrap();
        let mark = &b.bookmarks[0];
        assert_eq!((&*mark.title, &*mark.stamp), ("Site", "Work"));
        assert_eq!(b.history[0].at, 1_700_000_000);
        fs::remove_dir_all(root).unwrap()
    }
}
