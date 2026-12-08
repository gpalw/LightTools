param(
    [string]$OutputDirectory = 'artifacts/release',
    [string]$ToolDirectory = 'artifacts/inno-6.7.2'
)
$ErrorActionPreference = 'Stop'
$version = & (Join-Path $PSScriptRoot 'version.ps1')
$numericVersion = $version.Split('-')[0] + '.0'
$toolDir = if ([IO.Path]::IsPathRooted($ToolDirectory)) { $ToolDirectory } else { Join-Path $PSScriptRoot $ToolDirectory }
$outputDir = if ([IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory } else { Join-Path $PSScriptRoot $OutputDirectory }
New-Item -ItemType Directory -Path $toolDir,$outputDir -Force | Out-Null

function Get-VerifiedFile($Url, $Path, $Sha256) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        $download = $Path + '.' + [Guid]::NewGuid().ToString('N') + '.tmp'
        try {
            Invoke-WebRequest -UseBasicParsing -Uri $Url -OutFile $download
            if ((Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash -ne $Sha256) {
                throw "Checksum mismatch downloading $Url"
            }
            [IO.File]::Move($download, $Path)
        }
        finally {
            if (Test-Path -LiteralPath $download) { Remove-Item -LiteralPath $download }
        }
    }
    if ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ne $Sha256) {
        throw "Cached build tool failed checksum verification: $Path"
    }
}

$compilerInstaller = Join-Path $toolDir 'innosetup-6.7.2.exe'
Get-VerifiedFile 'https://github.com/jrsoftware/issrc/releases/download/is-6_7_2/innosetup-6.7.2.exe' $compilerInstaller '9F27F8386E554EB093336A1CA5C2DCACB7DBF04AB020889491D7AC53C38A12FF'
$messages = Join-Path $toolDir 'ChineseSimplified.isl'
Get-VerifiedFile 'https://raw.githubusercontent.com/jrsoftware/issrc/a8c2b1ea7b21bd1f0c93a7e289ba1f018ad5d328/Files/Languages/Unofficial/ChineseSimplified.isl' $messages '7D544B9BB1D142CFA11F2E5D3CC8ABE2E55F8E066C5124E3772675AA236E1278'

$portable = Join-Path $toolDir 'Inno Setup'
$compiler = Join-Path $portable 'ISCC.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $arguments = '/PORTABLE=1 /CURRENTUSER /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOICONS /DIR="' + $portable + '"'
    $process = Start-Process -FilePath $compilerInstaller -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $compiler)) {
        throw "Preparing the portable Inno Setup compiler failed: $($process.ExitCode)."
    }
}

$setup = Join-Path $outputDir "LightTools-Setup-$version.exe"
if (Test-Path -LiteralPath $setup) { throw "Installer already exists: $setup" }
& $compiler "/DBuildVersion=$version" "/DNumericVersion=$numericVersion" "/DChineseMessages=$messages" "/O$outputDir" (Join-Path $PSScriptRoot 'setup.iss') | Write-Host
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $setup -PathType Leaf)) {
    throw "Compiling the LightTools installer failed: $LASTEXITCODE."
}
if ([Diagnostics.FileVersionInfo]::GetVersionInfo($setup).ProductVersion.Trim() -cne $version) {
    throw 'Installer version does not match VERSION.'
}
$setup
