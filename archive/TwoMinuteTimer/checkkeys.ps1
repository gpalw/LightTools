. .\inspect.ps1 轻计时
Add-Type 'using System;using System.Runtime.InteropServices;public class TimerCheck{[DllImport("user32.dll")]public static extern bool PostMessage(IntPtr h,int msg,int k,int l);}'
function TimerControl($name){$win.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$name))}
$h=[IntPtr]$win.Current.NativeWindowHandle
$step=(TimerControl step).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
if((TimerControl digits).Current.Name -ne '02:00' -or $step.Current.Value){exit}
(TimerControl toggle).SetFocus()
function SendTimerKey($key){[void][TimerCheck]::PostMessage($h,256,$key,1);[void][TimerCheck]::PostMessage($h,257,$key,1);Start-Sleep -Milliseconds 200;(TimerControl digits).Current.Name}
SendTimerKey 107
$step.SetValue('12')
SendTimerKey 189
SendTimerKey 187
$step.SetValue('')
SendTimerKey 109
