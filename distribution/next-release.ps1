param(
 [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][version]$Version,
 [Parameter(Mandatory)][string]$App,
 [Parameter(Mandatory)][string]$Notes,
 [switch]$Draft
)
$ErrorActionPreference='Stop'
$App=(Resolve-Path -LiteralPath $App).Path
$Notes=(Resolve-Path -LiteralPath $Notes).Path
Set-Location $PSScriptRoot
. .\env.ps1
$repo='gpalw/LightTools'
$latest=gh release view -R $repo --json tagName --jq .tagName
if($LASTEXITCODE -ne 0 -or $latest -notmatch '^light-(\d+\.\d+\.\d+)$' -or $Version -le [version]$Matches[1]){throw 'Use a newer stable version'}
& .\restore-bootstrap.ps1
$dir=Join-Path $PWD "dist\$Version"
if(!(Test-Path $dir)){
 cargo build --release --locked --bin sign
 if($LASTEXITCODE){throw 'sign tool build failed'}
 & .\package.ps1 -Version $Version.ToString() -App $App
}
if((Get-FileHash $App).Hash -ne (Get-FileHash "$dir\LightTools.exe").Hash){throw 'different app for same version'}
if((Get-FileHash "$dir\LightSetup.exe").Hash -ne (Get-Content bootstrap\sha256.txt)){throw 'unexpected bootstrap'}
$check=Join-Path $PWD ('validation\'+[guid]::NewGuid())
$base=Join-Path $check 'Programs\LightTools'
$slot=Join-Path $base "versions.d\$Version"
New-Item -ItemType Directory $slot -Force|Out-Null
Copy-Item "$dir\LightTools.exe","$dir\channel.bin" $slot
[IO.File]::WriteAllText((Join-Path $base 'versions'),"$Version||$Version")
$test=Start-Process -FilePath .\bootstrap\LightSetup.exe -ArgumentList '--verify' -Environment @{LOCALAPPDATA=$check} -PassThru -WindowStyle Hidden -Wait
if($test.ExitCode){throw 'signed package verification failed'}
# Recreate the exact CRLF bytes of the published bootstrap, independent of Git's EOL settings.
$entry=Join-Path $dir 'i.txt'
$source=Join-Path $PSScriptRoot 'dist\1.3.0\i.txt'
[IO.File]::WriteAllText($entry,([IO.File]::ReadAllText($source).TrimEnd()+"`r`n"),[Text.Encoding]::ASCII)
if((Get-FileHash $entry).Hash -ne '6AD8F311C0DAE47466A51BE242A4007035388BEEDFB8B6D295ED294ED0B1EA54'){throw 'Check installer script'}
if(!$Draft){Write-Output "Ready locally at $dir"; return}
gh release create "light-$Version" -R $repo --draft --title "轻工具 $Version · Windows x64" --notes-file $Notes "$dir\LightSetup.exe" "$dir\LightTools.exe" "$dir\channel.bin" "$dir\SHA256SUMS.txt" "$dir\i.txt"
if($LASTEXITCODE){throw 'draft upload failed'}
$assets=gh release view "light-$Version" -R $repo --json assets | ConvertFrom-Json
if($assets.assets.Count -ne 5){throw 'asset count'}
foreach($file in $assets.assets){
 if($file.digest -ne ('sha256:'+(Get-FileHash (Join-Path $dir $file.name)).Hash)){throw 'GitHub digest mismatch'}
}
Write-Output 'Draft verified. Review the draft before marking it as latest.'
