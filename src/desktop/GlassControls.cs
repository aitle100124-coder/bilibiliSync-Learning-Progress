// Native input adapters for the original Liquid Glass shaders and motion constants (MIT).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal sealed class GlassLight {
    readonly GlassSpring beam=new GlassSpring(),flash=new GlassSpring(),spread=new GlassSpring();
    Point at;
    bool brief;
    double age=10,level,width=1,height=1;
    static double Limit(double v,double a=0,double b=1){return Math.Max(a,Math.Min(b,v));}
    public void Press(Point point,bool button){at=point;if(button){brief=false;level=Limit(flash.X+3.55,0,10.65);age=0;}}
    public void Land(){at=new Point();brief=true;age=0;level=3.55*.45;spread.Snap(0);}
    public void Reset(){beam.Snap(0);flash.Snap(0);spread.Snap(0);age=10;level=0;}
    public bool Step(double dt,bool held,double w,double h){
        width=w;height=h;
        if(dt<0){Reset();return false;}
        age+=dt;bool lit=age<(brief?.05:.2);
        bool moving=beam.Step(held?1:0,2*Math.PI/(held?.24:.42),held?.8:1,dt);
        double small=Limit((2.5-width/Math.Max(1,height))/.5);
        moving|=flash.Step(lit?level:0,brief?(lit?90:11):(lit?60-36*small:5.5),1,dt);
        moving|=spread.Step(lit || flash.X>.004?1:0,brief?10:5,1,dt);
        return moving || lit;
    }
    public void Apply(GlassFrame f,double unit){
        double small=Limit((2.5-width/Math.Max(1,height))/.5);
        double reach=brief?1.6+1.2*Limit(spread.X):(1.65-.95*small)+(3-2.3*small)*Limit(spread.X);
        f.Set("uGlow",at.X/unit,at.Y/unit,height*reach/unit,Math.Max(0,flash.X));
        f.Set("uLight",at.X/unit,at.Y/unit,Limit(.9*Math.Max(width,height),36,180)/unit,.3*Limit(beam.X));
    }
}

