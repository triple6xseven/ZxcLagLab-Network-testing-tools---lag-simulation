using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Win
{
    internal void RenderStudioChecks(string directory)
    {
        S.Theme="Network Studio";S.Lang="en";L.Set("en");S.Fun=false;S.Bg=false;Fx.Apply(S);rain.Stop();ApplyTheme();
        traffic.SetInventoryDemand(true);
        if(!System.Threading.SpinWait.SpinUntil(()=>traffic.Snapshot().Length>0,TimeSpan.FromSeconds(5)))throw new InvalidOperationException("No live connection inventory for UI check");
        foreach(int tab in new[]{0,9,10,11,12,13})foreach(int width in new[]{760,1500}){
            S.Tab=tab;Build();UpdateTrafficTables();var content=(FrameworkElement)Content;content.Measure(new Size(width,940));content.Arrange(new Rect(0,0,width,940));content.UpdateLayout();CheckControlColors(content);
            if(tab==9&&connectionTable.Items.Count==0)throw new InvalidOperationException("Connections table has no real rows");
            if(tab==0&&(guideStart.ActualWidth<=0||guideTarget.ActualWidth>runGuide.ActualWidth+1))throw new InvalidOperationException("Dashboard test guidance does not fit");
            var bitmap=new RenderTargetBitmap(width,940,96,96,PixelFormats.Pbgra32);bitmap.Render(content);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create(Path.Combine(directory,$"studio-{tab}-{width}.png"));encoder.Save(file);
        }
    }
    internal void RenderChecks(string directory)
    {
        S.Fun = false; S.Bg = false; Fx.Apply(S); rain.Stop();
        foreach (string theme in new[] { "Snow", "Merry Christmas", "Prism Glass", "Midnight Pink", "Windows XP", "Windows 7 Aero", "Dark Fantasy", "Alienwave", "zxc 2003", "Hacker", "Glass" })
        {
            S.Theme = theme; ApplyTheme();
            foreach (int tab in new[] { 0, 1, 3, 4, 5, 7, 8 })
            {
                S.Tab = tab; Build(); var content = (FrameworkElement)Content;
                content.Measure(new Size(1440, 900)); content.Arrange(new Rect(0, 0, 1440, 900)); content.UpdateLayout();
                RefreshSkins(content);FitTimeline();content.UpdateLayout();
                CheckControlColors(content);
                var bitmap = new RenderTargetBitmap(1440, 900, 96, 96, PixelFormats.Pbgra32); bitmap.Render(content);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                string file = Path.Combine(directory, theme.Replace(' ', '-') + "-" + tab + ".png"); using var stream = File.Create(file); encoder.Save(stream);
            }
        }
        foreach(int width in new[]{760,1000,1440,1800}) {
            S.Tab=5;BuildTab();Layout(width);
            foreach(int tab in new[]{1,4,3,0,7}){S.Tab=tab;BuildTab();Layout(width);if(tab is 1 or 4 && flow.Children.Count>0 && ((FrameworkElement)flow.Children[0]).ActualWidth<flow.ActualWidth-2)throw new InvalidOperationException("Single-card page did not fill its width after leaving scenarios");}
            for(int i=0;i<18;i++){S.Layout=i%3;ApplyLayout(true);Layout(width);Ticker.AdvanceFrame();}
            S.Layout=0;ApplyLayout(false);
        }
        S.Tab=7;BuildTab();Layout(1440);var tiles=themeBtns.ConvertAll(b=>b.TranslatePoint(new Point(),themeGallery));
        foreach(var t in Theme.All){S.Theme=t.Name;ApplyTheme();PaintThemes();Layout(1440);for(int i=0;i<tiles.Count;i++)if((themeBtns[i].TranslatePoint(new Point(),themeGallery)-tiles[i]).Length>.1)throw new InvalidOperationException("Theme gallery moved while changing a theme");}
        S.Tab=7;BuildTab();Layout(1440);
        for(int i=0;i<3;i++){((System.Windows.Controls.Button)testMaterials.Children[i]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));double expected=i==0?100:i==1?55:15;if(testOpacity.Val!=expected||!testOpacityValue.Text.Contains(expected.ToString()))throw new InvalidOperationException("Material opacity UI is stale");}
        S.CustomCaption=false;ApplyCaptionMode();if(WindowStyle!=WindowStyle.SingleBorderWindow)throw new InvalidOperationException("Native caption mode failed");S.CustomCaption=true;ApplyCaptionMode();
        void Layout(double width){var content=(FrameworkElement)Content;content.Measure(new Size(width,900));content.Arrange(new Rect(0,0,width,900));content.UpdateLayout();}
    }
    void CheckControlColors(DependencyObject node)
    {
        if (node is System.Windows.Controls.ListBox or System.Windows.Controls.ComboBox or System.Windows.Controls.Expander)
        {
            var c = (System.Windows.Controls.Control)node;
            if (c.Foreground is not SolidColorBrush foreground || Resources["Text"] is not SolidColorBrush expected || foreground.Color != expected.Color) throw new InvalidOperationException("Unstyled control: " + node.GetType().Name);
        }
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) CheckControlColors(VisualTreeHelper.GetChild(node, i));
    }
}
static class VisualChecks
{
    public static int RunWorkflows(string directory)
    {
        directory = Path.GetFullPath(directory);
        Directory.CreateDirectory(directory);
        Settings.DirectoryOverride = Path.Combine(directory, "config");
        new Settings { LangPicked = true, Lang = "en", BindVk = 0, Theme = "Network Studio", Bg = false }.Save();
        var app = new Application();
        var transport = new StudioTests.MemoryTransport();
        var window = new Win(transport);
        try { window.CheckWorkflowMvp(transport); }
        finally { window.Close(); app.Shutdown(); }
        return 0;
    }
    public static int RunStudio(string directory)
    {
        directory=Path.GetFullPath(directory);Directory.CreateDirectory(directory);Settings.DirectoryOverride=Path.Combine(directory,"config");new Settings{LangPicked=true,Lang="en",BindVk=0,Theme="Network Studio",Bg=false}.Save();var app=new Application();var window=new Win();try{window.RenderStudioChecks(directory);}finally{window.Close();app.Shutdown();}Console.WriteLine("PASS 12 studio workspace renders at two widths. Connections uses Windows rows.");return 0;
    }
    public static int Run(string directory)
    {
        directory = Path.GetFullPath(directory); Directory.CreateDirectory(directory); Settings.DirectoryOverride = Path.Combine(directory, "config");
        var config = new Settings { LangPicked = true, BindVk = 0, Bg = false }; config.Save();
        var app = new Application(); var window = new Win(); try { window.RenderChecks(directory); } finally { window.Close(); app.Shutdown(); }
        Console.WriteLine("PASS 77 theme renders, navigation at 4 widths, repeated layout changes and stable theme positions: " + directory); return 0;
    }
}
