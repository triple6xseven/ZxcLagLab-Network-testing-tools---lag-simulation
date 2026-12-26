using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

partial class Win
{
    ScenarioRunner runner;
    Scenario editing;
    ScenarioClip selectedClip;
    readonly Stack<string> undo = new(), redo = new();
    readonly ConcurrentQueue<string> notices = new();
    TextBlock scenarioStatus, measurementStatus;
    TextBlock globalEffectStatus;
    double rateTime, rateMbps; long rateBytes;
    StackPanel clipInspector;
    ListBox clipList, libraryList;
    ScenarioTimeline timeline;
    TelemetryChart telemetry;
    bool recording, startingScenario;
    readonly System.Diagnostics.Stopwatch recordClock = new();
    EffectTimelineRecorder recorder;
    bool recordingLastEngineState;
    string recordingPreviewId;
    Button scenarioRun, scenarioPause, scenarioStop, scenarioRecord;
    ProgressBar scenarioProgress;
    TextBlock scenarioPlanTitle;
    string UI(string ru, string en) => L.I == 1 ? en : L.Russian(ru);
    void SyncRecordState() { if (S == null || E == null) return; E.UpdateSettings(); if (recording) CaptureRecording(); }
    void InitScenarios()
    {
        runner = new(E, S); runner.Notice += m => { if (notices.Count < 200) notices.Enqueue(m); };
        if (S.Scenarios.Items.Count == 0)
        {
            AddScenarioExamples();
        }
        editing = ModelJson.Clone(S.Scenarios.Draft ?? S.Scenarios.Items.FirstOrDefault(x => x.Id == S.Scenarios.SelectedId) ?? S.Scenarios.Items.First());
        selectedClip = editing.Clips.FirstOrDefault();
    }