internal abstract class GlassControlMotion : GlassMotion {
    // WPF can skip Loaded for a subtree without instance or style handlers.
    // Opt in from each template's image, including images created later in an ItemsControl.
    public static void Install(Window window){
        var style=new Style(typeof(Image));
        style.Setters.Add(new EventSetter(FrameworkElement.LoadedEvent,new RoutedEventHandler((sender,e)=>{
            var image=(Image)sender;
            switch(image.Name){
                case "GlassImage": GlassButton.Attach((Button)image.TemplatedParent);break;
                case "CapImage": GlassCheck.Attach((CheckBox)image.TemplatedParent);break;
                case "KnobImage": GlassSwitch.Attach((ToggleButton)image.TemplatedParent);break;
                case "RangeImage": GlassRange.Attach((Slider)image.TemplatedParent);break;
            }
        })));
        window.Resources["GlassSurface"]=style;
    }
    protected readonly Control owner;
    protected readonly Image image;
    protected readonly FrameworkElement fallback;
    protected readonly GlassLight light=new GlassLight();
    protected GlassPicture picture;
    protected bool inputHeld;
    protected Point pressAt;
    protected GlassControlMotion(Control control,string part,string plain){
        owner=control;image=(Image)control.Template.FindName(part,control);
        fallback=control.Template.FindName(plain,control) as FrameworkElement;
        control.Loaded+=delegate{Start();};control.SizeChanged+=delegate{Start();};
        control.IsVisibleChanged+=delegate{if(control.IsVisible)Start();else{inputHeld=false;light.Reset();Stop();}};
        control.IsEnabledChanged+=delegate{if(!control.IsEnabled)inputHeld=false;Start();};
        control.Unloaded+=delegate{inputHeld=false;light.Reset();Stop();if(picture!=null){picture.Dispose();picture=null;}};
        control.LostMouseCapture+=delegate{inputHeld=false;Start();};
        control.LostKeyboardFocus+=delegate{inputHeld=false;Start();};
        control.AddHandler(Mouse.PreviewMouseDownEvent,new MouseButtonEventHandler((s,e)=>{
            if(e.ChangedButton!=MouseButton.Left || !control.IsEnabled)return;
            inputHeld=true;pressAt=e.GetPosition(control);Press(pressAt);Start();
        }),true);
        control.AddHandler(Mouse.PreviewMouseUpEvent,new MouseButtonEventHandler((s,e)=>{if(e.ChangedButton==MouseButton.Left){inputHeld=false;Start();}}),true);
        control.PreviewKeyDown+=(s,e)=>{
            if(e.IsRepeat || !control.IsEnabled || e.Key!=Key.Space && e.Key!=Key.Enter)return;
            inputHeld=true;Press(new Point(control.ActualWidth/2,control.ActualHeight/2));Start();
        };
        control.PreviewKeyUp+=(s,e)=>{inputHeld=false;Start();};
        Start();
    }
    protected virtual void Press(Point point){light.Press(new Point(point.X-owner.ActualWidth/2,point.Y-owner.ActualHeight/2),false);}
    protected bool Draw(GlassFrame f,BitmapSource back=null,BitmapSource front=null){
        if(picture==null)picture=new GlassPicture(image);
        bool native=picture.Draw(f,back,front);
        image.Visibility=native?Visibility.Visible:Visibility.Hidden;
        if(fallback!=null)fallback.Opacity=native?0:1;
        return native;
    }
    protected void Place(double w,double h,double left,double top){image.Width=w;image.Height=h;Canvas.SetLeft(image,left);Canvas.SetTop(image,top);}
    protected static Color Accent {get{return Color.FromRgb(50,145,255);}}
    protected static void Track(DrawingContext dc,double x,double y,double w,double h,double fill,double alpha=1){
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(198,197,201)),null,new Rect(x,y-h/2,w,h),h/2,h/2);
        if(fill<=0 || alpha<=0)return;
        dc.PushOpacity(alpha);dc.DrawRoundedRectangle(new SolidColorBrush(Accent),null,new Rect(x,y-h/2,Math.Max(h,fill),h),h/2,h/2);dc.Pop();
    }
    protected static void Optics(GlassFrame f,double press,double rw,double rh,double hw,double hh,double frost,double scale=1,double bend=37){
        double p=Clamp(press,-.12,1.15),pc=Clamp(press),cover=frost*(1-pc),clear=1-cover;
        double hx=Lerp(rw,hw,p)/2,hy=Lerp(rh,hh,p)/2;
        f.Set("uHalf",hx,hy).Set("uRadius",Math.Max(0,Math.Min(Lerp(rh/2,126,pc),Math.Min(hx,hy)-1)))
         .Set("uBevel",Math.Max(2,Lerp(rh*.42,62*scale,pc)))
         .Set("uRefract",Lerp(6*scale,bend*scale,pc)*Lerp(.06,1,clear)).Set("uMag",0).Set("uDisp",.12*clear)
         .Set("uBlurC",Lerp(.35,4,cover)).Set("uBlurE",Lerp(2.2,4,cover)).Set("uFrost",cover)
         .Set("uRim",.55*Lerp(.04,1,clear)).Set("uCaustic",.08*clear).Set("uInner",.1*clear).Set("uTopRefl",.3*clear)
         .Set("uShOp",.12*Lerp(.55,1,pc)*clear).Set("uShSoft",34*scale*Lerp(.6,1,pc)).Set("uShOff",22*scale*Lerp(.5,1,pc));
    }
}

