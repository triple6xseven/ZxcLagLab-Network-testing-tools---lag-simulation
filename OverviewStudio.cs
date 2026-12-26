using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

partial class Win
{
    TextBlock dashboardStats;
    void CardMonitor()
    {
        var p = Card(UI("Сеть сейчас", "Network now"));
        dashboardStats = Tx("", 14, true); p.Children.Add(dashboardStats);
        p.Children.Add(Tx(UI("Фактическое удержание пакетов · мс", "Actual packet residence · ms"), 11, false, "Sub"));
        if(S.LiveGraph){liveSpark = new Spark { Height = 120, Smooth = S.SmoothCharts, WindowSec = 12, ShowAxis = true }; p.Children.Add(liveSpark);}
        var legend = Tx(UI("Последние 12 с · Это время внутри программы, не RTT сети.", "Last 12 s · Time inside the app, not network RTT."), 11, false, "Sub"); legend.Margin = new Thickness(0, 8, 0, 0); p.Children.Add(legend);
        UpdateDashboard();
    }
    void UpdateDashboard()
    {
        UpdateRunGuide();
        if (dashboardStats != null) dashboardStats.Text = UI("Очередь ", "Queue ") + $"{E.Qn}  ·  {E.QueueBytes / 1024.0:0.0} KiB   /   " + UI("удержание ", "residence ") + $"{E.ActualHoldMs:0.0} ms";
    }
}

class StudioBackdrop : FrameworkElement
{
    public bool Prism;
    public bool ZxcLights;
    public Brush Artwork;
    public Transform PrismTransform = Transform.Identity;
    public double Intensity = 1;
    public StudioBackdrop() { IsHitTestVisible=false; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality); }
    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 1 || ActualHeight < 1) return;
        if (Artwork != null) {
            dc.PushOpacity(.88); dc.DrawRectangle(Artwork, null, new Rect(RenderSize)); dc.Pop();
        }
        if (!Prism || Intensity == 0 || Artwork != null) return;
        dc.PushClip(new RectangleGeometry(new Rect(RenderSize)));
        dc.PushTransform(PrismTransform);
        dc.PushOpacity(Intensity);
        void Glow(Color color, double x, double y, double radius) { var brush=new RadialGradientBrush(color,Color.FromArgb(0,color.R,color.G,color.B));brush.Freeze();dc.DrawEllipse(brush,null,new Point(ActualWidth*x,ActualHeight*y),ActualWidth*radius,ActualHeight*radius); }
        if (ZxcLights) {
            Glow(Color.FromArgb(170,219,95,166),.90,.32,.72);
            Glow(Color.FromArgb(155,80,95,207),.10,.83,.75);
            Glow(Color.FromArgb(125,75,188,225),.82,.94,.60);
        } else {
            Glow(Color.FromArgb(190,241,181,215),.15,.75,.8); Glow(Color.FromArgb(210,186,193,244),.65,.12,.65); Glow(Color.FromArgb(190,175,219,233),.95,.9,.7);
        }
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }
}
