param(
    [Parameter(Mandatory = $true)][string]$Tag,
    [string]$Commit,
    [switch]$IncludeInstaller,
    [string]$OutputDirectory = 'artifacts/release'
)
$ErrorActionPreference = 'Stop'
$version = & (Join-Path $PSScriptRoot 'version.ps1')
if ($Tag -cne "v$version") { throw "Tag '$Tag' does not match VERSION '$version'." }
if ($Commit -and $Commit -cnotmatch '^[0-9a-f]{40}$') { throw 'Invalid release commit.' }

$repo = Join-Path $PSScriptRoot '..\..'
$executables = @('LightTools.exe', 'LightCapture.exe', 'LightAudio.exe') | ForEach-Object {
    $path = Join-Path (Join-Path $PSScriptRoot 'bin') $_
    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($path)
    $expected = if ($Commit) { $version + '+' + $Commit.Substring(0, 12) } else { $null }
    if (($expected -and $info.ProductVersion -cne $expected) -or
        (-not $expected -and $info.ProductVersion -cnotmatch ('^' + [regex]::Escape($version) + '\+(?:[0-9a-f]{12}|unknown)$'))) {
        throw "Build $path from the tagged source before packaging."
    }
    $path
}
$files = @($executables) + @((Join-Path $PSScriptRoot 'PORTABLE.md'), (Join-Path $repo 'LICENSE'))
foreach ($file in $files) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing portable package file: $file" }
}

$outputDir = if ([IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory } else { Join-Path $PSScriptRoot $OutputDirectory }
New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
$zipName = "LightTools-$version-win-x64.zip"
$zip = Join-Path $outputDir $zipName
$sums = Join-Path $outputDir 'SHA256SUMS.txt'
if ((Test-Path -LiteralPath $zip) -or (Test-Path -LiteralPath $sums)) { throw 'Release outputs already exist. Choose a new output directory.' }

$packages = @($zip)
if ($IncludeInstaller) {
    $packages += & (Join-Path $PSScriptRoot 'build-installer.ps1') -OutputDirectory $outputDir
}
Compress-Archive -LiteralPath $files -DestinationPath $zip
$packages | ForEach-Object {
    $hash = (Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $([IO.Path]::GetFileName($_))"
} | Set-Content -LiteralPath $sums -Encoding ascii
$packages
$sums
