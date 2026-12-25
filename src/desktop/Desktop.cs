using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

public class Episode {
    public string name {get;set;}
    public string time {get;set;}
    public string link {get;set;}
    public bool CanPlay {get{return link!=null && link.StartsWith("https://www.bilibili.com/video/",StringComparison.Ordinal);}}
}
public class Course {
    public long at, duration, seconds;
    public int unknown;
    public string id, input, detail, estimate;
    public string title {get;set;}
    public string summary {get;set;}
    public bool active, unavailable;
    public int done, total, current;
    public Episode[] rows;
    public Course Named(string alias){
        var copy=(Course)MemberwiseClone();
        if(!String.IsNullOrWhiteSpace(alias))copy.title=alias;
        return copy;
    }
}
public class Reply {
    public string ticket;
    public bool expired;
    public long mid;
    public string error, warning, name, mobile, played, image, @checked;
    public int code,size;
    public int[] bits;
    public bool more;
    public Course[] courses, recent, list, removed;
    public string[] dismissed;
}
public partial class Desktop {
    readonly GlassTabs glassTabs;
    readonly GlassDialog removalDialog;
    ProgressWidgetWindow widget;
#if PORTABLE
    static readonly string Root=Portable.Root;
#else
    static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
#endif
    readonly string loginPath=Path.Combine(Root,"data","login.dat");
    bool restoring;
    string saveWarning="";
    class ExpiredLogin : Exception {}
    readonly Window window;
    readonly Process worker = new Process();
    readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength=32000000 };
    readonly DispatcherTimer timer = new DispatcherTimer();
    readonly List<Course> favorites = new List<Course>();
    Reply data;
    bool busy, polling, closed, picking, rendering;
    bool compact;
    int page=1;
    string favoriteWarning="";
    T Find<T>(string name) where T:FrameworkElement {return (T)window.FindName(name);}
    ListBox List(string name){return Find<ListBox>(name);}
    void Text(string name,string value){Find<TextBlock>(name).Text=value;}
    void Show(string name,bool visible){Find<FrameworkElement>(name).Visibility=visible?Visibility.Visible:Visibility.Collapsed;}
    void Click(string name,Func<Task> work){
        Find<Button>(name).Click+=async delegate {await Run(work);};
    }
    async Task Run(Func<Task> work){
        if(busy || closed)return;
        busy=true;
        Find<StackPanel>("Removed").IsEnabled=false;
        Find<StackPanel>("FavoriteOptions").IsEnabled=false;
        foreach(string name in new[]{"Sync","Renew","Add","More","RefreshFavorites","Import","Logout","WidgetToggle","Stop","Options","Manage","Back"})
            Find<FrameworkElement>(name).IsEnabled=false;
        Find<Button>("Forget").IsEnabled=false;
        try {
            bool expired=false;
            try{await work();}
            catch(ExpiredLogin){expired=true;}
            if(expired){
                await Logout();
                Text("Hint","登录已过期，请重新扫码");
            }
        }
        catch(Exception ex){
            if(!closed){
                Text("Status","操作失败    "+ex.Message);
                if(data==null){polling=false;Text("Hint",restoring?"验证失败，请检查网络后重试":"请刷新二维码重试");}
                else if(picking) Choices();
            }
        }finally{
            busy=false;
            Find<StackPanel>("Removed").IsEnabled=true;
            Find<StackPanel>("FavoriteOptions").IsEnabled=true;
            Find<Button>("Forget").IsEnabled=true;
            foreach(string name in new[]{"Sync","Renew","Add","More","RefreshFavorites","Import","Logout","WidgetToggle","Stop","Options","Manage","Back"})
                Find<FrameworkElement>(name).IsEnabled=true;
        }
    }
    async Task<Reply> Request(object body){
        var line=Convert.ToBase64String(Encoding.UTF8.GetBytes(json.Serialize(body)));
        await worker.StandardInput.WriteLineAsync(line);
        string result=await worker.StandardOutput.ReadLineAsync();
        if(result==null)throw new Exception("同步进程已结束，请重新启动 学习计划");
        var reply=json.Deserialize<Reply>(result);
        if(reply.expired)throw new ExpiredLogin();
        if(reply.error!=null)throw new Exception(reply.error);
        return reply;
    }
    void SaveLogin(string ticket){
        if(String.IsNullOrEmpty(ticket))throw new InvalidDataException();
        byte[] plain=Encoding.UTF8.GetBytes(ticket);
        try{
            byte[] encrypted=ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser);
            Directory.CreateDirectory(Path.GetDirectoryName(loginPath));
            string temp=loginPath+".tmp";
            File.WriteAllBytes(temp,encrypted);
            if(File.Exists(loginPath))File.Replace(temp,loginPath,null);
            else File.Move(temp,loginPath);
        }finally{Array.Clear(plain,0,plain.Length);}
    }
    async Task Startup(){
        if(!File.Exists(loginPath)){await Login();return;}
        restoring=true;
        Show("Forget",true);
        Text("LoginTitle","自动登录");
        Text("Hint","正在验证上次登录…");
        Text("Status","正在连接 B 站…");
        Find<Button>("Renew").Content="重试登录";
        string ticket;
        try{
            var plain=ProtectedData.Unprotect(File.ReadAllBytes(loginPath),null,DataProtectionScope.CurrentUser);
            try{ticket=Encoding.UTF8.GetString(plain);}
            finally{Array.Clear(plain,0,plain.Length);}
        }catch(CryptographicException){ticket=null;}
        if(String.IsNullOrEmpty(ticket)){
            await Logout();
            Text("Hint","无法读取上次登录，请重新扫码");
            return;
        }
        var restored=await Request(new {path="/restore",ticket});
        restoring=false;
        await Enter(restored);
    }
    async Task Logout(){
        if(File.Exists(loginPath))File.Delete(loginPath);
        if(File.Exists(loginPath+".tmp"))File.Delete(loginPath+".tmp");
        await Request(new {path="/logout"});
        List("Courses").ItemsSource=null;List("Recent").ItemsSource=null;
        Find<TextBox>("Address").Clear();Show("More",false);
        await Login();
    }
    async Task Login(){
        restoring=false;
        saveWarning="";
        Show("Forget",false);
        Text("LoginTitle","扫码登录");
        Find<Button>("Renew").Content="刷新二维码";
        polling=false;
        data=null;
        if(widget!=null)widget.Stop();
        UpdateSettings();
        favorites.Clear();
        favoriteWarning="";
        page=1;
        picking=false;
        Show("Login",true); Show("Logout",false); Show("WidgetToggle",false); Show("Nav",false); Show("Board",false); Show("Picker",false);
        Text("Account",""); Text("Hint","正在获取二维码…");
        Text("Status","登录后将在本机加密保存登录状态。点击「退出登录」可清除。");
        var image=Find<Image>("Qr");
        image.Source=null;
        var qr=await Request(new {path="/qr"});
        int n=qr.size+8;
        byte[] pixels=Enumerable.Repeat((byte)255,n*n).ToArray();
        for(int i=0;i<qr.bits.Length;i++)
            if(qr.bits[i]==1)pixels[(i/qr.size+4)*n+i%qr.size+4]=0;
        image.Source=BitmapSource.Create(n,n,96,96,PixelFormats.Gray8,null,pixels,n);
        Text("Hint","等待扫码");
        polling=true;
        timer.Interval=TimeSpan.FromSeconds(2);
        timer.Start();
    }
    async Task Tick(){
        if(data!=null){await Sync(false);return;}
        if(!polling)return;
        var r=await Request(new {path="/poll"});
        if(r.code==86038){polling=false;Text("Hint","二维码过期，请刷新");return;}
        if(r.code!=0){Text("Hint",r.code==86090?"已扫码，请在手机上确认":"等待扫码");return;}
        polling=false;
        try{SaveLogin(r.ticket);}
        catch(Exception){saveWarning="    ·    登录状态保存失败，重启后需重新扫码";}
        await Enter(await Request(new {path="/state"}));
    }
    async Task Enter(Reply state){
        data=state;
        ConfigureSync();
        Show("Login",false);Show("Board",true);Show("Logout",true);Show("Nav",true);
        Text("Account",data.name);
        LoadSubjects();
        if(widget==null){
            widget=new ProgressWidgetWindow(GetWidgetProgress,Root,PlayEpisode);
            widget.Changed+=WidgetChanged;
        }
        if(options.ShowWidget)widget.Start();
        Show("WidgetToggle",true);UpdateSettings();
        Navigate("Home",null);
        if(options.AutoSync)await Sync(true);
    }
    async Task Sync(bool deep){
        Text("Status",deep?"正在匹配最近的观看记录…":"正在同步…");
        data=await Request(new {path="/sync",deep});
        Render();
    }
    string lastImage;
    void Artwork(){
        if(lastImage==data.image)return;
        lastImage=data.image;
        var frame=Find<Border>("CoverFrame");
        frame.Visibility=Visibility.Collapsed;
        frame.Background=null;
        if(String.IsNullOrEmpty(lastImage))return;
        try{
            var bitmap=new BitmapImage();
            using(var stream=new MemoryStream(Convert.FromBase64String(lastImage))){
                bitmap.BeginInit();
                bitmap.CacheOption=BitmapCacheOption.OnLoad;
                bitmap.StreamSource=stream;
                bitmap.EndInit();
            }
            frame.Background=new ImageBrush(bitmap){Stretch=Stretch.UniformToFill};
        frame.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
        }catch(NotSupportedException){}catch(FileFormatException){}
    }
    void Render(bool resetSelection=false){
        Artwork();
        Text("Mobile",data.mobile);Text("Played",data.played);
        SyncStatus();
        var list=List("Courses");
        var old=resetSelection?null:list.SelectedItem as Course;
        var current=UpdateOverview();
        rendering=true;
        list.ItemsSource=current;
        list.SelectedItem=current.FirstOrDefault(c=>old!=null && c.id==old.id)??current.FirstOrDefault();
        rendering=false;
        var selected=list.SelectedItem as Course;
        Detail(old!=null && selected!=null && old.id==selected.id && old.current==selected.current);
        if(picking)Choices();
        if(widget!=null && widget.Enabled)widget.Refresh();
    }
    Progress[] GetWidgetProgress(){
        if(data==null)return new Progress[0];
        return subjects.Select(s=>new Progress(s,data.courses)).ToArray();
    }
    void UpdateWidgetButton(){
        if(widget==null)return;
        Find<Button>("WidgetToggle").Content=widget.Enabled?"隐藏浮窗":"显示浮窗";
    }
    void ToggleWidget(){
        if(widget==null || data==null)return;
        if(widget.Enabled)widget.Stop();else widget.Start();
        WidgetChanged();
    }
    void Detail(bool preserve){
        var c=List("Courses").SelectedItem as Course;
        Show("Detail",!picking && c!=null);Show("Empty",!picking && c==null);
        if(c==null)return;
        Text("Title",c.title);Text("Summary",c.summary);Text("Current",c.detail);
        Text("Estimate","已完成 "+c.done+" / "+c.total+" 集     "+c.estimate);
        double ratio=Progress.Fraction(c.duration,c.seconds);
        Text("Rate",Progress.Format(ratio));
        var ring=Find<System.Windows.Shapes.Path>("Ring");
        double angle=ratio*Math.PI*2;
        var end=new Point(38+35*Math.Sin(angle),38-35*Math.Cos(angle));
        var arc=new ArcSegment(end,new Size(35,35),0,ratio>.5,SweepDirection.Clockwise,true);
        var figure=new PathFigure(new Point(38,3),new[]{arc},false);
        ring.Data=ratio==0?null:ratio>=1?(Geometry)new EllipseGeometry(new Point(38,38),35,35):new PathGeometry(new[]{figure});
        var episodes=List("Episodes");
        int index=preserve?episodes.SelectedIndex:Math.Max(0,c.current);
        episodes.ItemsSource=c.rows;
        episodes.SelectedIndex=index;
        if(episodes.SelectedItem!=null)episodes.ScrollIntoView(episodes.SelectedItem);
    }
    TaskCompletionSource<bool> removal;
    async Task<bool> ConfirmRemoval(string title,bool permanent=false){
        removal=new TaskCompletionSource<bool>();
        Text("RemoveHeading",permanent?"彻底删除这门课程？":"移除这门课程？");
        Text("RemoveMessage",(permanent?"本地进度和科目关联将被删除，无法恢复。":"移除后将停止跟踪，可在「已移除」中恢复。")+"\nB 站收藏和观看记录不受影响。");
        Find<Button>("ConfirmRemove").Content=permanent?"彻底删除":"移除";
        Text("RemoveTitle",title);
        var previous=System.Windows.Input.Keyboard.FocusedElement as FrameworkElement;
        try{
            removalDialog.Open();
            Find<DockPanel>("AppBody").IsEnabled=false;
            Find<Button>("CancelRemove").Focus();
            bool confirmed=await removal.Task;
            await removalDialog.CloseAsync();
            return confirmed && !closed;
        }
        finally{
            Show("RemoveOverlay",false);
            Find<DockPanel>("AppBody").IsEnabled=true;
            removal=null;
            if(!closed && previous!=null && previous.IsEnabled && previous.IsVisible)previous.Focus();
        }
    }
    DockPanel ChoiceRow(Course course,bool recover){
        var row=new DockPanel();
        var button=new Button{Content=recover?"恢复":"移除",Style=(Style)window.Resources["Link"],
            MinHeight=36,Margin=new Thickness(8,0,6,0)};
        if(!recover)button.Foreground=new SolidColorBrush(Color.FromRgb(196,43,36));
        button.Click+=async delegate {
            await Run(async delegate {
                if(!recover && !await ConfirmRemoval(course.title))return;
                data=await Request(new {path=recover?"/recover":"/remove",id=course.id,title=course.title});
                Render();
                Text("Status",recover?"已恢复。仅收藏的项目会随收藏分页显示。":"已移除，可在“已移除”中恢复");
            });
        };
        if(recover){
            var purge=new Button{Content="彻底删除",Style=(Style)window.Resources["Link"],
                Foreground=new SolidColorBrush(Color.FromRgb(196,43,36)),MinHeight=36,Margin=new Thickness(0,0,6,0)};
            purge.Click+=async delegate {await Run(()=>PurgeCourse(course));};
            DockPanel.SetDock(purge,Dock.Right);
            row.Children.Add(purge);
        }
        DockPanel.SetDock(button,Dock.Right);
        row.Children.Add(button);
        return row;
    }
    async Task PurgeCourse(Course course){
        if(!await ConfirmRemoval(course.title,true))return;
        var before=subjects;
        if(before.Any(s=>s.Links.ContainsKey(course.id))){
            SaveSubjects(before.Select(s=>new Subject{Name=s.Name,
                Links=s.Links.Where(p=>p.Key!=course.id).ToDictionary(p=>p.Key,p=>p.Value)}).ToList());
        }
        try{data=await Request(new {path="/purge",id=course.id});}
        catch{
            if(subjects!=before)SaveSubjects(before);
            throw;
        }
        Render();
        Text("Status","已彻底删除本地课程");
    }
    void ShowRemoved(bool visible){
        Show("Sources",!visible);
        Show("RemovedView",visible);
        Find<Button>("ShowRemoved").Content=visible?"返回列表":"已移除";
    }
    void Choices(){
        var panel=Find<StackPanel>("Options");
        var saved=Find<StackPanel>("FavoriteOptions");
        int localIndex=0,savedIndex=0;
        var removed=Find<StackPanel>("Removed");
        removed.Children.Clear();
        var hidden=new HashSet<string>(data.dismissed??new string[0]);
        foreach(var course in data.removed??new Course[0]){
            hidden.Add(course.id);
            var row=ChoiceRow(course,true);
            row.Children.Add(new TextBlock{Text=course.title,TextWrapping=TextWrapping.Wrap,FontSize=17,VerticalAlignment=VerticalAlignment.Center});
            removed.Children.Add(row);
        }
        if(removed.Children.Count==0)removed.Children.Add(new TextBlock{Text="暂无已移除的课程",Margin=new Thickness(8,12,0,0)});
        var imported=data.courses.ToDictionary(c=>c.id);
        var synced=new HashSet<string>();
        int videos=0,collections=0,unavailable=0;
        foreach(var favorite in favorites){
            if(hidden.Contains(favorite.id) || !synced.Add(favorite.id))continue;
            if(favorite.unavailable)unavailable++;
            else if(favorite.id.StartsWith("s"))collections++;
            else videos++;
            Course tracked;
            PutChoice(saved,savedIndex++,imported.TryGetValue(favorite.id,out tracked)?tracked:favorite);
        }
        var summary=videos+" 个视频"+(collections>0?" · "+collections+" 个合集":"")+
            (unavailable>0?" · "+unavailable+" 个不可用":"");
        Text("FavoriteSummary",(page==1?"正在读取收藏…":summary)+
            (String.IsNullOrEmpty(favoriteWarning)?"":"\n"+favoriteWarning));
        foreach(var course in data.courses)
            if(!synced.Contains(course.id))PutChoice(panel,localIndex++,course);
        if(panel.Children.Count>localIndex)panel.Children.RemoveRange(localIndex,panel.Children.Count-localIndex);
        if(saved.Children.Count>savedIndex)saved.Children.RemoveRange(savedIndex,saved.Children.Count-savedIndex);
        if(panel.Children.Count==0)panel.Children.Add(new TextBlock{Text="暂无本地课程，可在上方粘贴链接或 BV 号添加。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(8,12,0,0)});
        if(saved.Children.Count==0 && page>1 && String.IsNullOrEmpty(favoriteWarning))
            saved.Children.Add(new TextBlock{Text="暂无可显示的收藏视频或合集",Margin=new Thickness(8,12,0,0)});
        var recent=List("Recent");
        var previous=recent.SelectedItem as Course;
        recent.ItemsSource=data.recent;
        if(previous!=null)recent.SelectedItem=data.recent.FirstOrDefault(x=>x.input==previous.input);
    }
    void PutChoice(StackPanel panel,int index,Course course){
            // Same row after a save or a sync: keep its live checkbox and focus.
            if(index<panel.Children.Count){
                var existing=panel.Children[index] as DockPanel;
                var previous=existing==null?null:existing.Tag as Course;
                if(previous!=null && previous.id==course.id && previous.title==course.title && previous.unavailable==course.unavailable){
                    existing.Tag=course;
                    ((CheckBox)existing.Children[existing.Children.Count-1]).IsChecked=course.active;
                    return;
                }
                panel.Children.RemoveAt(index);
            }
            var row=ChoiceRow(course,false);
            row.Tag=course;
            var box=new CheckBox {Content=new TextBlock{Text=course.title,TextWrapping=TextWrapping.Wrap},
                IsChecked=course.active,FontSize=17,Margin=new Thickness(0,4,8,4)};
            if(course.unavailable){
                box.IsEnabled=false;
                box.Foreground=(Brush)window.Resources["Sub"];
                box.Cursor=System.Windows.Input.Cursors.Arrow;
            }
            box.Click+=async delegate {
                var current=(Course)row.Tag;
                await Run(()=>Change(current.input!=null ? (object)new {path="/add",input=current.input,singleVideo=current.id==current.input}
                     : new {path="/toggle",id=current.id,active=box.IsChecked==true}));
            };
            box.VerticalAlignment=VerticalAlignment.Center;
            row.Children.Add(box);
            panel.Children.Insert(index,row);
    }
    async Task Change(object request){
        Text("Status","正在保存课程…");
        data=await Request(request);
        Render();
        await Sync(true);
    }
    async Task ReadFavorites(int nextPage){
        Text("FavoriteSummary",nextPage==1?"正在读取收藏…":"正在加载更多收藏…");
        Reply result;
        try{result=await Request(new {path="/favorites",page=nextPage});}
        catch{
            favoriteWarning="读取失败，请刷新收藏";
            Show("More",false);
            throw;
        }
        favorites.Clear();
        favorites.AddRange(result.list);
        page=nextPage+1;
        favoriteWarning=result.warning;
        Show("More",result.more);
        Choices();
    }
    async Task Manage(){
        ShowRemoved(false);
        Find<TabControl>("Sources").SelectedIndex=0;
        Navigate("Manage",null);
        if(page==1)await ReadFavorites(1);
    }
    void Play(){
        PlayEpisode(List("Episodes").SelectedItem as Episode);
    }
    void PlayEpisode(Episode row){
        if(row==null || !row.CanPlay)return;
        try {Process.Start(new ProcessStartInfo(row.link){UseShellExecute=true});}
        catch(Exception ex){Text("Status",ex.Message);}
    }
    public Desktop(){
        using(var stream=typeof(Desktop).Assembly.GetManifestResourceStream("Main.xaml"))
            window=(Window)XamlReader.Load(stream);
        using(var stream=typeof(Desktop).Assembly.GetManifestResourceStream("Aitle.ico")){
            var icon=new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            window.Icon=icon.Frames.Last();
            Find<Image>("AppMark").Source=icon.Frames.Last();
        }
        glassTabs=new GlassTabs(window);
        removalDialog=new GlassDialog(window);
        SetupSubjects();
        SetupSettings();
        var area=SystemParameters.WorkArea;
        window.Width=Math.Min(window.Width,area.Width);
        window.Height=Math.Min(window.Height,area.Height);
        window.SizeChanged+=delegate{
            Show("Account",window.ActualWidth>=1020);
            compact=window.ActualHeight<710;
            Find<Border>("PhoneBand").Padding=new Thickness(32,compact?5:16,32,compact?5:16);
            Find<Grid>("Panel").Margin=compact?new Thickness(20,8,20,4):new Thickness(28,18,28,12);
            Find<DockPanel>("Stats").Margin=new Thickness(0,compact?4:12,0,compact?4:12);
            Find<TextBlock>("Summary").FontSize=compact?28:40;
            Find<TextBlock>("Current").Margin=new Thickness(0,0,0,compact?5:14);
            Show("Gauge",!compact);
            Show("CoverFrame",!compact && Find<Border>("CoverFrame").Background!=null);
        };
#if PORTABLE
        string runtime=Path.Combine(Root,"runtime","node.exe");
        string script=@"resources\app.cjs --portable";
#else
        string runtime=File.Exists(@"D:\longxia\node.exe")?@"D:\longxia\node.exe":"node.exe";
        string script="app.cjs";
#endif
        worker.StartInfo=new ProcessStartInfo(runtime,script){
            WorkingDirectory=Root,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8
        };
        window.Closed+=delegate{
            closed=true;timer.Stop();
            if(removal!=null)removal.TrySetResult(false);
            DisposeTray();
            if(workerStarted){
                worker.StandardInput.Close();
                if(!worker.WaitForExit(1500))worker.Kill();
            }
            worker.Dispose();
            if(widget!=null)widget.Close();
        };
        timer.Tick+=async delegate {await Run(Tick);};
        window.PreviewKeyDown+=SettingsKey;
        Click("Renew",()=>restoring?Startup():Login());
        Click("Forget",Logout);
        Click("Logout",Logout);
        Click("Sync",()=>Sync(false));
        Click("WidgetToggle",()=>{ToggleWidget();return Task.CompletedTask;});
        Click("Manage",Manage);
        Find<Button>("CancelRemove").Click+=delegate {if(removal!=null)removal.TrySetResult(false);};
        Find<Button>("ConfirmRemove").Click+=delegate {if(removal!=null)removal.TrySetResult(true);};
        window.PreviewKeyDown+=(sender,e)=>{
            if(removal!=null && e.Key==System.Windows.Input.Key.Escape){
                e.Handled=true;
                removal.TrySetResult(false);
            }
        };
        Find<Button>("ShowRemoved").Click+=delegate {ShowRemoved(Find<FrameworkElement>("RemovedView").Visibility!=Visibility.Visible);};
        Click("More",()=>ReadFavorites(page));
        Click("RefreshFavorites",()=>ReadFavorites(1));
        Click("Add",async delegate {
            var address=Find<TextBox>("Address");
            await Change(new {path="/add",input=address.Text.Trim()});
            ShowRemoved(false);
            address.Clear();
        });
        Click("Import",async delegate {
            var recent=List("Recent").SelectedItem as Course;
            if(recent!=null)await Change(new {path="/add",input=recent.input});
            else Text("Status","请先选择一条观看记录");
        });
        Click("Stop",async delegate {
            var c=List("Courses").SelectedItem as Course;
            if(c!=null)await Change(new {path="/toggle",id=c.id,active=false});
        });
        Find<Button>("Back").Click+=delegate {Navigate("Library",null);};
        List("Courses").SelectionChanged+=delegate {if(!rendering)Detail(false);};
        Find<Button>("Open").Click+=delegate {Play();};
        List("Episodes").MouseDoubleClick+=delegate {Play();};
    }
    public void Start(){
        var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose,MainWindow=window};
        app.SessionEnding+=delegate{exiting=true;};
        workerStarted=worker.Start();
        SetupTray();
        window.Loaded+=async delegate {
            if(options.StartHidden && tray!=null)window.Hide();
            await Run(Startup);
        };
        app.Run(window);
    }
    [STAThread] public static void Main(){
        bool first;
#if PORTABLE
        string instanceName=Portable.InstanceName;
#else
        string instanceName=@"Local\BiliStudyNative17623";
#endif
        using(var mutex=new Mutex(true,instanceName,out first)){
            if(!first){MessageBox.Show("学习计划已在运行，请从任务栏或系统托盘打开。","学习计划");return;}
            try{
#if PORTABLE
                Portable.Prepare();
#endif
                new Desktop().Start();
            }
            catch(Exception ex){MessageBox.Show(ex.GetBaseException().Message,"学习计划 启动失败");}
            finally{GlassRenderer.Shutdown();}
        }
    }
}
