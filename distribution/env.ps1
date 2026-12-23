$localRust = Join-Path $env:LOCALAPPDATA 'LightBuild'
if (Test-Path "$localRust\cargo\bin\cargo.exe") {
    $env:CARGO_HOME = "$localRust\cargo"
    $env:RUSTUP_HOME = "$localRust\rustup"
    $env:PATH = "$env:CARGO_HOME\bin;$env:PATH"
}
if (!$env:CARGO_TARGET_DIR) { $env:CARGO_TARGET_DIR = Join-Path $localRust 'target' }
$env:CARGO_ENCODED_RUSTFLAGS = "--remap-path-prefix=$env:USERPROFILE=BUILD" + [char]31 + "--remap-path-prefix=$PSScriptRoot=LightDistribution"
