// O-012 登录启动走引导程序：links.ps1 一侧的验收测试（PO 依据验收标准编写，实现方不得修改）。
// 由 main.rs 中的 `#[cfg(test)] #[path = "tests/o012_startup.rs"] mod o012_startup;` 引入。
// shell() 在 cfg(test) 下把 Startup、开始菜单、桌面重定向到临时目录，不碰真实启动项。
use super::*;

fn sandbox(label: &str) -> PathBuf {
    let dir = env::temp_dir().join(format!(
        "LightO012-{}-{}-{}",
        std::process::id(),
        label,
        std::time::SystemTime::now()
            .duration_since(std::time::UNIX_EPOCH)
            .unwrap()
            .as_nanos()
    ));
    for sub in ["Startup", "Desktop", "Menu"] {
        fs::create_dir_all(dir.join(sub)).unwrap();
    }
    fs::write(dir.join(AGENT), b"bootstrap").unwrap();
    fs::write(dir.join("versions"), "1.3.0|1.2.0|1.3.0").unwrap();
    for v in ["1.2.0", "1.3.0"] {
        fs::create_dir_all(slot(&dir, v)).unwrap();
        fs::write(slot(&dir, v).join(EXE), v).unwrap();
    }
    dir
}
fn powershell(script: &str, vars: &[(&str, &Path)], args: &[&str]) -> String {
    let mut cmd = system("WindowsPowerShell/v1.0/powershell.exe");
    for (k, v) in vars {
        cmd.env(k, v);
    }
    for (i, a) in args.iter().enumerate() {
        cmd.env(format!("LT_ARG{i}"), a);
    }
    let out = cmd
        .args(["-NoProfile", "-NonInteractive", "-Command", script])
        .output()
        .unwrap();
    assert!(out.status.success(), "{}", String::from_utf8_lossy(&out.stderr));
    String::from_utf8_lossy(&out.stdout).trim().to_string()
}
fn make_link(path: &Path, target: &Path, arguments: &str) {
    powershell(
        "$w=New-Object -ComObject WScript.Shell; $l=$w.CreateShortcut($env:LT_LINK); $l.TargetPath=$env:LT_TARGET; $l.Arguments=$env:LT_ARG0; $l.Save()",
        &[("LT_LINK", path), ("LT_TARGET", target)],
        &[arguments],
    );
}
// 返回 (TargetPath, Arguments, WorkingDirectory)。
fn read_link(path: &Path) -> (String, String, String) {
    let text = powershell(
        "$l=(New-Object -ComObject WScript.Shell).CreateShortcut($env:LT_LINK); \"$($l.TargetPath)`n$($l.Arguments)`n$($l.WorkingDirectory)\"",
        &[("LT_LINK", path)],
        &[],
    );
    let mut parts = text.lines().map(str::to_string);
    (
        parts.next().unwrap_or_default(),
        parts.next().unwrap_or_default(),
        parts.next().unwrap_or_default(),
    )
}
fn same(a: &str, b: &Path) -> bool {
    a.trim_end_matches('\\').eq_ignore_ascii_case(b.to_string_lossy().trim_end_matches('\\'))
}

#[test]
fn refresh_moves_a_legacy_version_link_to_the_bootstrap() {
    let r = sandbox("legacy");
    let app = r.join("Startup").join("LightTools.lnk");
    make_link(&app, &slot(&r, "1.2.0").join(EXE), "--startup");
    shell(&r, "refresh").unwrap();
    let (target, arguments, working) = read_link(&app);
    assert!(same(&target, &r.join(AGENT)), "login link must run the bootstrap, got {target}");
    assert_eq!(arguments, "--startup");
    assert!(same(&working, &r), "working directory must be the install root, got {working}");
    fs::remove_dir_all(&r).unwrap();
}

#[test]
fn refresh_keeps_a_bootstrap_link_and_never_touches_other_installations() {
    let r = sandbox("keep");
    let app = r.join("Startup").join("LightTools.lnk");
    make_link(&app, &r.join(AGENT), "--startup");
    shell(&r, "refresh").unwrap();
    let (target, arguments, _) = read_link(&app);
    assert!(same(&target, &r.join(AGENT)) && arguments == "--startup", "bootstrap link changed: {target} {arguments}");

    let other = r.join("Other").join("LightTools.exe");
    fs::create_dir_all(other.parent().unwrap()).unwrap();
    fs::write(&other, b"other").unwrap();
    make_link(&app, &other, "--startup");
    shell(&r, "refresh").unwrap();
    let (target, _, _) = read_link(&app);
    assert!(same(&target, &other), "another installation's login link was changed to {target}");

    // 另一份引导安装自己 versions.d 里的旧格式链接，同样属于“其他安装”。
    let foreign = r.join("Other").join("versions.d").join("1.2.0").join(EXE);
    fs::create_dir_all(foreign.parent().unwrap()).unwrap();
    fs::write(&foreign, b"other 1.2.0").unwrap();
    make_link(&app, &foreign, "--startup");
    shell(&r, "refresh").unwrap();
    let (target, _, _) = read_link(&app);
    assert!(same(&target, &foreign), "another installation's legacy link was migrated to {target}");
    fs::remove_dir_all(&r).unwrap();
}

#[test]
fn pausing_and_resuming_updates_never_change_the_login_link() {
    let r = sandbox("pause");
    let app = r.join("Startup").join("LightTools.lnk");
    let checker = r.join("Startup").join("LightTools-Update.lnk");
    shell(&r, "install").unwrap();
    make_link(&app, &r.join(AGENT), "--startup");
    assert!(checker.exists(), "install must register the update checker");
    run(&r, "--pause").unwrap();
    assert!(!checker.exists(), "pause must remove the update checker");
    assert!(app.exists(), "pause must not remove the app login link");
    fs::remove_file(r.join("disabled")).unwrap();
    shell(&r, "resume").unwrap();
    assert!(checker.exists(), "resume must restore the update checker");
    let (target, arguments, _) = read_link(&app);
    assert!(same(&target, &r.join(AGENT)) && arguments == "--startup", "resume changed the login link");
    fs::remove_dir_all(&r).unwrap();
}
