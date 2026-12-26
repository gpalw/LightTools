#![windows_subsystem = "windows"]
use ed25519_dalek::{Signature, VerifyingKey};
use sha2::{Digest, Sha256};
use std::{
    env, fs,
    io::Write,
    os::windows::process::CommandExt,
    path::{Path, PathBuf},
    process::Command,
    thread,
    time::{Duration, Instant},
};
#[cfg(test)] #[path = "tests/o012_startup.rs"] mod o012_startup;

type R<T> = Result<T, Box<dyn std::error::Error>>;
const REPO: &str = "https://github.com/gpalw/LightTools/releases";
const EXE: &str = "LightTools.exe";
const AGENT: &str = "LightUpdater.exe";
const MAN: &str = "channel.bin";
const KEY: &[u8; 32] = include_bytes!("../public.key");
const LIMIT: u64 = 32 * 1024 * 1024;
const NO_USABLE: &str = "No usable version";

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum Intent {
    Check,
    Install,
}

#[derive(Debug, Clone, PartialEq, Eq)]
enum Outcome {
    Installed(String),
    Current(String),
    RolledBack { active: String, skipped: String },
}

fn explain(error: &str) -> String {
    if error.starts_with(NO_USABLE) {
        "轻工具当前版本无法使用，且没有可验证的备用版本。请重新运行安装程序 LightSetup.exe 修复。".into()
    } else {
        error.into()
    }
}

fn version(s: &str) -> R<[u32; 3]> {
    let v: Vec<u32> = s.split('.').map(str::parse).collect::<Result<_, _>>()?;
    if v.len() != 3 || format!("{}.{}.{}", v[0], v[1], v[2]) != s {
        return Err("Invalid version".into());
    }
    Ok([v[0], v[1], v[2]])
}
fn parse(data: &[u8], key: &[u8; 32]) -> R<(String, String)> {
    if !(65..=256).contains(&data.len()) {
        return Err("Invalid manifest size".into());
    }
    let (sig, msg) = data.split_at(64);
    VerifyingKey::from_bytes(key)?.verify_strict(msg, &Signature::from_slice(sig)?)?;
    let body = std::str::from_utf8(msg)?
        .strip_prefix("gpalw/LightTools win-x64 ")
        .ok_or("Wrong product")?;
    let (v, h) = body.split_once(' ').ok_or("Missing hash")?;
    version(v)?;
    if h.len() != 64 || !h.bytes().all(|b| b.is_ascii_hexdigit()) {
        return Err("Invalid digest".into());
    }
    Ok((v.into(), h.into()))
}
fn digest(p: &Path) -> R<String> {
    if fs::metadata(p)?.len() > LIMIT {
        return Err("Oversized download".into());
    }
    Ok(format!("{:x}", Sha256::digest(fs::read(p)?)))
}
fn verified(dir: &Path, key: &[u8; 32]) -> R<String> {
    let (v, h) = parse(&fs::read(dir.join(MAN))?, key)?;
    if digest(&dir.join(EXE))? != h {
        return Err("Package digest mismatch".into());
    }
    Ok(v)
}
fn system(file: &str) -> Command {
    let mut c = Command::new(
        PathBuf::from(env::var_os("SystemRoot").unwrap())
            .join("System32")
            .join(file),
    );
    c.creation_flags(0x08000000);
    c
}
fn download(url: &str, to: &Path, limit: u64) -> R<()> {
    let out = system("curl.exe")
        .args([
            "-q",
            "-fsSL",
            "--proto",
            "=https",
            "--proto-redir",
            "=https",
            "--connect-timeout",
            "12",
            "--max-time",
            "90",
            "--retry",
            "2",
            "--max-filesize",
            &limit.to_string(),
            "-o",
        ])
        .arg(to)
        .arg(url)
        .output()?;
    if !out.status.success() || fs::metadata(to)?.len() > limit {
        return Err(format!(
            "GitHub download failed: {}",
            String::from_utf8_lossy(&out.stderr)
        )
        .into());
    }
    Ok(())
}
fn lock(root: &Path, name: &str) -> R<fs::File> {
    let f = fs::OpenOptions::new()
        .create(true)
        .truncate(false)
        .read(true)
        .write(true)
        .open(root.join(name))?;
    f.try_lock()?;
    Ok(f)
}
fn write_atomic(root: &Path, name: &str, bytes: &[u8]) -> R<()> {
    let tmp = root.join(format!("{name}.tmp"));
    let mut f = fs::File::create(&tmp)?;
    f.write_all(bytes)?;
    f.sync_all()?;
    drop(f);
    fs::rename(tmp, root.join(name))?;
    Ok(())
}
#[derive(Default, Debug)]
struct State {
    active: String,
    previous: String,
    highest: String,
}
impl State {
    fn get(root: &Path) -> R<Self> {
        let file = root.join("versions");
        if !file.exists() {
            return Ok(Self::default());
        }
        let s = fs::read_to_string(file)?;
        let vals: Vec<_> = s.split('|').collect();
        if vals.len() != 3 {
            return Err("Invalid local state".into());
        }
        version(vals[0])?;
        version(vals[2])?;
        if !vals[1].is_empty() {
            version(vals[1])?;
        }
        Ok(Self {
            active: vals[0].into(),
            previous: vals[1].into(),
            highest: vals[2].into(),
        })
    }
    fn save(&self, root: &Path) -> R<()> {
        write_atomic(
            root,
            "versions",
            format!("{}|{}|{}", self.active, self.previous, self.highest).as_bytes(),
        )
    }
}
fn slot(root: &Path, v: &str) -> PathBuf {
    root.join("versions.d").join(v)
}
fn checked(root: &Path, v: &str, key: &[u8; 32]) -> R<PathBuf> {
    version(v)?;
    let dir = slot(root, v);
    if verified(&dir, key)? != v {
        return Err("Version mismatch".into());
    }
    Ok(dir.join(EXE))
}
fn require_slot(root: &Path, v: &str, key: &[u8; 32]) -> R<()> {
    if v.is_empty() {
        return Err(format!("{NO_USABLE}: empty slot").into());
    }
    checked(root, v, key)
        .map(|_| ())
        .map_err(|e| format!("{NO_USABLE}: {v}: {e}").into())
}

