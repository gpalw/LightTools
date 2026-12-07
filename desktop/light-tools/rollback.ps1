param([Parameter(Mandatory=$true)][string]$BackupDirectory)
$ErrorActionPreference = 'Stop'
$backupDir = [IO.Path]::GetFullPath($BackupDirectory)
$manifest = Get-Content -LiteralPath (Join-Path $backupDir 'manifest.json') -Raw | ConvertFrom-Json
$installDir = [IO.Path]::GetFullPath($manifest.InstallDirectory)
$startupDir = [IO.Path]::GetFullPath($manifest.StartupDirectory)
$hostExe = Join-Path $installDir 'LightTools.exe'
if (Test-Path -LiteralPath $hostExe) {
    $running = @(Get-Process LightTools -ErrorAction SilentlyContinue | Where-Object Path -EQ $hostExe)
    if ($running.Count -gt 0) { Start-Process -FilePath $hostExe -ArgumentList '--quit' -WindowStyle Hidden -Wait; foreach ($process in $running) { if (-not $process.WaitForExit(30000)) { throw 'LightTools is still saving. Rollback stopped.' } } }
}
foreach ($name in @('LightTools','LightCapture','LightAudio')) {
    $saved = Join-Path $backupDir ($name+'.exe')
    if (Test-Path -LiteralPath $saved) { Copy-Item -LiteralPath $saved -Destination (Join-Path $installDir ($name+'.exe')) -Force }
    $savedLink = Join-Path $backupDir ($name+'.lnk')
    $currentLink = Join-Path $startupDir ($name+'.lnk')
    if (Test-Path -LiteralPath $savedLink) { Copy-Item -LiteralPath $savedLink -Destination $currentLink -Force }
    elseif (Test-Path -LiteralPath $currentLink) { Remove-Item -LiteralPath $currentLink }
}
foreach ($name in @('LightTools','LightCapture','LightAudio')) { if (Test-Path -LiteralPath (Join-Path $backupDir ($name+'.lnk'))) { Start-Process -FilePath (Join-Path $installDir ($name+'.exe')) -ArgumentList '--startup' -WindowStyle Hidden } }
Write-Output 'Restored the backed-up executables and startup shortcuts. Captures, recordings and API settings were not reverted.'
