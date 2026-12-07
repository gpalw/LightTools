param([string]$OutputDirectory = 'bin')
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$outputDir = if ([IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory } else { Join-Path $PSScriptRoot $OutputDirectory }
New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
$sources = @('src','..\light-capture\src','..\light-audio\src','..\shared\ui') | ForEach-Object { Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot $_) -Filter '*.cs' } | Where-Object { $_.Name -ne 'AssemblyInfo.cs' } | ForEach-Object FullName
& $compiler /nologo /target:winexe /main:LightTools.Program /platform:x64 /optimize+ /warn:4 /codepage:65001 "/win32manifest:$(Join-Path $PSScriptRoot 'app.manifest')" "/out:$(Join-Path $outputDir 'LightTools.exe')" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Net.Http.dll /reference:System.Security.dll /reference:System.Web.Extensions.dll $sources
if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $LASTEXITCODE" }
foreach ($legacy in @('LightCapture','LightAudio')) {
    & $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$(Join-Path $outputDir ($legacy + '.exe'))" /reference:System.dll /reference:System.Core.dll /reference:System.Windows.Forms.dll (Join-Path $PSScriptRoot 'compat\Launcher.cs')
    if ($LASTEXITCODE -ne 0) { throw "Compatibility launcher compilation failed: $legacy" }
}
Write-Output (Join-Path $outputDir 'LightTools.exe')
