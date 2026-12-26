using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;

partial class Win
{
    static readonly string[] bundledInterfaceFonts =
    {
        "Cascadia Code", "PT Serif",
        "Alegreya",
        "Alumni Sans",
        "Alumni Sans Pinstripe",
        "Amatic SC",
        "Andika",
        "Bad Script",
        "Bellota",
        "Brygada 1918",
        "Caveat",
        "Comfortaa",
        "Commissioner",
        "Cormorant Garamond",
        "Cuprum",
        "Exo 2",
        "Fira Code",
        "Fira Mono",
        "Geologica",
        "Golos Text",
        "IBM Plex Mono",
        "Inter",
        "JetBrains Mono",
        "Lobster",
        "Lora",
        "Manrope",
        "Marck Script",
        "Montserrat",
        "Neucha",
        "Old Standard TT",
        "Onest",
        "Oswald",
        "Pacifico",
        "Pangolin",
        "Play",
        "Playfair Display",
        "Press Start 2P",
        "PT Mono",
        "Roboto Condensed",
        "Roboto Mono",
        "Ruslan Display",
        "Russo One",
        "Source Code Pro",
        "Unbounded",
        "Vollkorn",
        "Yanone Kaffeesatz",
        "Yeseva One",
    };
    internal static readonly DependencyProperty InterfaceTextScaleProperty = DependencyProperty.Register(
        "InterfaceTextScale", typeof(double), typeof(Win), new PropertyMetadata(1.0));
    sealed class TextScaleConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is double scale && parameter is double size ? scale * size : DependencyProperty.UnsetValue;
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
    static readonly IValueConverter textScaleConverter = new TextScaleConverter();

    void TrackTextSize(DependencyObject target, DependencyProperty property, double size) =>
        BindingOperations.SetBinding(target, property, new Binding {
            Source = this, Path = new PropertyPath(InterfaceTextScaleProperty), Mode = BindingMode.OneWay,
            Converter = textScaleConverter, ConverterParameter = size
        });

    internal static FontFamily InterfaceFont(string name) => name switch
    {
        string value when bundledInterfaceFonts.Contains(value) =>
            new FontFamily(new Uri(AppContext.BaseDirectory), $"./assets/fonts/#{value}, Segoe UI, Segoe UI Symbol"),
        "Calibri" => new FontFamily("Calibri, Segoe UI"),
        _ => new FontFamily("Segoe UI Variable Text, Segoe UI")
    };

    void ApplyTypography()
    {
        if (!string.IsNullOrEmpty(S.TextFont) && S.TextFont != "Calibri" && !bundledInterfaceFonts.Contains(S.TextFont))
            S.TextFont = "Cascadia Code";
        var scale = double.IsFinite(S.TextScale) ? Math.Clamp(S.TextScale, .8, 1.5) : 1;
        SetValue(InterfaceTextScaleProperty, scale);
        FontFamily = InterfaceFont(S.TextFont);
        FontSize = 12 * scale;
        ShellResized(null, null);
        if (captionTitle != null)
        {
            var theme = Theme.All.FirstOrDefault(item => item.Name == S.Theme) ?? Theme.All[0];
            captionTitle.FontFamily = string.IsNullOrEmpty(S.TextFont) ? new FontFamily(theme.ControlKind == 1 ? "Tahoma" : theme.Font) : FontFamily;
        }
    }

