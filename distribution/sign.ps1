param([string]$Directory,[string]$Version,[switch]$Init)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Security
$vault=Join-Path $env:LOCALAPPDATA LightReleaseKeys
$key=Join-Path $vault 'lighttools-stable.dpapi'
if($Init){
 if((Test-Path $key) -or (Test-Path public.key)){throw 'key already exists'}
 New-Item $vault -ItemType Directory -Force | Out-Null
 $raw=New-Object byte[] 32
 [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($raw)
 [IO.File]::WriteAllBytes($key,[Security.Cryptography.ProtectedData]::Protect($raw,$null,'CurrentUser'))
}
$seed=[Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($key),$null,'CurrentUser')
$p=New-Object Diagnostics.Process
$p.StartInfo.FileName=Join-Path $env:CARGO_TARGET_DIR 'release\sign.exe'
$p.StartInfo.UseShellExecute=$false
$p.StartInfo.RedirectStandardInput=$true
$p.StartInfo.WorkingDirectory=$PWD.Path
if($Init){$p.StartInfo.Arguments='public.key'}else{
 if($Version -notmatch '^\d+\.\d+\.\d+$'){throw 'version'}
 $p.StartInfo.Arguments='"'+(Resolve-Path $Directory).Path+'" '+$Version
}
[void]$p.Start()
try{$p.StandardInput.BaseStream.Write($seed,0,32)}finally{$p.StandardInput.Close();[Array]::Clear($seed,0,32)}
$p.WaitForExit()
if($p.ExitCode){throw 'sign failed'}
