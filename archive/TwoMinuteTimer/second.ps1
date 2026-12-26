. .\inspect.ps1 轻计时
Add-Type 'using System;using System.Runtime.InteropServices;public class TimerCheck{[DllImport("user32.dll")]public static extern bool PostMessage(IntPtr h,int msg,int k,int l);}'
function TimerControl($name){$win.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$name))}
$h=[IntPtr]$win.Current.NativeWindowHandle
$step=(TimerControl step).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
((TimerControl reset).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern)).Invoke(); Start-Sleep -Milliseconds 300
(TimerControl toggle).SetFocus()
function SendTimerKey($key){(TimerControl toggle).SetFocus();Start-Sleep -Milliseconds 100;[void][TimerCheck]::PostMessage($h,256,$key,1);[void][TimerCheck]::PostMessage($h,257,$key,1);Start-Sleep -Milliseconds 200;(TimerControl digits).Current.Name}
SendTimerKey 107
$step.SetValue('12')
SendTimerKey 189
SendTimerKey 187
$step.SetValue('')
SendTimerKey 109
; ((TimerControl reset).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern)).Invoke()
