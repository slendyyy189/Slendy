//! Extensions from the Chrome Web Store. WebView2 loads only unpacked folders, so Slendy does the
//! part of Chrome it lacks: it takes the package from Google's update service, checks it the way
//! Chromium's crx_verifier does and unpacks it into the profile. Nothing that fails a check is
//! written to the disk as an extension.
//!
//! CRX3: "Cr24", version 3, the size of a protobuf header, the header, then a ZIP archive.
//! Every proof in the header signs "CRX3 SignedData\0" + le32(len) + signed header data + archive.
//! As in Chromium with CRX3_WITH_PUBLISHER_PROOF: all proofs must hold, one of them must be the
//! developer key (its hash gives the extension id) and one must be the Web Store key.
use rsa::{pkcs1v15, pkcs8::DecodePublicKey, RsaPublicKey};
use sha2::{Digest, Sha256};
use std::{
    fs,
    io::{self, Read},
    path::Path,
};

/// SHA-256 of the DER SPKI "ecdsa_2017_public" key of the Chrome Web Store, from Chromium's
/// components/crx_file/crx_verifier.cc (kPublisherKeyHash).
const PUBLISHER_KEY_HASH: [u8; 32] = [
    0x61, 0xf7, 0xf2, 0xa6, 0xbf, 0xcf, 0x74, 0xcd, 0x0b, 0xc1, 0xfe, 0x24, 0x97, 0xcc, 0x9b, 0x04,
    0x25, 0x4c, 0x65, 0x8f, 0x79, 0xf2, 0x14, 0x53, 0x92, 0x86, 0x7e, 0xa8, 0x36, 0x63, 0x67, 0xcf,
];
const CONTEXT: &[u8] = b"CRX3 SignedData\x00";
pub const MAX_PACKAGE: u64 = 200 << 20;
const MAX_FILES: usize = 20_000;
const MAX_BYTES: u64 = 300 << 20;

#[derive(Debug, PartialEq)]
pub struct Package<'a> {
    pub id: String,
    /// The developer key, DER SubjectPublicKeyInfo. Put into the manifest it keeps the id unpacked.
    pub key: Vec<u8>,
    pub archive: &'a [u8],
}

fn varint(b: &[u8], i: &mut usize) -> Result<u64, String> {
    let mut v = 0u64;
    for shift in (0..64).step_by(7) {
        let c = *b.get(*i).ok_or("the header ends early")?;
        *i += 1;
        v |= u64::from(c & 0x7f) << shift;
        if c < 0x80 {
            return Ok(v);
        }
    }
    Err("bad number in the header".into())
}
/// Length-delimited fields of a protobuf message. Numbers are skipped, other types refused.
fn fields(b: &[u8]) -> Result<Vec<(u64, &[u8])>, String> {
    let (mut i, mut out) = (0, Vec::new());
    while i < b.len() {
        let key = varint(b, &mut i)?;
        match key & 7 {
            0 => {
                varint(b, &mut i)?;
            }
            2 => {
                let n = usize::try_from(varint(b, &mut i)?).map_err(|_| "bad length")?;
                let end = i
                    .checked_add(n)
                    .filter(|e| *e <= b.len())
                    .ok_or("bad length")?;
                out.push((key >> 3, &b[i..end]));
                i = end;
            }
            _ => return Err("unexpected field in the header".into()),
        }
    }
    Ok(out)
}
/// The extension id: the first 16 bytes of SHA-256 of the key, every half byte as a letter a..p.
pub fn id_of(key: &[u8]) -> String {
    id_from(&Sha256::digest(key)[..16])
}
fn id_from(bytes: &[u8]) -> String {
    bytes
        .iter()
        .flat_map(|b| [b >> 4, b & 15])
        .map(|n| char::from(b'a' + n))
        .collect()
}
pub fn valid_id(id: &str) -> bool {
    id.len() == 32 && id.bytes().all(|c| (b'a'..=b'p').contains(&c))
}

