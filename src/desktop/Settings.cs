using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

public partial class Desktop {
    public class Preferences {
        public bool CloseToTray,StartHidden;
        public bool AutoSync=true,ShowWidget=true;
        public int Seconds=30;
    }
    Preferences options=new Preferences();
    readonly string settingsPath=Path.Combine(Root,"data","settings.json");
    static readonly int[] intervals={30,60,120,300,600};
    static string IntervalLabel(int seconds){return seconds<60?seconds+" 秒":seconds/60+" 分钟";}
    bool updating,workerStarted,exiting;
    Forms.NotifyIcon tray;
    Forms.ContextMenuStrip trayMenu;
    System.Drawing.Icon trayIcon;
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName="Aitle.StudyPlan";
    static string LaunchCommand {get{return "\""+typeof(Desktop).Assembly.Location+"\"";}}
    static bool LaunchEnabled(){
        using(var key=Registry.CurrentUser.OpenSubKey(RunKey))
            return key!=null && String.Equals(key.GetValue(RunName) as string,LaunchCommand,StringComparison.OrdinalIgnoreCase);
    }
    static void LaunchAtLogin(bool enabled){
        using(var key=Registry.CurrentUser.CreateSubKey(RunKey)){
            if(enabled)key.SetValue(RunName,LaunchCommand);
            else if(LaunchEnabled())key.DeleteValue(RunName,false);
        }
    }
    void Notice(string message){
        Text("SettingsNotice",message);Show("SettingsNotice",!String.IsNullOrEmpty(message));
    }
    void SaveSettings(){
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
            string temp=settingsPath+".tmp";
            File.WriteAllText(temp,json.Serialize(options));
            if(File.Exists(settingsPath))File.Replace(temp,settingsPath,null);
            else File.Move(temp,settingsPath);
        }catch(Exception ex){
            Notice("未能保存设置，"+ex.Message);
            Text("Status","未能保存设置，"+ex.Message);
        }
    }
    void ConfigureSync(){
        if(data==null)return;
        timer.Stop();
        timer.Interval=TimeSpan.FromSeconds(options.Seconds);
        if(options.AutoSync)timer.Start();
        SyncStatus();
    }
    void SyncStatus(){
        Text("Status","上次同步    "+data.@checked+"       ·       "+
            (options.AutoSync?"每 "+IntervalLabel(options.Seconds)+" 自动更新":"自动同步已关闭")+saveWarning);
    }
    void WidgetChanged(){
        if(options.ShowWidget!=widget.Enabled){
            options.ShowWidget=widget.Enabled;
            SaveSettings();
        }
        UpdateSettings();
    }
    void Switch(string name,Action<bool> apply){
        var toggle=Find<ToggleButton>(name);
        RoutedEventHandler change=delegate{
            if(updating)return;
            Notice("");
            try{apply(toggle.IsChecked==true);}
            catch(Exception ex){Notice("设置未生效，"+ex.Message);}
            UpdateSettings();
        };
        toggle.Checked+=change;toggle.Unchecked+=change;
    }
    void UpdateSettings(){
        updating=true;
        try{
            Find<ToggleButton>("CloseToTray").IsChecked=options.CloseToTray;
            Find<ToggleButton>("StartHidden").IsChecked=options.StartHidden;
            Find<ToggleButton>("AutoSync").IsChecked=options.AutoSync;
            var interval=Find<ComboBox>("SyncInterval");
            interval.SelectedIndex=Array.IndexOf(intervals,options.Seconds);
            interval.IsEnabled=options.AutoSync;
            bool ready=widget!=null && data!=null;
            Find<ToggleButton>("ShowWidget").IsChecked=options.ShowWidget;
            Find<ToggleButton>("LockWidget").IsChecked=ready && widget.Locked;
            Find<ToggleButton>("HideFullscreen").IsChecked=ready && widget.HideOnFullscreen;
            Find<ToggleButton>("LockWidget").IsEnabled=ready;
            Find<ToggleButton>("HideFullscreen").IsEnabled=ready;
            UpdateWidgetButton();
            try{Find<ToggleButton>("LaunchAtLogin").IsChecked=LaunchEnabled();}
            catch(Exception){Find<ToggleButton>("LaunchAtLogin").IsEnabled=false;}
        }finally{updating=false;}
    }
    void SettingsKey(object sender,KeyEventArgs e){
        if(e.Key==Key.Escape && Find<DockPanel>("SettingsPage").IsVisible){
            ShowSettings(false);e.Handled=true;
        }
    }
    void ShowSettings(bool open){
        if(removal!=null)return;
        if(open){
            Notice("");
            UpdateSettings();
            Find<ScrollViewer>("SettingsScroll").ScrollToTop();
        }
        Show("AppBody",!open);Show("SettingsPage",open);
        Find<Button>(open?"SettingsBack":"OpenSettings").Focus();
    }

    void OpenLocation(string target){
        try{Process.Start(new ProcessStartInfo(target){UseShellExecute=true});}
        catch(Exception ex){Notice("无法打开，"+ex.Message);}
    }
    void RestoreWindow(bool settings){
        if(closed)return;
        window.Show();
        if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;
        window.Activate();
        ShowSettings(settings);
    }
    void DisposeTray(){
        if(tray!=null){tray.Visible=false;tray.Dispose();tray=null;}
        if(trayMenu!=null){trayMenu.Dispose();trayMenu=null;}
        if(trayIcon!=null){trayIcon.Dispose();trayIcon=null;}
    }
    void SetupTray(){
        try{
            using(var stream=typeof(Desktop).Assembly.GetManifestResourceStream("Aitle.ico"))
            using(var original=new System.Drawing.Icon(stream,32,32))
                trayIcon=(System.Drawing.Icon)original.Clone();
            trayMenu=new Forms.ContextMenuStrip{ShowImageMargin=false};
            trayMenu.Items.Add("打开主界面",null,delegate{RestoreWindow(false);});
            var toggle=trayMenu.Items.Add("显示浮窗",null,delegate{ToggleWidget();});
            var sync=trayMenu.Items.Add("立即同步",null,async delegate{if(data!=null)await Run(()=>Sync(false));});
            var settings=trayMenu.Items.Add("设置",null,delegate{RestoreWindow(true);});
            trayMenu.Items.Add(new Forms.ToolStripSeparator());
            trayMenu.Items.Add("彻底退出",null,delegate{
                exiting=true;
                window.Dispatcher.BeginInvoke(new Action(window.Close));
            });
            trayMenu.Opening+=delegate{
                toggle.Text=widget!=null && widget.Enabled?"隐藏浮窗":"显示浮窗";
                toggle.Enabled=data!=null && widget!=null;
                sync.Enabled=data!=null && !busy;
                settings.Enabled=removal==null;
            };
            tray=new Forms.NotifyIcon{Text="学习计划",Icon=trayIcon,ContextMenuStrip=trayMenu,Visible=true};
            tray.MouseDoubleClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)RestoreWindow(false);};
            window.Closing+=(s,e)=>{
                if(exiting || !options.CloseToTray || tray==null || !tray.Visible)return;
                e.Cancel=true;
                window.Hide();
            };
        }catch(Exception){
            DisposeTray();
            foreach(string name in new[]{"StartHidden","CloseToTray"}){
                var button=Find<ToggleButton>(name);
                button.IsEnabled=false;button.ToolTip="系统托盘不可用";
                ToolTipService.SetShowOnDisabled(button,true);
            }
        }
    }
    void LoadSettings(){
        try{
            if(File.Exists(settingsPath))
                options=json.Deserialize<Preferences>(File.ReadAllText(settingsPath))??new Preferences();
        }catch(Exception){options=new Preferences();}
        if(!intervals.Contains(options.Seconds))options.Seconds=30;
    }
    void SetupSettings(){
        LoadSettings();
        var interval=Find<ComboBox>("SyncInterval");
        interval.ItemsSource=intervals.Select(IntervalLabel).ToArray();
        UpdateSettings();
        interval.SelectionChanged+=delegate{
            if(updating || interval.SelectedIndex<0)return;
            options.Seconds=intervals[interval.SelectedIndex];ConfigureSync();SaveSettings();
        };
        Switch("CloseToTray",value=>{options.CloseToTray=value;SaveSettings();});
        Switch("StartHidden",value=>{options.StartHidden=value;SaveSettings();});
        Switch("LaunchAtLogin",LaunchAtLogin);
        Switch("AutoSync",value=>{options.AutoSync=value;ConfigureSync();SaveSettings();});
        Switch("ShowWidget",value=>{
            if(widget!=null && data!=null)ToggleWidget();
            else {options.ShowWidget=value;SaveSettings();}
        });
        Switch("LockWidget",value=>widget.Locked=value);
        Switch("HideFullscreen",value=>widget.HideOnFullscreen=value);
        Find<Button>("OpenSettings").Click+=delegate{ShowSettings(true);};
        Find<Button>("SettingsBack").Click+=delegate{ShowSettings(false);};
        Find<Button>("OpenData").Click+=delegate{OpenLocation(Path.Combine(Root,"data"));};
        Find<Button>("ClearArtwork").Click+=async delegate{
            if(busy){Notice("正在同步，请稍后再试");return;}
            await Run(async delegate{
                await Request(new {path="/clear-artwork"});
                if(data!=null){data.image=null;Artwork();}
                Notice("已清理视频封面缓存");
            });
        };
        Text("AppVersion","版本 "+typeof(Desktop).Assembly.GetName().Version.ToString(3));

        Find<Button>("Credits").Click+=delegate{
            bool reveal=!Find<StackPanel>("CreditList").IsVisible;
            Show("CreditList",reveal);Find<Button>("Credits").Content=reveal?"收起":"查看";
            if(reveal)Find<ScrollViewer>("SettingsScroll").ScrollToEnd();
        };
        Find<Button>("GlassSource").Click+=delegate{OpenLocation("https://github.com/bilalgursen/liquid-glass");};
        Find<Button>("OpenLicenses").Click+=delegate{OpenLocation(Path.Combine(Root,"resources"));};
    }
}
