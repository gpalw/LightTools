param([Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,[Parameter(Mandatory)][string]$App)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
. .\env.ps1
$folder=Join-Path $PSScriptRoot "dist\$Version"
if(Test-Path $folder){throw 'Use a fresh version folder'}
New-Item -Path $folder -ItemType Directory -Force|Out-Null
Copy-Item -LiteralPath $App -Destination (Join-Path $folder LightTools.exe)
$setup=Join-Path $PSScriptRoot 'bootstrap\LightSetup.exe'
if((Get-FileHash $setup).Hash -ne (Get-Content bootstrap\sha256.txt -Raw).Trim()){throw 'Bootstrap changed'}
Copy-Item $setup $folder
& .\sign.ps1 -Directory $folder -Version $Version
$files='LightSetup.exe','LightTools.exe','channel.bin'
$files | ForEach-Object { (Get-FileHash (Join-Path $folder $_)).Hash.ToLowerInvariant()+'  '+$_ } | Set-Content (Join-Path $folder SHA256SUMS.txt) -Encoding ascii
Get-Content (Join-Path $folder SHA256SUMS.txt)
