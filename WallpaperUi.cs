using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

enum WallpaperMode { Stretch, Center, Tile }

sealed record WallpaperAdjustment(double X = 0, double Y = 0, double Zoom = 1, WallpaperMode? Placement = null)
{
    public static double LimitZoom(double zoom) => double.IsFinite(zoom) ? Math.Clamp(zoom, .25, 4) : 1;
    public WallpaperAdjustment Move(double x, double y) => this with { X = Math.Clamp(x, -8192, 8192), Y = Math.Clamp(y, -8192, 8192) };
    public WallpaperAdjustment ZoomAt(Point anchor, double factor)
    {
        double zoom = LimitZoom(Zoom * factor), ratio = zoom / Zoom;
        return Move(anchor.X + (X - anchor.X) * ratio, anchor.Y + (Y - anchor.Y) * ratio) with { Zoom = zoom };
    }
    public Transform MakeTransform() => Zoom == 1 ? new TranslateTransform(X, Y) : new MatrixTransform(Zoom, 0, 0, Zoom, X, Y);
}

partial class Win
{
    BitmapSource customWallpaper;
    int wallpaperRequest;
    TextBlock wallpaperFileLabel;
    ComboBox wallpaperPlacementPicker;
    Grid wallpaperMoveSurface;
    WallpaperAdjustment wallpaperPreview;
    readonly System.Collections.Generic.Dictionary<string, BitmapSource> themeWallpapers = new();

    void ApplyWallpaper(Theme theme)
    {
        var adjustment = wallpaperPreview ?? CurrentWallpaperAdjustment(theme.Name);
        var bitmap = customWallpaper;
        if (bitmap == null && theme.Artwork is string file && !themeWallpapers.TryGetValue(file, out bitmap))
        {
            string path = Path.Combine(AppContext.BaseDirectory, "assets", file);
            if (File.Exists(path))
            {
                var full = new BitmapImage(new Uri(path));
                full.Freeze();
                themeWallpapers[file] = bitmap = full;
            }
        }
        studioBackdrop.Artwork = bitmap == null ? null : WallpaperBrush(bitmap, adjustment);
        studioBackdrop.PrismTransform = adjustment.MakeTransform();
        studioBackdrop.InvalidateVisual();
    }

    WallpaperAdjustment CurrentWallpaperAdjustment(string theme)
    {
        if (customWallpaper != null) return new(S.WallpaperX, S.WallpaperY, S.WallpaperZoom, S.WallpaperPlacement);
        if (!S.ThemeWallpaperAdjustments.TryGetValue(theme, out var saved) || saved == null) return new();
        return new WallpaperAdjustment(Zoom: WallpaperAdjustment.LimitZoom(saved.Zoom))
            .Move(double.IsFinite(saved.X) ? saved.X : 0, double.IsFinite(saved.Y) ? saved.Y : 0);
    }

    void SaveWallpaperAdjustment(WallpaperAdjustment adjustment)
    {
        if (customWallpaper != null)
        {
            S.WallpaperX = adjustment.X; S.WallpaperY = adjustment.Y; S.WallpaperZoom = adjustment.Zoom;
            S.WallpaperPlacement = adjustment.Placement ?? WallpaperMode.Stretch;
        }
        else S.ThemeWallpaperAdjustments[S.Theme] = adjustment;
        Dirty();
    }

    internal static ImageBrush WallpaperBrush(BitmapSource bitmap, WallpaperAdjustment adjustment)
    {
        var brush = new ImageBrush(bitmap) { Stretch = adjustment.Placement == null ? Stretch.UniformToFill : Stretch.Fill };
        if (adjustment.Placement == WallpaperMode.Center)
            brush.Stretch = Stretch.None;
        else if (adjustment.Placement == WallpaperMode.Tile)
        {
            brush.ViewportUnits = BrushMappingMode.Absolute;
            brush.Viewport = new Rect(0, 0, bitmap.Width, bitmap.Height);
            brush.TileMode = TileMode.Tile;
        }
        brush.Transform = adjustment.MakeTransform();
        brush.Freeze();
        return brush;
    }

