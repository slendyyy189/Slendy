//! Passwords that the user brought from another browser. The file is encrypted by Windows for the current
//! account (DPAPI). Lists carry no passwords, one password leaves the vault per request of the user.
use crate::{model::now, navigation::safe};
use serde::{Deserialize, Serialize};
use std::{
    collections::HashMap,
    ffi::c_void,
    fs,
    io::Write,
    path::Path,
    ptr::{null, null_mut},
    sync::Mutex,
};
#[repr(C)]
struct Blob {
    len: u32,
    data: *mut u8,
}
#[link(name = "crypt32")]
extern "system" {
    fn CryptProtectData(
        data: *const Blob,
        name: *const u16,
        salt: *const Blob,
        reserved: *const c_void,
        prompt: *const c_void,
        flags: u32,
        out: *mut Blob,
    ) -> i32;
    fn CryptUnprotectData(
        data: *const Blob,
        name: *mut *mut u16,
        salt: *const Blob,
        reserved: *const c_void,
        prompt: *const c_void,
        flags: u32,
        out: *mut Blob,
    ) -> i32;
}
#[link(name = "kernel32")]
extern "system" {
    fn LocalFree(p: *mut c_void) -> *mut c_void;
}
fn protect(data: &[u8], lock: bool) -> Option<Vec<u8>> {
    let input = Blob {
        len: u32::try_from(data.len()).ok()?,
        data: data.as_ptr() as *mut u8,
    };
    let mut out = Blob {
        len: 0,
        data: null_mut(),
    };
    // SAFETY: the input outlives the call and is only read, the output is copied and then released.
    unsafe {
        let done = if lock {
            CryptProtectData(&input, null(), null(), null(), null(), 1, &mut out)
        } else {
            CryptUnprotectData(&input, null_mut(), null(), null(), null(), 1, &mut out)
        };
        if done == 0 || out.data.is_null() {
            return None;
        }
        let copy = std::slice::from_raw_parts(out.data, out.len as usize).to_vec();
        std::ptr::write_bytes(out.data, 0, out.len as usize);
        LocalFree(out.data as *mut c_void);
        Some(copy)
    }
}
#[derive(Clone, Default, Serialize, Deserialize)]
#[serde(default)]
struct Entry {
    id: u32,
    site: String,
    user: String,
    pass: String,
    at: u64,
}
/// What lists show.
#[derive(Clone, Serialize, Debug, PartialEq)]
pub struct Login {
    pub id: u32,
    pub site: String,
    pub user: String,
}
/// Sites and names of opened vaults, so the address bar does not decrypt the file on every page.
static KNOWN: Mutex<Option<HashMap<String, Vec<Login>>>> = Mutex::new(None);
const DAMAGED: &str =
    "Хранилище паролей не открывается. Его могла создать другая учётная запись Windows.";
