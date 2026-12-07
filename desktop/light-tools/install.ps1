param([Parameter(Mandatory=$true)][string]$InstallDirectory)
$ErrorActionPreference = 'Stop'
$installDir = [IO.Path]::GetFullPath($InstallDirectory)
$dataDir = Join-Path $env:LOCALAPPDATA 'LightTools'
$backupDir = Join-Path $dataDir ('Backups\' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
$startupDir = [Environment]::GetFolderPath('Startup')
New-Item -ItemType Directory -Path $installDir,$backupDir -Force | Out-Null
foreach ($name in @('LightTools','LightCapture','LightAudio')) {
    $exe = Join-Path $installDir ($name + '.exe')
    $link = Join-Path $startupDir ($name + '.lnk')
    if (Test-Path -LiteralPath $exe) { Copy-Item -LiteralPath $exe -Destination $backupDir }
    if (Test-Path -LiteralPath $link) { Copy-Item -LiteralPath $link -Destination $backupDir }
}
foreach ($product in @('LightTools','LightCapture')) {
    $api = Join-Path $env:LOCALAPPDATA ($product + '\ai-settings.json')
    if (Test-Path -LiteralPath $api) { Copy-Item -LiteralPath $api -Destination (Join-Path $backupDir ($product + '-ai-settings.encrypted.json')) }
}
@{ InstallDirectory=$installDir; StartupDirectory=$startupDir; Created=(Get-Date -Format o) } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $backupDir 'manifest.json') -Encoding UTF8
& (Join-Path $PSScriptRoot 'build.ps1') | Write-Output
foreach ($name in @('LightTools','LightAudio','LightCapture')) {
    $exe = Join-Path $installDir ($name + '.exe')
    $running = @(Get-Process -Name $name -ErrorAction SilentlyContinue | Where-Object Path -EQ $exe)
    if ($running.Count -gt 0) {
        Start-Process -FilePath $exe -ArgumentList '--quit' -WindowStyle Hidden -Wait
        foreach ($process in $running) { if (-not $process.WaitForExit(30000)) { throw "Could not close $name safely. No forced termination was performed. Backup: $backupDir" } }
    }
}
foreach ($name in @('LightTools','LightCapture','LightAudio')) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot ('bin\'+$name+'.exe')) -Destination (Join-Path $installDir ($name+'.exe')) -Force }
$hostExe = Join-Path $installDir 'LightTools.exe'
$registration = Start-Process -FilePath $hostExe -ArgumentList '--enable-startup' -WindowStyle Hidden -Wait -PassThru
if ($registration.ExitCode -ne 0) { throw "Startup registration failed. Backup: $backupDir" }
$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut((Join-Path $startupDir 'LightTools.lnk'))
if ($link.TargetPath -ne $hostExe -or $link.Arguments -ne '--startup') { throw "Startup target did not validate. Backup: $backupDir" }
[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($link)
[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell)
foreach ($name in @('LightCapture','LightAudio')) { $legacyLink = Join-Path $startupDir ($name+'.lnk'); if (Test-Path -LiteralPath $legacyLink) { Remove-Item -LiteralPath $legacyLink } }
Start-Process -FilePath $hostExe -ArgumentList '--startup' -WindowStyle Hidden
Write-Output "Installed: $hostExe"
Write-Output "Backup: $backupDir"
Write-Output 'The legacy executables now forward to LightTools. Existing captures, recordings and encrypted API settings were preserved.'