fn usable(root: &Path, key: &[u8; 32]) -> R<String> {
    let active = State::get(root).map_err(|e| format!("{NO_USABLE}: {e}"))?.active;
    require_slot(root, &active, key)?;
    Ok(active)
}

fn update(root: &Path, key: &[u8; 32], local: Option<&Path>, intent: Intent) -> R<Outcome> {
    let _guard = lock(root, "update.lock")?;
    let state = State::get(root)?;
    let stage = root.join("incoming");
    fs::create_dir_all(&stage)?;
    let m = stage.join(MAN);
    if let Some(src) = local {
        fs::copy(src.join(MAN), &m)?;
    } else {
        download(&format!("{REPO}/latest/download/{MAN}"), &m, 256)?;
    }
    let (v, _) = parse(&fs::read(&m)?, key)?;
    if !state.highest.is_empty() {
        let candidate = version(&v)?;
        let highest = version(&state.highest)?;
        if candidate < highest {
            return Err("Refusing downgrade".into());
        }
        if candidate == highest {
            match require_slot(root, &state.active, key) {
                Ok(()) if v == state.active => return Ok(Outcome::Current(v)),
                Ok(()) => return Ok(Outcome::RolledBack { active: state.active, skipped: v }),
                // Only explicit repair can retry a quarantined release.
                Err(e) if v != state.active && intent == Intent::Check => return Err(e),
                Err(_) => {}
            }
        }
    }
    let binary = stage.join(EXE);
    if let Some(src) = local {
        fs::copy(src.join(EXE), &binary)?;
    } else {
        download(&format!("{REPO}/download/light-{v}/{EXE}"), &binary, LIMIT)?;
    }
    if verified(&stage, key)? != v {
        return Err("Invalid update".into());
    }
    let dir = slot(root, &v);
    fs::create_dir_all(&dir)?;
    fs::rename(binary, dir.join(EXE))?;
    fs::rename(m, dir.join(MAN))?;
    checked(root, &v, key)?;
    let fallback = if state.active == v {
        state.previous
    } else {
        state.active
    };
    let previous = if fallback != v && checked(root, &fallback, key).is_ok() {
        fallback
    } else {
        String::new()
    };
    State {
        active: v.clone(),
        previous,
        highest: v.clone(),
    }
    .save(root)?;
    if local.is_none() && !state.highest.is_empty() {
        refresh_after_commit(root);
    }
    Ok(Outcome::Installed(v))
}

