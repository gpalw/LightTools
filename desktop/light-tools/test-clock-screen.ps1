$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,System.Drawing,System.Windows.Forms
$a=[Reflection.Assembly]::LoadFile((Resolve-Path bin\LightTools.exe).Path)
$dir=New-Item -ItemType Directory -Path ("artifacts\clock-"+[Guid]::NewGuid())
$a.GetType('LightTools.Program').GetField('DataDir','Static,NonPublic').SetValue($null,$dir.FullName)
$kind=$a.GetType('LightTools.TimerTool')
$flag=[Reflection.BindingFlags]'Instance,NonPublic'
$script:sample=''
$provider=[Func[Drawing.Rectangle,Drawing.Bitmap]]{
 param($area)
 if($area.Left -ne 140 -or $area.Top -ne 145){throw 'wrong area'}
 if($script:phase){
  if($script:phase.ElapsedMilliseconds -ge 350){$script:sample='02:34'}else{$script:sample='02:35'}
 }
 $b=[Drawing.Bitmap]::new($area.Width,$area.Height,[Drawing.Imaging.PixelFormat]::Format32bppRgb)
 $g=[Drawing.Graphics]::FromImage($b)
 $g.Clear([Drawing.Color]::FromArgb(26,38,50))
 $g.TextRenderingHint='AntiAliasGridFit'
 $g.DrawString($script:sample,$font,[Drawing.Brushes]::White,10,5)
 $g.Dispose()
 return $b
}
$tool=$kind.GetConstructors($flag)[0].Invoke(@($provider))
$font=[Drawing.Font]::new('Arial',32,[Drawing.FontStyle]::Bold,[Drawing.GraphicsUnit]::Pixel)
function WaitRead($ms){$sw=[Diagnostics.Stopwatch]::StartNew();while($sw.ElapsedMilliseconds -lt $ms){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 10}}
try{
$kind.GetMethod('EnsureTimer',$flag).Invoke($tool,@($false))
$kind.GetField('timer',$flag).GetValue($tool).View.Left=-3000
@(140,145,120,49) | Set-Content (Join-Path $dir.FullName 'timer-region.txt')
foreach($sample in '02:35','01:09','MENU'){
 $script:sample=$sample
 $kind.GetMethod('Sync',$flag).Invoke($tool,@($false))
 if($sample -eq 'MENU'){WaitRead 950}else{WaitRead 450}
 $w=$kind.GetField('timer',$flag).GetValue($tool).View
 $actual=$w.FindName('digits').Text
 "$sample -> $actual "+$w.FindName('feedback').Text
 if($sample -ne 'MENU' -and $actual -ne $sample){throw 'mismatch'}
 if($sample -eq 'MENU' -and $actual -notmatch '^01:0[78]$'){throw 'failure did not preserve timer'}
}
$script:phase=[Diagnostics.Stopwatch]::StartNew()
$kind.GetMethod('Sync',$flag).Invoke($tool,@($false))
WaitRead 850
$c=$kind.GetField('timer',$flag).GetValue($tool)
$target=$c.GetType().GetField('target',$flag).GetValue($c)
$actual=$w.FindName('digits').Text
"phase test: $actual adjusted target $target"
if($actual -ne '02:34' -or $target -gt 154.60){throw 'tick alignment failed'}
$pickerType=$a.GetType('LightTools.LiveTimerPicker')
$picker=[Activator]::CreateInstance($pickerType,$true)
$picker.Location=[Drawing.Point]::new(-5000,100)
$picker.Size=[Drawing.Size]::new(600,500)
$picker.Show()
$pickerType.GetMethod('OnMouseDown',$flag).Invoke($picker,@([Windows.Forms.MouseEventArgs]::new('Left',1,160,90,0)))
$pickerType.GetMethod('OnMouseUp',$flag).Invoke($picker,@([Windows.Forms.MouseEventArgs]::new('Left',1,40,41,0)))
$area=$pickerType.GetField('Result',$flag).GetValue($picker)
"selection test: $area"
if($area.Width -ne 120 -or $area.Height -ne 49){throw 'selection'}
}finally{$tool.Dispose();$font.Dispose()}