/// Checks a CRX3 package. `store` demands the Web Store proof, as Chrome does for its store.
pub fn verify(data: &[u8], store: bool) -> Result<Package<'_>, String> {
    if data.len() < 12 || &data[..4] != b"Cr24" {
        return Err("not a CRX package".into());
    }
    let word = |i: usize| u32::from_le_bytes([data[i], data[i + 1], data[i + 2], data[i + 3]]);
    if word(4) != 3 {
        return Err("only CRX3 packages are supported".into());
    }
    let size = word(8) as usize;
    let header = data.get(12..12 + size).ok_or("the package ends early")?;
    let archive = &data[12 + size..];
    let all = fields(header)?;
    let signed = all
        .iter()
        .find(|(f, _)| *f == 10000)
        .map(|(_, v)| *v)
        .ok_or("no signed header data")?;
    let crx_id = fields(signed)?
        .into_iter()
        .find(|(f, _)| *f == 1)
        .map(|(_, v)| v)
        .filter(|v| v.len() == 16)
        .ok_or("no extension id in the package")?;
    let id = id_from(crx_id);
    let mut message = Sha256::new();
    message.update(CONTEXT);
    message.update((signed.len() as u32).to_le_bytes());
    message.update(signed);
    message.update(archive);
    let digest = message.finalize();
    let (mut developer, mut publisher, mut proofs) = (None, false, 0);
    for (field, proof) in &all {
        if *field != 2 && *field != 3 {
            continue;
        }
        let parts = fields(proof)?;
        let part = |n| parts.iter().find(|(f, _)| *f == n).map(|(_, v)| *v);
        let (key, signature) = (part(1).ok_or("no key")?, part(2).ok_or("no signature")?);
        let good = if *field == 2 {
            let k = RsaPublicKey::from_public_key_der(key).map_err(|_| "bad RSA key")?;
            k.verify(pkcs1v15::Pkcs1v15Sign::new::<Sha256>(), &digest, signature)
                .is_ok()
        } else {
            use p256::ecdsa::{signature::hazmat::PrehashVerifier, Signature, VerifyingKey};
            let k = VerifyingKey::from_public_key_der(key).map_err(|_| "bad ECDSA key")?;
            let s = Signature::from_der(signature).map_err(|_| "bad ECDSA signature")?;
            k.verify_prehash(&digest, &s).is_ok()
        };
        if !good {
            return Err("a signature of the package does not match".into());
        }
        proofs += 1;
        let hash = Sha256::digest(key);
        if hash[..16] == *crx_id {
            developer = Some(key.to_vec());
        }
        publisher |= hash[..] == PUBLISHER_KEY_HASH;
    }
    if proofs == 0 {
        return Err("the package is not signed".into());
    }
    let key = developer.ok_or("the developer signature is missing")?;
    if store && !publisher {
        return Err("the package is not signed by the Chrome Web Store".into());
    }
    if !archive.starts_with(b"PK") {
        return Err("the package holds no archive".into());
    }
    Ok(Package { id, key, archive })
}

fn base64(data: &[u8]) -> String {
    const A: &[u8; 64] = b"ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    let mut out = String::with_capacity(data.len().div_ceil(3) * 4);
    for c in data.chunks(3) {
        let n = (u32::from(c[0]) << 16)
            | (u32::from(*c.get(1).unwrap_or(&0)) << 8)
            | u32::from(*c.get(2).unwrap_or(&0));
        for k in 0..4 {
            out.push(if k <= c.len() {
                char::from(A[(n >> (18 - 6 * k)) as usize & 63])
            } else {
                '='
            });
        }
    }
    out
}