    void AddScenarioExamples()
    {
        void Add(string tag, string name, string description, double delay, double jitter, double loss, double rate = 0)
        {
            if (S.Scenarios.Items.Any(item => item.Tags?.Contains(tag, StringComparison.Ordinal) == true)) return;
            var example = ScenarioLibrary.Example(name, delay, jitter, loss, rate);
            example.Tags = $"{tag}, {UI("Пример", "Example")}";
            example.Description = description;
            example.Clips[0].Name = UI("Чистая сеть", "Baseline");
            example.Clips[1].Name = UI("Ухудшение", "Degradation");
            example.Clips[2].Name = UI("Восстановление", "Recovery");
            if (tag == "example-bufferbloat") example.Clips[1].Effects.Outbound.Kbps = 32;
            S.Scenarios.Items.Add(example);
        }
        Add("example-wifi", UI("Нестабильный Wi-Fi", "Unstable Wi-Fi"), UI("Плавное ухудшение задержки, джиттера и потерь с восстановлением.", "Gradual delay, jitter and loss with recovery."), 60, 40, 3);
        Add("example-mobile", UI("Мобильный канал", "Mobile uplink"), UI("Повышенный джиттер и ограничение пропускной способности.", "Elevated jitter and a bandwidth limit."), 120, 80, 2, 128);
        Add("example-bufferbloat", UI("Перегруженный буфер", "Bufferbloat"), UI("Разные ограничения скорости для входящего и исходящего трафика.", "Different bandwidth limits for inbound and outbound traffic."), 50, 20, 0, 64);
    }
    WrapPanel Actions(StackPanel parent, params (string label, Action action)[] actions) { var panel = new WrapPanel { Margin = new Thickness(0, 6, 0, 6) }; foreach (var a in actions) { var b = Btn(a.label, a.action); b.Margin = new Thickness(0, 0, 6, 6); panel.Children.Add(b); } parent.Children.Add(panel); return panel; }
    void TextEdit(StackPanel p, string label, string text, Action<string> change) { p.Children.Add(Tx(label, 12, false, "Sub")); var box = new TextBox { Text = text ?? "", Margin = new Thickness(0, 3, 0, 7) }; box.LostKeyboardFocus += (_, _) => { if (box.Text != (text ?? "")) { change(box.Text); text = box.Text; } }; p.Children.Add(box); }
    void Number(StackPanel p, string label, double value, double min, double max, Action<double> change)
    {
        p.Children.Add(Tx(label, 12, false, "Sub")); var b = new TextBox { Text = value.ToString("0.###", CultureInfo.InvariantCulture), Margin = new Thickness(0, 3, 0, 7) };
        void Commit() { if (double.TryParse(b.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) && v >= min && v <= max) { if (v != value) { change(v); value = v; } b.ClearValue(Control.BorderBrushProperty); } else { b.SetResourceReference(Control.BorderBrushProperty, "Bad"); b.ToolTip = $"{min} … {max}"; b.Text = value.ToString(CultureInfo.InvariantCulture); } }
        b.LostKeyboardFocus += (_, _) => Commit(); b.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { Commit(); e.Handled = true; } }; p.Children.Add(b);
    }
    Sw Toggle(StackPanel p, string text, bool value, Action<bool> change)
    {
        var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
        var sw = new Sw(value);
        System.Windows.Automation.AutomationProperties.SetName(sw, text);
        DockPanel.SetDock(sw, Dock.Right);
        row.Children.Add(sw);
        row.Children.Add(Tx(text));
        sw.Changed += change;
        p.Children.Add(row);
        return sw;
    }
    void Choice(StackPanel p, string label, string[] labels, int selected, Action<int> changed) { p.Children.Add(Tx(label, 12, false, "Sub")); if (labels.Length == 0) return; var combo = new ComboBox { ItemsSource = labels, SelectedIndex = Math.Clamp(selected, 0, labels.Length - 1), Margin = new Thickness(0, 4, 0, 8), Padding = new Thickness(6) }; combo.SelectionChanged += (_, _) => { if (combo.SelectedIndex >= 0) changed(combo.SelectedIndex); }; p.Children.Add(combo); }
    void RememberEdit() { undo.Push(JsonSerializer.Serialize(editing, ModelJson.Options)); if (undo.Count > 100) { var keep = undo.Take(100).Reverse().ToArray(); undo.Clear(); foreach (var s in keep) undo.Push(s); } redo.Clear(); }
    void Changed() { S.Scenarios.Draft = editing; Dirty(); if (scenarioPlanTitle != null) scenarioPlanTitle.Text = editing.Name; timeline?.InvalidatePlan(); RefreshClipList(); }
    void Edit(Action action) { RememberEdit(); action(); Changed(); }
    async void StartScenario() => await StartScenarioFromUiAsync();
    async System.Threading.Tasks.Task StartScenarioFromUiAsync()
    {
        if (recording || startingScenario || runner.Running || busy || stoppingAll) return;
        if (editing.Clips.Count == 0) { Say(UI("Добавьте хотя бы один шаг.", "Add at least one step."), true); return; }
        startingScenario = true;
        UpdateScenarioStatus();
        bool replacing = E.On;
        try { StoreCompletedScenario(); traffic.StopCapture(); comparisonCaptureStart = System.Threading.Interlocked.Read(ref traffic.CapturePackets); await runner.StartAsync(editing); gen++; runLaunchStatus = ""; }
        catch (Exception error)
        {
            var reason = error.Message.StartsWith("err.", StringComparison.Ordinal) ? ErrorMessage(error.Message) : error.Message;
            runLaunchStatus = reason + " · " + (E.On
                ? UI("Предыдущий сеанс продолжает работать.", "The previous session is still active.")
                : replacing ? UI("Предыдущий сеанс остановлен. Эффекты выключены.", "The previous session stopped. Effects are off.")
                    : UI("Эффекты выключены.", "Effects are off."));
            Say(runLaunchStatus, true);
        }
        finally { startingScenario = false; UpdBtn(); UpdateScenarioStatus(); UpdateRunGuide(); SyncMonitoring(); }
    }
    bool stoppingAll;
    async void StopScenario(bool emergency = false) => await StopScenarioFromUiAsync(emergency);
    async System.Threading.Tasks.Task StopScenarioFromUiAsync(bool emergency = false) {
        if (emergency) {
            if (stoppingAll) return;
            stoppingAll = true;
            UpdateRunGuide();
            try {
                ReleaseCursorFence();
                if (busy) wantOff = true;
                traffic.StopCapture();
                await runner.StopAsync(true);
                await streamProxy.StopAsync();
                UpdateTrafficTables();
                runLaunchStatus = "";
            }
            finally { stoppingAll = false; }
        }
        else await runner.StopAsync();
        StoreCompletedScenario();
        UpdBtn();
        UpdateScenarioStatus();
        UpdateRunGuide();
    }
    void CardScript()
    {
        var c = Card("c.script");
        var plans = S.Scenarios.Items.ToArray();
        var names = new[] { UI("Открытый черновик", "Current draft") }.Concat(plans.Select(x => x.Name)).ToArray();
        Choice(c, UI("Открыть из библиотеки", "Open from the library"), names, 1 + Array.FindIndex(plans, x => x.Id == editing.Id), i => { if (i > 0 && !runner.Running) OpenScenario(plans[i - 1]); });
        scenarioStatus = Tx("", 12, false, "Sub"); c.Children.Add(scenarioStatus);
        BuildRunActions(c);
        timeline = new ScenarioTimeline { Plan = editing, Height = 84, Compact = true, Res = ResourceBrush }; c.Children.Add(timeline);
        c.Children.Add(Tx(RecordingExplanation(), 11, false, "Sub"));
        Actions(c, (UI("Открыть редактор →", "Open editor →"), () => { S.Tab = 5; Build(); }), (UI("Отключить всё", "Emergency stop"), () => StopScenario(true)));
        UpdateScenarioStatus();
    }

    string RecordingExplanation() => UI("Запись сохраняет настройки глобальных эффектов, время изменений и состояние движка. Меняйте эффекты на «Обзоре», затем завершите запись. Проверьте шаги в предпросмотре и сохраните сценарий.",
        "Recording saves global effect settings, change times and engine state. Adjust effects on the Dashboard, then finish recording. Review the steps in the preview and save the scenario.");

    void BuildRunActions(StackPanel panel)
    {
        var actions = Actions(panel,
            (UI("▶ Запустить сценарий", "▶ Run scenario"), StartScenario),
            (UI("Ⅱ Пауза", "Ⅱ Pause"), () => { if (runner.Paused) runner.Resume(); else runner.Pause(); UpdateScenarioStatus(); }),
            (UI("■ Остановить", "■ Stop"), () => StopScenario()),
            (UI("● Записать настройки", "● Record settings"), () => { if (recording) StopRecording(); else StartRecording(); }));
        scenarioRun = (Button)actions.Children[0];
        scenarioPause = (Button)actions.Children[1];
        scenarioStop = (Button)actions.Children[2];
        scenarioRecord = (Button)actions.Children[3];
        scenarioRecord.ToolTip = RecordingExplanation();
        scenarioProgress = new ProgressBar { Height = 4, Margin = new Thickness(0, 2, 0, 4), Minimum = 0, Maximum = 1, Visibility = Visibility.Collapsed };
        scenarioProgress.SetResourceReference(Control.ForegroundProperty, "Accent");
        scenarioProgress.SetResourceReference(Control.BackgroundProperty, "Track");
        panel.Children.Add(scenarioProgress);
    }
    Brush ResourceBrush(string k) => (Brush)Resources[k];
    bool loadingScenarioLibrary;
    void FillLibrary(string filter)
    {
        if (libraryList == null) return;
        loadingScenarioLibrary = true;
        try
        {
            libraryList.Items.Clear();
            foreach (var plan in S.Scenarios.Items.Where(x => (x.Name + " " + x.Tags + " " + x.Description).Contains(filter, StringComparison.OrdinalIgnoreCase)))
            {
                var text = new StackPanel(); text.Children.Add(Tx(plan.Name, 12, true));
                text.Children.Add(Tx($"{plan.Clips.Count} · {plan.Length:0.#} {U("s")}", 11, false, "Sub"));
                var item = new ListBoxItem { Content = text, Tag = plan, ToolTip = plan.Description };
                System.Windows.Automation.AutomationProperties.SetName(item, plan.Name);
                libraryList.Items.Add(item);
                if (plan.Id == editing.Id) libraryList.SelectedItem = item;
            }
        }
        finally { loadingScenarioLibrary = false; }
    }
    bool ConfirmLeavingScenario()
    {
        if (editing.Clips.Count == 0 && string.IsNullOrEmpty(editing.Description) && string.IsNullOrEmpty(editing.Tags)) return true;
        var saved = S.Scenarios.Items.FirstOrDefault(x => x.Id == editing.Id);
        if (saved != null && JsonSerializer.Serialize(saved, ModelJson.Options) == JsonSerializer.Serialize(editing, ModelJson.Options)) return true;
        return ConfirmWorkflowChange(UI("Открыть другой сценарий", "Open another scenario"),
            UI("Есть несохранённые изменения. Перейти к другому сценарию без сохранения?", "Unsaved scenario changes will be discarded. Continue?"));
    }

    void OpenScenario(Scenario plan)
    {
        if (plan.Id == editing.Id) return;
        if (!ConfirmLeavingScenario()) { FillLibrary(""); return; }
        SetScenarioDraft(ModelJson.Clone(plan));
        BuildTab();
    }

    void SetScenarioDraft(Scenario plan)
    {
        editing = plan;
        selectedClip = plan.Clips.FirstOrDefault();
        undo.Clear(); redo.Clear();
        S.Scenarios.SelectedId = plan.Id;
        Changed();
    }

    void SaveScenario()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(editing.Name)) throw new ArgumentException(UI("Укажите название сценария.", "Enter a scenario name."));
            if (editing.Clips.Count == 0) throw new ArgumentException(UI("Добавьте хотя бы один шаг.", "Add at least one step."));
            editing.Validate();
            var copy = ModelJson.Clone(editing);
            int index = S.Scenarios.Items.FindIndex(x => x.Id == copy.Id);
            if (index < 0) S.Scenarios.Items.Add(copy); else S.Scenarios.Items[index] = copy;
            S.Scenarios.Draft = ModelJson.Clone(editing);
            S.Scenarios.SelectedId = editing.Id;
            if (editing.Id == recordingPreviewId) { recordingPreviewId = null; BuildTab(); }
            else FillLibrary("");
            Dirty();
            Say(UI("Сценарий сохранён в библиотеке.", "Scenario saved to the library."), false);
        }
        catch (Exception error) { Say(error.Message, true); }
    }
    void History(bool forward) { var from = forward ? redo : undo; var to = forward ? undo : redo; if (from.Count == 0) return; to.Push(JsonSerializer.Serialize(editing, ModelJson.Options)); editing = JsonSerializer.Deserialize<Scenario>(from.Pop(), ModelJson.Options); selectedClip = editing.Clips.FirstOrDefault(); S.Scenarios.Draft = editing; Dirty(); BuildTab(); }
    void RefreshClipList() { if (clipList == null) return; var selected = selectedClip; clipList.ItemsSource = null; clipList.DisplayMemberPath = ""; clipList.ItemsSource = editing.Clips.OrderBy(x => x.Start).ToArray(); if (timeline != null) { timeline.Plan = editing; timeline.Selected = selected?.Id; timeline.InvalidateVisual(); } }
    void LoadClip()
    {
        if (clipInspector == null) return; clipInspector.Children.Clear(); if (selectedClip == null) { clipInspector.Children.Add(Tx(UI("Добавь или выбери шаг на таймлайне", "Add or select a clip on the timeline"), 13)); return; }
        var clip = selectedClip; timeline.Selected = clip.Id; timeline.InvalidateVisual();
        TextEdit(clipInspector, UI("Название шага", "Clip name"), clip.Name, s => Edit(() => clip.Name = s));
        var timing = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 }; clipInspector.Children.Add(timing);
        StackPanel Cell() { var p = new StackPanel { Margin = new Thickness(0, 0, 8, 0) }; timing.Children.Add(p); return p; }
        Number(Cell(), UI("Начало, с", "Start, s"), clip.Start, 0, 86400000, v => Edit(() => clip.Start = v));
        Number(Cell(), UI("Длительность, с", "Duration, s"), clip.Duration, 0.01, 86400, v => Edit(() => { clip.Duration = v; clip.RampIn = Math.Min(clip.RampIn, v); clip.RampOut = Math.Min(clip.RampOut, v - clip.RampIn); }));
        Number(Cell(), UI("Повторы", "Repeats"), clip.Repeat, 1, 1000000, v => Edit(() => clip.Repeat = (int)v));
        Toggle(clipInspector, UI("Эффекты включены", "Effects enabled"), clip.Effects.Enabled, v => Edit(() => clip.Effects.Enabled = v));
        var presets = S.Presets.ToArray(); if (presets.Length > 0) Choice(clipInspector, UI("Взять параметры пресета", "Copy preset parameters"), new[] { UI("Выбрать…", "Select…") }.Concat(presets.Select(PName)).ToArray(), 0, i => { if (i == 0) return; var preset = presets[i - 1]; var p = ProfileFromPreset(preset); Edit(() => { clip.Effects = preset.Snapshot?.Copy() ?? new() { Inbound = p.Copy(), Outbound = p.Copy() }; clip.PresetId = preset.Id; }); LoadClip(); });
        clipInspector.Children.Add(Tx(UI("Эффекты шага", "Clip effects"), 14, true));
        EditTrafficDirections(clipInspector, clip.Effects, RememberEdit, Changed);
        var advanced = new StackPanel(); clipInspector.Children.Add(new Expander { Header = UI("Переходы и пересечения", "Transitions and overlaps"), Content = advanced, Margin = new Thickness(0, 6, 0, 6) });
        Number(advanced, UI("Нарастание, с", "Ramp in, s"), clip.RampIn, 0, clip.Duration, v => Edit(() => { clip.RampIn = v; clip.RampOut = Math.Min(clip.RampOut, clip.Duration - v); }));
        Number(advanced, UI("Спад, с", "Ramp out, s"), clip.RampOut, 0, clip.Duration, v => Edit(() => { clip.RampOut = v; clip.RampIn = Math.Min(clip.RampIn, clip.Duration - v); }));
        Number(advanced, UI("Приоритет (больше — позже)", "Priority (higher applies later)"), clip.Priority, -100000, 100000, v => Edit(() => clip.Priority = (int)v));
        Choice(advanced, UI("Пересечения", "Overlap mode"), new[] { "Replace", "Add", "Priority / replace" }, (int)clip.Blend, i => Edit(() => clip.Blend = (BlendMode)i));
        Toggle(advanced, UI("Обновлять связанный пресет при запуске", "Resolve linked preset at run start"), clip.LinkedPreset, v => Edit(() => clip.LinkedPreset = v));
        Actions(advanced, (UI("Обрезать начало до позиции", "Trim start to playhead"), () => { double t = runner.Position; if (t > clip.Start && t < clip.End) Edit(() => { double end = clip.End; clip.Start = t; clip.Duration = end - t; clip.Repeat = 1; clip.RampIn = clip.RampOut = 0; }); LoadClip(); }), (UI("Обрезать конец до позиции", "Trim end to playhead"), () => { double t = runner.Position; if (t > clip.Start && t < clip.End) Edit(() => { clip.Duration = t - clip.Start; clip.Repeat = 1; clip.RampIn = clip.RampOut = 0; }); LoadClip(); }));
    }
    EffectProfile ProfileFromPreset(Preset preset) { var p = new EffectProfile(); foreach (var pair in preset.V) { var f = typeof(EffectProfile).GetField(pair.Key); if (f != null) f.SetValue(p, f.FieldType == typeof(bool) ? (object)(pair.Value > 0.5) : pair.Value); } return p.Normalize(); }
    void CardAdaptive() { BuildAdaptivePanel(Card(UI("Адаптивные правила", "Adaptive rules"))); }
    void BuildAdaptivePanel(StackPanel c)
    {

        TextEdit(c, UI("Сервер RTT (ICMP; пусто = отключено)", "RTT probe host (ICMP; blank = off)"), runner.ProbeHost, s => runner.ProbeHost = s);
        Toggle(c, UI("Измерять с учётом собственных эффектов (обратная связь)", "Include own impairments in probes (feedback)"), S.ProbeFeedback, v => { if (runner.Running) { Say(UI("Сначала остановите тест", "Stop the run first"), true); return; } S.ProbeFeedback = v; Dirty(); });
        c.Children.Add(Tx(UI("В базовом режиме ICMP исключён из эффектов. RTT-jitter — среднее |RTT[n] − RTT[n−1]| за последние 20 проб. Потери — доля неответивших ICMP-проб, а не всех пакетов приложения.", "Baseline mode excludes ICMP from impairments. RTT jitter = mean |RTT[n] − RTT[n−1]| over 20 probes. Probe loss is unanswered ICMP probes, not application packet loss."), 12, false, "Sub"));
        Toggle(c, UI("Использовать сохранённые измерения вместо живых", "Replay saved measurements instead of live probes"), editing.ReplayMeasurements, v => Edit(() => editing.ReplayMeasurements = v));
        Actions(c, (UI("+ Правило из выбранного шага", "+ Rule from selected clip"), () => { Edit(() => editing.Rules.Add(new() { Name = "Rule " + (editing.Rules.Count + 1), Effects = selectedClip?.Effects.Copy() ?? NetworkConfig.From(S) })); BuildTab(); }), (UI("Взять измерения последнего запуска", "Use last run measurements"), () => { if (runner.Report == null) return; Edit(() => { editing.Measurements = ModelJson.Clone(runner.Report.Probes); editing.ReplayMeasurements = true; }); }));
        foreach (var rule in editing.Rules.ToArray())
        {
            var p = new StackPanel(); c.Children.Add(new Expander { Header = rule.Name, Content = p });
            TextEdit(p, UI("Название", "Name"), rule.Name, s => Edit(() => rule.Name = s)); Choice(p, UI("Метрика", "Metric"), new[] { "RTT (ms)", "RTT jitter (ms)", "ICMP loss (%)" }, (int)rule.Metric, i => Edit(() => rule.Metric = (RuleMetric)i));
            Number(p, UI("Порог входа ≥", "Enter ≥"), rule.Enter, 0, 100000, v => Edit(() => rule.Enter = v)); Number(p, UI("Порог выхода ≤", "Exit ≤"), rule.Exit, 0, 100000, v => Edit(() => rule.Exit = v)); Number(p, UI("Удержание входа, с", "Enter dwell, s"), rule.EnterSeconds, 0, 3600, v => Edit(() => rule.EnterSeconds = v)); Number(p, UI("Удержание выхода, с", "Exit dwell, s"), rule.ExitSeconds, 0, 3600, v => Edit(() => rule.ExitSeconds = v)); Number(p, UI("Интервал срабатываний, с", "Cooldown, s"), rule.Cooldown, 0, 3600, v => Edit(() => rule.Cooldown = v)); Number(p, UI("Приоритет", "Priority"), rule.Priority, -10000, 10000, v => Edit(() => rule.Priority = (int)v));
            EffectEditor(p, "Inbound", rule.Effects.Inbound, RememberEdit, Changed); EffectEditor(p, "Outbound", rule.Effects.Outbound, RememberEdit, Changed); Actions(p, (UI("Удалить правило", "Delete rule"), () => { Edit(() => editing.Rules.Remove(rule)); BuildTab(); }));
        }
    }
    void UpdateScenarioStatus()
    {
        double sampleTime = Engine.Now(); if (rateTime > 0 && sampleTime > rateTime && E.SentBytes >= rateBytes) rateMbps = (E.SentBytes - rateBytes) * 8 / (sampleTime - rateTime) / 1000; rateBytes = E.SentBytes; rateTime = sampleTime;
        if (measurementStatus != null) UpdateScenarioMeasurements();
        if (recording && recordingLastEngineState != E.On) CaptureRecording();
        if (scenarioStatus == null) return;
        var plan = runner.Running ? runner.Active : editing;
        double elapsed = runner.Running ? runner.Position : 0;
        double duration = plan.Length;
        double cursor = duration > 0 && runner.Running ? elapsed % duration : 0;
        if (scenarioRun != null) scenarioRun.IsEnabled = !busy && !stoppingAll && !startingScenario && !runner.Running && !recording && editing.Clips.Count != 0;
        if (scenarioPause != null)
        {
            scenarioPause.IsEnabled = runner.Running;
            scenarioPause.Content = runner.Paused ? UI("▶ Продолжить", "▶ Resume") : UI("Ⅱ Пауза", "Ⅱ Pause");
        }
        if (scenarioStop != null) scenarioStop.IsEnabled = runner.Running;
        if (scenarioRecord != null)
        {
            scenarioRecord.IsEnabled = !startingScenario && !runner.Running;
            scenarioRecord.Content = recording ? UI("■ Завершить запись", "■ Finish recording") : UI("● Записать настройки", "● Record settings");
        }
        if (scenarioProgress != null)
        {
            scenarioProgress.Visibility = runner.Running ? Visibility.Visible : Visibility.Collapsed;
            scenarioProgress.Value = duration == 0 ? 0 : Math.Clamp(cursor / duration, 0, 1);
        }
        if (recording)
        {
            scenarioStatus.Text = UI($"● Запись настроек  {recordClock.Elapsed.TotalSeconds:0.0} с  ·  шагов: {recorder.Count}", $"● Recording settings  {recordClock.Elapsed.TotalSeconds:0.0} s  ·  {recorder.Count} steps");
            scenarioStatus.SetResourceReference(TextBlock.ForegroundProperty, "Bad");
        }
        else
        {
            scenarioStatus.SetResourceReference(TextBlock.ForegroundProperty, "Sub");
            if (startingScenario && !runner.Running)
                scenarioStatus.Text = $"{UI("Запуск", "Starting")} · {editing.Name}";
            else if (runner.Running)
            {
                var activeClip = plan.Clips.Where(c => cursor >= c.Start && cursor < c.End).OrderByDescending(c => c.Priority).FirstOrDefault();
                string state = runner.Paused ? UI("Пауза", "Paused") : UI("Выполняется", "Running");
                double loop = duration > 0 ? 1 + Math.Floor(elapsed / duration) : 1;
                string loopText = $"{loop:0}/{(plan.Loops == 0 ? "∞" : plan.Loops.ToString())}";
                scenarioStatus.Text = $"{state} · {plan.Name} · {UI("цикл", "loop")} {loopText} · {cursor:0.0}/{duration:0.0} {U("s")} · {activeClip?.Name ?? UI("чистая сеть", "baseline")}";
            }
            else if (runner.CompletedSummary() is ScenarioHistoryEntry result)
            {
                scenarioStatus.Text = $"{DescribeCompletedScenario(result)} · {result.Duration:0.0} {U("s")}";
            }
            else scenarioStatus.Text = editing.Clips.Count == 0 ? UI("Добавьте шаг или откройте сценарий из библиотеки.", "Add a step or open a scenario from the library.") :
                $"{UI("Готов к запуску", "Ready to run")} · {editing.Name} · {duration:0.0} {U("s")}";
            if (!startingScenario && !runner.Running && !string.IsNullOrEmpty(runLaunchStatus))
                scenarioStatus.Text = runLaunchStatus + "\n" + scenarioStatus.Text;
        }
        if (timeline != null)
        {
            var timelinePlan = runner.Running && timeline.Compact ? plan : editing;
            double playhead = timelinePlan.Id == plan.Id && runner.Running ? cursor : 0;
            if (timeline.Plan != timelinePlan || Math.Abs(timeline.Playhead - playhead) > .001)
            {
                timeline.Plan = timelinePlan;
                timeline.Playhead = playhead;
                timeline.InvalidateVisual();
            }
        }
    }

    void UpdateScenarioMeasurements()
    {
        var probes = runner.ProbeSnapshot();
        var valid = probes.Where(p => p.Rtt >= 0).Select(p => p.Rtt).ToArray();
        string pct = valid.Length == 0 ? "—" : string.Join(" / ", new[] { .5, .95, .99 }.Select(rank => $"{ProbeStatistics.Percentile(valid, rank):0.0}"));
        bool jitterMeasured = probes.Zip(probes.Skip(1), (a, b) => a.Rtt >= 0 && b.Rtt >= 0).Any(adjacent => adjacent);
        string jitter = jitterMeasured ? $"{ProbeStatistics.Jitter(probes.Select(p => p.Rtt)):0.0}" : "—";
        string loss = probes.Length == 0 ? "—" : $"{100.0 * probes.Count(p => p.Rtt < 0) / probes.Length:0.0}%";
        string target = probes.Length == 0 ? UI("Цель не измерена", "No measured target") : probes[^1].Host;
        measurementStatus.Text = $"{target} · ICMP · {UI("последние пробы", "latest probes")} {probes.Length}\n" +
            $"RTT p50 / p95 / p99: {pct} {U("ms")} · {UI("джиттер", "jitter")} {jitter} {U("ms")} · {UI("потери", "loss")} {loss}\n" +
            $"{UI("Отправка отобранных IP-пакетов", "Selected IP packet send rate")} {rateMbps:0.000} Mbit/s · {UI("захвачено", "captured")} {E.Seen} · {UI("отправлено всего", "reinjected total")} {E.Reinjected}\n" +
            $"{UI("Отброшено", "Dropped")} {E.Dropped} · {UI("потери", "loss")} {E.LossDropped} · {UI("обрывы", "outages")} {E.OutageDropped} · {UI("переполнение", "overflow")} {E.OverflowDropped} · {UI("истёк срок", "expired")} {E.ExpiredDropped} · {UI("остановка", "stop")} {E.StopDropped}\n" +
            $"{UI("Ошибки отправки", "Send errors")} {E.SendErrors} · {UI("код", "code")} {(E.SendErrors > 0 ? E.LastSendError : "—")}\n" +
            $"{UI("Очередь", "Queue")} {E.Qn} / {E.QueueBytes / 1048576.0:0.00} MiB · seed {E.Seed}";
        telemetry?.SetProbes(probes);
    }

    void StartRecording()
    {
        if (recording || startingScenario || runner.Running) { Say(UI("Сначала остановите текущий запуск", "Stop the active run first"), true); return; }
        if (!ConfirmLeavingScenario()) return;
        recorder = new EffectTimelineRecorder(
            UI("Запись ", "Recording ") + DateTime.Now.ToString("yyyy-MM-dd HH:mm"), S.RandomSeed,
            UI("Изменения глобальных эффектов и состояния движка.", "Global effect and engine-state changes."));
        recordClock.Restart();
        recording = true;
        CaptureRecording();
        UpdateScenarioStatus();
    }

    void CaptureRecording()
    {
        if (!recording) return;
        recordingLastEngineState = E.On;
        recorder.Capture(NetworkConfig.From(S), recordingLastEngineState, recordClock.Elapsed.TotalSeconds,
            recordingLastEngineState ? UI("Эффекты включены", "Effects on") : UI("Эффекты выключены", "Effects off"));
    }

    void StopRecording()
    {
        if (!recording) return;
        CaptureRecording();
        recordClock.Stop();
        recording = false;
        var preview = recorder.Finish(recordClock.Elapsed.TotalSeconds);
        recorder = null;
        recordingPreviewId = preview.Id;
        SetScenarioDraft(preview);
        S.Tab = 5;
        Build();
    }

    void ExportScenario() { var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "LagLab scenario (*.zxcscenario)|*.zxcscenario", FileName = "scenario.zxcscenario" }; if (dialog.ShowDialog(this) == true) { try { editing.Validate(); File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(editing, ModelJson.Options)); } catch (Exception e) { Say(e.Message, true); } } }
    void ImportScenario()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Scenario / report (*.zxcscenario;*.json)|*.zxcscenario;*.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            if (new FileInfo(dialog.FileName).Length > 64 * 1024 * 1024) throw new ArgumentException(UI("Файл больше 64 MiB.", "File exceeds 64 MiB."));
            string json = File.ReadAllText(dialog.FileName);
            using var document = JsonDocument.Parse(json);
            bool isReport = document.RootElement.TryGetProperty("Scenario", out _);
            RunReport report = isReport ? JsonSerializer.Deserialize<RunReport>(json, ModelJson.Options) : null;
            Scenario plan = isReport ? report?.Scenario : JsonSerializer.Deserialize<Scenario>(json, ModelJson.Options);
            if (plan == null) throw new ArgumentException(UI("Сценарий отсутствует в файле.", "The file contains no scenario."));
            if (report?.Probes?.Count > 0) { plan.Measurements = report.Probes; plan.ReplayMeasurements = true; }
            plan.Validate();
            if (!ConfirmLeavingScenario()) return;
            if (S.Scenarios.Items.Any(saved => saved.Id == plan.Id))
            {
                plan.Id = Guid.NewGuid().ToString("N");
                plan.Name += UI(" — импорт", " — imported");
            }
            SetScenarioDraft(plan);
            BuildTab();
        }
        catch (Exception error) { Say(error.Message, true); }
    }
    void CardNetworkAdvanced()
    {
        var content = Card(UI("Параметры сети", "Network settings"));
        var effects = new StackPanel();
        content.Children.Add(effects);
        effects.Children.Add(Tx(UI("Глобальный профиль эффектов", "Global effects profile"), 17, true));
        globalEffectStatus = GuideText(effects, true);
        UpdateGlobalEffectStatus();
        effects.Children.Add(Tx(UI("Тумблеры ниже выбирают эффекты профиля. Чтобы применить их к трафику, запустите движок кнопкой «Включить эффекты».",
            "The switches below select effects for this profile. Start the engine with Enable effects to apply them to traffic."), 12, false, "Sub"));
        Actions(effects,
            (UI("Выбрать цель →", "Choose target →"), () => { S.Tab = 0; BuildTab(); Dirty(); }),
            (UI("Открыть правила соединений →", "Open flow rules →"), () => { S.Tab = 11; BuildTab(); Dirty(); }));
        var directionPanel = new StackPanel();
        void RenderEffects()
        {
            directionPanel.Children.Clear();
            var config = NetworkConfig.From(S);
            void Apply()
            {
                config.Inbound.To(S);
                if (S.SplitDirections) S.Outbound = config.Outbound.Copy();
                Dirty();
            }
            if (S.SplitDirections) EditTrafficDirections(directionPanel, config, () => { }, Apply, dashboard: true);
            else EffectEditor(directionPanel, UI("Оба направления", "Both directions"), config.Inbound, () => { }, Apply, dashboard: true);
        }
        var split = Toggle(effects, UI("Раздельные входящие и исходящие параметры", "Separate inbound and outbound settings"), S.SplitDirections,
            value => { S.SplitDirections = value; Dirty(); RenderEffects(); });
        effects.Children.Add(directionPanel);
        RenderEffects();
        refresh.Add(() => { split.Put(S.SplitDirections); RenderEffects(); });

        var advanced = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        content.Children.Insert(0, new Expander { Header = UI("Лимиты очереди и seed", "Queue limits and seed"), Content = advanced, Margin = new Thickness(0, 0, 0, 8) });
        advanced.Children.Add(Tx(UI("Лимиты очереди и seed применяются при следующем запуске. Скорость ограничивается в KiB/s (1024 байта/с).", "Queue limits and seed apply on the next start. Bandwidth limits use KiB/s (1024 bytes/s)."), 12, false, "Sub"));
        Toggle(advanced, UI("Фиксировать seed", "Fixed seed"), S.FixedSeed, v => { S.FixedSeed = v; Dirty(); });
        var queue = new WrapPanel();
        advanced.Children.Add(queue);
        Number(CompactField(queue), UI("Максимум пакетов", "Maximum packets"), S.QueuePackets, 16, 1000000, v => { S.QueuePackets = (int)v; Dirty(); });
        Number(CompactField(queue), UI("Память очереди, MiB", "Queue memory, MiB"), S.QueueMegabytes, 1, 1024, v => { S.QueueMegabytes = (int)v; Dirty(); });
        Number(CompactField(queue), UI("Хранение пакета, с", "Packet age, s"), S.QueueAgeSeconds, .1, 3600, v => { S.QueueAgeSeconds = v; Dirty(); });
        Number(CompactField(queue), "Seed", S.RandomSeed, int.MinValue, int.MaxValue, v => { S.RandomSeed = (int)v; Dirty(); });
        Choice(CompactField(queue, 200), UI("При переполнении", "On queue overflow"),
            new[] { UI("Отбросить новый пакет", "Drop newest packet"), UI("Отбросить старый пакет", "Drop oldest packet") },
            (int)S.QueuePolicy, i => { S.QueuePolicy = (QueuePolicy)i; Dirty(); });
    }

    void UpdateGlobalEffectStatus()
    {
        if (globalEffectStatus == null) return;
        var rules = E.On ? E.ActiveRules.AsEnumerable() : RunTarget.From(S, "", snapshotRules: false).FlowRules;
        bool exact = rules.Any();
        int linked = rules.Count(r => r.Enabled && r.FollowScenario);
        string state = !E.On
            ? UI("Движок выключен · трафик проходит без воздействия LagLab", "Engine off · LagLab effects are inactive")
            : runner.Running
                ? UI("Сценарий запущен · связанные правила и общая цель используют текущий шаг", "Scenario running · linked rules and the global target use the current step")
                : UI("Движок включён", "Engine on");
        if (exact && linked == 0) state += "\n" +
            UI("Этот профиль сейчас вне охвата. Среди точных правил нет включённых правил, использующих глобальный профиль.",
                "This profile is outside the current scope. No enabled exact rule uses the global profile.");
        else if (exact) state += "\n" + (UI("Точных правил на общем профиле: ", "Exact rules using the shared profile: ") + linked);
        else if (E.On && !runner.Running) state += " · " + UI("профиль цели: ", "target profile: ") + DescribeProfile(E.Current);
        SetGuideText(globalEffectStatus, state);
    }
    void CardTelemetry()
    {
        var c = Card(UI("Измерения и отчёт", "Measurements and report")); measurementStatus = Tx("", 12, false, "Sub"); c.Children.Add(measurementStatus);
        telemetry = new TelemetryChart { Height = 440, Res = ResourceBrush }; c.Children.Add(telemetry);
        c.Children.Add(Tx(UI("Добавленная задержка — оценка планировщика, удержание — время внутри программы. RTT — отдельные ICMP-пробы. p95/p99 считаются только по успешным ответам. Пропуски не соединяются линией.", "Added delay is a scheduler estimate; residence is time inside the app. RTT uses separate ICMP probes. p95/p99 use successful responses only. Missing responses are not joined."), 12, false, "Sub"));
        Actions(c, (UI("Сравнить два прогона", "Compare two runs"), ShowComparison), (UI("Экспорт JSON", "Export JSON"), () => ExportReport(false)), (UI("Пакет для коллеги (.zip)", "Share test bundle (.zip)"), () => ExportReport(true)));
        TextEdit(c, UI("Сервер RTT (пусто = отключено)", "RTT probe host (blank = off)"), runner.ProbeHost, s => runner.ProbeHost = s);
    }
    void ExportReport(bool bundle) { if (runner.Running) { Say(UI("Остановите запуск перед экспортом", "Stop run before export"), true); return; } if (runner.Report == null) { Say(UI("Сначала выполните сценарий", "Run a scenario first"), true); return; } var dialog = new Microsoft.Win32.SaveFileDialog { Filter = bundle ? "Test bundle (*.zip)|*.zip" : "Report (*.json)|*.json", FileName = bundle ? "laglab-test.zip" : "laglab-report.json" }; if (dialog.ShowDialog(this) != true) return; try { if (!bundle) runner.Export(dialog.FileName); else { using var archive = ZipFile.Open(dialog.FileName, ZipArchiveMode.Create); using (var w = new StreamWriter(archive.CreateEntry("report.json").Open())) w.Write(JsonSerializer.Serialize(runner.Report, ModelJson.Options)); using (var w = new StreamWriter(archive.CreateEntry("scenario.zxcscenario").Open())) w.Write(JsonSerializer.Serialize(runner.Report.Scenario, ModelJson.Options)); using (var w = new StreamWriter(archive.CreateEntry("target.json").Open())) w.Write(JsonSerializer.Serialize(runner.Report.TargetConfig, ModelJson.Options)); using (var w = new StreamWriter(archive.CreateEntry("README.txt").Open())) w.Write("zxcLagLab --run scenario.zxcscenario --target target.json --report result.json\nEngine " + Engine.Version + "\nTarget and probe host are recorded in report.json. Seed reproduces RNG sequence, not incoming traffic."); } } catch (Exception e) { Say(e.Message, true); } }
}
