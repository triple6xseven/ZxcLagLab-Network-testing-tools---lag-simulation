using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Win
{
    readonly List<Button> captionButtons = new();
    readonly Dictionary<string, ImageBrush> themeTextures = new();
    void ApplyThemeChrome(Theme t)
    {
        Resources["ControlKind"] = t.ControlKind;
        Resources["CardCorner"] = new CornerRadius(t.Pixel ? 0 : t.ControlKind == 1 ? 3 : t.ControlKind is 3 or 4 or 6 ? 4 : 12);
        Resources["ButtonSurface"] = t.ControlKind == 1 ? Gradient("#FFFDF6", "#D7D4CA") : t.ControlKind == 2 ? Gradient(t.Card, t.Track) : t.ControlKind == 4 ? Gradient(t.Track, t.Card) : (Brush)Resources["Track"];
        Resources["ButtonText"] = (Brush)Resources["Text"];
        Resources["ButtonOutline"] = t.ControlKind == 4 ? new SolidColorBrush(Col(t.Accent)) : t.ControlKind == 1 ? new SolidColorBrush(Col("#305177")) : (Brush)Resources["Sub"];
        Resources["ButtonGloss"] = t.ControlKind is 1 or 2 ? 0.4 : 0.0;
        Resources["ButtonOrnament"] = t.ControlKind == 4 ? 1.0 : 0.0;
        Resources["ThemeTextureOpacity"] = t.ControlKind is 3 or 4 ? 0.24 : 0.0;
        Resources["ThemeTexture"] = t.Name == "zxc" ? Gradient(t.Track, t.Accent2) : Texture(t.Artwork ?? (t.ControlKind == 4 ? "dark-forged.png" : "alien-alloy.png"));
        var surfaceCorner = new CornerRadius(t.ControlKind switch { 1 => 2, 2 => 4, 4 => 7, 6 => 4, _ => 8 });
        Resources["SurfaceCorner"] = surfaceCorner;
        Resources["SurfaceFill"] = t.ControlKind is 1 or 2 or 4 ? Gradient(t.Track, t.Card) : ResourceBrush("Track");
        Resources["SurfaceOutline"] = t.ControlKind == 4 ? ResourceBrush("Accent") : ResourceBrush("Sub");
        var outlineColor = ((SolidColorBrush)Resources["SurfaceOutline"]).Color;
        outlineColor.A = t.ControlKind == 4 ? (byte)200 : (byte)115;
        var plotLine = new Pen(new SolidColorBrush(outlineColor), 1);
        plotLine.Freeze();
        Resources["PlotOutline"] = plotLine;
        var detail = Color.FromArgb(t.ControlKind == 4 ? (byte)65 : (byte)0, outlineColor.R, outlineColor.G, outlineColor.B);
        var detailBrush = new SolidColorBrush(detail);
        detailBrush.Freeze();
        Resources["SurfaceInset"] = detailBrush;
        var insetLine = new Pen(detailBrush, 1);
        insetLine.Freeze();
        Resources["PlotInset"] = insetLine;
        string themedTemplate = t.ControlKind switch { 3 => "AlienButtonTemplate", 4 => "FantasyButtonTemplate", 5 => "ZxcButtonTemplate",
            6 => "OverdriveButtonTemplate", _ => "ModernButtonTemplate" };
        if(Resources.Contains("ModernButtonTemplate"))Resources["MaterialButtonTemplate"]=Resources[themedTemplate];
        Resources["CaptionCorner"] = new CornerRadius(t.ControlKind == 2 ? 0 : 3);
        if (caption != null)
        {
            captionTitle.Foreground = t.ControlKind == 1 ? Brushes.White : (Brush)Resources["Text"];
            captionTitle.FontFamily = string.IsNullOrEmpty(S.TextFont) ? new FontFamily(t.ControlKind == 1 ? "Tahoma" : t.Font) : FontFamily;
            captionTitle.FontWeight = t.ControlKind == 1 ? FontWeights.Bold : FontWeights.Normal;
            for (int i = 0; i < captionButtons.Count; i++)
                StyleCaptionButton(captionButtons[i], t, i == 2);
        }
        RefreshSkins(this);
        UpdateShellState();
        ApplyTransparency(); ApplyCaptionMode();
    }
    void StyleCaptionButton(Button button, Theme theme, bool close)
    {
        int kind = theme.ControlKind;
        bool retro = kind is 1 or 2;
        bool wide = kind >= 3;
        button.Width = wide ? 48 : kind == 1 ? 26 : kind == 2 ? (close ? 46 : 28) : 38;
        button.Height = wide ? 32 : retro ? 25 : 28;
        button.Margin = wide ? new Thickness(1, 0, 1, 0) : new Thickness(2, 0, 2, 0);
        button.FontFamily = new FontFamily("Segoe UI");
        button.FontWeight = FontWeights.Bold;
        button.Foreground = retro ? Brushes.White : ResourceBrush("Text");
        button.Background = close && retro ? Gradient("#F39B80", "#B42D20")
            : kind == 1 ? Gradient("#6BACF6", "#145CD0")
            : kind == 2 ? Gradient("#B5CEDF", "#487792")
            : kind == 0 ? Brushes.Transparent : ResourceBrush("Track");
        button.BorderThickness = new Thickness(kind == 0 ? 0 : 1);
        button.BorderBrush = retro ? Brushes.White : ResourceBrush("Accent");
        button.Template = (ControlTemplate)Resources[retro ? "CaptionTemplate" : "MaterialButtonTemplate"];
    }
    static Brush Gradient(string a, string b) { var brush = new LinearGradientBrush(Col(a), Col(b), 90); brush.Freeze(); return brush; }
    Brush Texture(string file)
    {
        if (themeTextures.TryGetValue(file, out var cached)) return cached;
        string path = Path.Combine(AppContext.BaseDirectory, "assets", file); if (!File.Exists(path)) return Brushes.Transparent;
        var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.DecodePixelWidth = 768; image.UriSource = new Uri(path); image.EndInit(); image.Freeze(); var brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill }; brush.Freeze(); themeTextures[file] = brush; return brush;
    }
    static void RefreshSkins(DependencyObject node)
    {
        if (node is Sw sw) sw.RefreshSkin();
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) RefreshSkins(VisualTreeHelper.GetChild(node, i));
    }
    void InitMaterialTemplates()
    {
        const string ns = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";
        Resources["CaptionTemplate"] = XamlReader.Parse("<ControlTemplate " + ns + " TargetType='Button'><Border x:Name='face' CornerRadius='{DynamicResource CaptionCorner}' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'><Grid><Border Background='White' Opacity='0.18' Height='10' VerticalAlignment='Top'/><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='face' Property='Opacity' Value='0.8'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='face' Property='Opacity' Value='0.6'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
        InitStudioButtons();
    }
}