/// Unpacks a checked archive into `dest`, which must not exist yet.
fn unpack(archive: &[u8], dest: &Path) -> Result<(), String> {
    let mut zip =
        zip::ZipArchive::new(io::Cursor::new(archive)).map_err(|e| format!("archive: {e}"))?;
    if zip.len() > MAX_FILES {
        return Err("the extension is too large".into());
    }
    let mut total = 0u64;
    for i in 0..zip.len() {
        let mut entry = zip.by_index(i).map_err(|e| format!("archive: {e}"))?;
        // Names that leave the folder or are absolute are refused, not cleaned up.
        let rel = entry
            .enclosed_name()
            .ok_or("a file in the archive points outside")?;
        let target = dest.join(rel);
        if entry.is_dir() {
            fs::create_dir_all(&target).map_err(|e| e.to_string())?;
            continue;
        }
        if let Some(parent) = target.parent() {
            fs::create_dir_all(parent).map_err(|e| e.to_string())?;
        }
        let mut file = fs::File::create(&target).map_err(|e| e.to_string())?;
        // The sizes in the archive are only claims: count what is really written.
        let left = MAX_BYTES - total;
        let written = io::copy(&mut (&mut entry).take(left + 1), &mut file)
            .map_err(|e| format!("archive: {e}"))?;
        total += written;
        if total > MAX_BYTES {
            return Err("the extension is too large".into());
        }
    }
    Ok(())
}

/// Puts the developer key into manifest.json, so the unpacked extension keeps its store id.
fn add_key(dir: &Path, key: &[u8]) -> Result<(), String> {
    let path = dir.join("manifest.json");
    let data = fs::read(&path).map_err(|_| "the package has no manifest.json")?;
    let data = data.strip_prefix(b"\xEF\xBB\xBF").unwrap_or(&data);
    let mut m: serde_json::Value =
        serde_json::from_slice(data).map_err(|e| format!("manifest.json: {e}"))?;
    let obj = m.as_object_mut().ok_or("manifest.json is not an object")?;
    obj.insert("key".into(), base64(key).into());
    fs::write(
        &path,
        serde_json::to_vec_pretty(&m).map_err(|e| e.to_string())?,
    )
    .map_err(|e| e.to_string())
}

/// Checks the downloaded package of `id`, unpacks it into `<profile>/Extensions` and returns
/// the folder. Any failure leaves nothing behind.
pub fn install(file: &str, profile: &str, id: &str) -> Result<String, String> {
    if !valid_id(id) {
        return Err("bad extension id".into());
    }
    let size = fs::metadata(file).map_err(|e| e.to_string())?.len();
    if size > MAX_PACKAGE {
        return Err("the package is too large".into());
    }
    let data = fs::read(file).map_err(|e| e.to_string())?;
    let package = verify(&data, true)?;
    if package.id != id {
        return Err("the package belongs to another extension".into());
    }
    let base = Path::new(profile).join("Extensions");
    let staging = base.join(format!(".store-{id}"));
    let _ = fs::remove_dir_all(&staging);
    let done = unpack(package.archive, &staging)
        .and_then(|_| add_key(&staging, &package.key))
        .and_then(|_| fs::write(staging.join(".slendy-store"), id).map_err(|e| e.to_string()))
        .and_then(|_| crate::extensions::read(&staging.to_string_lossy(), "").map(|m| m.name));
    let name = match done {
        Ok(name) => name,
        Err(e) => {
            let _ = fs::remove_dir_all(&staging);
            return Err(e);
        }
    };
    let stem: String = name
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
    fs::rename(&staging, &dest).map_err(|e| {
        let _ = fs::remove_dir_all(&staging);
        e.to_string()
    })?;
    Ok(dest.to_string_lossy().into_owned())
}

/// The store id of an extension that came from the store, else empty.
pub fn origin(folder: &str) -> String {
    fs::read_to_string(Path::new(folder).join(".slendy-store"))
        .map(|s| s.trim().to_string())
        .ok()
        .filter(|s| valid_id(s))
        .unwrap_or_default()
}