    void RefreshWallpaper()
    {
        ApplyWallpaper(Theme.All.FirstOrDefault(theme => theme.Name == S.Theme) ?? Theme.All[0]);
        ApplyTransparency();
        SyncWallpaperOptions();
    }

    void SyncWallpaperOptions()
    {
        if (wallpaperFileLabel?.IsLoaded == true) wallpaperFileLabel.Text = WallpaperLabel();
        if (wallpaperPlacementPicker?.IsLoaded != true) return;
        wallpaperPlacementPicker.IsEnabled = customWallpaper != null;
        int index = (int)S.WallpaperPlacement;
        if (wallpaperPlacementPicker.SelectedIndex != index) wallpaperPlacementPicker.SelectedIndex = index;
    }

    string WallpaperLabel() => string.IsNullOrWhiteSpace(S.WallpaperPath)
        ? UI("Фон выбранной темы", "Theme wallpaper")
        : Path.GetFileName(S.WallpaperPath);

    void RestoreThemeWallpaper()
    {
        wallpaperRequest++;
        S.WallpaperPath = "";
        customWallpaper = null;
        S.WallpaperX = S.WallpaperY = 0;
        S.WallpaperZoom = 1;
        S.WallpaperPlacement = WallpaperMode.Stretch;
        S.ThemeWallpaperAdjustments.Remove(S.Theme);
        RefreshWallpaper();
        Dirty();
    }

