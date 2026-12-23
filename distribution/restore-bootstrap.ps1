$ErrorActionPreference = 'Stop'
$path = Join-Path $PSScriptRoot 'bootstrap\LightSetup.exe'
$expected = (Get-Content (Join-Path $PSScriptRoot 'bootstrap\sha256.txt') -Raw).Trim()
if (!(Test-Path -LiteralPath $path)) {
    $url = 'https://github.com/gpalw/LightTools/releases/download/light-1.3.0/LightSetup.exe'
    $data = [byte[]](Invoke-WebRequest -UseBasicParsing $url).Content
    $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($data))
    if ($hash -ne $expected) { throw 'Bootstrap download checksum mismatch' }
    [IO.File]::WriteAllBytes($path,$data)
}
if ((Get-FileHash -LiteralPath $path).Hash -ne $expected) { throw 'Bootstrap checksum mismatch' }