/// The extension id of a Chrome Web Store page, else empty.
pub fn store_page(address: &str) -> String {
    let Ok(u) = url::Url::parse(address) else {
        return String::new();
    };
    let path: Vec<&str> = u.path_segments().map(|s| s.collect()).unwrap_or_default();
    let detail = match (u.scheme(), u.host_str()) {
        ("https", Some("chromewebstore.google.com")) => path.first() == Some(&"detail"),
        ("https", Some("chrome.google.com")) => path.get(..2) == Some(&["webstore", "detail"][..]),
        _ => false,
    };
    if !detail {
        return String::new();
    }
    path.iter()
        .rev()
        .find(|p| valid_id(p))
        .map(|p| p.to_string())
        .unwrap_or_default()
}

/// Google's update service, the same request Chromium sends for an on-demand install.
pub fn download_address(id: &str, engine: &str) -> Result<String, String> {
    if !valid_id(id) {
        return Err("bad extension id".into());
    }
    let version: String = engine
        .chars()
        .filter(|c| c.is_ascii_digit() || *c == '.')
        .collect();
    let version = if version.is_empty() {
        "130.0.0.0"
    } else {
        &version
    };
    Ok(format!(
        "https://clients2.google.com/service/update2/crx?response=redirect&prodversion={version}\
         &acceptformat=crx3&x=id%3D{id}%26installsource%3Dondemand%26uc"
    ))
}

#[cfg(test)]
mod tests {
    use super::*;
    use p256::ecdsa::{signature::hazmat::PrehashSigner, Signature, SigningKey};
    use p256::pkcs8::EncodePublicKey;

    fn field(n: u64, data: &[u8]) -> Vec<u8> {
        let mut out = Vec::new();
        let mut put = |mut v: u64| loop {
            let b = (v & 0x7f) as u8;
            v >>= 7;
            if v == 0 {
                out.push(b);
                break;
            }
            out.push(b | 0x80);
        };
        put(n << 3 | 2);
        put(data.len() as u64);
        out.extend_from_slice(data);
        out
    }
    fn zip_with(files: &[(&str, &[u8])]) -> Vec<u8> {
        use std::io::Write;
        let mut w = zip::ZipWriter::new(io::Cursor::new(Vec::new()));
        for (name, data) in files {
            w.start_file(*name, zip::write::SimpleFileOptions::default())
                .unwrap();
            w.write_all(data).unwrap();
        }
        w.finish().unwrap().into_inner()
    }
    /// A package signed by an ECDSA developer key, without the store proof.
    fn package(archive: &[u8], seed: u8) -> (Vec<u8>, String) {
        let signer = SigningKey::from_bytes(&[seed; 32].into()).unwrap();
        let key = signer
            .verifying_key()
            .to_public_key_der()
            .unwrap()
            .into_vec();
        let signed = field(1, &Sha256::digest(&key)[..16]);
        let mut h = Sha256::new();
        h.update(CONTEXT);
        h.update((signed.len() as u32).to_le_bytes());
        h.update(&signed);
        h.update(archive);
        let s: Signature = signer.sign_prehash(&h.finalize()).unwrap();
        let proof = [field(1, &key), field(2, s.to_der().as_bytes())].concat();
        let header = [field(3, &proof), field(10000, &signed)].concat();
        let mut out = b"Cr24".to_vec();
        out.extend(3u32.to_le_bytes());
        out.extend((header.len() as u32).to_le_bytes());
        out.extend(header);
        out.extend_from_slice(archive);
        (out, id_of(&key))
    }

