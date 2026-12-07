param([string]$OutputDirectory = 'artifacts', [switch]$Device)
$ErrorActionPreference = 'Stop'
$outputDir = if ([System.IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory } else { Join-Path $PSScriptRoot $OutputDirectory }
New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
$exe = Join-Path $PSScriptRoot 'bin\LightAudio.exe'
$mode = if ($Device) { '--device-test' } else { '--self-test' }
$process = Start-Process -FilePath $exe -ArgumentList @($mode, ('"' + $outputDir + '"')) -PassThru -WindowStyle Hidden -Wait
$report = Join-Path $outputDir $(if ($Device) { 'device-test.txt' } else { 'self-test.txt' })
if (Test-Path -LiteralPath $report) { Get-Content -LiteralPath $report }
if ($process.ExitCode -ne 0) { throw "LightAudio tests failed: $($process.ExitCode)" }
if (-not (Test-Path -LiteralPath $report)) { throw 'The test report was not created.' }