internal sealed class GlassButton : GlassControlMotion {
    static readonly ConditionalWeakTable<Button,GlassButton> instances=new ConditionalWeakTable<Button,GlassButton>();
    public static void Attach(Button control){
        GlassButton item;
        if(!instances.TryGetValue(control,out item))instances.Add(control,new GlassButton(control));
    }
    readonly Button button;
    readonly GlassSpring hoverX=new GlassSpring(),hoverY=new GlassSpring(),press=new GlassSpring(),offsetX=new GlassSpring(),offsetY=new GlassSpring();
    readonly bool link;
    double age=10;
    GlassButton(Button b):base(b,"GlassImage","Glass"){
        button=b;var brush=b.Background as SolidColorBrush;link=brush!=null && brush.Color.A==0;
        b.MouseEnter+=delegate{Start();};b.MouseLeave+=delegate{Start();};b.MouseMove+=delegate{if(b.IsMouseCaptured)Start();};
        b.IsVisibleChanged+=delegate{
            if(b.IsVisible)return;
            hoverX.Snap(0);hoverY.Snap(0);offsetX.Snap(0);offsetY.Snap(0);press.Snap(0);age=10;
        };
    }
    protected override void Press(Point at){
        age=0;light.Press(new Point(at.X-owner.ActualWidth/2,at.Y-owner.ActualHeight/2),true);
    }
    protected override bool Update(double dt){
        if(!owner.IsVisible || owner.ActualWidth<=0 || owner.ActualHeight<=0)return false;
        double w=owner.ActualWidth,h=owner.ActualHeight;
        bool captured=button.IsMouseCaptured && Mouse.LeftButton==MouseButtonState.Pressed;
        bool held=button.IsEnabled && (button.IsPressed || inputHeld || captured);
        bool hot=button.IsEnabled && button.IsMouseOver;
        if(dt<0)age=10;else age+=dt;
        if(link && !hot && !held && age>=.09 && hoverX.X==0 && hoverY.X==0 && press.X==0){
            image.Opacity=0;light.Reset();offsetX.Snap(0);offsetY.Snap(0);return false;
        }
        bool moving=hoverX.Step(hot?1:0,17,.42,dt);moving|=hoverY.Step(hot?1:0,12,.34,dt);
        moving|=press.Step(held || age<.09?1:0,16,.6,dt);
        Point point=captured?Mouse.GetPosition(button):new Point();
        double size=Math.Max(w,h),limit=size<=72?4+.15*size:Math.Min(10,3+.04*size);
        Func<double,double> band=d=>d*.55/(1+.55*Math.Abs(d)/limit);
        double dx=size<=72?point.X-pressAt.X:point.X-Clamp(point.X,0,w);
        double dy=size<=72?point.Y-pressAt.Y:point.Y-Clamp(point.Y,0,h);
        double omega=captured?2*Math.PI/(.18+.0005*size):2*Math.PI/.5;
        moving|=offsetX.Step(captured?band(dx):0,omega,captured?1:.58,dt);
        moving|=offsetY.Step(captured?band(dy):0,omega,captured?1:.58,dt);
        moving|=light.Step(dt,held,w,h);
        double p=Clamp(press.X,-.12,1.15),pc=Clamp(press.X),k=Lerp(1,Math.Min(1.08,1+12/w),p);
        double most=size<=72?.2:.12;
        double sx=Math.Min(most,.5*Math.Abs(offsetX.X)/w+.00007*Math.Abs(offsetX.V));
        double sy=Math.Min(most,.5*Math.Abs(offsetY.X)/h+.00007*Math.Abs(offsetY.V));
        double hx=(w/2*k+h*.08*hoverX.X)*(1+sx)/Math.Sqrt(1+sy);
        double hy=(h/2*k+h*.08*hoverY.X)*(1+sy)/Math.Sqrt(1+sx);
        const double pad=24;double bottom=h*.8+12,cw=w+pad*2,ch=h+pad+bottom;
        Place(cw,ch,-pad,-pad);
        var solid=button.Background as SolidColorBrush;Color c=solid==null?Accent:solid.Color;
        if(link)c=Colors.White;
        double unit=h/120;
        var face=fallback as Border;
        double radius=face==null || face.CornerRadius.TopLeft>=h/2?999:face.CornerRadius.TopLeft*hy*2/h;
        var f=GlassFrame.Engine(cw,ch,GlassSnapshot.Density(owner),unit,pad+w/2+offsetX.X,pad+h/2+offsetY.X,hx,hy,radius);
        f.Set("uColor",c.R/255.0,c.G/255.0,c.B/255.0).Set("uBevel",Math.Min(Lerp(50.4,62,pc),1.2*radius/unit))
         .Set("uShadow",.12*Lerp(.55,1,pc)).Set("uShadowSoft",34*Lerp(.6,1,pc)).Set("uShadowOffset",22*Lerp(.5,1,pc));
        light.Apply(f,unit);Draw(f);
        image.Opacity=link?Clamp(hoverX.X*.45+pc*.55):1;
        return moving || age<.09;
    }
}