    #[test]
    fn packages_are_checked_like_chromium() {
        let archive = zip_with(&[(
            "manifest.json",
            br#"{"manifest_version":3,"name":"T","version":"1"}"#,
        )]);
        let (good, id) = package(&archive, 7);
        let p = verify(&good, false).unwrap();
        assert_eq!(p.id, id);
        assert!(valid_id(&id));
        // A package that is not from the store is refused where the store is required.
        assert_eq!(
            verify(&good, true).unwrap_err(),
            "the package is not signed by the Chrome Web Store"
        );
        // One changed byte of the archive breaks the signature.
        let mut bad = good.clone();
        let last = bad.len() - 30;
        bad[last] ^= 1;
        assert!(verify(&bad, false).is_err());
        assert!(verify(b"PK\x03\x04", false).is_err());
        assert!(verify(&good[..20], false).is_err());
        let mut v2 = good.clone();
        v2[4] = 2;
        assert!(verify(&v2, false).is_err());
    }
    #[test]
    fn unpacking_keeps_the_id_and_stays_inside() {
        let root = std::env::temp_dir().join(format!("slendy-crx-{}", std::process::id()));
        let archive = zip_with(&[
            (
                "manifest.json",
                br#"{"manifest_version":3,"name":"Store test","version":"1.2"}"#,
            ),
            ("js/a.js", b"1"),
        ]);
        let (data, _) = package(&archive, 9);
        let p = verify(&data, false).unwrap();
        let dir = root.join("x");
        unpack(p.archive, &dir).unwrap();
        add_key(&dir, &p.key).unwrap();
        let m: serde_json::Value =
            serde_json::from_slice(&fs::read(dir.join("manifest.json")).unwrap()).unwrap();
        assert_eq!(m["key"].as_str().unwrap(), base64(&p.key));
        assert!(dir.join("js/a.js").exists());
        let evil = zip_with(&[("../evil.txt", b"x")]);
        assert!(unpack(&evil, &root.join("y")).is_err());
        assert!(!root.join("evil.txt").exists());
        // install() demands the store proof, so a self-signed package never reaches the disk.
        let file = root.join("t.crx");
        fs::write(&file, &data).unwrap();
        let profile = root.join("profile");
        let id = id_of(&p.key);
        assert!(install(file.to_str().unwrap(), profile.to_str().unwrap(), &id).is_err());
        assert!(!profile
            .join("Extensions")
            .join(format!(".store-{id}"))
            .exists());
        fs::remove_dir_all(root).unwrap();
    }
    #[test]
    fn store_pages_and_requests() {
        let id = "lecdgiabamcdkcpkbddcdkogamnehfbe";
        assert_eq!(
            store_page(&format!(
                "https://chromewebstore.google.com/detail/cybershoke-enhancer-facei/{id}"
            )),
            id
        );
        assert_eq!(
            store_page(&format!(
                "https://chromewebstore.google.com/detail/{id}?hl=de"
            )),
            id
        );
        assert_eq!(
            store_page(&format!("https://chrome.google.com/webstore/detail/x/{id}")),
            id
        );
        assert_eq!(
            store_page(&format!("http://chromewebstore.google.com/detail/x/{id}")),
            ""
        );
        assert_eq!(
            store_page(&format!("https://evil.example/detail/x/{id}")),
            ""
        );
        assert_eq!(
            store_page("https://chromewebstore.google.com/category/extensions"),
            ""
        );
        let u = download_address(id, "158.0.4370.61").unwrap();
        assert!(u.starts_with("https://clients2.google.com/service/update2/crx?"));
        assert!(u.contains("prodversion=158.0.4370.61") && u.contains(id));
        assert!(download_address("../x", "1").is_err());
        assert_eq!(base64(b"Man"), "TWFu");
        assert_eq!(base64(b"Ma"), "TWE=");
        assert_eq!(base64(b"M"), "TQ==");
        assert_eq!(id_from(&[0x0f, 0xa1]), "apkb");
    }
    /// Real packages from the store: `SLENDY_CRX=a.crx;b.crx cargo test -- --ignored`.
    #[test]
    #[ignore]
    fn real_store_packages() {
        let list = std::env::var("SLENDY_CRX").unwrap();
        for file in list.split(';') {
            let data = fs::read(file).unwrap();
            let p = verify(&data, true).unwrap();
            println!("{file}: {}", p.id);
            let mut broken = data.clone();
            let n = broken.len() / 2;
            broken[n] ^= 0x40;
            assert!(verify(&broken, true).is_err());
        }
    }
}