// A shortcut error after the durable switch must not report a failed update.
fn refresh_after_commit(root: &Path) {
    if let Err(e) = shell(root, "refresh") {
        log(root, &format!("Shortcut refresh failed after version switch: {e}"));
    }
}
fn rollback(root: &Path, key: &[u8; 32], failed: &str) -> R<String> {
    let _guard = lock(root, "update.lock")?;
    let s = State::get(root)?;
    if s.active != failed {
        require_slot(root, &s.active, key)?;
        return Ok(s.active);
    }
    require_slot(root, &s.previous, key)?;
    let previous = s.previous;
    State {
        active: previous.clone(),
        previous: String::new(),
        highest: s.highest,
    }
    .save(root)?;
    if key == KEY {
        refresh_after_commit(root);
    }
    Ok(previous)
}
fn launch(root: &Path, flag: &str) -> R<()> {
    let mut v = State::get(root)?.active;
    for attempt in 0..2 {
        let start = || -> R<()> {
            let path = checked(root, &v, KEY)?;
            let mut cmd = Command::new(&path);
            cmd.current_dir(path.parent().unwrap());
            if !flag.is_empty() {
                cmd.arg(flag);
            }
            let mut child = cmd.spawn()?;
            for _ in 0..20 {
                thread::sleep(Duration::from_millis(100));
                if let Some(exit) = child.try_wait()? {
                    if !exit.success() {
                        return Err("LightTools failed to start".into());
                    }
                    break;
                }
            }
            Ok(())
        };
        match start() {
            Ok(()) => return Ok(()),
            Err(e) if attempt == 0 => {
                log(root, &format!("{v}: {e}"));
                v = rollback(root, KEY, &v)?;
            }
            Err(e) => return Err(e),
        }
    }
    unreachable!()
}
fn log(root: &Path, msg: &str) {
    if let Ok(mut f) = fs::OpenOptions::new()
        .create(true)
        .append(true)
        .open(root.join("update.log"))
    {
        let _ = writeln!(f, "{:?} {}", std::time::SystemTime::now(), msg);
    }
}
fn shell(root: &Path, action: &str) -> R<()> {
    let mut process = system("WindowsPowerShell/v1.0/powershell.exe");
    let script = if cfg!(test) {
        include_str!("links.ps1")
            .replace(
                "[Environment]::GetFolderPath('Programs')",
                "(Join-Path $r 'Menu')",
            )
            .replace(
                "[Environment]::GetFolderPath('Desktop')",
                "(Join-Path $r 'Desktop')",
            )
            .replace(
                "[Environment]::GetFolderPath('Startup')",
                "(Join-Path $r 'Startup')",
            )
    } else {
        include_str!("links.ps1").to_owned()
    };
    let out = process
        .env("LT_ROOT", root)
        .env("LT_OP", action)
        .args(["-NoProfile", "-NonInteractive", "-Command", &script])
        .output()?;
    if !out.status.success() {
        return Err(format!(
            "Windows shortcut registration failed: {}",
            String::from_utf8_lossy(&out.stderr)
        )
        .into());
    }
    Ok(())
}
fn watch(root: &Path) -> R<()> {
    let Ok(_guard) = lock(root, "watch.lock") else {
        return Ok(());
    };
    let mut next = Instant::now();
    while !root.join("disabled").exists() && root.join("versions").is_file() {
        if Instant::now() >= next {
            let result = update(root, KEY, None, Intent::Check);
            let seconds = if let Err(e) = result {
                log(root, &e.to_string());
                1800
            } else {
                21600
            };
            next = Instant::now() + Duration::from_secs(seconds);
        }
        thread::sleep(Duration::from_secs(15));
    }
    Ok(())
}
fn start_watch(root: &Path) -> R<()> {
    if !root.join("disabled").exists() {
        Command::new(root.join(AGENT)).arg("--watch").spawn()?;
    }
    Ok(())
}
fn install(root: &Path) -> R<()> {
    update(root, KEY, None, Intent::Install)?;
    let me = env::current_exe()?;
    let agent = root.join(AGENT);
    if agent.exists() && digest(&agent)? != digest(&me)? {
        return Err("Existing updater differs from installer".into());
    }
    if !agent.exists() {
        write_atomic(root, AGENT, &fs::read(me)?)?;
    }
    shell(root, "install")?;
    start_watch(root)?;
    launch(root, "")
}
fn run(root: &Path, arg: &str) -> R<()> {
    fs::create_dir_all(root)?;
    match arg {
        "--watch" => watch(root),
        "--startup" => launch(root, "--startup"),
        "--open" => launch(root, ""),
        "--timer" => launch(root, "--timer"),
        "--pause" => {
            write_atomic(root, "disabled", b"off")?;
            shell(root, "pause")
        }
        "--resume" => {
            let off = root.join("disabled");
            if off.exists() {
                fs::remove_file(off)?;
            }
            shell(root, "resume")?;
            start_watch(root)
        }
        "--check" => update(root, KEY, None, Intent::Check).map(|_| ()),
        "--rollback" => {
            rollback(root, KEY, &State::get(root)?.active)?;
            Ok(())
        }
        "--verify" => usable(root, KEY).map(|_| ()),
        "" | "--install" => install(root),
        _ => Err("Unknown option".into()),
    }
}
fn main() {
    let root = PathBuf::from(env::var_os("LOCALAPPDATA").expect("LOCALAPPDATA"))
        .join("Programs/LightTools");
    let arg = env::args().nth(1).unwrap_or_default();
    if let Err(e) = run(&root, &arg) {
        let message = e.to_string();
        log(&root, &message);
        if !matches!(arg.as_str(), "--watch" | "--verify")
            && (arg != "--check" || message.starts_with(NO_USABLE))
        {
            let shown = system("WindowsPowerShell/v1.0/powershell.exe")
                .env("LT_ERR", explain(&message))
                .args(["-NoProfile", "-NonInteractive", "-Command",
                    "Add-Type -AssemblyName PresentationFramework; [Windows.MessageBox]::Show($env:LT_ERR,'LightTools')"])
                .status();
            if let Err(error) = shown {
                log(&root, &format!("Could not show error: {error}"));
            }
        }
        std::process::exit(1);
    }
}

