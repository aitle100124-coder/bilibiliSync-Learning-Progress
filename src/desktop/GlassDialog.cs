// GlassDialog and GlassCard parameters from bilalgursen/liquid-glass (MIT).
using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

internal sealed class GlassDialog {
    readonly Grid overlay,pane;
    readonly FrameworkElement body,dim;
    readonly Image image;
    readonly ScaleTransform scale;
    readonly GlassPicture glass;
    bool open;
    static readonly double[] Rise={0,.094,.303,.54,.752,.914,1.02,1.076,1.094,1.089,1.07,1.048,1.027,1.011,1,.993,.991,.991,.993,.995,1};
    public GlassDialog(Window window){
        overlay=(Grid)window.FindName("RemoveOverlay");pane=(Grid)window.FindName("RemovePane");
        dim=(FrameworkElement)window.FindName("RemoveDim");body=(FrameworkElement)window.FindName("AppBody");
        image=(Image)window.FindName("RemoveGlass");glass=new GlassPicture(image);
        scale=(ScaleTransform)pane.RenderTransform;
        overlay.SizeChanged+=delegate{if(open)Paint();};
        window.Closed+=delegate{open=false;glass.Dispose();};
    }
    void Paint(){
        if(pane.ActualHeight<=0 || body.ActualWidth<=0 || GlassRenderer.Shared==null)return;
        // Snapshot the undimmed, unscaled page once. During the spring only the compositor moves.
        const double pad=4;
        double w=pane.ActualWidth,h=pane.ActualHeight,cw=w+pad*2,ch=h+pad*2;
        double unit=h/120,density=GlassSnapshot.Density(body);
        var origin=VisualTreeHelper.GetOffset(pane);
        var back=GlassSnapshot.Region(body,new Rect(origin.X-pad,origin.Y-pad,cw,ch),density);
        var f=GlassFrame.Engine(cw,ch,density,unit,cw/2,ch/2,w/2,h/2,38);
        f.Set("uTextured",1).Set("uFrost",.6).Set("uFrostBlur",10.25/unit).Set("uFrostMix",.89)
         .Set("uFrostEdge",1.15).Set("uSaturation",1.5).Set("uBendCurve",12).Set("uEdgeBand",.35*.7)
         .Set("uRadial",.065*body.ActualWidth/unit,.065*body.ActualHeight/unit)
         .Set("uBorderWidth",.3/unit).Set("uBorderAlpha",.08).Set("uShadow",0)
         .Set("uRim",0).Set("uCaustic",0).Set("uInner",0).Set("uTopRefl",0).Set("uTopBase",0);
        image.Width=cw;image.Height=ch;Canvas.SetLeft(image,-pad);Canvas.SetTop(image,-pad);
        image.Visibility=glass.Draw(f,back)?Visibility.Visible:Visibility.Hidden;
    }
    static DoubleAnimationUsingKeyFrames Ease(double from,double to,int ms,bool close){
        var curve=new KeySpline(close?.23:0,close?1:0,close?.32:.58,1);
        var a=new DoubleAnimationUsingKeyFrames();
        a.KeyFrames.Add(new LinearDoubleKeyFrame(from,KeyTime.FromTimeSpan(TimeSpan.Zero)));
        a.KeyFrames.Add(new SplineDoubleKeyFrame(to,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)),curve));
        return a;
    }
    void Zoom(DoubleAnimationUsingKeyFrames animation){
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,animation);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty,animation);
    }
    public void Open(){
        overlay.Visibility=Visibility.Visible;overlay.UpdateLayout();
        open=true;Paint();
        if(!SystemParameters.ClientAreaAnimation)return;
        var rise=new DoubleAnimationUsingKeyFrames();
        for(int i=0;i<Rise.Length;i++)rise.KeyFrames.Add(new LinearDoubleKeyFrame(.92+.08*Rise[i],KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(30*i))));
        Zoom(rise);
        dim.BeginAnimation(UIElement.OpacityProperty,Ease(0,1,200,false));
        pane.BeginAnimation(UIElement.OpacityProperty,Ease(0,1,200,false));
    }
    public async Task CloseAsync(){
        if(open && SystemParameters.ClientAreaAnimation){
            Zoom(Ease(scale.ScaleX,.97,150,true));
            dim.BeginAnimation(UIElement.OpacityProperty,Ease(dim.Opacity,0,150,false));
            pane.BeginAnimation(UIElement.OpacityProperty,Ease(pane.Opacity,0,150,true));
            await Task.Delay(150);
        }
        open=false;overlay.Visibility=Visibility.Collapsed;
        Zoom(null);dim.BeginAnimation(UIElement.OpacityProperty,null);pane.BeginAnimation(UIElement.OpacityProperty,null);
    }
}