    void BuildWallpaperOptions(StackPanel parent)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 9, 0, 0) };
        panel.Children.Add(Tx(L.I == 2 ? "Своя обоина" : UI("Обои окна", "Window wallpaper"), 17, true));
        wallpaperFileLabel = Tx(WallpaperLabel(), 12, false, "Sub");
        panel.Children.Add(wallpaperFileLabel);
        Actions(panel, (UI("Выбрать изображение…", "Choose image…"), ChooseWallpaper),
            (UI("Подвинуть мышью", "Move with mouse"), EditWallpaperPosition),
            (UI("Вернуть фон темы", "Restore theme wallpaper"), RestoreThemeWallpaper));
        panel.Children.Add(Tx(UI("Размещение своего изображения", "Custom image placement"), 12, false, "Sub"));
        var placement = wallpaperPlacementPicker = new ComboBox { ItemsSource = new[] {
            UI("Растянуть", "Stretch"), UI("По центру", "Center"), UI("Замостить", "Tile")
        }, IsEnabled = customWallpaper != null, Margin = new Thickness(0, 4, 0, 0),
            SelectedIndex = (int)S.WallpaperPlacement };
        placement.SelectionChanged += (_, _) =>
        {
            if (placement.SelectedIndex < 0 || customWallpaper == null) return;
            var current = CurrentWallpaperAdjustment(S.Theme);
            var mode = (WallpaperMode)placement.SelectedIndex;
            if (current.Placement == mode) return;
            SaveWallpaperAdjustment(current with { Placement = mode });
            RefreshWallpaper();
        };
        panel.Children.Add(placement);
        parent.Children.Add(WorkspacePanel(panel));
    }

    void EditWallpaperPosition()
    {
        if (studioBackdrop.Artwork == null && !studioBackdrop.Prism)
        {
            Say(UI("У этой темы однотонный фон. Выберите изображение.", "This theme has a solid background. Choose an image first."), true);
            return;
        }
        if (wallpaperMoveSurface != null) return;
        var surface = wallpaperMoveSurface = new Grid { Focusable = true };
        var dragArea = new Border { Background = Brushes.Transparent, Cursor = Cursors.SizeAll };
        surface.Children.Add(dragArea);
        var controls = new StackPanel { Margin = new Thickness(14), HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top };
        controls.SetResourceReference(Panel.BackgroundProperty, "PopupSurface");
        var help = Tx("", 13, true);
        controls.Children.Add(help);
        wallpaperPreview = CurrentWallpaperAdjustment(S.Theme);
        void UpdateHelp() => help.Text = UI("Перетащите обои · Колесо — масштаб · Esc — отмена", "Drag to move · Wheel to zoom · Esc cancels") +
            $" · {wallpaperPreview.Zoom * 100:0}%";
        UpdateHelp();
        Point start = new();
        WallpaperAdjustment before = null;
        void Preview(WallpaperAdjustment adjustment)
        {
            wallpaperPreview = adjustment;
            ApplyWallpaper(Theme.All.FirstOrDefault(theme => theme.Name == S.Theme) ?? Theme.All[0]);
            UpdateHelp();
        }
        void Finish(bool save)
        {
            dragArea.ReleaseMouseCapture();
            if (save) SaveWallpaperAdjustment(wallpaperPreview);
            wallpaperPreview = null;
            host.Children.Remove(surface);
            wallpaperMoveSurface = null;
            RefreshWallpaper();
        }
        Actions(controls, (UI("Готово", "Done"), () => Finish(true)),
            (UI("Сбросить положение и масштаб", "Reset position and zoom"), () => Preview(new WallpaperAdjustment(Placement: wallpaperPreview.Placement))),
            (UI("Отмена", "Cancel"), () => Finish(false)));
        surface.Children.Add(controls);
        surface.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Finish(false); } };
        surface.PreviewMouseWheel += (_, e) =>
        {
            Preview(wallpaperPreview.ZoomAt(e.GetPosition(studioBackdrop), Math.Pow(1.12, e.Delta / 120.0)));
            if (dragArea.IsMouseCaptured) { before = wallpaperPreview; start = e.GetPosition(surface); }
            e.Handled = true;
        };
        surface.PreviewMouseDown += (_, e) => { if (e.ChangedButton is MouseButton.XButton1 or MouseButton.XButton2) e.Handled = true; };
        dragArea.MouseLeftButtonDown += (_, e) =>
        {
            start = e.GetPosition(surface); before = wallpaperPreview;
            surface.Focus(); dragArea.CaptureMouse(); e.Handled = true;
        };
        dragArea.MouseMove += (_, e) =>
        {
            if (dragArea.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
            {
                var displacement = e.GetPosition(surface) - start;
                Preview(before.Move(before.X + displacement.X, before.Y + displacement.Y));
            }
        };
        dragArea.MouseLeftButtonUp += (_, _) => dragArea.ReleaseMouseCapture();
        host.Children.Add(surface);
        surface.Focus();
    }

    async void ChooseWallpaper()
    {
        var dialog = new OpenFileDialog {
            Filter = UI("Изображения PNG, JPG, BMP", "PNG, JPG, BMP images") + "|*.png;*.jpg;*.jpeg;*.bmp",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) == true) await ReadWallpaper(dialog.FileName, save: true);
    }

    async void LoadSavedWallpaper()
    {
        if (!string.IsNullOrWhiteSpace(S.WallpaperPath))
            await ReadWallpaper(S.WallpaperPath, save: false);
    }

    async Task ReadWallpaper(string path, bool save)
    {
        int request = ++wallpaperRequest;
        try
        {
            var image = await Task.Run(() =>
            {
                using var input = File.OpenRead(path);
                var metadata = BitmapDecoder.Create(input, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
                double scale = 3840.0 / Math.Max(metadata.PixelWidth, metadata.PixelHeight);
                input.Position = 0;
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                if (scale < 1) bitmap.DecodePixelWidth = Math.Max(1, (int)Math.Round(metadata.PixelWidth * scale));
                bitmap.StreamSource = input;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            });
            if (request != wallpaperRequest || closingMonitoring) return;
            customWallpaper = image;
            S.WallpaperPath = path;
            if (save) { S.WallpaperX = S.WallpaperY = 0; S.WallpaperZoom = 1; }
            RefreshWallpaper();
            if (save) Dirty();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or FormatException
            or System.Runtime.InteropServices.COMException)
        {
            if (request != wallpaperRequest || closingMonitoring) return;
            if (!save)
            {
                S.WallpaperPath = "";
                RefreshWallpaper();
            }
            Say(UI("Не удалось открыть обои. Проверьте файл изображения.", "Could not open the wallpaper. Check the image file."), true);
        }
    }
}
