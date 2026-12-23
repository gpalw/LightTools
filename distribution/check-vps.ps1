$ErrorActionPreference='Stop'
$received=Invoke-RestMethod https://liangwendev.com/lt
if($received -isnot [string] -or $received.Trim() -cne (Get-Content vps\lt -Raw).Trim()){throw 'remote content mismatch'}
[void][scriptblock]::Create($received)
$PSVersionTable.PSVersion.ToString()+' verified'
