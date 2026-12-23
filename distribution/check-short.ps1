$ErrorActionPreference='Stop'
$received=Invoke-RestMethod https://github.com/gpalw/LightTools/releases/latest/download/i.txt
if($received -isnot [string] -or $received.Trim() -cne (Get-Content dist\1.3.0\i.txt -Raw).Trim()){throw 'remote content mismatch'}
[void][scriptblock]::Create($received)
$PSVersionTable.PSVersion.ToString()+' verified'