internal sealed class GlassCheck : GlassControlMotion {
    // A long list of courses shares its three resting caps at each DPI.
    static readonly Dictionary<Tuple<double,int>,BitmapSource> resting=new Dictionary<Tuple<double,int>,BitmapSource>();
    static readonly ConditionalWeakTable<CheckBox,GlassCheck> instances=new ConditionalWeakTable<CheckBox,GlassCheck>();
    public static void Attach(CheckBox control){
        GlassCheck item;
        if(!instances.TryGetValue(control,out item))instances.Add(control,new GlassCheck(control));
    }
    readonly CheckBox box;
    readonly GlassSpring fill=new GlassSpring(),press=new GlassSpring();
    GlassCheck(CheckBox b):base(b,"CapImage","Circle"){
        box=b;fill.Snap(b.IsChecked!=false?1:0);
        b.Checked+=delegate{Start();};b.Unchecked+=delegate{Start();};b.Indeterminate+=delegate{Start();};
        b.MouseLeave+=delegate{inputHeld=false;Start();};
    }
    protected override void Press(Point point){
        var center=fallback.TranslatePoint(new Point(11,11),box);
        light.Press(new Point(Clamp(point.X-center.X,-11,11),Clamp(point.Y-center.Y,-11,11)),false);
    }
    protected override bool Update(double dt){
        if(!owner.IsVisible || GlassRenderer.Shared==null)return false;
        bool held=owner.IsEnabled && (inputHeld || box.IsPressed);
        bool moving=fill.Step(box.IsChecked!=false?1:0,18,1,dt);moving|=press.Step(held?1:0,16,.6,dt);
        moving|=light.Step(dt,held,26.4,26.4);
        const double unit=.22,w=39.6,h=57.2;
        double density=GlassSnapshot.Density(owner),p=Clamp(fill.X),pc=Clamp(press.X),raw=Clamp(press.X,-.12,1.15);
        Place(w,h,-8.8,-8.8);
        var key=Tuple.Create(density,box.IsChecked==null?2:box.IsChecked==true?1:0);
        bool flat=!moving && !held && pc==0;
        BitmapSource cached;
        if(flat && resting.TryGetValue(key,out cached)){
            if(picture!=null){picture.Dispose();picture=null;}
            fallback.Opacity=0;image.Visibility=Visibility.Visible;image.Source=cached;return false;
        }
        var back=GlassSnapshot.Paint(w,h,density,dc=>{
            var rect=new Rect(8.8,8.8,22,22);dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(14,0,0,0)),null,rect,6.6,6.6);
            if(p<=0)return;
            dc.PushOpacity(p);dc.DrawRoundedRectangle(new SolidColorBrush(Accent),null,rect,6.6,6.6);
            if(box.IsChecked==null)dc.DrawLine(new Pen(Brushes.White,2.86),new Point(14,19.8),new Point(25,19.8));
            else if(p>.02){
                Point a=new Point(19.8-22*.27,19.8+22*.02),b=new Point(19.8-22*.08,19.8+22*.2),c=new Point(19.8+22*.29,19.8-22*.2);
                double l1=(b-a).Length,l2=(c-b).Length,total=(l1+l2)*p;
                var pen=new Pen(Brushes.White,2.86){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
                dc.DrawLine(pen,a,a+(b-a)*Math.Min(1,total/l1));
                if(total>l1)dc.DrawLine(pen,b,b+(c-b)*Math.Min(1,(total-l1)/l2));
            }
            dc.Pop();
        });
        double half=Lerp(60,70.8,raw),scale=1.18;
        var f=GlassFrame.Control(w,h,density,unit,90,90,half,half,30*(half/50));
        f.Set("uBevel",Lerp(50.4,62*scale,pc)).Set("uRefract",Lerp(37*scale*.55,37*scale,pc))
         .Set("uShSoft",34*scale*Lerp(.6,1,pc)).Set("uShOff",22*scale*Lerp(.5,1,pc)).Set("uShOp",.12*Lerp(.55,1,pc));
        light.Apply(f,unit);
        if(Draw(f,back) && flat){
            cached=new WriteableBitmap((BitmapSource)image.Source);cached.Freeze();resting[key]=cached;
            picture.Dispose();picture=null;image.Source=cached;
        }
        return moving;
    }
}

