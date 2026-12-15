use crate::model::State;
use std::{
    fs,
    io::Write,
    path::{Path, PathBuf},
    sync::{
        mpsc::{channel, Receiver, RecvTimeoutError, Sender},
        Arc, Mutex,
    },
    time::{Duration, Instant},
};
/// Changes inside this window share one write. A flush or a privacy purge does not wait.
const QUIET: Duration = Duration::from_millis(900);
enum Job {
    Dirty(bool),
    Barrier(Sender<String>),
}
pub struct Store(Option<Sender<Job>>);
fn read(p: &Path) -> Option<State> {
    let mut s: State = serde_json::from_slice(&fs::read(p).ok()?).ok()?;
    crate::shortcuts::upgrade(&mut s.keys);
    s.upgrade_shield();
    s.valid().then_some(s)
}
/// `sound` tells that session.json on disk was validated or written by this process.
fn write(dir: &Path, data: &[u8], purge: bool, sound: bool) -> std::io::Result<()> {
    let path = dir.join("session.json");
    let tmp = dir.join("session.tmp");
    let backup = dir.join("previous.json");
    let mut f = fs::File::create(&tmp)?;
    f.write_all(data)?;
    f.sync_all()?;
    drop(f);
    if purge {
        fs::copy(&tmp, &backup)?;
    } else if sound && path.exists() {
        // A crash between the two renames leaves previous.json, which open() restores.
        fs::rename(&path, &backup)?;
    }
    fs::rename(&tmp, &path)
}
fn worker(dir: PathBuf, state: Arc<Mutex<State>>, rx: Receiver<Job>, mut sound: bool) {
    let mut error = String::new();
    while let Ok(job) = rx.recv() {
        let mut waiting = None;
        let mut dirty = false;
        let mut purge = false;
        let mut take = |job| match job {
            Job::Dirty(clear) => {
                dirty = true;
                purge |= clear;
                clear
            }
            Job::Barrier(done) => {
                waiting = Some(done);
                true
            }
        };
        let until = Instant::now() + QUIET;
        let mut now = take(job);
        while !now {
            match rx.recv_timeout(until.saturating_duration_since(Instant::now())) {
                Ok(next) => now = take(next),
                Err(RecvTimeoutError::Timeout | RecvTimeoutError::Disconnected) => break,
            }
        }
        if dirty {
            let data = {
                let s = state.lock().unwrap_or_else(|e| e.into_inner());
                serde_json::to_vec(&*s).map_err(std::io::Error::from)
            };
            match data.and_then(|d| write(&dir, &d, purge, sound)) {
                Ok(()) => {
                    sound = true;
                    error.clear()
                }
                Err(e) => error = e.to_string(),
            }
        }
        if let Some(done) = waiting {
            let _ = done.send(error.clone());
        }
    }
}
impl Store {
    pub fn open(root: &str, private: bool) -> Result<(Arc<Mutex<State>>, Self), String> {
        if private {
            return Ok((Default::default(), Store(None)));
        }
        let dir = PathBuf::from(root);
        fs::create_dir_all(&dir).map_err(|e| e.to_string())?;
        let path = dir.join("session.json");
        let found = read(&path);
        let sound = found.is_some();
        let s = if let Some(s) = found {
            s
        } else {
            if path.exists() {
                let damaged = dir.join(format!("damaged-{}.json", std::process::id()));
                fs::copy(&path, damaged).map_err(|e| e.to_string())?;
            }
            read(&dir.join("previous.json")).unwrap_or_default()
        };
        let state = Arc::new(Mutex::new(s));
        let (tx, rx) = channel();
        let shared = state.clone();
        std::thread::spawn(move || worker(dir, shared, rx, sound));
        Ok((state, Store(Some(tx))))
    }
    /// Constant time. The writer takes its own snapshot when the burst is over.
    pub fn save(&self, purge: bool) -> Result<(), String> {
        match &self.0 {
            Some(tx) => tx.send(Job::Dirty(purge)).map_err(|e| e.to_string()),
            None => Ok(()),
        }
    }
    /// Never call with the state locked: the writer needs it.
    pub fn barrier(&self) -> Result<Option<Receiver<String>>, String> {
        let Some(tx) = &self.0 else { return Ok(None) };
        let (done, rx) = channel();
        tx.send(Job::Barrier(done)).map_err(|e| e.to_string())?;
        Ok(Some(rx))
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    fn flush(d: &Store) {
        let e = d.barrier().unwrap().unwrap().recv().unwrap();
        assert_eq!(e, "");
    }
    fn folder(name: &str) -> PathBuf {
        std::env::temp_dir().join(format!("slendy-{name}-{}", std::process::id()))
    }
    fn mode(root: &str) -> usize {
        let (s, _) = Store::open(root, false).unwrap();
        let n = s.lock().unwrap().mode;
        n
    }
    #[test]
    fn recover_corrupt() {
        let dir = folder("test");
        let root = dir.to_str().unwrap();
        let (s, d) = Store::open(root, false).unwrap();
        for n in [2, 0] {
            s.lock().unwrap().mode = n;
            d.save(false).unwrap();
            flush(&d);
        }
        assert_eq!(mode(root), 0);
        fs::write(dir.join("session.json"), "{").unwrap();
        assert_eq!(mode(root), 2);
        // Simulate a power cut between the two renames.
        fs::remove_file(dir.join("session.json")).unwrap();
        assert_eq!(mode(root), 2);
        fs::remove_dir_all(dir).unwrap()
    }
    #[test]
    fn damaged_file_never_becomes_backup() {
        let dir = folder("damage");
        fs::create_dir_all(&dir).unwrap();
        let good = State {
            mode: 2,
            ..State::default()
        };
        fs::write(
            dir.join("previous.json"),
            serde_json::to_vec(&good).unwrap(),
        )
        .unwrap();
        fs::write(dir.join("session.json"), "broken").unwrap();
        let (_, d) = Store::open(dir.to_str().unwrap(), false).unwrap();
        d.save(false).unwrap();
        flush(&d);
        assert!(read(&dir.join("previous.json")).is_some());
        assert!(read(&dir.join("session.json")).is_some());
        fs::remove_dir_all(dir).unwrap()
    }
    #[test]
    fn purge_rewrites_both_copies() {
        let dir = folder("purge");
        let root = dir.to_str().unwrap();
        let (s, d) = Store::open(root, false).unwrap();
        s.lock()
            .unwrap()
            .apply("visit", 1, "https://secret.example/", "x", "")
            .unwrap();
        d.save(false).unwrap();
        flush(&d);
        s.lock().unwrap().apply("close", 1, "", "", "").unwrap();
        s.lock().unwrap().apply("clear", 0, "", "", "").unwrap();
        d.save(true).unwrap();
        flush(&d);
        for name in ["session.json", "previous.json"] {
            let text = fs::read_to_string(dir.join(name)).unwrap();
            assert!(!text.contains("secret"), "{name}");
        }
        fs::remove_dir_all(dir).unwrap()
    }
}
