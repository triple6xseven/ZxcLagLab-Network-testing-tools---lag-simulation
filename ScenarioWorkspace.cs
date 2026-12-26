using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

partial class Win
{
    Grid editorSurface;
    StackPanel projectInspector, adaptiveInspector;
    Grid workspaceBody, workspaceCenter;
    ColumnDefinition workspaceLibraryColumn, workspaceInspectorColumn;
    RowDefinition workspaceTimelineRow, workspaceStepsRow;

    void ExitScenarioWorkspace()
    {
        if (editorSurface != null) { pageBody.Children.Remove(editorSurface); editorSurface = null; }
        workspaceBody = null; workspaceCenter = null;
        scenarioRun = scenarioPause = scenarioStop = scenarioRecord = null;
        scenarioPlanTitle = null;
        scenarioProgress = null;
        sv.Visibility = Visibility.Visible;
    }
    GridSplitter WorkflowSplitter(bool rows, string name)
    {
        var splitter = new GridSplitter
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            ResizeDirection = rows ? GridResizeDirection.Rows : GridResizeDirection.Columns,
            ShowsPreview = true, ToolTip = name
        };
        splitter.SetResourceReference(Control.BackgroundProperty, "Track");
        System.Windows.Automation.AutomationProperties.SetName(splitter, name);
        return splitter;
    }
    Border WorkspacePanel(UIElement content) { var panel = new Border { Child = content, CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Margin = new Thickness(4) }; panel.SetResourceReference(Border.BorderThicknessProperty,"FrameThickness");panel.SetResourceReference(Border.BackgroundProperty, "Card"); panel.SetResourceReference(Border.BorderBrushProperty, "PanelOutline"); return panel; }
    ScrollViewer InspectorScroll(StackPanel content) { var view = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, CanContentScroll = false }; _ = new SmoothWheel(view, () => S.SmoothScroll, () => S.ScrollDurationMs); return view; }
    void BuildScenarioWorkspace()
    {
        sv.Visibility = Visibility.Collapsed;
        editorSurface = new Grid { Margin = new Thickness(18,10,18,18) };
        editorSurface.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); editorSurface.RowDefinitions.Add(new RowDefinition());
        var top = new StackPanel();
        BuildRunActions(top);
        var steps = Actions(top, (UI("Сохранить сценарий", "Save scenario"), SaveScenario), (UI("Отменить", "Undo"), () => History(false)), (UI("Повторить", "Redo"), () => History(true)),
            (UI("Результаты", "Results"), () => { S.Tab = 6; BuildTab(); }), (UI("История запусков", "Run history"), ShowRunHistory),
            (UI("Сбросить размеры панелей", "Reset pane sizes"), () => { S.ScenarioLibraryWidth = 180; S.ScenarioInspectorWidth = 320; S.ScenarioTimelineShare = .55; ApplyScenarioPaneSizes(); Dirty(); }));
        steps.Margin = new Thickness(0, 0, 0, 4);
        scenarioStatus = Tx("", 12, false, "Sub"); top.Children.Add(scenarioStatus); top.Margin = new Thickness(4, 0, 4, 10); editorSurface.Children.Add(top);
        var body = workspaceBody = new Grid();
        workspaceLibraryColumn = new ColumnDefinition { MinWidth = 118, MaxWidth = 320 };
        workspaceInspectorColumn = new ColumnDefinition { MinWidth = 225, MaxWidth = 600 };
        body.ColumnDefinitions.Add(workspaceLibraryColumn);
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
        body.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 200 });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
        body.ColumnDefinitions.Add(workspaceInspectorColumn);
        Grid.SetRow(body, 1); editorSurface.Children.Add(body);
        var librarySplitter = WorkflowSplitter(false, UI("Ширина библиотеки", "Library width"));
        Grid.SetColumn(librarySplitter, 1); body.Children.Add(librarySplitter);
        librarySplitter.DragCompleted += (_, _) => { S.ScenarioLibraryWidth = workspaceLibraryColumn.ActualWidth; Dirty(); };
        var inspectorSplitter = WorkflowSplitter(false, UI("Ширина инспектора", "Inspector width"));
        Grid.SetColumn(inspectorSplitter, 3); body.Children.Add(inspectorSplitter);
        inspectorSplitter.DragCompleted += (_, _) => { S.ScenarioInspectorWidth = workspaceInspectorColumn.ActualWidth; Dirty(); };
        var library = new Grid(); library.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); library.RowDefinitions.Add(new RowDefinition()); library.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var libraryHead = new StackPanel(); libraryHead.Children.Add(Tx(UI("Библиотека", "Library"), 16, true)); var search = new TextBox { Margin = new Thickness(0, 10, 0, 10) }; search.SetCurrentValue(ToolTipProperty, UI("Поиск по названию, описанию и тегам", "Search name, description and tags")); search.TextChanged += (_, _) => FillLibrary(search.Text); libraryHead.Children.Add(search); library.Children.Add(libraryHead);
        libraryList = new ListBox(); Grid.SetRow(libraryList, 1); library.Children.Add(libraryList); FillLibrary("");
        libraryList.SelectionChanged += (_, _) => { if (!loadingScenarioLibrary && libraryList.SelectedItem is ListBoxItem item && item.Tag is Scenario plan && plan.Id != editing.Id) OpenScenario(plan); };
        var libraryActions = new StackPanel();
        Actions(libraryActions,
            (UI("+ Новый", "+ New"), () => { if (!ConfirmLeavingScenario()) return; SetScenarioDraft(new Scenario { Name = UI("Новый сценарий", "New scenario") }); BuildTab(); }),
            (UI("Копия", "Copy"), () => { var copy = ModelJson.Clone(editing); copy.Id = Guid.NewGuid().ToString("N"); copy.Name += UI(" — копия", " — copy"); SetScenarioDraft(copy); BuildTab(); }),
            (UI("Импорт", "Import"), ImportScenario), (UI("Экспорт", "Export"), ExportScenario));
        Actions(libraryActions,
            (UI("Примеры", "Examples"), () => { AddScenarioExamples(); FillLibrary(search.Text); Dirty(); }),
            (UI("Удалить", "Delete"), () =>
            {
                var saved = S.Scenarios.Items.FirstOrDefault(item => item.Id == editing.Id);
                if (saved == null) { Say(UI("Этот сценарий ещё не сохранён.", "This scenario has not been saved."), true); return; }
                if (!ConfirmWorkflowChange(UI("Удалить сценарий", "Delete scenario"), saved.Name)) return;
                S.Scenarios.Items.Remove(saved);
                Dirty(); FillLibrary(search.Text);
            }));
        Grid.SetRow(libraryActions, 2); library.Children.Add(libraryActions); body.Children.Add(WorkspacePanel(library));
        var center = workspaceCenter = new Grid();
        center.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        center.RowDefinitions.Add(workspaceTimelineRow = new RowDefinition { MinHeight = 70 });
        center.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
        center.RowDefinitions.Add(workspaceStepsRow = new RowDefinition { MinHeight = 55 });
        var centerHead = new StackPanel();
        centerHead.Children.Add(scenarioPlanTitle = Tx(editing.Name, 18, true));
        if (recordingPreviewId == editing.Id)
            centerHead.Children.Add(Tx(UI("Предпросмотр записи. Проверьте шаги, задайте название и сохраните сценарий.", "Recording preview. Review the steps, enter a name and save the scenario."), 12, true, "Accent"));
        else centerHead.Children.Add(Tx(UI("Откройте сценарий или добавьте шаг. Выбранный шаг редактируется справа.", "Open a scenario or add a step. Edit the selected step on the right."), 12, false, "Sub"));
        TextEdit(centerHead, UI("Название сценария", "Scenario name"), editing.Name, name => Edit(() => editing.Name = name));
        var viewControls = new WrapPanel { Margin = new Thickness(0, 2, 0, 4) };
        Button Small(string text, Action action) { var b = Btn(text, action); b.Padding = new Thickness(8, 4, 8, 4); b.Margin = new Thickness(0, 0, 5, 0); return b; }
        viewControls.Children.Add(Small("−", () => { timeline.PixelsPerSecond = Math.Max(2, timeline.PixelsPerSecond / 1.5); timeline.InvalidateVisual(); }));
        viewControls.Children.Add(Small("+", () => { timeline.PixelsPerSecond = Math.Min(500, timeline.PixelsPerSecond * 1.5); timeline.InvalidateVisual(); }));
        viewControls.Children.Add(Small(UI("Весь сценарий", "Fit timeline"), () => FitTimeline()));
        viewControls.Children.Add(Small("←", () => { timeline.Offset = Math.Max(0, timeline.Offset - 5); timeline.InvalidateVisual(); })); viewControls.Children.Add(Small("→", () => { timeline.Offset += 5; timeline.InvalidateVisual(); }));
        centerHead.Children.Add(viewControls); center.Children.Add(centerHead);
        timeline = new ScenarioTimeline { Plan = editing, Res = ResourceBrush, MinHeight = 70, Selected = selectedClip?.Id }; Grid.SetRow(timeline, 1); center.Children.Add(timeline);
        var timelineSplitter = WorkflowSplitter(true, UI("Высота шкалы и шагов", "Timeline and steps height"));
        Grid.SetRow(timelineSplitter, 2); center.Children.Add(timelineSplitter);
        timelineSplitter.DragCompleted += (_, _) =>
        {
            double height = workspaceTimelineRow.ActualHeight + workspaceStepsRow.ActualHeight;
            if (height > 0) { S.ScenarioTimelineShare = Math.Clamp(workspaceTimelineRow.ActualHeight / height, .2, .8); Dirty(); }
        };
        timeline.Pick += id => { selectedClip = editing.Clips.FirstOrDefault(x => x.Id == id); ShowInspector(0); LoadClip(); };
        timeline.Move += (id, time) => { var clip = editing.Clips.FirstOrDefault(x => x.Id == id); if (clip != null) { Edit(() => clip.Start = time); LoadClip(); } };
        timeline.Loaded += (_, _) => FitTimeline();
        var clipActions = new StackPanel(); Actions(clipActions, (UI("+ Шаг", "+ Clip"), () => { var clip = new ScenarioClip { Start = editing.Length, Name = UI("Шаг", "Clip") }; Edit(() => editing.Clips.Add(clip)); selectedClip = clip; ShowInspector(0); LoadClip(); FitTimeline(); }), (UI("Дублировать", "Duplicate"), () => { if (selectedClip == null) return; var copy = ModelJson.Clone(selectedClip); copy.Id = Guid.NewGuid().ToString("N"); copy.Start = selectedClip.End; Edit(() => editing.Clips.Add(copy)); selectedClip = copy; LoadClip(); FitTimeline(); }), (UI("Удалить шаг", "Delete clip"), () => { if (selectedClip == null) return; Edit(() => editing.Clips.Remove(selectedClip)); selectedClip = editing.Clips.FirstOrDefault(); LoadClip(); }), (UI("+ Маркер", "+ Marker"), () => { Edit(() => editing.Markers.Add(new() { Time = runner.Running ? runner.Position : selectedClip?.Start ?? 0, Text = "Marker " + (editing.Markers.Count + 1) })); BuildProjectInspector(); }));
        var stepsPane = new DockPanel(); Grid.SetRow(stepsPane, 3); center.Children.Add(stepsPane);
        DockPanel.SetDock(clipActions, Dock.Top); stepsPane.Children.Add(clipActions);
        clipList = new ListBox{ItemTemplate=ClipTableTemplate()}; VirtualizingStackPanel.SetIsVirtualizing(clipList, true); VirtualizingStackPanel.SetVirtualizationMode(clipList, VirtualizationMode.Recycling); stepsPane.Children.Add(clipList); RefreshClipList(); clipList.SelectionChanged += (_, _) => { if (clipList.SelectedItem is ScenarioClip clip) { selectedClip = clip; ShowInspector(0); LoadClip(); } };
        var middle = WorkspacePanel(center); Grid.SetColumn(middle, 2); body.Children.Add(middle);
        var inspector = new DockPanel(); var tabs = new StackPanel(); Actions(tabs, (UI("Шаг", "Clip"), () => ShowInspector(0)), (UI("Сценарий", "Project"), () => ShowInspector(1)), (UI("Правила", "Rules"), () => ShowInspector(2))); DockPanel.SetDock(tabs, Dock.Top); inspector.Children.Add(tabs);
        var inspectorViews = new Grid(); clipInspector = new(); projectInspector = new() { Visibility = Visibility.Collapsed }; adaptiveInspector = new() { Visibility = Visibility.Collapsed };
        inspectorViews.Children.Add(InspectorScroll(clipInspector)); inspectorViews.Children.Add(InspectorScroll(projectInspector)); inspectorViews.Children.Add(InspectorScroll(adaptiveInspector)); inspector.Children.Add(inspectorViews);
        var right = WorkspacePanel(inspector); Grid.SetColumn(right, 4); body.Children.Add(right); pageBody.Children.Add(editorSurface);
        editorSurface.SizeChanged += (_, _) => UpdateWorkspaceColumns();
        ApplyScenarioPaneSizes();
        BuildProjectInspector(); BuildAdaptivePanel(adaptiveInspector); ShowInspector(0); LoadClip(); UpdateScenarioStatus();
    }
    void UpdateWorkspaceColumns()
    {
        if (workspaceBody == null || editorSurface.ActualWidth <= 0) return;
        ApplyScenarioColumnLimits(editorSurface.ActualWidth);
    }

    void ApplyScenarioColumnLimits(double width)
    {
        workspaceLibraryColumn.MaxWidth = Math.Clamp(width * .25, workspaceLibraryColumn.MinWidth, 320);
        workspaceInspectorColumn.MaxWidth = Math.Clamp(width * .4, workspaceInspectorColumn.MinWidth, 600);
        workspaceLibraryColumn.Width = new GridLength(Math.Clamp(S.ScenarioLibraryWidth, workspaceLibraryColumn.MinWidth, workspaceLibraryColumn.MaxWidth));
        workspaceInspectorColumn.Width = new GridLength(Math.Clamp(S.ScenarioInspectorWidth, workspaceInspectorColumn.MinWidth, workspaceInspectorColumn.MaxWidth));
    }

    void ApplyScenarioPaneSizes()
    {
        ApplyScenarioColumnLimits(editorSurface.ActualWidth > 0 ? editorSurface.ActualWidth : 950);
        double share = double.IsFinite(S.ScenarioTimelineShare) ? Math.Clamp(S.ScenarioTimelineShare, .2, .8) : .55;
        workspaceTimelineRow.Height = new GridLength(share, GridUnitType.Star);
        workspaceStepsRow.Height = new GridLength(1 - share, GridUnitType.Star);
    }
    void FitTimeline() { if (timeline == null) return; timeline.Offset = 0; timeline.PixelsPerSecond = Math.Clamp((Math.Max(80, timeline.ActualWidth) - 24) / Math.Max(1, editing.Length), 0.01, 500); timeline.InvalidateVisual(); }
    void ShowInspector(int index) { if (clipInspector == null) return; var panels = new[] { clipInspector, projectInspector, adaptiveInspector }; for (int i = 0; i < panels.Length; i++) { panels[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed; if (panels[i].Parent is ScrollViewer view) view.Visibility = i == index ? Visibility.Visible : Visibility.Collapsed; } }
    void BuildProjectInspector()
    {
        if (projectInspector == null) return; var p = projectInspector; p.Children.Clear();
        TextEdit(p, UI("Описание", "Description"), editing.Description, s => Edit(() => editing.Description = s)); TextEdit(p, UI("Теги", "Tags"), editing.Tags, s => Edit(() => editing.Tags = s));
        Number(p, "Seed", editing.Seed, int.MinValue, int.MaxValue, v => Edit(() => editing.Seed = (int)v)); Number(p, UI("Повторы (0 — бесконечно)", "Loops (0 = infinite)"), editing.Loops, 0, 1000000, v => Edit(() => editing.Loops = (int)v));
        Choice(p, UI("После остановки", "After stop"), new[] { UI("Исходные эффекты", "Restore effects"), UI("Отключить эффекты", "Disable effects"), UI("Оставить как есть", "Keep effects") }, (int)editing.Stop, i => Edit(() => editing.Stop = (StopBehavior)i));
        p.Children.Add(Tx(UI("После обычной остановки движок остаётся открыт. Этот выбор относится к общему профилю и связанным правилам. «Стоп всё» останавливает движок.",
            "After a normal stop, the engine stays open. This choice affects the shared profile and linked rules. Stop all closes the engine."), 11, false, "Sub"));
        Number(p, UI("Сетка таймлайна, с", "Timeline snap, s"), timeline.Snap, 0, 60, v => timeline.Snap = v);
        p.Children.Add(Tx(UI("Пробелы — чистая сеть. Пауза удерживает текущие эффекты. Replace заменяет профиль; Add объединяет эффекты. Больший приоритет применяется позже.", "Gaps are clean. Pause holds current effects. Replace replaces the profile; Add combines effects. Higher priority applies later."), 12, false, "Sub"));
        foreach (var mark in editing.Markers.ToArray()) { TextEdit(p, $"{mark.Time:0.###} s", mark.Text, s => Edit(() => mark.Text = s)); Actions(p, (UI("Удалить маркер", "Remove marker"), () => { Edit(() => editing.Markers.Remove(mark)); BuildProjectInspector(); })); }
    }
}
