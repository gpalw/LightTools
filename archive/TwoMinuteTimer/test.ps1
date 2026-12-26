$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework
$a=[Reflection.Assembly]::LoadFile((Resolve-Path TwoMinuteTimer.exe).Path)
$t=$a.GetType('Countdown')
$c=[Activator]::CreateInstance($t)
function ReadTimerField($name){$t.GetField($name,'NonPublic,Instance').GetValue($c)}
$w=ReadTimerField window
function PushTimerButton($name){$w.FindName($name).RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))}
function CheckTimer($time,$message){if((ReadTimerField digits).Text -ne $time -or (ReadTimerField hint).Text -ne $message){throw (ReadTimerField hint).Text}; "$time $message"}
$w.Measure([Windows.Size]::new(226,151))
$w.Arrange([Windows.Rect]::new(0,0,226,151))
$w.UpdateLayout()
PushTimerButton plus
CheckTimer '02:05' '点击开始'
$w.FindName('step').Text='12'
PushTimerButton minus
CheckTimer '01:53' '点击开始'
$w.FindName('step').Clear()
PushTimerButton reset
if(!$w.Topmost){throw 'topmost'}
CheckTimer '02:00' '点击开始'
PushTimerButton toggle
Start-Sleep -Milliseconds 1100
PushTimerButton toggle
CheckTimer '01:59' '已暂停 · 点击继续'
PushTimerButton toggle
CheckTimer '01:59' '点击暂停'
PushTimerButton reset
CheckTimer '02:00' '点击开始'
$sw=ReadTimerField watch
[Diagnostics.Stopwatch].GetField('elapsed','Instance,NonPublic').SetValue($sw,[long]([Diagnostics.Stopwatch]::Frequency*120))
$t.GetMethod('Render',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($c,$null)
CheckTimer '00:00' '时间到 · 点击再来一次'
PushTimerButton toggle
CheckTimer '02:00' '点击暂停'
$w.Close()
