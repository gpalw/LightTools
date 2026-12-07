param([string]$ReportDirectory = 'artifacts/self-test')
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'build.ps1') | Write-Output
$reportDir = if ([IO.Path]::IsPathRooted($ReportDirectory)) { $ReportDirectory } else { Join-Path $PSScriptRoot $ReportDirectory }
$process = Start-Process -FilePath (Join-Path $PSScriptRoot 'bin\LightTools.exe') -ArgumentList ('--self-test "' + $reportDir + '"') -WindowStyle Hidden -PassThru -Wait
Get-Content -LiteralPath (Join-Path $reportDir 'host.txt')
if ($process.ExitCode -ne 0) { throw 'LightTools self-tests failed.' }
