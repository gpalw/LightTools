$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$a=[Reflection.Assembly]::LoadFile((Resolve-Path bin\LightTools.exe).Path)
$t=$a.GetType('LightTools.ClockReader')
$read=$t.GetMethod('Read',[Reflection.BindingFlags]'Static,NonPublic')
foreach($font in 'Arial','Consolas','Segoe UI'){
 foreach($sample in '02:35','1:09','00:07','12:58','00:00','02:60','1234','MENU'){
 $f=[Drawing.Font]::new($font,18,[Drawing.FontStyle]::Bold,[Drawing.GraphicsUnit]::Pixel)
 $b=[Drawing.Bitmap]::new(62,28)
 $g=[Drawing.Graphics]::FromImage($b);$g.Clear([Drawing.Color]::FromArgb(26,38,50))
 $g.TextRenderingHint='AntiAliasGridFit'
 $g.DrawString($sample,$f,[Drawing.Brushes]::White,2,2)
 $g.Dispose()
 $v=$read.Invoke($null,@($b,'mm:ss'))
 $expected=@{'02:35'=155;'1:09'=69;'00:07'=7;'12:58'=778;'00:00'=0}
 if($expected.ContainsKey($sample)){if($expected[$sample] -ne $v){throw "$font $sample => $v"}}elseif($v -ne -1){throw 'false positive'}
 "$font $sample => $v"
 $b.Dispose();$f.Dispose()
 }
}
$parse=$t.GetMethod('Parse',[Reflection.BindingFlags]'Static,NonPublic')
foreach($case in @(@('02:35','mm:ss',155),@('1:02:35','hh:mm:ss',3755),@('剩余 2：35','剩余 mm:ss',155),@('2分5秒','m分s秒',125),@('35秒','s秒',35),@('35','s',35),@('02:35 1:00','mm:ss',-1),@('1:60:30','hh:mm:ss',-1),@('3:05','m:ss',185),@('35s','s秒',-1))){
 if($parse.Invoke($null,@($case[0],$case[1])) -ne $case[2]){throw $case[0]}
}
'PASS parse'
