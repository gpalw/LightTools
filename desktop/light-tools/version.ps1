$ErrorActionPreference = 'Stop'
$version = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'VERSION') -Raw).Trim()
if ($version -cnotmatch '^(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})(?:-[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)*)?$') {
    throw 'VERSION must contain MAJOR.MINOR.PATCH with an optional prerelease suffix.'
}
foreach ($part in $Matches[1], $Matches[2], $Matches[3]) {
    if ([int]$part -gt 65534) { throw 'Each numeric version component must be at most 65534.' }
}
$version
