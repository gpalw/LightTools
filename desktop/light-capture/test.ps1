param([string]$OutputDirectory = 'artifacts')
$ErrorActionPreference = 'Stop'
$moduleRoot = $PSScriptRoot
$reportDirectory = if ([System.IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory } else { Join-Path $moduleRoot $OutputDirectory }
New-Item -ItemType Directory -Path $reportDirectory -Force | Out-Null
$report = Join-Path $reportDirectory 'self-test.txt'
$executable = Join-Path $moduleRoot 'bin\LightCapture.exe'
if (-not (Test-Path -LiteralPath $executable)) { throw 'Build LightCapture.exe first with build.ps1.' }
$testProcess = Start-Process -FilePath $executable -ArgumentList @('--self-test', ('"' + $report + '"')) -PassThru -Wait -WindowStyle Hidden
if (Test-Path -LiteralPath $report) { Get-Content -LiteralPath $report }
if ($testProcess.ExitCode -ne 0) { throw "Light Capture self-tests failed with exit code $($testProcess.ExitCode)." }
if (-not (Test-Path -LiteralPath $report)) { throw 'Self-tests did not produce a report.' }
