using System;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.IO;
using Path = System.Windows.Shapes.Path;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

public class Countdown {
    readonly Stopwatch watch = new Stopwatch();
    readonly DispatcherTimer pulse = new DispatcherTimer();
    int duration = 120, style;
    readonly string config = System.IO.Path.Combine(LightTools.Program.DataDir, "timer.txt");
    TextBox minutes, secondsBox;
    ComboBox styles;
    Grid settings, face;
    Border panel;
    bool resume, repeat, queue, loop;
    int delay=3, index;
    double originalLeft, originalTop;
    readonly Stopwatch waiting=new Stopwatch(), transition=new Stopwatch();
    TextBox list, delayBox;
    CheckBox autoBox, queueBox, loopBox;
    sealed class Entry {
        public string Name;
        public int Length;
    }
    Entry[] entries=new Entry[0];
    string sequence="02:00 专注\r\n00:30 休息";
    int Current { get { return queue ? entries[index].Length : duration; } }
    bool synced;
    internal string Format="mm:ss";
    ComboBox formatBox;
    internal int Revision;
    internal bool InSettings { get { return settings.Visibility==Visibility.Visible; } }
    internal event Action<bool> ReadScreen;
    internal void SyncTime(int value,double latency) {
        Begin(0,true);
        synced=true;
        pulse.Interval=TimeSpan.FromMilliseconds(40);
        scale=Math.Max(1,value); target=Math.Max(0,value-latency);
        Render();
    }
    internal void AlignTick(int seconds,double age) {
        if(!synced || done || !watch.IsRunning) return;
        target=watch.Elapsed.TotalSeconds+Math.Max(0,seconds-age);
        Render();
    }
    internal void Report(string message) {
        Get<TextBlock>("feedback").Text=message;
        var note=Get<Border>("toast");
        note.Opacity=1;
        note.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(350)) {BeginTime=TimeSpan.FromSeconds(2.5)});
    }
    bool HasNext { get { return !synced && (queue ? index+1<entries.Length || loop : repeat); } }
    bool resumeWait;
    bool alarming;
    static readonly Brush red = new SolidColorBrush(Color.FromRgb(255,93,106));
    double target, scale;
    TextBox step;
    public Window View { get { return window; } }
    bool done;
    Window window;
    TextBlock digits, hint;
    Border bar;
    static readonly Brush mint = new SolidColorBrush(Color.FromRgb(82,230,195));
    static readonly Brush orange = new SolidColorBrush(Color.FromRgb(255,177,88));

    public Countdown() {
        window = (Window)System.Windows.Markup.XamlReader.Parse(@"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
 Title='轻计时' Width='226' Height='231' WindowStyle='None' AllowsTransparency='True'
 Background='Transparent' ResizeMode='NoResize' Topmost='True' FontFamily='Microsoft YaHei UI' Foreground='White'>
 <Window.Resources>
  <Style TargetType='Button'>
   <Setter Property='Cursor' Value='Hand'/>
   <Setter Property='Foreground' Value='#C6D4E6'/>
   <Setter Property='Background' Value='Transparent'/>
   <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
    <Border Background='{TemplateBinding Background}' CornerRadius='7'><ContentPresenter VerticalAlignment='Center' HorizontalAlignment='Center'/></Border>
    <ControlTemplate.Triggers>
     <Trigger Property='IsMouseOver' Value='True'><Setter Property='Background' Value='#243550'/></Trigger>
     <Trigger Property='IsPressed' Value='True'><Setter Property='Background' Value='#334763'/></Trigger>
    </ControlTemplate.Triggers>
   </ControlTemplate></Setter.Value></Setter>
  </Style>
 </Window.Resources>
 <Border Name='panel' Background='#142034' CornerRadius='16' BorderBrush='#41516A' BorderThickness='1' Padding='8'>
  <Grid>
   <Grid.RowDefinitions><RowDefinition Height='29'/><RowDefinition/><RowDefinition Height='40'/></Grid.RowDefinitions>
   <Grid>
    <StackPanel Name='drag' Background='Transparent' Margin='0,0,123,0' Orientation='Horizontal' Cursor='SizeAll' ToolTip='按住拖动'>
     <Ellipse Width='7' Height='7' Fill='#52E6C3' Margin='10,0,7,0'/>
     <TextBlock Name='title' MaxWidth='66' TextTrimming='CharacterEllipsis' Text='轻计时' VerticalAlignment='Center' Foreground='#C6D4E6'/>
    </StackPanel>
    <Button Name='scan' HorizontalAlignment='Right' Margin='0,0,96,0' Width='28' FontFamily='Segoe MDL2 Assets' Content='&#xE722;' ToolTip='读取游戏时间 Alt+T · 右键重新框选 Alt+Shift+T'/>
    <Button Name='options' HorizontalAlignment='Right' Margin='0,0,64,0' Width='30' FontFamily='Segoe MDL2 Assets' Content='&#xE713;' ToolTip='计时设置'/>
    <Button Name='reset' HorizontalAlignment='Right' Margin='0,0,32,0' Width='30' FontFamily='Segoe MDL2 Assets' Content='&#xE72C;' ToolTip='重置'/>
    <Button Name='quit' HorizontalAlignment='Right' Width='30' FontFamily='Segoe MDL2 Assets' Content='&#xE711;' ToolTip='关闭'/>
   </Grid>
   <Button Name='toggle' Grid.Row='1'>
    <StackPanel Width='208' Height='144'>
     <Grid Name='face' Height='116' RenderTransformOrigin='0.5,0.5'>
      <Grid.RenderTransform><ScaleTransform/></Grid.RenderTransform>
      <Grid Name='ring' Width='110' Height='110'>
       <Ellipse Stroke='#32445C' StrokeThickness='6'/>
       <Path Name='arc' StrokeThickness='6' StrokeStartLineCap='Round' StrokeEndLineCap='Round'/>
      </Grid>
      <Canvas Name='glass' Width='64' Height='92' HorizontalAlignment='Left' Margin='10,0,0,0'>
       <Path Fill='#203950' Stroke='#7DA0B8' StrokeThickness='2' Data='M8,6 Q8,31 30,46 Q8,61 8,86 L56,86 Q56,61 34,46 Q56,31 56,6 Z'/>
       <Path Name='upper'/>
       <Path Name='lower'/>
       <Line Name='stream' X1='32' X2='32' Y1='45' Y2='83' StrokeThickness='2'/>
       <Path Stroke='#D3E4F0' StrokeThickness='5' StrokeStartLineCap='Round' StrokeEndLineCap='Round' Data='M5,5 H59 M5,87 H59'/>
      </Canvas>
      <StackPanel Name='flip' Orientation='Horizontal' HorizontalAlignment='Center' VerticalAlignment='Center'>
       <Border Name='card0' Width='83' Height='78' CornerRadius='10' Background='#30445E' RenderTransformOrigin='0.5,0.5'>
        <Border.RenderTransform><ScaleTransform/></Border.RenderTransform>
        <Grid>
         <TextBlock Name='value0' FontSize='52' FontWeight='Bold' FontFamily='Consolas' VerticalAlignment='Center' TextAlignment='Center'/>
         <Border Height='2' Background='#142034'/>
        </Grid>
       </Border>
       <TextBlock Text=':' FontSize='34' Margin='4,0' VerticalAlignment='Center' Foreground='#94AAC3'/>
       <Border Name='card1' Width='83' Height='78' CornerRadius='10' Background='#30445E' RenderTransformOrigin='0.5,0.5'>
        <Border.RenderTransform><ScaleTransform/></Border.RenderTransform>
        <Grid>
         <TextBlock Name='value1' FontSize='52' FontWeight='Bold' FontFamily='Consolas' VerticalAlignment='Center' TextAlignment='Center'/>
         <Border Height='2' Background='#142034'/>
        </Grid>
       </Border>
      </StackPanel>
      <TextBlock Name='digits' FontFamily='Consolas' FontWeight='Bold' VerticalAlignment='Center' TextAlignment='Center' Foreground='White'/>
      <Border Name='track' Width='186' Height='5' VerticalAlignment='Bottom' Margin='0,0,0,12' Background='#35465F' CornerRadius='3'>
       <Border Name='bar' HorizontalAlignment='Left' CornerRadius='3'/>
      </Border>
     </Grid>
     <TextBlock Name='hint' FontSize='13' Margin='0,1,0,0' TextAlignment='Center'/>
    </StackPanel>
   </Button>
   <StackPanel Grid.Row='2' Orientation='Horizontal' HorizontalAlignment='Center' VerticalAlignment='Center' Height='32'>
    <Button Name='minus' Width='47' Background='#293D58' FontSize='20' Content='−' ToolTip='减少时间（−）'/>
    <Border Background='#0D1728' CornerRadius='7' Margin='6,0' Width='80'>
     <Grid>
      <TextBlock Name='placeholder' Text='5' Foreground='#95A8BF' HorizontalAlignment='Center' VerticalAlignment='Center' Margin='0,0,20,0' FontSize='16'/>
      <TextBox Name='step' MaxLength='4' Margin='2,0,22,0' TextAlignment='Center' VerticalContentAlignment='Center' Foreground='White' Background='Transparent' BorderThickness='0' CaretBrush='White' FontSize='16' ToolTip='每次加减的秒数，留空默认 5 秒'/>
      <TextBlock Text='秒' HorizontalAlignment='Right' Margin='0,0,9,0' VerticalAlignment='Center' Foreground='#95A8BF'/>
     </Grid>
    </Border>
    <Button Name='plus' Width='47' Background='#293D58' FontSize='20' Content='+' ToolTip='增加时间（+）'/>
   </StackPanel>
   <Border Name='toast' Grid.Row='1' VerticalAlignment='Bottom' Height='29' CornerRadius='6' Background='#223A53' Opacity='0' IsHitTestVisible='False'>
    <TextBlock Name='feedback' FontSize='12' Foreground='White' HorizontalAlignment='Center' VerticalAlignment='Center'/>
   </Border>
   <Grid Name='settings' Grid.Row='1' Grid.RowSpan='2' Background='#142034' Visibility='Collapsed'>
    <StackPanel Margin='8,3'>
     <StackPanel.Resources>
      <Style TargetType='TextBox'>
       <Setter Property='Foreground' Value='White'/><Setter Property='Background' Value='#0C1728'/>
       <Setter Property='BorderBrush' Value='#495F77'/><Setter Property='CaretBrush' Value='White'/>
      </Style>
      <Style TargetType='CheckBox'><Setter Property='Foreground' Value='#E2EFF9'/><Setter Property='VerticalContentAlignment' Value='Center'/></Style>
     </StackPanel.Resources>
     <TextBlock Text='单次计时 · 默认时长' Foreground='#AEBFD0'/>
     <StackPanel Orientation='Horizontal' Margin='0,5,0,9'>
      <TextBox Name='minutes' Width='62' MaxLength='2' FontSize='17' TextAlignment='Center' Height='30' VerticalContentAlignment='Center'/>
      <TextBlock Text='分' Margin='7,0,14,0' VerticalAlignment='Center'/>
      <TextBox Name='seconds' Width='62' MaxLength='2' FontSize='17' TextAlignment='Center' Height='30' VerticalContentAlignment='Center'/>
      <TextBlock Text='秒' Margin='7,0,0,0' VerticalAlignment='Center'/>
     </StackPanel>
     <ComboBox Name='styles' Height='29' VerticalContentAlignment='Center' Foreground='#142034'>
      <ComboBoxItem Content='进度条'/><ComboBoxItem Content='沙漏'/><ComboBoxItem Content='圆环'/><ComboBoxItem Content='翻页钟'/>
     </ComboBox>
     <StackPanel Orientation='Horizontal' Margin='0,10,0,9'>
      <CheckBox Name='auto' Content='自动重新计时' VerticalAlignment='Center' Width='130'/>
      <TextBlock Text='间隔' VerticalAlignment='Center'/>
      <TextBox Name='delay' Width='51' Height='27' Margin='6,0' MaxLength='4' TextAlignment='Center' VerticalContentAlignment='Center'/>
      <TextBlock Text='秒' VerticalAlignment='Center'/>
     </StackPanel>
     <TextBlock Foreground='#AEBFD0' FontSize='11' Text='间隔也适用于队列，填 0 立即开始下一项'/>
     <Border Height='1' Background='#374861' Margin='0,12'/>
     <Grid Height='28'>
      <CheckBox Name='queue' Content='队列计时' VerticalAlignment='Center'/>
      <CheckBox Name='loop' Content='循环' Margin='105,0,0,0' VerticalAlignment='Center'/>
      <Button Name='pomodoro' Width='80' HorizontalAlignment='Right' Background='#293D58' Content='番茄钟预设' ToolTip='填入 4 轮专注，替换下方列表，保存后生效'/>
     </Grid>
     <TextBlock Foreground='#AEBFD0' FontSize='11' Margin='0,7' Text='每行一项，填写 分:秒 或秒数，名称可省略'/>
     <TextBox Name='list' Height='108' AcceptsReturn='True' VerticalScrollBarVisibility='Auto' Padding='7,4' FontSize='14' MaxLength='6000'/>
     <Border Height='1' Background='#374861' Margin='0,10'/>
     <TextBlock Text='游戏读时 · 识别格式（可直接输入）' Foreground='#AEBFD0'/>
     <ComboBox Name='format' Height='28' Margin='0,5' IsEditable='True' IsTextSearchEnabled='False' Foreground='#142034' VerticalContentAlignment='Center'><ComboBox.Resources><Style TargetType='TextBox'><Setter Property='Foreground' Value='#142034'/></Style></ComboBox.Resources></ComboBox>
     <TextBlock FontSize='11' Foreground='#BCCDE0' Text='h 时  m 分  s 秒 · 例如 剩余 mm:ss'/>
     <TextBlock FontSize='11' Foreground='#52E6C3' Margin='0,4,0,0' Name='keyInfo' Text='Alt+T 读取  ·  Alt+Shift+T 重选区域'/>
     <TextBlock Name='notice' FontSize='11' Margin='0,7' Foreground='#BCCDE0' Text='修改时长会重置本轮计时'/>
     <Grid Height='32'>
      <Button Name='cancel' Width='120' HorizontalAlignment='Left' Background='#293D58' Content='取消'/>
      <Button Name='save' Width='130' HorizontalAlignment='Right' Background='#52E6C3' Foreground='#102238' FontWeight='Bold' Content='保存'/>
     </Grid>
    </StackPanel>
   </Grid>
  </Grid>
 </Border>
</Window>");
        InitSettings();
        Get<Button>("scan").Click+=delegate { if(ReadScreen!=null) ReadScreen(false); };
        Get<Button>("scan").PreviewMouseRightButtonUp+=delegate(object sender,MouseButtonEventArgs e) { e.Handled=true; if(!InSettings && ReadScreen!=null) ReadScreen(true); };
        var area = SystemParameters.WorkArea;
        window.Left = area.Right - window.Width - 24;
        window.Top = area.Top + 32;
        digits = (TextBlock)window.FindName("digits");
        hint = (TextBlock)window.FindName("hint");
        bar = (Border)window.FindName("bar");
        step = (TextBox)window.FindName("step");
        var placeholder = (TextBlock)window.FindName("placeholder");
        step.TextChanged += delegate {
            string clean = System.Text.RegularExpressions.Regex.Replace(step.Text, "[^0-9]", "");
            if(clean!=step.Text) { step.Text=clean; step.CaretIndex=clean.Length; }
            placeholder.Visibility=clean.Length==0 ? Visibility.Visible : Visibility.Hidden;
        };
        step.LostKeyboardFocus += delegate { if(step.Text.Trim('0').Length==0) step.Clear(); };
        window.Closed += delegate { pulse.Stop(); waiting.Stop(); Alarm(false); };
        ((Button)window.FindName("plus")).Click += delegate { Adjust(1); };
        ((Button)window.FindName("minus")).Click += delegate { Adjust(-1); };
        window.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
            if (settings.IsVisible) {
                if(e.Key==Key.Escape && !formatBox.IsDropDownOpen && !styles.IsDropDownOpen) { CloseOptions(); e.Handled=true; }
                else if(e.Key==Key.Enter && !styles.IsDropDownOpen && !formatBox.IsDropDownOpen && Keyboard.FocusedElement is TextBox && !list.IsKeyboardFocused) { Save(); e.Handled=true; }
                return;
            }
            if ((Keyboard.Modifiers & ~ModifierKeys.Shift)!=0) return;
            if(e.Key==Key.Add || e.Key==Key.OemPlus) Adjust(1);
            else if(e.Key==Key.Subtract || e.Key==Key.OemMinus) Adjust(-1);
            else if(e.Key==Key.Enter && step.IsKeyboardFocused) ((Button)window.FindName("toggle")).Focus();
            else return;
            e.Handled=true;
        };
        ((Button)window.FindName("quit")).Click += delegate { window.Close(); };
        ((Button)window.FindName("reset")).Click += delegate { Begin(0,false); Render(); };
        ((Button)window.FindName("toggle")).Click += delegate {
            Revision++;
            if(done) Begin(HasNext ? NextIndex() : 0,true);
            else if (watch.IsRunning) { watch.Stop(); pulse.Stop(); }
            else {

                watch.Start(); pulse.Start();
            }
            Render();
        };
        ((StackPanel)window.FindName("drag")).MouseLeftButtonDown += delegate { if(Mouse.LeftButton==MouseButtonState.Pressed) window.DragMove(); };
        pulse.Interval = TimeSpan.FromMilliseconds(100);
        pulse.Tick += delegate { Render(); };
        Render();
    }
    int NextIndex() { return queue ? (index+1)%entries.Length : 0; }
    void Begin(int position, bool start) {
        Revision++; synced=false; pulse.Interval=TimeSpan.FromMilliseconds(100);
        pulse.Stop(); waiting.Reset(); transition.Reset(); watch.Reset(); done=false;
        index=position; target=scale=Current;
        if(start) { watch.Start(); pulse.Start(); }
    }
    void Adjust(int sign) {
        Revision++;
        int amount;
        if(!int.TryParse(step.Text,out amount) || amount==0) amount=5;
        double elapsed=watch.Elapsed.TotalSeconds;
        double next=Math.Max(0,Math.Min(synced ? 359999 : 5999,Math.Max(0,target-elapsed)+sign*amount));
        if(next>0 && done) { bool wasSynced=synced; Begin(index,false); synced=wasSynced; elapsed=0; }
        target=elapsed+next;
        scale=watch.ElapsedTicks==0 ? Math.Max(1,next) : Math.Max(scale,next);
        Render();
    }
    void Render() {
        double left = Math.Max(0, target-watch.Elapsed.TotalSeconds);
        if (left==0 && !done) {
            done=true; pulse.Stop(); watch.Stop();
            System.Media.SystemSounds.Exclamation.Play();
            if(HasNext) { waiting.Restart(); pulse.Start(); }
        }
        if(done && HasNext && waiting.IsRunning && waiting.Elapsed.TotalSeconds>=delay) {
            Begin(NextIndex(),true);
            if(delay==0) transition.Restart();
            left=target;
        }
        int seconds=(int)Math.Ceiling(left);
        digits.Text=synced && scale>=3600 ? String.Format("{0:00}:{1:00}:{2:00}",seconds/3600,seconds/60%60,seconds%60) : String.Format("{0:00}:{1:00}",seconds/60,seconds%60);
        hint.Text=done ? "时间到 · 点击再来一次" : watch.IsRunning ? "点击暂停" : watch.ElapsedTicks==0 ? "点击开始" : "已暂停 · 点击继续";
        var title=Get<TextBlock>("title");
        title.Text=synced ? "游戏计时" : queue ? String.Format("{0}/{1} {2}",index+1,entries.Length,entries[index].Name) : repeat ? "轻计时 · 自动" : "轻计时";
        title.ToolTip=title.Text;
        if(done && HasNext) hint.Text=String.Format("{0} 秒后{1} · 点击立即开始",Math.Max(0,Math.Ceiling(delay-waiting.Elapsed.TotalSeconds)),queue ? "下一项" : "重计");
        else if(done && synced) hint.Text="时间到 · Alt+T 重新读取";
        else if(done && queue) hint.Text="队列完成 · 点击重新开始";
        Brush accent=done ? red : left<=10 ? orange : mint;
        digits.Foreground=!done && left<=10 ? accent : Brushes.White;
        hint.Foreground=bar.Background=accent;
        bool flash=watch.IsRunning && transition.IsRunning && transition.ElapsedMilliseconds<1050;
        if(done || flash) hint.Foreground=digits.Foreground=Brushes.White;
        Draw(Math.Min(1,left/scale),accent);
        Alarm((done || flash) && settings.Visibility!=Visibility.Visible);
    }
    T Get<T>(string name) where T:FrameworkElement { return (T)window.FindName(name); }

    void InitSettings() {
        panel=Get<Border>("panel");
        face=Get<Grid>("face");
        settings=Get<Grid>("settings");
        minutes=Get<TextBox>("minutes");
        secondsBox=Get<TextBox>("seconds");
        styles=Get<ComboBox>("styles");
        formatBox=Get<ComboBox>("format");
        formatBox.ItemsSource=new[]{"mm:ss","hh:mm:ss","s","s秒","m分s秒","剩余 mm:ss","mm:ss 剩余"};
        list=Get<TextBox>("list"); delayBox=Get<TextBox>("delay");
        autoBox=Get<CheckBox>("auto"); queueBox=Get<CheckBox>("queue"); loopBox=Get<CheckBox>("loop");
        queueBox.Checked+=delegate { Mode(true); };
        queueBox.Unchecked+=delegate { Mode(false); };
        Get<Button>("pomodoro").Click+=delegate {
            queueBox.IsChecked=true;
            list.Text="25:00 专注 1\r\n05:00 短休息\r\n25:00 专注 2\r\n05:00 短休息\r\n25:00 专注 3\r\n05:00 短休息\r\n25:00 专注 4\r\n15:00 长休息";
            delayBox.Text="0";
            list.ScrollToHome();
            Get<TextBlock>("notice").Text="4 轮专注 · 短休 5 分钟，长休 15 分钟";
        };
        try {
            if(File.Exists(config)) {
                string[] parts=File.ReadAllLines(config);
                int d,s;
                if(parts.Length>=2 && int.TryParse(parts[0],out d) && d>=1 && d<=5999 &&
                   int.TryParse(parts[1],out s) && s>=0 && s<4) { duration=d; style=s; }
                if(parts.Length>=7 && int.TryParse(parts[2],out d) && d>=0 && d<=9999) {
                    delay=d; repeat=parts[3]=="1"; loop=parts[5]=="1";
                    int first=6;
                    if(parts[6].StartsWith("format=")) {
                        string saved=parts[6].Substring(7);
                        if(LightTools.ClockReader.Valid(saved)) Format=saved;
                        first=7;
                    }
                    sequence=String.Join("\r\n",parts,first,parts.Length-first);
                    queue=parts[4]=="1" && ParseList(sequence,out entries)==0;
                }
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        target=scale=Current;
        Get<Button>("options").Click+=delegate {
            if(settings.Visibility==Visibility.Visible) { CloseOptions(); return; }
            Revision++; Get<Button>("scan").IsEnabled=false;
            resume=watch.IsRunning; resumeWait=waiting.IsRunning; waiting.Stop();
            originalLeft=window.Left; originalTop=window.Top;
            window.Width=300; window.Height=573; formatBox.Text=Format;
            var screen=System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(window).Handle).WorkingArea;
            var source=PresentationSource.FromVisual(window);
            if(source!=null) {
                var matrix=source.CompositionTarget.TransformFromDevice;
                window.Left=Math.Max(screen.Left*matrix.M11,Math.Min(originalLeft,screen.Right*matrix.M11-window.Width));
                window.Top=Math.Max(screen.Top*matrix.M22,Math.Min(originalTop,screen.Bottom*matrix.M22-window.Height));
            }
            delayBox.Text=delay.ToString(); autoBox.IsChecked=repeat;
            queueBox.IsChecked=queue; loopBox.IsChecked=loop; list.Text=sequence;
            Mode(queue);
            Get<TextBlock>("title").Text="计时设置";
            watch.Stop(); pulse.Stop(); Alarm(false);
            minutes.Text=(duration/60).ToString("00");
            secondsBox.Text=(duration%60).ToString("00");
            styles.SelectedIndex=style;
            Get<TextBlock>("notice").Text="更改模式、时长或队列后从头开始";
            settings.Visibility=Visibility.Visible;
            Get<Button>("reset").IsEnabled=Get<Button>("toggle").IsEnabled=false;
            Get<Button>("plus").IsEnabled=Get<Button>("minus").IsEnabled=false;
            step.IsEnabled=false;
            minutes.Focus(); minutes.SelectAll();
        };
        Get<Button>("cancel").Click+=delegate { CloseOptions(); };
        Get<Button>("save").Click+=delegate { Save(); };
    }
    void Mode(bool enabled) {
        autoBox.IsEnabled=minutes.IsEnabled=secondsBox.IsEnabled=!enabled;
        list.IsEnabled=loopBox.IsEnabled=enabled;
        list.Opacity=enabled ? 1 : 0.5;
        autoBox.Opacity=enabled ? 0.5 : 1;
    }
    static int ParseList(string input,out Entry[] result) {
        var items=new System.Collections.Generic.List<Entry>();
        result=new Entry[0];
        int line=0;
        foreach(string row in input.Split('\n')) {
            line++;
            if(String.IsNullOrWhiteSpace(row)) continue;
            var match=System.Text.RegularExpressions.Regex.Match(row.Trim(),@"^([0-9]{1,4})(?:[:：]([0-9]{1,2}))?(?:\s+(.+))?$");
            if(!match.Success) return line;
            int value=int.Parse(match.Groups[1].Value);
            if(match.Groups[2].Success) {
                int sec=int.Parse(match.Groups[2].Value);
                if(sec>59) return line;
                value=60*value+sec;
            }
            if(value<1 || value>5999) return line;
            items.Add(new Entry {Length=value,Name=match.Groups[3].Success ? match.Groups[3].Value : "计时"});
        }
        result=items.ToArray();
        return result.Length==0 ? 1 : 0;
    }
    void Save() {
        int m,s;
        var notice=Get<TextBlock>("notice");
        bool useQueue=queueBox.IsChecked==true;
        if(useQueue) { m=duration/60; s=duration%60; }
        else if(!int.TryParse("0"+minutes.Text.Trim(),out m) || !int.TryParse("0"+secondsBox.Text.Trim(),out s)
           || m>99 || s>59 || m+s==0) {
            notice.Text="请输入 00:01 至 99:59"; return;
        }
        int value=m*60+s, gap;
        if(!int.TryParse(delayBox.Text,out gap) || gap<0 || gap>9999) { notice.Text="间隔请填写 0 至 9999 秒"; return; }
        Entry[] parsed;
        string rows=list.Text.Trim();
        int error=ParseList(rows,out parsed);
        if(error!=0) {
            if(useQueue) { notice.Text="请检查第 "+error+" 行，例如 02:00 专注"; return; }
            rows=sequence;
        }
        bool auto=autoBox.IsChecked==true, cycle=loopBox.IsChecked==true;
        try {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(config));
            if(!LightTools.ClockReader.Valid(formatBox.Text)) { notice.Text="格式示例：mm:ss、hh:mm:ss 或 s"; return; }
            File.WriteAllLines(config,new[]{value.ToString(),styles.SelectedIndex.ToString(),gap.ToString(),auto?"1":"0",useQueue?"1":"0",cycle?"1":"0","format="+formatBox.Text.Trim(),rows});
        } catch(IOException) { notice.Text="写入失败，请检查存储空间"; return; }
          catch(UnauthorizedAccessException) { notice.Text="无法写入设置文件"; return; }
        Format=formatBox.Text.Trim(); style=styles.SelectedIndex;
        bool reset=queue!=useQueue || (useQueue ? rows!=sequence : value!=duration);
        duration=value; delay=gap; queue=useQueue; entries=parsed; sequence=rows; repeat=auto; loop=cycle;
        if(reset) { Begin(0,false); resume=resumeWait=false; }
        else if(done && !HasNext) { waiting.Reset(); resumeWait=false; }
        else if(done && HasNext) resumeWait=true;
        CloseOptions();
    }
    void CloseOptions() {
        window.Width=226; window.Height=231; window.Left=originalLeft; window.Top=originalTop;
        Get<Button>("scan").IsEnabled=true;
        settings.Visibility=Visibility.Collapsed;
        Get<Button>("reset").IsEnabled=Get<Button>("toggle").IsEnabled=true;
        Get<Button>("plus").IsEnabled=Get<Button>("minus").IsEnabled=step.IsEnabled=true;
        if(resumeWait) { waiting.Start(); pulse.Start(); }
        if(resume) { watch.Start(); pulse.Start(); }
        Get<Button>("toggle").Focus();
        Render();
    }
    void Alarm(bool on) {
        if(on==alarming) return;
        alarming=on;
        var transform=(ScaleTransform)face.RenderTransform;
        var bg=new SolidColorBrush(Color.FromRgb(20,32,52));
        panel.Background=bg;
        var half=TimeSpan.FromMilliseconds(610);
        var zoom=new DoubleAnimation(0.94,1.065,half) {
            AutoReverse=true, RepeatBehavior=RepeatBehavior.Forever,
            EasingFunction=new SineEase { EasingMode=EasingMode.EaseInOut }
        };
        transform.BeginAnimation(ScaleTransform.ScaleXProperty,on ? zoom : null);
        transform.BeginAnimation(ScaleTransform.ScaleYProperty,on ? zoom : null);
        if(on) bg.BeginAnimation(SolidColorBrush.ColorProperty,
            new ColorAnimation(Color.FromRgb(50,19,35),Color.FromRgb(154,20,41),half) {
                AutoReverse=true, RepeatBehavior=RepeatBehavior.Forever
            });
    }
    void Show(string name,bool visible) {
        Get<FrameworkElement>(name).Visibility=visible ? Visibility.Visible : Visibility.Collapsed;
    }
    void Draw(double ratio, Brush accent) {
        Show("track",style==0); Show("glass",style==1); Show("ring",style==2);
        Show("flip",style==3); Show("digits",style!=3);
        digits.FontSize=style==0 ? 54 : style==1 ? 40 : 30;
        if(digits.Text.Length>5) digits.FontSize=style==0 ? 36 : style==1 ? 26 : 19;
        digits.Margin=new Thickness(style==1 ? 80 : 0,0,0,style==0 ? 10 : 0);
        if(style==0) bar.Width=186*ratio;
        if(style==1) {
            var upper=Get<Path>("upper"); var lower=Get<Path>("lower");
            var stream=Get<Line>("stream");
            upper.Fill=lower.Fill=stream.Stroke=accent;
            double h=34*Math.Sqrt(ratio), w=h*0.52;
            upper.Data=new PathGeometry(new[]{new PathFigure(new Point(32,45),
                new PathSegment[]{new LineSegment(new Point(32-w,45-h),true),
                                  new LineSegment(new Point(32+w,45-h),true)},true)});
            double pile=32*(1-ratio);
            lower.Data=new PathGeometry(new[]{new PathFigure(new Point(13,82),
                new PathSegment[]{new LineSegment(new Point(32,82-pile),true),
                                  new LineSegment(new Point(51,82),true)},true)});
            stream.Y2=82-pile;
            Show("stream",watch.IsRunning);
        }
        if(style==2) {
            var arc=Get<Path>("arc");
            arc.Stroke=accent;
            double angle=ratio*Math.PI*2;
            arc.Data=ratio>=1 ? (Geometry)new EllipseGeometry(new Point(55,55),52,52) :
                ratio<=0 ? Geometry.Empty : new PathGeometry(new[]{new PathFigure(new Point(55,3),
                new PathSegment[]{new ArcSegment(new Point(55+52*Math.Sin(angle),55-52*Math.Cos(angle)),
                    new Size(52,52),0,ratio>0.5,SweepDirection.Clockwise,true)},false)});
        }
        if(style==3) {
            for(int i=0;i<2;i++) {
                var text=Get<TextBlock>("value"+i);
                text.Foreground=digits.Foreground;
                bool longTime=digits.Text.Length>5;
                text.FontSize=longTime && i==0 ? 26 : 52;
                string next=i==0 ? digits.Text.Substring(0,digits.Text.Length-3) : digits.Text.Substring(digits.Text.Length-2);
                if(text.Text==next) continue;
                text.Text=next;
                var transform=(ScaleTransform)Get<Border>("card"+i).RenderTransform;
                transform.BeginAnimation(ScaleTransform.ScaleYProperty,
                    new DoubleAnimation(0.12,1,TimeSpan.FromMilliseconds(240)) {
                        EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}
                    });
            }
        }
    }
}