    void BuildTypographyOptions(StackPanel parent)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 9, 0, 0) };
        panel.Children.Add(Tx(UI("Шрифт интерфейса", "Interface font"), 17, true));
        var searchLabel = UI("Поиск шрифта", "Find a font");
        panel.Children.Add(Tx(searchLabel, 12, false, "Sub"));
        var search = new TextBox { Margin = new Thickness(0, 3, 0, 7), FontFamily = InterfaceFont("") };
        System.Windows.Automation.AutomationProperties.SetName(search, searchLabel);
        panel.Children.Add(search);
        var picker = new ComboBox { MaxDropDownHeight = 300, FontFamily = InterfaceFont("") };
        System.Windows.Automation.AutomationProperties.SetName(picker, UI("Гарнитура", "Typeface"));
        panel.Children.Add(picker);
        var names = new[] { "", "Calibri" }.Concat(bundledInterfaceFonts)
            .Select(name => (Name: name, Label: name.Length == 0 ? UI("Системный", "System default") : name)).ToArray();
        picker.ItemsSource = names.Select(n => n.Label).ToArray();
        var results = new StackPanel();
        var resultScroll = new ScrollViewer { Content = results, MaxHeight = 180,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed };
        panel.Children.Add(resultScroll);
        void SelectFont(string name)
        {
            if (string.Equals(S.TextFont, name, StringComparison.Ordinal)) return;
            S.TextFont = name;
            ApplyTypography();
            Dirty();
        }
        var noMatches = Tx(UI("Шрифты не найдены", "No matching fonts"), 11, false, "Sub");
        panel.Children.Add(noMatches);
        var sample = Tx("LagLab · Connections 0123456789\nСоединения · Съешь ещё этих мягких французских булок", 13, false, "Sub");
        sample.Margin = new Thickness(0, 7, 0, 8);
        panel.Children.Add(sample);
        string Candidate() => picker.SelectedIndex >= 0 ? names[picker.SelectedIndex].Name : S.TextFont;
        var previewTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        previewTimer.Tick += (_, _) =>
        {
            previewTimer.Stop();
            if (picker.Visibility == Visibility.Visible) SelectFont(Candidate());
        };
        panel.Unloaded += (_, _) => previewTimer.Stop();
        string lastApplied = null;
        void FilterFonts()
        {
            string query = search.Text.Trim();
            string applied = S.TextFont ?? "";
            if (lastApplied != applied)
            {
                previewTimer.Stop();
                lastApplied = applied;
                picker.SelectedIndex = Array.FindIndex(names, n => n.Name == applied);
            }
            picker.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            results.Children.Clear();
            if (query.Length > 0)
            {
                foreach (var font in names.Where(n => n.Label.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    (n.Name == "Fira Mono" && "zxc".Contains(query, StringComparison.OrdinalIgnoreCase))))
                {
                    var match = Btn(font.Label, () => { SelectFont(font.Name); FilterFonts(); });
                    match.FontFamily = InterfaceFont("");
                    match.Margin = new Thickness(0, 0, 0, 4);
                    results.Children.Add(match);
                }
            }
            resultScroll.Visibility = results.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            resultScroll.ScrollToTop();
            noMatches.Visibility = query.Length > 0 && results.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        FilterFonts();
        refresh.Add(FilterFonts);
        search.TextChanged += (_, _) => FilterFonts();
        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedIndex < 0 || picker.SelectedIndex >= names.Length) return;
            previewTimer.Stop();
            if (Candidate() != S.TextFont) previewTimer.Start();
        };
        var caption = Tx("", 12, true);
        panel.Children.Add(caption);
        var size = new Sld(80, 150, S.TextScale * 100);
        panel.Children.Add(size);
        void UpdateLabel() => caption.Text = UI("Размер текста · ", "Text size · ") + (S.TextScale * 100).ToString("0") + "%";
        void SetSize(double percent)
        {
            S.TextScale = Math.Clamp(Math.Round(percent), 80, 150) / 100;
            ApplyTypography(); UpdateLabel(); Dirty();
        }
        size.Changed += SetSize;
        Actions(panel, (UI("− Меньше", "− Smaller"), () => { SetSize(S.TextScale * 100 - 5); size.Put(S.TextScale * 100); }),
            ("100%", () => { SetSize(100); size.Put(100); }),
            (UI("＋ Больше", "＋ Larger"), () => { SetSize(S.TextScale * 100 + 5); size.Put(S.TextScale * 100); }));
        UpdateLabel();
        parent.Children.Add(WorkspacePanel(panel));
    }
}