#[cfg(test)] #[path = "tests/o011_rollback.rs"] mod o011_rollback;

#[cfg(test)]
mod tests {
    use super::*;
    use ed25519_dalek::{Signer, SigningKey};
    fn sandbox(label: &str) -> PathBuf {
        let dir = env::temp_dir().join(format!(
            "LightTest-{}-{}-{}",
            std::process::id(),
            label,
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap()
                .as_nanos()
        ));
        fs::create_dir_all(&dir).unwrap();
        dir
    }
    fn release(src: &Path, ver: &str, key: &SigningKey) {
        fs::write(src.join(EXE), ver).unwrap();
        let text = format!(
            "gpalw/LightTools win-x64 {ver} {}",
            digest(&src.join(EXE)).unwrap()
        );
        let mut signed = key.sign(text.as_bytes()).to_bytes().to_vec();
        signed.extend(text.as_bytes());
        fs::write(src.join(MAN), signed).unwrap();
    }
    #[test]
    fn lifecycle() -> R<()> {
        let root = sandbox("versions");
        let src = root.join("feed");
        fs::create_dir(&src)?;
        let signing = SigningKey::from_bytes(&[123; 32]);
        let public = signing.verifying_key().to_bytes();
        let apply = || update(&root, &public, Some(&src), Intent::Check);
        release(&src, "1.3.0", &signing);
        assert!(update(&root, KEY, Some(&src), Intent::Check).is_err());
        apply()?;
        apply()?;
        assert_eq!(State::get(&root)?.active, "1.3.0");
        release(&src, "1.4.0", &signing);
        fs::write(src.join(EXE), b"corrupt")?;
        assert!(apply().is_err());
        assert_eq!(State::get(&root)?.active, "1.3.0");
        release(&src, "1.4.0", &signing);
        let old = fs::File::open(checked(&root, "1.3.0", &public)?)?;
        apply()?;
        drop(old);
        assert_eq!(State::get(&root)?.previous, "1.3.0");
        assert_eq!(rollback(&root, &public, "1.4.0")?, "1.3.0");
        apply()?;
        assert_eq!(State::get(&root)?.active, "1.3.0");
        release(&src, "1.2.0", &signing);
        assert!(apply().is_err());
        release(&src, "1.5.0", &signing);
        apply()?;
        assert_eq!(State::get(&root)?.active, "1.5.0");
        let guard = lock(&root, "update.lock")?;
        assert!(apply().is_err());
        drop(guard);
        for bad in ["../bad", "1/3/0", "01.4.0", "1.0", "1.2.3.4"] {
            assert!(version(bad).is_err())
        }
        fs::remove_dir_all(&root)?;
        Ok(())
    }
    #[test]
    fn shortcuts() -> R<()> {
        let r = sandbox("links");
        for dir in ["Startup", "Desktop", "Menu"] {
            fs::create_dir(r.join(dir))?;
        }
        fs::write(r.join(AGENT), b"test")?;
        shell(&r, "install")?;
        assert!(r.join("Desktop/轻工具.lnk").exists());
        assert!(r.join("Menu/轻工具/轻计时.lnk").exists());
        let link = r.join("Startup/LightTools-Update.lnk");
        assert!(link.exists());
        run(&r, "--pause")?;
        assert!(!link.exists());
        fs::remove_file(r.join("disabled"))?;
        shell(&r, "resume")?;
        assert!(link.exists());
        fs::remove_dir_all(r)?;
        Ok(())
    }
}
