// O-011 回退后的可用性校验：验收测试（PO 依据验收标准编写，实现方不得修改）。
// 由 main.rs 中的 `#[cfg(test)] #[path = "tests/o011_rollback.rs"] mod o011_rollback;` 引入。
// 全部使用本地签名源（local feed）和临时目录，不联网、不调用 PowerShell、不碰真实安装。
use super::*;
use ed25519_dalek::{Signer, SigningKey};

fn sandbox(label: &str) -> PathBuf {
    let dir = env::temp_dir().join(format!(
        "LightO011-{}-{}-{}",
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
fn signing() -> SigningKey {
    SigningKey::from_bytes(&[11; 32])
}
// 在 dir 写入一个版本号为 ver 的“程序”和对应的签名清单。
fn signed(dir: &Path, ver: &str, key: &SigningKey) {
    fs::create_dir_all(dir).unwrap();
    fs::write(dir.join(EXE), format!("LightTools {ver} fixture")).unwrap();
    let text = format!(
        "gpalw/LightTools win-x64 {ver} {}",
        digest(&dir.join(EXE)).unwrap()
    );
    let mut bytes = key.sign(text.as_bytes()).to_bytes().to_vec();
    bytes.extend(text.as_bytes());
    fs::write(dir.join(MAN), bytes).unwrap();
}
fn feed(root: &Path, ver: &str, key: &SigningKey) -> PathBuf {
    let dir = root.join(format!("feed-{ver}"));
    signed(&dir, ver, key);
    dir
}
// 线上清单仍在，但程序文件拿不到：实现只要尝试重新下载被跳过的版本，就会以 IO 错误失败。
fn manifest_only(feed: &Path) {
    fs::remove_file(feed.join(EXE)).unwrap();
}
fn versions(root: &Path) -> String {
    fs::read_to_string(root.join("versions")).unwrap()
}
fn slot_bytes(root: &Path, ver: &str) -> (Vec<u8>, Vec<u8>) {
    let dir = slot(root, ver);
    (fs::read(dir.join(EXE)).unwrap(), fs::read(dir.join(MAN)).unwrap())
}
fn no_usable<T: std::fmt::Debug>(result: R<T>, what: &str) {
    match result {
        Ok(v) => panic!("{what}: expected a No usable version error, got Ok({v:?})"),
        Err(e) => assert!(
            e.to_string().starts_with(NO_USABLE),
            "{what}: error must start with {NO_USABLE:?}, got {e}"
        ),
    }
}

// 安装真实签名的 1.3.0，再放一个有效的 1.2.0 槽位，合成回退状态 1.2.0||1.3.0。
fn rolled_back(label: &str) -> (PathBuf, [u8; 32], PathBuf) {
    let root = sandbox(label);
    let key = signing();
    let public = key.verifying_key().to_bytes();
    let f13 = feed(&root, "1.3.0", &key);
    update(&root, &public, Some(&f13), Intent::Install).unwrap();
    assert_eq!(usable(&root, &public).unwrap(), "1.3.0", "real 1.3.0 slot must verify first");
    signed(&slot(&root, "1.2.0"), "1.2.0", &key);
    fs::write(root.join("versions"), "1.2.0||1.3.0").unwrap();
    (root, public, f13)
}

#[test]
fn healthy_rollback_is_reported_and_the_skipped_version_stays_isolated() {
    let (root, public, f13) = rolled_back("healthy");
    manifest_only(&f13);
    let before = slot_bytes(&root, "1.3.0");
    let outcome = update(&root, &public, Some(&f13), Intent::Check).unwrap();
    assert_eq!(
        outcome,
        Outcome::RolledBack { active: "1.2.0".into(), skipped: "1.3.0".into() }
    );
    assert_eq!(versions(&root), "1.2.0||1.3.0", "state must not change");
    assert_eq!(slot_bytes(&root, "1.3.0"), before, "skipped version slot must stay untouched");
    assert!(!root.join("incoming").join(EXE).exists(), "the skipped version must not be fetched again");
    assert_eq!(usable(&root, &public).unwrap(), "1.2.0");
    fs::remove_dir_all(&root).unwrap();
}

#[test]
fn check_and_verify_agree_when_the_rolled_back_slot_is_unusable() {
    let breakers: [(&str, fn(&Path, &SigningKey)); 3] = [
        ("missing", |root, _| fs::remove_dir_all(slot(root, "1.2.0")).unwrap()),
        ("truncated", |root, _| {
            let exe = slot(root, "1.2.0").join(EXE);
            let bytes = fs::read(&exe).unwrap();
            fs::write(&exe, &bytes[..bytes.len() / 2]).unwrap();
        }),
        ("mismatch", |root, key| {
            fs::remove_dir_all(slot(root, "1.2.0")).unwrap();
            signed(&slot(root, "1.2.0"), "1.3.0", key);
        }),
    ];
    for (label, breaker) in breakers {
        let (root, public, f13) = rolled_back(label);
        let key = signing();
        breaker(&root, &key);
        manifest_only(&f13);
        let before = slot_bytes(&root, "1.3.0");
        no_usable(update(&root, &public, Some(&f13), Intent::Check), &format!("--check ({label})"));
        no_usable(usable(&root, &public), &format!("--verify ({label})"));
        assert_eq!(versions(&root), "1.2.0||1.3.0", "{label}: state must not change");
        assert_eq!(slot_bytes(&root, "1.3.0"), before, "{label}: skipped version must stay untouched");
        assert!(!root.join("incoming").join(EXE).exists(), "{label}: the skipped version must not be fetched");
        fs::remove_dir_all(&root).unwrap();
    }
}

#[test]
fn the_installer_repairs_an_unusable_rollback_by_reinstalling_the_latest_release() {
    let (root, public, f13) = rolled_back("install-repair");
    fs::remove_dir_all(slot(&root, "1.2.0")).unwrap();
    let outcome = update(&root, &public, Some(&f13), Intent::Install).unwrap();
    assert_eq!(outcome, Outcome::Installed("1.3.0".into()));
    assert_eq!(versions(&root), "1.3.0||1.3.0", "no unverifiable version may stay as previous");
    assert_eq!(usable(&root, &public).unwrap(), "1.3.0");
    fs::remove_dir_all(&root).unwrap();
}

#[test]
fn the_installer_keeps_a_healthy_rollback() {
    let (root, public, f13) = rolled_back("install-keep");
    manifest_only(&f13);
    let outcome = update(&root, &public, Some(&f13), Intent::Install).unwrap();
    assert_eq!(
        outcome,
        Outcome::RolledBack { active: "1.2.0".into(), skipped: "1.3.0".into() }
    );
    assert_eq!(versions(&root), "1.2.0||1.3.0");
    assert_eq!(usable(&root, &public).unwrap(), "1.2.0");
    fs::remove_dir_all(&root).unwrap();
}

#[test]
fn the_current_version_is_reported_and_repaired_when_not_rolled_back() {
    let root = sandbox("current");
    let key = signing();
    let public = key.verifying_key().to_bytes();
    let f13 = feed(&root, "1.3.0", &key);
    assert_eq!(update(&root, &public, Some(&f13), Intent::Install).unwrap(), Outcome::Installed("1.3.0".into()));
    assert_eq!(update(&root, &public, Some(&f13), Intent::Check).unwrap(), Outcome::Current("1.3.0".into()));
    fs::write(slot(&root, "1.3.0").join(EXE), b"truncated").unwrap();
    no_usable(usable(&root, &public), "--verify with a damaged current version");
    assert_eq!(update(&root, &public, Some(&f13), Intent::Check).unwrap(), Outcome::Installed("1.3.0".into()));
    assert_eq!(usable(&root, &public).unwrap(), "1.3.0");
    fs::remove_dir_all(&root).unwrap();
}

#[test]
fn a_newer_release_ends_the_rollback_and_older_ones_are_refused() {
    let (root, public, _) = rolled_back("newer");
    let key = signing();
    let f12 = feed(&root, "1.2.0", &key);
    assert!(update(&root, &public, Some(&f12), Intent::Check).is_err(), "downgrade must be refused");
    assert_eq!(versions(&root), "1.2.0||1.3.0");
    let f14 = feed(&root, "1.4.0", &key);
    assert_eq!(update(&root, &public, Some(&f14), Intent::Check).unwrap(), Outcome::Installed("1.4.0".into()));
    assert_eq!(versions(&root), "1.4.0|1.2.0|1.4.0");
    fs::remove_dir_all(&root).unwrap();
}

#[test]
fn rollback_without_a_verifiable_previous_version_reports_no_usable_version() {
    let root = sandbox("no-previous");
    let key = signing();
    let public = key.verifying_key().to_bytes();
    let f13 = feed(&root, "1.3.0", &key);
    update(&root, &public, Some(&f13), Intent::Install).unwrap();
    no_usable(rollback(&root, &public, "1.3.0"), "rollback with an empty previous");
    assert_eq!(versions(&root), "1.3.0||1.3.0", "a failed rollback must not change state");
    signed(&slot(&root, "1.2.0"), "1.2.0", &key);
    fs::write(root.join("versions"), "1.3.0|1.2.0|1.3.0").unwrap();
    fs::write(slot(&root, "1.2.0").join(EXE), b"broken").unwrap();
    no_usable(rollback(&root, &public, "1.3.0"), "rollback to a broken previous");
    assert_eq!(versions(&root), "1.3.0|1.2.0|1.3.0", "a failed rollback must not change state");
    assert!(slot(&root, "1.2.0").join(EXE).exists(), "a failed rollback must not delete the previous slot");
    assert_eq!(usable(&root, &public).unwrap(), "1.3.0", "a failed rollback must leave the current version usable");
    fs::remove_dir_all(&root).unwrap();
}

#[test]
fn users_see_a_recovery_hint_only_for_unusable_versions() {
    let hint = explain(&format!("{NO_USABLE}: 1.2.0 Package digest mismatch"));
    assert!(hint.contains("LightSetup.exe"), "the hint must tell users to run LightSetup.exe: {hint}");
    assert!(hint.contains("无法使用"), "the hint must say the current version cannot be used: {hint}");
    assert_eq!(explain("GitHub download failed: timeout"), "GitHub download failed: timeout");
}
