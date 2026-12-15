//! Read-only access to SQLite files through the library that ships with Windows.
use std::{
    ffi::{c_char, c_int, c_void, CStr, CString},
    fs,
    path::{Path, PathBuf},
    ptr::{null, null_mut},
    sync::{
        atomic::{AtomicU32, Ordering},
        OnceLock,
    },
};
type Db = *mut c_void;
type Statement = *mut c_void;
#[link(name = "kernel32")]
extern "system" {
    fn LoadLibraryExW(name: *const u16, file: usize, flags: u32) -> isize;
    fn GetProcAddress(module: isize, name: *const u8) -> *const ();
}
struct Api {
    open: unsafe extern "system" fn(*const c_char, *mut Db, c_int, *const c_char) -> c_int,
    close: unsafe extern "system" fn(Db) -> c_int,
    prepare: unsafe extern "system" fn(
        Db,
        *const c_char,
        c_int,
        *mut Statement,
        *mut *const c_char,
    ) -> c_int,
    step: unsafe extern "system" fn(Statement) -> c_int,
    finalize: unsafe extern "system" fn(Statement) -> c_int,
    int64: unsafe extern "system" fn(Statement, c_int) -> i64,
    blob: unsafe extern "system" fn(Statement, c_int) -> *const u8,
    text: unsafe extern "system" fn(Statement, c_int) -> *const u8,
    bytes: unsafe extern "system" fn(Statement, c_int) -> c_int,
}
/// The library is loaded on the first import, so the start of the browser does not pay for it.
#[allow(clippy::missing_transmute_annotations)] // The fields of Api name the types.
fn api() -> Option<&'static Api> {
    static API: OnceLock<Option<Api>> = OnceLock::new();
    API.get_or_init(|| {
        const SYSTEM32: u32 = 0x800;
        let name: Vec<u16> = "winsqlite3.dll\0".encode_utf16().collect();
        // SAFETY: names are null-terminated, the signatures follow sqlite3.h (winsqlite3 is stdcall).
        unsafe {
            let dll = LoadLibraryExW(name.as_ptr(), 0, SYSTEM32);
            if dll == 0 {
                return None;
            }
            let find = |name: &CStr| {
                let f = GetProcAddress(dll, name.as_ptr().cast());
                (!f.is_null()).then_some(f)
            };
            use std::mem::transmute as cast;
            Some(Api {
                open: cast(find(c"sqlite3_open_v2")?),
                close: cast(find(c"sqlite3_close_v2")?),
                prepare: cast(find(c"sqlite3_prepare_v2")?),
                step: cast(find(c"sqlite3_step")?),
                finalize: cast(find(c"sqlite3_finalize")?),
                int64: cast(find(c"sqlite3_column_int64")?),
                blob: cast(find(c"sqlite3_column_blob")?),
                text: cast(find(c"sqlite3_column_text")?),
                bytes: cast(find(c"sqlite3_column_bytes")?),
            })
        }
    })
    .as_ref()
}
const ROW: c_int = 100;
const DONE: c_int = 101;
pub struct Row(&'static Api, Statement);
impl Row {
    pub fn number(&self, n: i32) -> i64 {
        // SAFETY: a row lives only inside the callback of `query`, between two steps.
        unsafe { (self.0.int64)(self.1, n) }
    }
    pub fn bytes(&self, n: i32) -> &[u8] {
        // SAFETY: as above. SQLite keeps the buffer until the next step.
        unsafe {
            let p = (self.0.blob)(self.1, n);
            let len = (self.0.bytes)(self.1, n);
            if p.is_null() || len <= 0 {
                &[]
            } else {
                std::slice::from_raw_parts(p, len as usize)
            }
        }
    }
    pub fn text(&self, n: i32) -> String {
        // SAFETY: as above. The text is asked first: SQLite turns UTF-16 into UTF-8, then the length fits.
        unsafe {
            let p = (self.0.text)(self.1, n);
            let len = (self.0.bytes)(self.1, n);
            if p.is_null() || len <= 0 {
                return String::new();
            }
            String::from_utf8_lossy(std::slice::from_raw_parts(p, len as usize)).into_owned()
        }
    }
}
/// A private copy of a database: the browser that owns it may be running.
pub struct Copy {
    folder: PathBuf,
    db: *mut c_void,
}
impl Copy {
    pub fn open(source: &Path) -> Result<Self, String> {
        static NEXT: AtomicU32 = AtomicU32::new(0);
        let folder = std::env::temp_dir().join(format!(
            "slendy-import-{}-{}",
            std::process::id(),
            NEXT.fetch_add(1, Ordering::Relaxed)
        ));
        fs::create_dir_all(&folder).map_err(|e| e.to_string())?;
        let mut copy = Copy {
            folder,
            db: null_mut(),
        };
        let file = copy.folder.join("copy.db");
        fs::copy(source, &file).map_err(|_| "Закройте этот браузер и повторите.")?;
        for tail in ["-wal", "-journal"] {
            let mut name = source.as_os_str().to_owned();
            name.push(tail);
            if Path::new(&name).exists() {
                let _ = fs::copy(&name, copy.folder.join(format!("copy.db{tail}")));
            }
        }
        // Read and write: an unfinished journal of the copy has to be applied.
        copy.connect(&file, 2)?;
        Ok(copy)
    }
    fn connect(&mut self, file: &Path, flags: c_int) -> Result<(), String> {
        let api = api().ok_or("winsqlite3.dll")?;
        let name =
            CString::new(file.to_string_lossy().as_bytes()).map_err(|_| "Path".to_string())?;
        // SAFETY: the name is a live C string, `db` receives a handle that Drop closes.
        let code = unsafe { (api.open)(name.as_ptr(), &mut self.db, flags, null()) };
        if code == 0 {
            Ok(())
        } else {
            Err(format!("SQLite {code}"))
        }
    }
    pub fn query(&self, sql: &str, mut each: impl FnMut(&Row)) -> Result<(), String> {
        let api = api().ok_or("winsqlite3.dll")?;
        let sql = CString::new(sql).map_err(|_| "SQL".to_string())?;
        let mut statement = null_mut();
        // SAFETY: the handle is open, the text is terminated, the statement is finalized below.
        unsafe {
            let code = (api.prepare)(self.db, sql.as_ptr(), -1, &mut statement, null_mut());
            if code != 0 {
                return Err(format!("SQLite {code}"));
            }
            let row = Row(api, statement);
            let end = loop {
                match (api.step)(statement) {
                    ROW => each(&row),
                    code => break code,
                }
            };
            (api.finalize)(statement);
            if end == DONE {
                Ok(())
            } else {
                Err(format!("SQLite {end}"))
            }
        }
    }
}
impl Drop for Copy {
    fn drop(&mut self) {
        // SAFETY: a null handle is allowed, the handle is not used afterwards.
        if let Some(api) = api() {
            unsafe { (api.close)(self.db) };
        }
        let _ = fs::remove_dir_all(&self.folder);
    }
}
/// Builds a database for a test.
#[cfg(test)]
pub fn build(file: &Path, commands: &[&str]) {
    let mut db = Copy {
        folder: std::env::temp_dir().join("slendy-no-such-folder"),
        db: null_mut(),
    };
    db.connect(file, 6).unwrap();
    for sql in commands {
        db.query(sql, |_| {}).unwrap()
    }
}
