using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using IOPath=System.IO.Path;
using System.Runtime.InteropServices;
using System.Windows.Threading;

internal sealed class ProgressWidgetWindow : Window {
    readonly Func<Progress[]> read;
    readonly Action<Episode> play;
    readonly ControlTemplate dotTemplate=new ControlTemplate(typeof(Button)){
        VisualTree=new FrameworkElementFactory(typeof(ContentPresenter))
    };
    readonly string positionFile;
    readonly StackPanel list=new StackPanel();
    readonly DispatcherTimer timer=new DispatcherTimer();
    Point dragStart;
    bool locked;
    readonly string lockFile;
    readonly string modeFile;
    bool hideOnFullscreen;
    readonly Button lockButton,modeButton;
    public event Action Changed;
    public bool Enabled {get{return timer.IsEnabled;}}
    public bool Locked {get{return locked;} set{SetLocked(lockButton,value);SaveLock();Notify();}}
    public bool HideOnFullscreen {get{return hideOnFullscreen;} set{
        hideOnFullscreen=value;UpdateMode();SaveMode();UpdateVisibility();Notify();
    }}
    void Notify(){if(Changed!=null)Changed();}
    DateTime nextRefresh;
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left,Top,Right,Bottom; }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Rect rect);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct MonitorInfo { public int Size; public Rect Monitor; public Rect Work; public uint Flags; }
    public ProgressWidgetWindow(Func<Progress[]> source,string root,Action<Episode> playEpisode){
        read=source;play=playEpisode;positionFile=IOPath.Combine(root,"data","widget-position.txt");
        lockFile=IOPath.Combine(root,"data","widget-lock.txt");
        modeFile=IOPath.Combine(root,"data","widget-display-mode.txt");
        Title="学习计划"; Width=286; MinHeight=100; MaxHeight=520;
        WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true; Background=Brushes.Transparent; ShowInTaskbar=false; Topmost=true;
        var shell=new Border{Background=new SolidColorBrush(Color.FromArgb(244,255,255,255)),
            BorderBrush=new SolidColorBrush(Color.FromArgb(230,220,220,225)),BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(18),Padding=new Thickness(14,12,14,10)};
        var rootPanel=new DockPanel();
        var header=new DockPanel{Margin=new Thickness(0,0,0,8)};
        var title=new TextBlock{Text="学习进度",FontSize=16,FontWeight=FontWeights.SemiBold};
        lockButton=new Button{Content="锁定",Width=48,Height=24,Padding=new Thickness(0),FontSize=11,
            Background=Brushes.Transparent,BorderThickness=new Thickness(0),Foreground=Brushes.Gray};
        lockButton.Click+=(s,e)=>Locked=!Locked;
        modeButton=new Button{Width=84,Height=24,Padding=new Thickness(0),FontSize=11,
            Background=Brushes.Transparent,BorderThickness=new Thickness(0),Foreground=Brushes.Gray};
        modeButton.Click+=(s,e)=>HideOnFullscreen=!HideOnFullscreen;
        var close=new Button{Content="×",Width=24,Height=24,Padding=new Thickness(0),FontSize=18,
            Background=Brushes.Transparent,BorderThickness=new Thickness(0),Foreground=Brushes.Gray};
        close.Click+=(s,e)=>{Stop();Notify();};
        DockPanel.SetDock(close,Dock.Right);DockPanel.SetDock(lockButton,Dock.Right);DockPanel.SetDock(modeButton,Dock.Right);
        header.Children.Add(close);header.Children.Add(lockButton);header.Children.Add(modeButton);header.Children.Add(title);
        header.MouseLeftButtonDown+=DragDown;
        MouseMove+=DragMove;MouseLeftButtonUp+=DragUp;
        DockPanel.SetDock(header,Dock.Top);rootPanel.Children.Add(header);rootPanel.Children.Add(list);
        shell.Child=rootPanel;Content=shell;
        ShowActivated=false;
        LoadPosition();LoadLock(lockButton);LoadMode();Refresh();
        nextRefresh=DateTime.UtcNow.AddSeconds(5);timer.Interval=TimeSpan.FromMilliseconds(500);timer.Tick+=(s,e)=>{UpdateVisibility();if(DateTime.UtcNow>=nextRefresh){Refresh();nextRefresh=DateTime.UtcNow.AddSeconds(5);}};
        Closed+=(s,e)=>timer.Stop();
    }
    void DragDown(object s,MouseButtonEventArgs e){if(locked)return;if(e.ChangedButton==MouseButton.Left){dragStart=e.GetPosition(this);Mouse.Capture(this);e.Handled=true;}}
    void DragMove(object s,MouseEventArgs e){if(locked||!IsMouseCaptured)return;var p=e.GetPosition(this);Left+=p.X-dragStart.X;Top+=p.Y-dragStart.Y;}
    void DragUp(object s,MouseButtonEventArgs e){if(IsMouseCaptured){ReleaseMouseCapture();SavePosition();}}
    void LoadPosition(){try{var p=File.ReadAllText(positionFile).Split(',');Left=double.Parse(p[0]);Top=double.Parse(p[1]);return;}catch{} Left=SystemParameters.WorkArea.Right-Width-24;Top=SystemParameters.WorkArea.Top+80;}
    void SavePosition(){try{Directory.CreateDirectory(IOPath.GetDirectoryName(positionFile));File.WriteAllText(positionFile,Left+","+Top);}catch{}}
    void SetLocked(Button button,bool value){
        locked=value;button.Content=locked?"解锁":"锁定";
        list.IsEnabled=!locked;list.IsHitTestVisible=!locked;
    }
    void LoadLock(Button button){try{SetLocked(button,File.ReadAllText(lockFile)=="1");}catch{}}
    void SaveLock(){try{Directory.CreateDirectory(IOPath.GetDirectoryName(lockFile));File.WriteAllText(lockFile,locked?"1":"0");}catch{}}
    void LoadMode(){try{hideOnFullscreen=File.ReadAllText(modeFile)=="hide";}catch{}UpdateMode();}
    void UpdateMode(){modeButton.Content=hideOnFullscreen?"全屏时隐藏":"始终置顶";}
    void SaveMode(){try{Directory.CreateDirectory(IOPath.GetDirectoryName(modeFile));File.WriteAllText(modeFile,hideOnFullscreen?"hide":"always");}catch{}}
    void UpdateVisibility(){
        if(!Enabled)return;
        if(!hideOnFullscreen){if(!IsVisible)Show();return;}
        IntPtr foreground=GetForegroundWindow();
        if(foreground==IntPtr.Zero || foreground==new System.Windows.Interop.WindowInteropHelper(this).Handle || foreground==Process.GetCurrentProcess().MainWindowHandle){if(!IsVisible)Show();return;}
        bool fullscreen=IsZoomed(foreground);
        Rect rect;MonitorInfo info=new MonitorInfo{Size=Marshal.SizeOf(typeof(MonitorInfo))};
        if(GetWindowRect(foreground,out rect) && GetMonitorInfo(MonitorFromWindow(foreground,2),ref info))
            fullscreen|=rect.Left<=info.Monitor.Left && rect.Top<=info.Monitor.Top && rect.Right>=info.Monitor.Right && rect.Bottom>=info.Monitor.Bottom;
        if(fullscreen)Hide();else if(!IsVisible)Show();
    }
    public void Start(){Refresh();timer.Start();UpdateVisibility();}
    public void Stop(){timer.Stop();Hide();}
    public void Refresh(){
        list.Children.Clear();var source=read();var rows=(source==null?new Progress[0]:source.Where(x=>x.Courses.Length>0).ToArray());
        if(rows.Length==0){list.Children.Add(new TextBlock{Text="暂无科目进度",Foreground=Brushes.Gray,Margin=new Thickness(0,5,0,4)});return;}
        foreach(var row in rows){
            var panel=new Grid{Margin=new Thickness(0,0,0,14)};
            panel.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(34)});
            panel.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            var color=new[]{Color.FromRgb(35,125,235),Color.FromRgb(246,58,58),Color.FromRgb(236,151,0)}[list.Children.Count%3];
            var dot=new Grid{Width=28,Height=28,Background=Brushes.Transparent};
            // The reference mark is a colored outer ring, a white gap, and a solid colored center.
            dot.Children.Add(new Ellipse{Width=24,Height=24,Fill=new SolidColorBrush(color),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});
            dot.Children.Add(new Ellipse{Width=18,Height=18,Fill=Brushes.White,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});
            dot.Children.Add(new Ellipse{Width=14,Height=14,Fill=new SolidColorBrush(color),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});
            var episode=row.ResumeEpisode;
            bool available=episode!=null && episode.CanPlay;
            var resume=new Button{Content=dot,Template=dotTemplate,FocusVisualStyle=null,
                HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,
                IsEnabled=available,Cursor=available?Cursors.Hand:Cursors.Arrow};
            if(available){
                string hint=(row.Courses[0].current<0?"从第一集开始":"继续观看")+" · "+row.CourseName+" · "+episode.name;
                resume.ToolTip=hint;
                System.Windows.Automation.AutomationProperties.SetName(resume,hint);
                resume.Click+=delegate{if(!locked && list.IsAncestorOf(resume))play(episode);};
            }
            panel.Children.Add(resume);
            var content=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            content.Children.Add(new TextBlock{Text=row.Name,FontSize=14,FontWeight=FontWeights.SemiBold});
            content.Children.Add(new TextBlock{Text=row.Current,FontSize=11,Foreground=Brushes.Gray});
            var track=new Border{Height=6,CornerRadius=new CornerRadius(3),Background=new SolidColorBrush(Color.FromRgb(205,205,210)),Margin=new Thickness(0,5,0,0)};
            track.Child=new Border{Height=6,CornerRadius=new CornerRadius(3),Background=new SolidColorBrush(color),HorizontalAlignment=HorizontalAlignment.Left,Width=Math.Max(2,220*row.Ratio)};
            content.Children.Add(track);Grid.SetColumn(content,1);panel.Children.Add(content);list.Children.Add(panel);
        }
    }
}