internal sealed class GlassSwitch : GlassControlMotion {
    static readonly ConditionalWeakTable<ToggleButton,GlassSwitch> instances=new ConditionalWeakTable<ToggleButton,GlassSwitch>();
    public static void Attach(ToggleButton control){
        GlassSwitch item;
        if(!instances.TryGetValue(control,out item))instances.Add(control,new GlassSwitch(control));
    }
    readonly ToggleButton toggle;
    readonly GlassSpring position=new GlassSpring(),press=new GlassSpring();
    readonly Stopwatch clock=new Stopwatch();
    readonly List<Point> trail=new List<Point>();
    bool dragging,moved;
    double startX,startPosition,dragPosition;
    GlassSwitch(ToggleButton b):base(b,"KnobImage","SwitchPlain"){
        toggle=b;position.Snap(b.IsChecked==true?1:0);
        b.Checked+=delegate{Start();};b.Unchecked+=delegate{Start();};
        b.PreviewMouseLeftButtonDown+=(s,e)=>{if(!b.IsEnabled || dragging)return;e.Handled=true;b.Focus();if(b.CaptureMouse())Begin(e.GetPosition(b).X);else inputHeld=false;};
        b.PreviewKeyDown+=(s,e)=>{if(dragging && e.Key==Key.Escape){Release(true,startX);e.Handled=true;}};
        b.PreviewMouseMove+=(s,e)=>{if(dragging)Drag(e.GetPosition(b).X);};
        b.PreviewMouseLeftButtonUp+=(s,e)=>{if(!dragging)return;e.Handled=true;Release(false,e.GetPosition(b).X);};
        b.LostMouseCapture+=delegate{if(dragging)Release(true,startX);};
    }
    void Begin(double x){dragging=true;moved=false;startX=x;startPosition=dragPosition=toggle.IsChecked==true?1:0;trail.Clear();clock.Restart();trail.Add(new Point(x,0));Start();}
    void Drag(double x){
        if(!dragging)return;
        double now=clock.Elapsed.TotalMilliseconds;trail.Add(new Point(x,now));while(trail.Count>2 && now-trail[0].Y>80)trail.RemoveAt(0);
        if(Math.Abs(x-startX)>=3)moved=true;
        if(moved)dragPosition=Clamp(startPosition+(x-startX)/(47*owner.ActualHeight/60));Start();
    }
    void Release(bool cancel,double x){
        if(!dragging)return;
        double span=clock.Elapsed.TotalMilliseconds-trail[0].Y,speed=span>0 && span<=160?(x-trail[0].X)/span:0;
        bool next=!moved?toggle.IsChecked!=true:Math.Abs(speed)>=.11?speed>0:dragPosition>.5;
        dragging=false;inputHeld=false;if(toggle.IsMouseCaptured)toggle.ReleaseMouseCapture();
        if(!cancel && toggle.IsEnabled)toggle.SetCurrentValue(ToggleButton.IsCheckedProperty,next);
        Start();
    }
    protected override bool Update(double dt){
        if(!owner.IsVisible || owner.ActualHeight<=0)return false;
        if(!owner.IsEnabled && dragging)Release(true,startX);
        double target=dragging && moved?dragPosition:toggle.IsChecked==true?1:0;
        bool travelling=dt>=0 && !dragging && Math.Abs(position.X-target)>.08;
        bool moving=position.Step(target,dragging?40:15,dragging?1:.7,dt);
        moving|=press.Step(dragging || inputHeld || travelling?1:0,16,.6,dt);
        double unit=owner.ActualHeight/60,w=257*unit,h=240*unit,density=GlassSnapshot.Density(owner);
        moving|=light.Step(dt,inputHeld,81*unit,51*unit);
        var back=GlassSnapshot.Paint(w,h,density,dc=>Track(dc,60*unit,80*unit,137*unit,60*unit,137*unit,Clamp(position.X)));
        var f=GlassFrame.Control(w,h,density,unit,60+4.5+40.5+position.X*47,80,40.5,25.5,25.5);
        Optics(f,press.X,81,51,81*1.55,51*1.55,1,51*1.55/120,26/(51*1.55/120));
        f.Set("uFrostCenter",1,1,1).Set("uFrostEdge",233/255.0,235/255.0,239/255.0);
        light.Apply(f,unit);Place(w,h,-60*unit,-50*unit);Draw(f,back);return moving;
    }
}

