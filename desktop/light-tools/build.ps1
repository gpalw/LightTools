param([string]$OutputDirectory = 'bin')
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$outputDir = if ([IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory } else { Join-Path $PSScriptRoot $OutputDirectory }
New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
$version = & (Join-Path $PSScriptRoot 'version.ps1')
$assemblyVersion = ($version.Split('-')[0]) + '.0'
$commit = 'unknown'
$git = Get-Command git -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
$repo = Join-Path $PSScriptRoot '..\..'
if ($git -and (Test-Path -LiteralPath (Join-Path $repo '.git'))) {
    $head = & $git.Source -C $repo rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0 -or $head -cnotmatch '^[0-9a-f]{40}$') { throw 'Could not determine the source Git commit.' }
    $commit = $head.Substring(0, 12)
}
$productVersion = "$version+$commit"
$appIcon = Join-Path $PSScriptRoot 'app.ico'
$recordingIcon = Join-Path $PSScriptRoot 'recording.ico'
$generated = Join-Path $outputDir ('ProductInfo.' + [Guid]::NewGuid().ToString('N') + '.cs')
@"
using System.Reflection;
[assembly: AssemblyVersion("$assemblyVersion")]
[assembly: AssemblyFileVersion("$assemblyVersion")]
[assembly: AssemblyInformationalVersion("$productVersion")]
namespace LightTools
{
    internal static class ProductInfo
    {
        internal const string Version = "$version";
        internal const string Commit = "$commit";
    }
}
"@ | Set-Content -LiteralPath $generated -Encoding utf8
$sources = @('src','..\light-capture\src','..\light-audio\src','..\shared\ui') | ForEach-Object { Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot $_) -Filter '*.cs' } | Where-Object { $_.Name -ne 'AssemblyInfo.cs' } | ForEach-Object FullName
$fxWpf = Join-Path (Split-Path $compiler) 'WPF'
$metadata = Join-Path $env:WINDIR 'System32\WinMetadata'
$ocrRefs = @('/r:System.Runtime.WindowsRuntime.dll','/r:System.Runtime.dll','/r:System.Runtime.InteropServices.WindowsRuntime.dll')
foreach ($name in 'Foundation','Media','Graphics','Globalization','Storage') {
    $ocrRefs += "/r:$metadata\Windows.$name.winmd"
}
try {
    & $compiler @ocrRefs /nologo /target:winexe /main:LightTools.Program /platform:x64 /langversion:5 /optimize+ /warn:4 /codepage:65001 "/win32manifest:$(Join-Path $PSScriptRoot 'app.manifest')" "/win32icon:$appIcon" "/resource:$appIcon,LightTools.AppIcon" "/resource:$recordingIcon,LightTools.RecordingIcon" "/out:$(Join-Path $outputDir 'LightTools.exe')" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Net.Http.dll /reference:System.Security.dll /reference:System.Web.Extensions.dll /r:System.Xaml.dll "/r:$fxWpf\PresentationCore.dll" "/r:$fxWpf\PresentationFramework.dll" "/r:$fxWpf\WindowsBase.dll" "/r:$fxWpf\WindowsFormsIntegration.dll" $sources $generated
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $LASTEXITCODE" }
    foreach ($legacy in @('LightCapture','LightAudio')) {
        & $compiler /nologo /target:winexe /platform:x64 /langversion:5 /optimize+ /codepage:65001 "/win32icon:$appIcon" "/out:$(Join-Path $outputDir ($legacy + '.exe'))" /reference:System.dll /reference:System.Core.dll /reference:System.Windows.Forms.dll (Join-Path $PSScriptRoot 'compat\Launcher.cs') (Join-Path $PSScriptRoot 'src\ProductInfo.cs') $generated
        if ($LASTEXITCODE -ne 0) { throw "Compatibility launcher compilation failed: $legacy" }
    }
    foreach ($name in 'LightTools.exe', 'LightCapture.exe', 'LightAudio.exe') {
        $info = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $outputDir $name))
        if ($info.ProductVersion -cne $productVersion -or $info.FileVersion -cne $assemblyVersion) {
            throw "Built version metadata does not match VERSION and Git HEAD: $name"
        }
    }
}
finally {
    Remove-Item -LiteralPath $generated
}
Write-Output (Join-Path $outputDir 'LightTools.exe')
