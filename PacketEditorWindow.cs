using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

partial class Win
{
    Window CreatePacketEditorWindow(string title, StackPanel content, double width, double height)
    {
        var theme = Theme.All.FirstOrDefault(t => t.Name == S.Theme) ?? Theme.All[0];
        var editor = new Window
        {
            Title = title, Owner = this, Icon = Icon, ShowInTaskbar = false, FontFamily = FontFamily, FontSize = FontSize,
            Width = width, Height = height, MinWidth = 400, MinHeight = 360, UseLayoutRounding = true,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = ResourceBrush("Bg"),
            WindowStyle = S.CustomCaption ? WindowStyle.None : WindowStyle.SingleBorderWindow
        };
        editor.Resources.MergedDictionaries.Add(Resources);
        var root = new Grid { ClipToBounds = true };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        var scroll = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);
        editor.Content = root;
        editor.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; editor.Close(); } };
        if (!S.CustomCaption) return editor;

        WindowChrome.SetWindowChrome(editor, new WindowChrome
        {
            CaptionHeight = 36, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false
        });
        var bar = new Grid { Height = 36, Background = theme.ControlKind == 1 ? Gradient("#2188F1", "#0754C2") : Gradient(theme.Track, theme.Card) };
        if (theme.Artwork != null)
            bar.Children.Add(new Border { Background = ResourceBrush("ThemeTexture"), Opacity = .23, IsHitTestVisible = false });
        var row = new DockPanel { Margin = new Thickness(12, 0, 3, 0) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(buttons, Dock.Right);
        row.Children.Add(buttons);
        Button AddButton(string symbol, string actionName, Action action, bool close = false)
        {
            var button = new Button { Content = symbol, Padding = new Thickness(0), FontSize = 15 };
            WindowChrome.SetIsHitTestVisibleInChrome(button, true);
            System.Windows.Automation.AutomationProperties.SetName(button, actionName);
            StyleCaptionButton(button, theme, close);
            button.Click += (_, _) => action();
            buttons.Children.Add(button);
            return button;
        }
        AddButton("—", UI("Свернуть", "Minimize"), () => SystemCommands.MinimizeWindow(editor));
        var maximize = AddButton("□", UI("Развернуть или восстановить", "Maximize or restore"), () =>
        {
            if (editor.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(editor);
            else SystemCommands.MaximizeWindow(editor);
        });
        AddButton("×", UI("Закрыть", "Close"), editor.Close, close: true);
        editor.StateChanged += (_, _) =>
        {
            maximize.Content = editor.WindowState == WindowState.Maximized ? "❐" : "□";
            editor.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
                new Action(() => root.Margin = MaximizedContentInsets(editor)));
        };
        var label = Tx(title, 13, true);
        label.TextWrapping = TextWrapping.NoWrap;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        if (theme.ControlKind == 1) label.Foreground = Brushes.White;
        row.Children.Add(label);
        bar.Children.Add(row);
        root.Children.Add(bar);
        return editor;
    }
}
