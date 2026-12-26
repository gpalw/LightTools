$ErrorActionPreference='Stop'
# WScript expands existing 8.3 paths (e.g. RUNNER~1) when reading links.
$r=[IO.Path]::GetFullPath($env:LT_ROOT)
$agent=Join-Path $r 'LightUpdater.exe'
$w=New-Object -ComObject WScript.Shell
$menu=Join-Path ([Environment]::GetFolderPath('Programs')) '轻工具'
$startup=Join-Path ([Environment]::GetFolderPath('Startup')) 'LightTools-Update.lnk'
function Set-LightLink($path,$argument){
 # WScript.Shell can lose Unicode characters in the .lnk filename on save.
 # Write under an ASCII name and let .NET publish the original Unicode path.
 $stage=Join-Path $r ([guid]::NewGuid().ToString('N')+'.lnk')
 try{
  $exists=[IO.File]::Exists($path)
  if($exists){
   [IO.File]::Copy($path,$stage)
   if($w.CreateShortcut($stage).TargetPath -ne $agent){throw 'Shortcut belongs to another installation'}
  }
  $link=$w.CreateShortcut($stage)
  $link.TargetPath=$agent
  $link.Arguments=$argument
  $link.WorkingDirectory=$r
  $link.Save()
  if($exists){[IO.File]::Copy($stage,$path,$true)}
  else{[IO.File]::Copy($stage,$path)}
 }finally{
  if([IO.File]::Exists($stage)){[IO.File]::Delete($stage)}
 }
}
if($env:LT_OP -eq 'refresh'){
 $startupApp=Join-Path ([Environment]::GetFolderPath('Startup')) 'LightTools.lnk'
 if(![IO.File]::Exists($startupApp) -or ![IO.File]::Exists($agent)){return}
 if([IO.File]::GetAttributes($startupApp) -band [IO.FileAttributes]::ReparsePoint){return}
 $link=$w.CreateShortcut($startupApp)
 if($link.Arguments -cne '--startup' -or ![IO.Path]::IsPathRooted($link.TargetPath)){return}
 $target=[IO.Path]::GetFullPath($link.TargetPath)
 $prefix=(Join-Path $r 'versions.d')+'\'
 if(!$target.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){return}
 $relative=$target.Substring($prefix.Length)
 if($relative -notmatch '^([0-9]+\.[0-9]+\.[0-9]+)\\LightTools\.exe$'){return}
 foreach($part in $Matches[1].Split('.')){
  [uint32]$n=0
  if(![uint32]::TryParse($part,[ref]$n) -or $part -cne $n.ToString()){return}
 }
 $link.TargetPath=$agent
 $link.WorkingDirectory=$r
 $link.Save()
 return
}
if($env:LT_OP -eq 'install'){
 New-Item -Path $menu -ItemType Directory -Force|Out-Null
 Set-LightLink (Join-Path $menu '轻工具.lnk') '--open'
 Set-LightLink (Join-Path $menu '轻计时.lnk') '--timer'
 Set-LightLink (Join-Path $menu '检查更新.lnk') '--check'
 Set-LightLink (Join-Path $menu '暂停自动更新.lnk') '--pause'
 Set-LightLink (Join-Path $menu '恢复自动更新.lnk') '--resume'
 Set-LightLink (Join-Path $menu '回退上一版.lnk') '--rollback'
 $desk=Join-Path ([Environment]::GetFolderPath('Desktop')) '轻工具.lnk'
 if(!(Test-Path -LiteralPath $desk)){Set-LightLink $desk '--open'}
}
if(Test-Path (Join-Path $r 'disabled')){
 if((Test-Path $startup) -and $w.CreateShortcut($startup).TargetPath -eq $agent){Remove-Item -LiteralPath $startup}
}else{Set-LightLink $startup '--watch'}
