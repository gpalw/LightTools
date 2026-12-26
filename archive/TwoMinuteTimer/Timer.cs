using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

public class Countdown {
    readonly Stopwatch watch = new Stopwatch();
    readonly DispatcherTimer pulse = new DispatcherTimer();
    const int duration = 120;
    double target = duration, scale = duration;
    TextBox step;
    public Window View { get { return window; } }
    bool done;
    Window window;
    TextBlock digits, hint;
    Border bar;
    static readonly Brush mint = new SolidColorBrush(Color.FromRgb(82,230,195));
    static readonly Brush orange = new SolidColorBrush(Color.FromRgb(255,177,88));

    [STAThread] public static void Main() {
        var app = new Application();
        var timer = new Countdown();
        app.Run(timer.window);
    }
    public Countdown() {
        window = (Window)System.Windows.Markup.XamlReader.Parse(@"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
 Title='轻计时' Width='226' Height='191' WindowStyle='None' AllowsTransparency='True'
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
 <Border Background='#142034' CornerRadius='16' BorderBrush='#41516A' BorderThickness='1' Padding='8'>
  <Grid>
   <Grid.RowDefinitions><RowDefinition Height='29'/><RowDefinition/><RowDefinition Height='40'/></Grid.RowDefinitions>
   <Grid>
    <StackPanel Name='drag' Background='Transparent' Margin='0,0,64,0' Orientation='Horizontal' Cursor='SizeAll' ToolTip='按住拖动'>
     <Ellipse Width='7' Height='7' Fill='#52E6C3' Margin='10,0,7,0'/>
     <TextBlock Text='轻计时' VerticalAlignment='Center' Foreground='#C6D4E6'/>
    </StackPanel>
    <Button Name='reset' HorizontalAlignment='Right' Margin='0,0,32,0' Width='30' FontFamily='Segoe MDL2 Assets' Content='&#xE72C;' ToolTip='重置'/>
    <Button Name='quit' HorizontalAlignment='Right' Width='30' FontFamily='Segoe MDL2 Assets' Content='&#xE711;' ToolTip='关闭'/>
   </Grid>
   <Button Name='toggle' Grid.Row='1'>
    <StackPanel Width='208' Height='104'>
     <TextBlock Name='digits' FontFamily='Consolas' FontWeight='Bold' FontSize='54' Height='64' TextAlignment='Center' Foreground='White'/>
     <Border Width='186' Height='4' Background='#35465F' CornerRadius='2'>
      <Border Name='bar' HorizontalAlignment='Left' CornerRadius='2'/>
     </Border>
     <TextBlock Name='hint' FontSize='13' Margin='0,8,0,0' TextAlignment='Center'/>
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
  </Grid>
 </Border>
</Window>");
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
        window.Closed += delegate { pulse.Stop(); };
        ((Button)window.FindName("plus")).Click += delegate { Adjust(1); };
        ((Button)window.FindName("minus")).Click += delegate { Adjust(-1); };
        window.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
            if ((Keyboard.Modifiers & ~ModifierKeys.Shift)!=0) return;
            if(e.Key==Key.Add || e.Key==Key.OemPlus) Adjust(1);
            else if(e.Key==Key.Subtract || e.Key==Key.OemMinus) Adjust(-1);
            else if(e.Key==Key.Enter && step.IsKeyboardFocused) ((Button)window.FindName("toggle")).Focus();
            else return;
            e.Handled=true;
        };
        ((Button)window.FindName("quit")).Click += delegate { window.Close(); };
        ((Button)window.FindName("reset")).Click += delegate { pulse.Stop(); watch.Reset(); target=scale=duration; done=false; Render(); };
        ((Button)window.FindName("toggle")).Click += delegate {
            if (watch.IsRunning) { watch.Stop(); pulse.Stop(); }
            else {
                if (done) { watch.Reset(); target=scale=duration; done=false; }
                watch.Start(); pulse.Start();
            }
            Render();
        };
        ((StackPanel)window.FindName("drag")).MouseLeftButtonDown += delegate { if(Mouse.LeftButton==MouseButtonState.Pressed) window.DragMove(); };
        pulse.Interval = TimeSpan.FromMilliseconds(100);
        pulse.Tick += delegate { Render(); };
        Render();
    }
    void Adjust(int sign) {
        int amount;
        if(!int.TryParse(step.Text,out amount) || amount==0) amount=5;
        double elapsed=watch.Elapsed.TotalSeconds;
        double next=Math.Max(0,Math.Min(5999,Math.Max(0,target-elapsed)+sign*amount));
        if(next>0) done=false;
        target=elapsed+next;
        scale=watch.ElapsedTicks==0 ? Math.Max(1,next) : Math.Max(scale,next);
        Render();
    }
    void Render() {
        double left = Math.Max(0, target-watch.Elapsed.TotalSeconds);
        if (left==0 && !done) {
            done=true; pulse.Stop(); watch.Stop();
            System.Media.SystemSounds.Exclamation.Play();
        }
        int seconds=(int)Math.Ceiling(left);
        digits.Text=String.Format("{0:00}:{1:00}",seconds/60,seconds%60);
        hint.Text=done ? "时间到 · 点击再来一次" : watch.IsRunning ? "点击暂停" : watch.ElapsedTicks==0 ? "点击开始" : "已暂停 · 点击继续";
        digits.Foreground=left<=10 ? orange : Brushes.White;
        hint.Foreground=bar.Background=left<=10 ? orange : mint;
        bar.Width=186*left/scale;
    }
}
