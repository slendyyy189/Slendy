//! Unpacked browser extensions. WebView2 installs them from a folder, and fails on long paths, so
//! an imported extension is copied into the profile first. The manifest is read here for the
//! extensions page: name, version, permissions and the extension's own pages.
use serde::Serialize;
use serde_json::Value;
use std::{
    fs,
    path::{Path, PathBuf},
};
#[derive(Serialize, Default, Debug, PartialEq)]
pub struct Manifest {
    pub name: String,
    pub version: String,
    pub description: String,
    pub author: String,
    pub manifest: u64,
    pub permissions: Vec<String>,
    pub hosts: Vec<String>,
    pub icon: String,
    pub options: String,
    pub popup: String,
    pub folder: String,
}
const MAX_FILES: usize = 20_000;
const MAX_BYTES: u64 = 300 << 20;
fn text(v: &Value) -> String {
    v.as_str().unwrap_or_default().trim().to_string()
}
/// `__MSG_name__` is looked up in _locales of the wanted language, then the default one.
fn message(dir: &Path, raw: &str, lang: &str, default: &str) -> String {
    let Some(key) = raw
        .strip_prefix("__MSG_")
        .and_then(|k| k.strip_suffix("__"))
    else {
        return raw.to_string();
    };
    for l in [lang, default, "en"] {
        if l.is_empty() || l.contains(['/', '\\', '.']) {
            continue;
        }
        let file = dir.join("_locales").join(l).join("messages.json");
        let Ok(data) = fs::read(&file) else { continue };
        let Ok(all) = serde_json::from_slice::<serde_json::Map<String, Value>>(&data) else {
            continue;
        };
        if let Some((_, v)) = all.iter().find(|(k, _)| k.eq_ignore_ascii_case(key)) {
            let found = text(&v["message"]);
            if !found.is_empty() {
                return found;
            }
        }
    }
    raw.to_string()
}
/// A relative path inside the extension, never one that leaves its folder.
fn inside(dir: &Path, rel: &str) -> Option<PathBuf> {
    let rel = rel.trim_start_matches('/');
    if rel.is_empty() || rel.contains("..") || rel.contains(':') {
        return None;
    }
    let p = dir.join(rel);
    p.is_file().then_some(p)
}
pub fn read(folder: &str, lang: &str) -> Result<Manifest, String> {
    let dir = Path::new(folder);
    let data = fs::read(dir.join("manifest.json")).map_err(|_| "no manifest.json".to_string())?;
    // Some manifests start with a byte order mark.
    let data = data.strip_prefix(b"\xEF\xBB\xBF").unwrap_or(&data);
    let m: Value = serde_json::from_slice(data).map_err(|e| format!("manifest.json: {e}"))?;
    let version = m["manifest_version"].as_u64().unwrap_or(0);
    if !(2..=3).contains(&version) {
        return Err("unsupported manifest_version".into());
    }
    let default = text(&m["default_locale"]);
    let name = message(dir, &text(&m["name"]), lang, &default);
    if name.is_empty() {
        return Err("the manifest has no name".into());
    }
    let list = |v: &Value| -> Vec<String> {
        v.as_array()
            .map(|a| {
                a.iter()
                    .filter_map(|x| x.as_str().map(String::from))
                    .collect()
            })
            .unwrap_or_default()
    };
    let mut permissions = list(&m["permissions"]);
    let mut hosts = list(&m["host_permissions"]);
    // Manifest V2 keeps hosts among the permissions.
    permissions.retain(|p| {
        let host = p.contains("://") || p == "<all_urls>";
        if host {
            hosts.push(p.clone());
        }
        !host
    });
    for script in m["content_scripts"].as_array().into_iter().flatten() {
        hosts.extend(list(&script["matches"]));
    }
    hosts.sort();
    hosts.dedup();
    let action = if m["action"].is_object() {
        &m["action"]
    } else {
        &m["browser_action"]
    };
    let icon = m["icons"]
        .as_object()
        .and_then(|icons| {
            let mut all: Vec<(u32, String)> = icons
                .iter()
                .filter_map(|(k, v)| Some((k.parse().ok()?, v.as_str()?.to_string())))
                .collect();
            // The smallest icon that is at least 32 pixels, else the largest.
            all.sort();
            all.iter()
                .find(|(n, _)| *n >= 32)
                .or(all.last())
                .map(|(_, p)| p.clone())
        })
        .and_then(|p| inside(dir, &p))
        .map(|p| p.to_string_lossy().into_owned())
        .unwrap_or_default();
    let page =
        |v: &Value| inside(dir, &text(v)).map(|_| text(v).trim_start_matches('/').to_string());
    Ok(Manifest {
        name,
        version: text(&m["version"]),
        description: message(dir, &text(&m["description"]), lang, &default),
        author: if m["author"].is_object() {
            text(&m["author"]["email"])
        } else {
            text(&m["author"])
        },
        manifest: version,
        permissions,
        hosts,
        icon,
        options: page(&m["options_ui"]["page"])
            .or_else(|| page(&m["options_page"]))
            .unwrap_or_default(),
        popup: page(&action["default_popup"]).unwrap_or_default(),
        folder: folder.to_string(),
    })
}
fn copy(from: &Path, to: &Path, files: &mut usize, bytes: &mut u64) -> Result<(), String> {
    fs::create_dir_all(to).map_err(|e| e.to_string())?;
    for entry in fs::read_dir(from).map_err(|e| e.to_string())? {
        let entry = entry.map_err(|e| e.to_string())?;
        let kind = entry.file_type().map_err(|e| e.to_string())?;
        // Links could point anywhere on the disk.
        if kind.is_symlink() {
            continue;
        }
        let target = to.join(entry.file_name());
        if kind.is_dir() {
            copy(&entry.path(), &target, files, bytes)?;
        } else if kind.is_file() {
            *files += 1;
            *bytes += entry.metadata().map(|m| m.len()).unwrap_or(0);
            if *files > MAX_FILES || *bytes > MAX_BYTES {
                return Err("the extension is too large".into());
            }
            fs::copy(entry.path(), &target).map_err(|e| e.to_string())?;
        }
    }
    Ok(())
}
/// Copies a checked extension folder to `<profile>/Extensions/<name>`. Returns the new folder.
pub fn import(source: &str, profile: &str) -> Result<String, String> {
    let found = read(source, "")?;
    let base = Path::new(profile).join("Extensions");
    let stem: String = found
        .name
        .chars()
        .map(|c| if c.is_alphanumeric() { c } else { '-' })
        .take(24)
        .collect();
    let mut n = 1;
    let mut dest = base.join(&stem);
    while dest.exists() {
        n += 1;
        dest = base.join(format!("{stem}-{n}"));
    }
    let (mut files, mut bytes) = (0, 0);
    if let Err(e) = copy(Path::new(source), &dest, &mut files, &mut bytes) {
        let _ = fs::remove_dir_all(&dest);
        return Err(e);
    }
    Ok(dest.to_string_lossy().into_owned())
}
/// Folders of imported extensions. The engine knows them by id, the folder keeps the id file.
pub fn folders(profile: &str) -> Vec<(String, String)> {
    let base = Path::new(profile).join("Extensions");
    let mut out: Vec<(String, String)> = fs::read_dir(base)
        .into_iter()
        .flatten()
        .flatten()
        .filter_map(|e| {
            let id = fs::read_to_string(e.path().join(".slendy-id")).ok()?;
            Some((
                id.trim().to_string(),
                e.path().to_string_lossy().into_owned(),
            ))
        })
        .collect();
    out.sort();
    out
}
pub fn remember(folder: &str, id: &str) -> Result<(), String> {
    if id.is_empty() || !id.chars().all(|c| c.is_ascii_lowercase()) {
        return Err("bad extension id".into());
    }
    fs::write(Path::new(folder).join(".slendy-id"), id).map_err(|e| e.to_string())
}
/// Removes a folder that `import` created, nothing else.
pub fn forget(profile: &str, folder: &str) -> Result<(), String> {
    let base = Path::new(profile).join("Extensions");
    let target = Path::new(folder);
    if target.parent() != Some(base.as_path()) || !target.join("manifest.json").exists() {
        return Err("not an imported extension".into());
    }
    fs::remove_dir_all(target).map_err(|e| e.to_string())
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn import_reads_and_forgets() {
        let root = std::env::temp_dir().join(format!("slendy-ext-{}", std::process::id()));
        let src = root.join("src");
        fs::create_dir_all(src.join("_locales/de")).unwrap();
        fs::write(
            src.join("manifest.json"),
            br#"{"manifest_version":2,"name":"__MSG_n__","default_locale":"de","version":"2.0",
            "permissions":["storage","https://*.example/*"],"content_scripts":[{"matches":["<all_urls>"]}],
            "browser_action":{"default_popup":"/p.html"},"options_page":"../evil.html","icons":{"16":"a.png","48":"b.png"}}"#,
        )
        .unwrap();
        fs::write(
            src.join("_locales/de/messages.json"),
            br#"{"N":{"message":"Name DE"}}"#,
        )
        .unwrap();
        fs::write(src.join("p.html"), "x").unwrap();
        fs::write(src.join("b.png"), "x").unwrap();
        let profile = root.join("profile");
        let dest = import(src.to_str().unwrap(), profile.to_str().unwrap()).unwrap();
        let m = read(&dest, "ru").unwrap();
        assert_eq!(m.name, "Name DE");
        assert_eq!(m.permissions, ["storage"]);
        assert_eq!(m.hosts, ["<all_urls>", "https://*.example/*"]);
        assert_eq!(m.popup, "p.html");
        assert_eq!(m.options, "", "a page outside the folder is ignored");
        assert!(m.icon.ends_with("b.png"));
        remember(&dest, "abcdef").unwrap();
        assert!(remember(&dest, "../x").is_err());
        assert_eq!(folders(profile.to_str().unwrap())[0].0, "abcdef");
        let second = import(src.to_str().unwrap(), profile.to_str().unwrap()).unwrap();
        assert_ne!(dest, second);
        assert!(forget(profile.to_str().unwrap(), src.to_str().unwrap()).is_err());
        forget(profile.to_str().unwrap(), &dest).unwrap();
        assert!(!Path::new(&dest).exists());
        fs::write(
            src.join("manifest.json"),
            br#"{"manifest_version":1,"name":"x"}"#,
        )
        .unwrap();
        assert!(read(src.to_str().unwrap(), "").is_err());
        fs::remove_dir_all(root).unwrap();
    }
}