internal sealed class GlassRange : GlassControlMotion {
    static readonly ConditionalWeakTable<Slider,GlassRange> instances=new ConditionalWeakTable<Slider,GlassRange>();
    public static void Attach(Slider control){
        GlassRange item;
        if(!instances.TryGetValue(control,out item))instances.Add(control,new GlassRange(control));
    }
    readonly Slider slider;
    readonly GlassSpring position=new GlassSpring(),press=new GlassSpring();
    bool dragging,moved;
    double startX,startValue,before,stretch;
    double Fraction {get{return slider.Maximum<=slider.Minimum?0:Clamp((slider.Value-slider.Minimum)/(slider.Maximum-slider.Minimum));}}
    GlassRange(Slider b):base(b,"RangeImage","RangePlain"){
        slider=b;position.Snap(Fraction);b.ValueChanged+=delegate{Start();};
        b.PreviewMouseLeftButtonDown+=(s,e)=>{if(!b.IsEnabled || dragging)return;e.Handled=true;b.Focus();if(b.CaptureMouse())Begin(e.GetPosition(b).X);else inputHeld=false;};
        b.PreviewKeyDown+=(s,e)=>{if(dragging && e.Key==Key.Escape){moved=false;Release(true);e.Handled=true;}};
        b.PreviewMouseMove+=(s,e)=>{if(dragging)Drag(e.GetPosition(b).X);};
        b.PreviewMouseLeftButtonUp+=(s,e)=>{if(!dragging)return;e.Handled=true;Release(false);};
        b.LostMouseCapture+=delegate{if(dragging)Release(true);};
    }
    void Set(double fraction){
        double raw=slider.Minimum+Clamp(fraction)*(slider.Maximum-slider.Minimum);
        double step=slider.IsSnapToTickEnabled?slider.TickFrequency:slider.SmallChange;
        if(step>0)raw=slider.Minimum+Math.Round((raw-slider.Minimum)/step,MidpointRounding.AwayFromZero)*step;
        slider.SetCurrentValue(Slider.ValueProperty,Clamp(raw,slider.Minimum,slider.Maximum));
    }
    double HalfWidth {get{return Lerp(66,122.5,Clamp(press.X,-.12,1.15));}}
    double ThumbCenter(double length){
        double pc=Clamp(press.X),inset=HalfWidth*(1-.44*pc);
        return Clamp(position.X*length-22*pc,inset,length-inset);
    }
    void Begin(double x){
        dragging=true;moved=false;startX=x;before=slider.Value;startValue=Fraction;
        if(Math.Abs(x/.375-ThumbCenter(owner.ActualWidth/.375))>HalfWidth+8){startValue=Clamp(x/owner.ActualWidth);Set(startValue);}Start();
    }
    void Drag(double x){if(!dragging)return;if(Math.Abs(x-startX)>3)moved=true;Set(startValue+(x-startX)/owner.ActualWidth);Start();}
    void Release(bool cancel){
        if(!dragging)return;dragging=false;inputHeld=false;
        if(cancel && !moved)slider.SetCurrentValue(Slider.ValueProperty,before);
        if(slider.IsMouseCaptured)slider.ReleaseMouseCapture();Start();
    }
    protected override bool Update(double dt){
        if(!owner.IsVisible || owner.ActualWidth<=0)return false;
        if(!owner.IsEnabled && dragging)Release(true);
        bool moving=position.Step(Fraction,30,1,dt);moving|=press.Step(dragging?1:0,16,.6,dt);
        double length=owner.ActualWidth/.375;
        if(dt<0)stretch=0;else stretch+=(Clamp(position.V*length*.00009,-.04,.04)-stretch)*Math.Min(1,dt*18);
        moving|=Math.Abs(stretch)>.0001;moving|=light.Step(dt,dragging,49.5,25.5);
        const double unit=.375;double w=owner.ActualWidth+160*unit,h=300*unit,density=GlassSnapshot.Density(owner);
        var back=GlassSnapshot.Paint(w,h,density,dc=>Track(dc,80*unit,80*unit,owner.ActualWidth,32*unit,Clamp(position.X)*owner.ActualWidth));
        var f=GlassFrame.Control(w,h,density,unit,80+ThumbCenter(length),80,HalfWidth,34,34);
        Optics(f,press.X,132,68,245,120,1);
        f.Set("uStretch",1+Math.Abs(stretch),1-Math.Abs(stretch)*.45).Set("uShift",stretch*-60,0)
         .Set("uFrostCenter",1,1,1).Set("uFrostEdge",233/255.0,235/255.0,239/255.0);
        light.Apply(f,unit);Place(w,h,-80*unit,owner.ActualHeight/2-80*unit);Draw(f,back);return moving;
    }
}
