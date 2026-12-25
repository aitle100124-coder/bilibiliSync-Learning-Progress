// Behaviour ported from bilalgursen/liquid-glass (MIT). Original shaders draw the glass.
// The application keeps its native controls and immutable label styling.
using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal sealed class GlassSpring {
    public double X,V;
    public void Snap(double x){X=x;V=0;}
    public bool Step(double target,double omega,double zeta,double dt){
        if(dt<0){Snap(target);return false;}
        double d=X-target;
        if(zeta>.9995){
            double b=V+omega*d,e=Math.Exp(-omega*dt);
            X=target+(d+b*dt)*e;V=(V-omega*b*dt)*e;
        }else{
            double wd=omega*Math.Sqrt(1-zeta*zeta),b=(V+zeta*omega*d)/wd;
            double e=Math.Exp(-zeta*omega*dt),cos=Math.Cos(wd*dt),sin=Math.Sin(wd*dt);
            double x=(d*cos+b*sin)*e;
            X=target+x;V=e*wd*(b*cos-d*sin)-zeta*omega*x;
        }
        double scale=Math.Max(1,Math.Abs(target));
        if(Math.Abs(X-target)>=.0005*scale || Math.Abs(V)>=.005*scale)return true;
        Snap(target);return false;
    }
}
internal abstract class GlassMotion {
    readonly Stopwatch clock=new Stopwatch();
    protected static double Clamp(double v,double low=0,double high=1){return Math.Max(low,Math.Min(high,v));}
    protected static double Lerp(double a,double b,double t){return a+(b-a)*t;}
    protected void Start(){if(clock.IsRunning)return;clock.Restart();CompositionTarget.Rendering+=Frame;}
    protected void Stop(){CompositionTarget.Rendering-=Frame;clock.Reset();}
    void Frame(object sender,EventArgs args){
        double dt=Math.Min(.1,clock.Elapsed.TotalSeconds);clock.Restart();
        if(!Update(SystemParameters.ClientAreaAnimation?dt:-1))Stop();
    }
    protected abstract bool Update(double dt);
}
internal sealed class GlassTabs : GlassMotion {
    readonly Button[] tabs;
    readonly Grid surface,scene;
    readonly FrameworkElement body;
    readonly Border lens;
    readonly Image image;
    readonly GlassPicture picture;
    readonly GlassSpring center=new GlassSpring(),pressure=new GlassSpring(),bud=new GlassSpring();
    readonly GlassLight light=new GlassLight();
    BitmapSource back,around;
    int selected=-1,pressed=-1;
    bool dragging,apart,leaving,byKey,travelling;
    double origin,pointer,heldFor,apartAge,density;
    const double PadX=16,PadTop=17,PadBottom=50,Reach=24;
    double Pitch {get{return (surface.ActualWidth-40)/3;}}
    double At(int i){return 20+Pitch*(i+.5);}
    int Nearest(double x){return (int)Clamp(Math.Floor((x-20)/Pitch),0,2);}
    public GlassTabs(Window window){
        GlassControlMotion.Install(window);
        tabs=new[]{(Button)window.FindName("Home"),(Button)window.FindName("Library"),(Button)window.FindName("Manage")};
        surface=(Grid)window.FindName("TabSurface");scene=(Grid)window.FindName("TrackBackdrop");
        body=(FrameworkElement)window.FindName("AppBody");lens=(Border)window.FindName("LiquidLens");
        image=(Image)window.FindName("LiquidGlassCanvas");picture=new GlassPicture(image);bud.Snap(1);
        surface.SizeChanged+=delegate{Reset();};
        surface.IsVisibleChanged+=delegate{if(surface.IsVisible)Reset();else{Cancel();Stop();selected=-1;}};
        surface.PreviewMouseLeftButtonDown+=Down;surface.PreviewMouseMove+=Move;surface.PreviewMouseLeftButtonUp+=Up;
        surface.LostMouseCapture+=delegate{if(pressed>=0)Cancel();};
        surface.PreviewKeyDown+=KeyDown;
        // A drag captures the pointer while keyboard focus may still be in a text field.
        window.PreviewKeyDown+=(s,e)=>{if(pressed>=0 && e.Key==Key.Escape){Cancel();e.Handled=true;}};
        window.Deactivated+=delegate{Cancel();};
        window.Closed+=delegate{Stop();picture.Dispose();};
    }
    void Snapshot(){
        double w=surface.ActualWidth,h=surface.ActualHeight;if(w<=0 || h<=0)return;
        density=GlassSnapshot.Density(surface);
        double cw=w+2*PadX,ch=h+PadTop+PadBottom;
        // Labels are real WPF foreground content. Only the track passes through the lens.
        back=GlassSnapshot.Paint(cw,ch,density,dc=>{
            dc.DrawRectangle(Brushes.White,null,new Rect(0,0,cw,ch));
            dc.DrawRectangle(new VisualBrush(scene){Stretch=Stretch.Fill},null,new Rect(PadX,PadTop,w,h));
        });
        Point start=surface.TranslatePoint(new Point(-PadX-Reach,-PadTop-Reach),body);
        double opacity=image.Opacity;image.Opacity=0;
        try{around=GlassSnapshot.Region(body,new Rect(start,new Size(cw+Reach*2,ch+Reach*2)),.5);}
        finally{image.Opacity=opacity;}
        image.Width=cw;image.Height=ch;Canvas.SetLeft(image,-PadX);Canvas.SetTop(image,-PadTop);
    }
    void Reset(){
        if(selected<0 || Pitch<=0)return;
        center.Snap(At(selected));pressure.Snap(0);bud.Snap(1);
        apart=leaving=dragging=travelling=false;light.Reset();Snapshot();Render();
    }
    void Down(object sender,MouseButtonEventArgs e){
        int i=Array.FindIndex(tabs,t=>t.IsMouseOver && t.IsEnabled);
        if(i<0 || selected<0 || pressed>=0 || !surface.CaptureMouse())return;
        e.Handled=true;byKey=false;Begin(i,e.GetPosition(surface).X);
    }
    void Begin(int index,double x){
        if(index<0 || index>=tabs.Length || !tabs[index].IsEnabled)return;
        if(leaving){leaving=apart=false;center.Snap(At(selected));bud.Snap(1);}
        pressed=index;origin=pointer=x;heldFor=0;dragging=false;
        if(index==selected)Snapshot();
        light.Press(new Point(x-center.X,0),false);Start();
    }
    void Move(object sender,MouseEventArgs e){if(pressed>=0)Drag(e.GetPosition(surface).X);}
    void Drag(double x){
        pointer=x;if(pressed<0)return;
        if(Math.Abs(pointer-origin)>=4){dragging=true;if(pressed!=selected && !apart)Appear();}
        Start();
    }
    void Appear(){
        apart=true;leaving=false;apartAge=0;Snapshot();light.Press(new Point(),false);
        center.Snap(Clamp(pointer,At(0),At(2)));pressure.Snap(1);bud.Snap(0);
    }
    void Cancel(){if(pressed>=0)End(true,pointer,-1);}
    void Up(object sender,MouseButtonEventArgs e){
        if(pressed<0)return;e.Handled=true;Point p=e.GetPosition(surface);End(false,p.X,p.Y);
    }
    void End(bool cancelled,double x,double y){
        int was=pressed;if(was<0)return;
        bool moved=dragging;int next=moved?Nearest(x):was;
        bool inside=y>=0 && y<=surface.ActualHeight && x>=20 && x<=surface.ActualWidth-20;
        bool choose=!cancelled && tabs[next].IsEnabled && (moved || inside && Nearest(x)==was);
        pressed=-1;dragging=false;if(surface.IsMouseCaptured)surface.ReleaseMouseCapture();
        if(choose){apart=leaving=false;if(!moved || next!=selected)Choose(next);}else if(apart)leaving=true;
        Start();
    }
    void Choose(int i){
        if(!tabs[i].IsEnabled)return;
        tabs[i].Focus();tabs[i].RaiseEvent(new RoutedEventArgs(Button.ClickEvent,tabs[i]));
    }
    void KeyDown(object sender,KeyEventArgs e){
        byKey=e.Key==Key.Space || e.Key==Key.Enter;
        if(e.Key!=Key.Left && e.Key!=Key.Right && e.Key!=Key.Home && e.Key!=Key.End)return;
        int i=Array.FindIndex(tabs,t=>t.IsKeyboardFocused);if(i<0)return;
        e.Handled=true;
        int next=e.Key==Key.Home?0:e.Key==Key.End?2:(i+(e.Key==Key.Left?2:1))%3;
        for(int n=0;n<3 && !tabs[next].IsEnabled;n++)next=(next+(e.Key==Key.Left?2:1))%3;
        byKey=true;Choose(next);
    }
    public void Select(string name){
        int next=Array.FindIndex(tabs,t=>t.Name==name);if(next<0)return;
        bool first=selected<0;selected=next;
        for(int i=0;i<tabs.Length;i++)tabs[i].IsTabStop=i==next;
        if(first || byKey || !SystemParameters.ClientAreaAnimation){Reset();byKey=false;return;}
        apart=leaving=false;Snapshot();Start();
    }
    protected override bool Update(double dt){
        if(selected<0 || !surface.IsVisible || Pitch<=0)return false;
        if(dt<0){center.Snap(At(selected));pressure.Snap(0);bud.Snap(1);apart=leaving=false;light.Reset();Render();return false;}
        if(pressed>=0)heldFor+=dt;
        bool waiting=pressed>=0 && pressed!=selected && !apart && !dragging && heldFor<.1;
        if(pressed>=0 && pressed!=selected && !apart && !dragging && heldFor>=.1)Appear();
        double goal=apart || dragging?Clamp(pointer,At(0),At(2)):At(selected);
        if(leaving)goal=center.X;
        bool moving=center.Step(goal,dragging?40:14,dragging?.999:.75,dt);
        bool wasTravelling=travelling;
        travelling=!dragging && Math.Abs(center.X-goal)>(Pitch-4)*.06;
        if(wasTravelling && !travelling && pressed<0 && !apart && !leaving)light.Land();
        bool open=pressed>=0 && !waiting || travelling || apart;
        moving|=pressure.Step(open?1:0,16,.6,dt);moving|=bud.Step(leaving?0:1,16,.6,dt);
        if(apart)apartAge=Clamp(apartAge+(leaving?-dt:dt),0,.14);
        moving|=light.Step(dt,pressed>=0 && !waiting,Pitch-4,38);
        if(leaving && bud.X<.02){apart=leaving=false;center.Snap(At(selected));pressure.Snap(0);bud.Snap(1);}
        Render();return moving || waiting || apart && apartAge<.14;
    }
    void Render(){
        if(back==null || selected<0)return;
        double p=Clamp(pressure.X,-.12,1.15),pc=Clamp(pressure.X),s=Clamp(bud.X,0,1.15);
        double cw=surface.ActualWidth+2*PadX,ch=surface.ActualHeight+PadTop+PadBottom;
        var f=GlassFrame.Engine(cw,ch,density,38/80.0*Math.Max(.02,s),PadX+center.X,PadTop+surface.ActualHeight/2,
            (Pitch-4)/2*(1+.12*p)*s,19*(1+.35*p)*s,999);
        f.Set("uTextured",1).Set("uFrost",1-pc).Set("uColor",1,1,1).Set("uBevel",Lerp(33.6,55.8,pc))
         .Set("uRefract",Lerp(6,37,pc)*.9*Lerp(.06,1,pc)).Set("uMag",.12*pc).Set("uDisp",.12*pc)
         .Set("uBlurCenter",Lerp(.35,4,1-pc)).Set("uBlurEdge",Lerp(2.2,4,1-pc))
         .Set("uRim",.55*pc).Set("uCaustic",.08*pc).Set("uInner",.1*pc).Set("uTopRefl",.3*pc).Set("uTopBase",.02*pc)
         .Set("uShadow",.12*Lerp(.55,1,pc)*pc).Set("uShadowSoft",30.6*Lerp(.6,1,pc)).Set("uShadowOffset",19.8*Lerp(.5,1,pc));
        double unit=38/80.0*Math.Max(.02,s),clear=Clamp(pc/.4),mirror=pc*clear;
        f.Set("uAroundBox",-Reach/unit,-Reach/unit,(cw+Reach*2)/unit,(ch+Reach*2)/unit)
         .Set("uAroundScale",unit*.5).Set("uReach",Reach/unit).Set("uSoft",Reach/unit)
         .Set("uMirror",mirror,mirror*.7,.58*Math.Max(1,Math.Min(Reach,19*(1+.35*p)*s))/unit,.65)
         .Set("uBounce",.6,clear).Set("uEdgeClear",0);
        light.Apply(f,unit);
        bool native=picture.Draw(f,back,null,around);image.Visibility=native?Visibility.Visible:Visibility.Hidden;
        lens.Width=Pitch-4;lens.Margin=new Thickness(At(selected)-lens.Width/2,0,0,0);
        lens.Opacity=native?(apart?1-Math.Pow(Clamp(apartAge/.14),.5):0):1;
    }
}
