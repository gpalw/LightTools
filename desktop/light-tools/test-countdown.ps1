$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework
$a=[Reflection.Assembly]::LoadFile((Resolve-Path bin\LightTools.exe).Path)
$a.GetType('LightTools.Program').GetField('DataDir','Static,NonPublic').SetValue($null,(Join-Path $PWD ('artifacts\timer-preview-'+[guid]::NewGuid())))
$c=[Activator]::CreateInstance($a.GetType('Countdown'))
$w=$c.View
$w.Left=-3000
$w.ShowActivated=$false
$w.Show()
function PressButton($id){$w.FindName($id).RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent)); $w.Left=-3000}
function WaitFrame($ms){$frame=New-Object Windows.Threading.DispatcherFrame;$t=New-Object Windows.Threading.DispatcherTimer;$t.Interval=[timespan]::FromMilliseconds($ms);$t.Add_Tick({$frame.Continue=$false});$t.Start();[Windows.Threading.Dispatcher]::PushFrame($frame);$t.Stop()}
function Snapshot($name){
 WaitFrame 300
 $w.UpdateLayout()
 $bmp=[Windows.Media.Imaging.RenderTargetBitmap]::new($w.Width,$w.Height,96,96,[Windows.Media.PixelFormats]::Pbgra32)
 $bmp.Render($w)
 $enc=New-Object Windows.Media.Imaging.PngBitmapEncoder
 $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
 $file=[IO.File]::Create((Join-Path $PWD "artifacts\timer-$name.png"));$enc.Save($file);$file.Close()
}
function VerifyState($id,$pattern){
 $timeout=[Diagnostics.Stopwatch]::StartNew()
 while($w.FindName($id).Text -notmatch $pattern -and $timeout.ElapsedMilliseconds -lt 5000){WaitFrame 30}
 $actual=$w.FindName($id).Text
 if($actual -notmatch $pattern){throw "$id expected $pattern got $actual"}
 Write-Output "PASS $actual"
}
PressButton options
Snapshot settings
$w.FindName('minutes').Text='0';$w.FindName('seconds').Text='1';$w.FindName('auto').IsChecked=$true;$w.FindName('delay').Text='1'
PressButton save
PressButton toggle
WaitFrame 150
VerifyState hint '秒后重计'
Snapshot alarm
WaitFrame 150
VerifyState hint '点击暂停'
PressButton reset
PressButton options
PressButton pomodoro
Snapshot preset
if($w.FindName('list').LineCount -ne 8){throw 'preset'}
$w.FindName('list').Text='00:60';PressButton save
VerifyState notice '第 1 行'
$w.FindName('list').Text="1 工作`r`n00:01 休息";PressButton save
VerifyState title '1/2 工作'
PressButton toggle
WaitFrame 150
VerifyState title '2/2 休息'
WaitFrame 150
VerifyState hint '队列完成'
PressButton reset
PressButton options
$w.FindName('loop').IsChecked=$true;PressButton save
PressButton toggle
WaitFrame 150
VerifyState title '2/2'
WaitFrame 150
VerifyState title '1/2'
VerifyState hint '点击暂停'
PressButton reset
PressButton options
PressButton pomodoro
PressButton save
VerifyState title '1/8'
VerifyState digits '25:00'
foreach($i in 0..3){
 PressButton options
 $w.FindName('styles').SelectedIndex=$i;PressButton save
 Snapshot $i
}
$w.Close()
$c=[Activator]::CreateInstance($a.GetType('Countdown'))
$w=$c.View
VerifyState title '1/8'
VerifyState digits '25:00'
if($w.FindName('flip').Visibility -ne 'Visible'){throw 'persist'}
$w.Close()
'PASS'