fn load(root: &str) -> Result<Vec<Entry>, String> {
    let path = Path::new(root).join("passwords.dat");
    if !path.exists() {
        return Ok(vec![]);
    }
    let data = fs::read(path).map_err(|e| e.to_string())?;
    let data = protect(&data, false).ok_or(DAMAGED)?;
    serde_json::from_slice(&data).map_err(|_| DAMAGED.into())
}
fn save(root: &str, entries: &[Entry]) -> Result<(), String> {
    let text = serde_json::to_vec(entries).map_err(|e| e.to_string())?;
    let data = protect(&text, true).ok_or("DPAPI")?;
    let path = Path::new(root).join("passwords.dat");
    let tmp = Path::new(root).join("passwords.tmp");
    let write = || {
        let mut f = fs::File::create(&tmp)?;
        f.write_all(&data)?;
        f.sync_all()?;
        drop(f);
        fs::rename(&tmp, &path)
    };
    write().map_err(|e| e.to_string())?;
    remember(root, entries);
    Ok(())
}
fn remember(root: &str, entries: &[Entry]) -> Vec<Login> {
    let list: Vec<_> = entries
        .iter()
        .map(|e| Login {
            id: e.id,
            site: e.site.clone(),
            user: e.user.clone(),
        })
        .collect();
    crate::lock(&KNOWN)
        .get_or_insert_with(HashMap::new)
        .insert(root.into(), list.clone());
    list
}
pub fn list(root: &str) -> Result<Vec<Login>, String> {
    if let Some(v) = crate::lock(&KNOWN).as_ref().and_then(|k| k.get(root)) {
        return Ok(v.clone());
    }
    Ok(remember(root, &load(root)?))
}
/// Mail addresses and logins without a site and without a password. They are offered everywhere.
pub fn names(root: &str, new: Vec<String>) -> Result<usize, String> {
    let mut all = load(root)?;
    let before = all.len();
    let mut next = all.iter().map(|e| e.id).max().unwrap_or(0) + 1;
    for user in new {
        let user = user.trim();
        if user.is_empty()
            || user.len() > 200
            || all.iter().any(|e| e.site.is_empty() && e.user == user)
        {
            continue;
        }
        all.push(Entry {
            id: next,
            user: user.into(),
            at: now(),
            ..Entry::default()
        });
        next += 1
    }
    let count = all.len() - before;
    if count > 0 {
        save(root, &all)?
    }
    Ok(count)
}
/// Registrable domain, so that a login of accounts.example.com is offered on www.example.com.
fn family(url: &url::Url) -> Option<String> {
    let name = addr::parse_domain_name(url.domain()?).ok()?;
    name.root().map(Into::into)
}
/// Logins for a page, those of the very same address first. A password of a protected site is never
/// offered to an unprotected one.
pub fn matching(root: &str, page: &str) -> Result<Vec<Login>, String> {
    let Some(page) = safe(page) else {
        return Ok(vec![]);
    };
    let home = family(&page);
    let (plain, sites): (Vec<_>, Vec<_>) = list(root)?.into_iter().partition(|l| l.site.is_empty());
    let mut found: Vec<_> = sites
        .into_iter()
        .filter_map(|l| {
            let site = safe(&l.site)?;
            if site.scheme() == "https" && page.scheme() != "https" {
                return None;
            }
            let same = site.host_str() == page.host_str() && site.port() == page.port();
            let near = home.is_some()
                && family(&site) == home
                && site.port().is_none()
                && page.port().is_none();
            (same || near).then_some((!same, l))
        })
        .collect();
    found.sort_by(|a, b| (a.0, &a.1.site, &a.1.user).cmp(&(b.0, &b.1.site, &b.1.user)));
    let mut found: Vec<_> = found.into_iter().map(|x| x.1).collect();
    for l in plain {
        if !found.iter().any(|f| f.user == l.user) {
            found.push(l)
        }
    }
    Ok(found)
}
pub fn take(root: &str, id: u32) -> Result<[String; 3], String> {
    load(root)?
        .into_iter()
        .find(|e| e.id == id)
        .map(|e| [e.site, e.user, e.pass])
        .ok_or_else(|| "Запись не найдена".into())
}
pub fn forget(root: &str, id: u32) -> Result<(), String> {
    let mut v = load(root)?;
    v.retain(|e| e.id != id);
    save(root, &v)
}
pub fn clear(root: &str) -> Result<(), String> {
    if let Some(known) = crate::lock(&KNOWN).as_mut() {
        known.remove(root);
    }
    match fs::remove_file(Path::new(root).join("passwords.dat")) {
        Err(e) if e.kind() != std::io::ErrorKind::NotFound => Err(e.to_string()),
        _ => Ok(()),
    }
}
fn table(text: &str) -> Vec<Vec<String>> {
    let mut rows = vec![];
    let (mut row, mut cell, mut quoted) = (vec![], String::new(), false);
    let mut chars = text.chars().peekable();
    while let Some(c) = chars.next() {
        match c {
            '"' if quoted && chars.peek() == Some(&'"') => {
                chars.next();
                cell.push('"')
            }
            '"' if quoted => quoted = false,
            '"' if cell.is_empty() => quoted = true,
            ',' if !quoted => row.push(std::mem::take(&mut cell)),
            '\r' if !quoted => {}
            '\n' if !quoted => {
                row.push(std::mem::take(&mut cell));
                rows.push(std::mem::take(&mut row))
            }
            _ => cell.push(c),
        }
    }
    if !cell.is_empty() || !row.is_empty() {
        row.push(cell);
        rows.push(row)
    }
    rows
}
/// New, replaced and skipped records of a CSV file made by Opera, Chrome, Edge, Firefox and others.
pub fn import(root: &str, file: &str) -> Result<[usize; 3], String> {
    if fs::metadata(file).map_err(|e| e.to_string())?.len() > 16 << 20 {
        return Err("CSV > 16 MiB".into());
    }
    let data = fs::read(file).map_err(|e| e.to_string())?;
    let text = String::from_utf8(data).map_err(|_| "CSV: UTF-8")?;
    let mut rows = table(text.trim_start_matches('\u{feff}')).into_iter();
    let head: Vec<_> = rows
        .next()
        .unwrap_or_default()
        .iter()
        .map(|c| c.trim().to_lowercase())
        .collect();
    let column = |names: &[&str]| head.iter().position(|h| names.contains(&h.as_str()));
    let (Some(url), Some(user), Some(pass)) = (
        column(&["url", "origin", "website", "login_uri"]),
        column(&["username", "login", "user", "login_username"]),
        column(&["password", "login_password"]),
    ) else {
        return Err("В файле нет столбцов url, username и password.".into());
    };
    let mut all = load(root)?;
    let mut next = all.iter().map(|e| e.id).max().unwrap_or(0) + 1;
    let mut count = [0; 3];
    for row in rows {
        if row.iter().all(String::is_empty) {
            continue;
        }
        let cell = |i: usize| row.get(i).map(String::as_str).unwrap_or("");
        let site = safe(cell(url)).map(|u| u.origin().ascii_serialization());
        let (Some(site), false) = (site, cell(pass).is_empty()) else {
            count[2] += 1;
            continue;
        };
        match all
            .iter_mut()
            .find(|e| e.site == site && e.user == cell(user))
        {
            Some(e) if e.pass == cell(pass) => count[2] += 1,
            Some(e) => {
                e.pass = cell(pass).into();
                e.at = now();
                count[1] += 1
            }
            None => {
                all.push(Entry {
                    id: next,
                    site,
                    user: cell(user).into(),
                    pass: cell(pass).into(),
                    at: now(),
                });
                next += 1;
                count[0] += 1
            }
        }
    }
    if count[0] + count[1] > 0 {
        save(root, &all)?
    }
    Ok(count)
}
#[test]
fn plain_names() {
    let dir = std::env::temp_dir().join(format!("slendy-names-{}", std::process::id()));
    fs::create_dir_all(&dir).unwrap();
    let root = dir.to_str().unwrap();
    let add = |v: &[&str]| names(root, v.iter().map(|s| s.to_string()).collect());
    assert_eq!(add(&["me@example.com", " tester ", "", "tester"]), Ok(2));
    assert_eq!(add(&["tester"]), Ok(0));
    let csv = dir.join("p.csv");
    fs::write(&csv, "url,username,password\nhttps://a.example/,tester,p").unwrap();
    assert_eq!(import(root, csv.to_str().unwrap()), Ok([1, 0, 0]));
    let offer = |page: &str| -> Vec<u32> {
        let v = matching(root, page).unwrap();
        v.into_iter().map(|l| l.id).collect()
    };
    assert_eq!(offer("https://a.example/"), [3, 1]);
    assert_eq!(offer("https://b.example/"), [1, 2]);
    assert_eq!(take(root, 1).unwrap(), ["", "me@example.com", ""]);
    fs::remove_dir_all(dir).unwrap()
}
#[test]
fn bring_find_and_forget() {
    let dir = std::env::temp_dir().join(format!("slendy-vault-{}", std::process::id()));
    fs::create_dir_all(&dir).unwrap();
    let root = dir.to_str().unwrap();
    let csv = dir.join("p.csv");
    let bring = |text: &str| {
        fs::write(&csv, text).unwrap();
        import(root, csv.to_str().unwrap())
    };
    let first = "\u{feff}name,url,username,password\r\nA,https://accounts.example.com/login,me@example.com,\"a,\"\"b\"\"\nc\"\r\nB,http://plain.example/,u,p\r\nC,android://x@y/,u,p\r\n";
    assert_eq!(bring(first), Ok([2, 0, 1]));
    assert_eq!(bring(first), Ok([0, 0, 3]));
    let fox =
        "\"url\",\"username\",\"password\",\"guid\"\n\"http://plain.example\",\"u\",\"new\",\"1\"";
    assert_eq!(bring(fox), Ok([0, 1, 0]));
    assert!(bring("a,b\n1,2").is_err());
    let sites = |page: &str| -> Vec<u32> {
        let v = matching(root, page).unwrap();
        v.into_iter().map(|l| l.id).collect()
    };
    let none: Vec<u32> = vec![];
    assert_eq!(sites("https://www.example.com/"), [1]);
    assert_eq!(sites("http://accounts.example.com/"), none);
    assert_eq!(sites("https://example.com.evil.example/"), none);
    assert_eq!(sites("https://plain.example/x"), [2]);
    assert_eq!(take(root, 1).unwrap()[2], "a,\"b\"\nc");
    assert_eq!(take(root, 2).unwrap()[2], "new");
    let raw = fs::read(dir.join("passwords.dat")).unwrap();
    assert!(!String::from_utf8_lossy(&raw).contains("example"));
    forget(root, 1).unwrap();
    assert_eq!(list(root).unwrap().len(), 1);
    // A file that cannot be opened is never replaced by a new one.
    fs::write(dir.join("passwords.dat"), b"broken").unwrap();
    assert!(bring(first).is_err());
    assert_eq!(fs::read(dir.join("passwords.dat")).unwrap(), b"broken");
    clear(root).unwrap();
    assert!(list(root).unwrap().is_empty());
    fs::remove_dir_all(dir).unwrap()
}
