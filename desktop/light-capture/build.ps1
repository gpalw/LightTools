param([string]$OutputDirectory = 'bin')
$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw '.NET Framework 4.x compiler was not found.' }
$outputDir = if ([System.IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory } else { Join-Path $projectRoot $OutputDirectory }
New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
$sourceFiles = @(@('src','..\shared\ui') | ForEach-Object { Get-ChildItem -LiteralPath (Join-Path $projectRoot $_) -Filter '*.cs' } | ForEach-Object FullName)
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /warn:4 /codepage:65001 "/win32manifest:$(Join-Path $projectRoot 'app.manifest')" "/out:$(Join-Path $outputDir 'LightCapture.exe')" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Net.Http.dll /reference:System.Security.dll /reference:System.Web.Extensions.dll $sourceFiles
if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $LASTEXITCODE" }
Write-Output (Join-Path $outputDir 'LightCapture.exe')
