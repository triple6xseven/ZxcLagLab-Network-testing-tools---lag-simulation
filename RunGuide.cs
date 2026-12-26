using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

partial class Win
{
    StackPanel runGuide, overviewTargetEditor;
    TextBlock guideTarget, guideProfile, guideState, guideResult;
    Button guideLocal, guideApply, guideStart, guideRepeat, guideResults;
    ComboBox guidePreset;
    Engine.ManualRunResult evaluatedRepeat;
    NetworkConfig evaluatedRepeatProfile;
    int settingsRevision, evaluatedRepeatRevision = -1;
    bool repeatSettingsMatch;
    string runLaunchStatus = "";

    void BuildRunGuide()
    {
        var card = runGuide = Card(UI("Первый тест", "Run a network test"));
        var frame = (FrameworkElement)card.Parent;
        flow.Children.Remove(frame);
        frame.Margin = new Thickness(0, 0, 0, 12);
        col.Children.Insert(0, frame);

        guideTarget = GuideText(card, true);
        var target = Actions(card,
            (UI("Локальный тест · 127.0.0.1", "Local test · 127.0.0.1"), SelectLoopbackTarget),
            (UI("Настроить цель", "Configure target"), ShowOverviewTarget),
            (UI("Правила соединений", "Connection rules"), () => OpenGuidePage(11)),
            (UI("Драйвер и захват →", "Driver and capture →"), () =>
            {
                OpenGuidePage(9);
                if (captureOptions != null) captureOptions.IsExpanded = true;
            }));
        guideLocal = (Button)target.Children[0];

        guideProfile = GuideText(card, true);
        var presets = S.Presets.ToArray();
        var presetControls = new WrapPanel();
        guidePreset = new ComboBox { ItemsSource = presets.Select(PName).ToArray(), MaxWidth = 330,
            HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 185, Margin = new Thickness(0, 0, 8, 4),
            SelectedIndex = presets.Length == 0 ? -1 : Math.Max(0, Array.FindIndex(presets, p => p.Id == S.ActivePreset)) };
        presetControls.Children.Add(guidePreset);
        guideApply = Btn(UI("Применить пресет", "Apply preset"), () =>
        {
            if (guidePreset.SelectedIndex >= 0 && !E.On) ApplyPreset(presets[guidePreset.SelectedIndex]);
            UpdateRunGuide();
        });
        guideApply.Margin = new Thickness(0, 0, 0, 4);
        presetControls.Children.Add(guideApply);
        card.Children.Add(presetControls);
        guidePreset.SelectionChanged += (_, _) => UpdateRunGuide();

        guideState = GuideText(card, true);
        guideStart = (Button)Actions(card, (UI("Запустить воздействие", "Start effects"), Flip)).Children[0];
        guideResult = GuideText(card, false);
        var results = Actions(card, (UI("Открыть результаты", "Open results"), () => OpenGuidePage(6)),
            (UI("Повторить", "Repeat"), () => { if (CanRepeatManual()) Flip(); }));
        guideResults = (Button)results.Children[0];
        guideRepeat = (Button)results.Children[1];
        UpdateRunGuide();
    }

    TextBlock GuideText(StackPanel card, bool bold)
    {
        var text = Tx("", 12, bold, bold ? "Text" : "Sub");
        text.Margin = new Thickness(0, 6, 0, 4);
        text.TextWrapping = TextWrapping.Wrap;
        card.Children.Add(text);
        return text;
    }

    void OpenGuidePage(int page) { S.Tab = page; BuildTab(); Dirty(); }

    void SelectLoopbackTarget()
    {
        if (E.On || busy || startingScenario || stoppingAll) return;
        S.UseLocalTestScope = S.TrafficRules.Count != 0;
        E.SetTrafficRules(Array.Empty<TrafficRule>());
        S.All = false; S.Proc = ""; S.Ip = "127.0.0.1"; S.Port = "";
        S.Tree = false; S.Loop = true; S.Dir = 0; S.Tcp = S.Udp = true; S.Icmp = false;
        runLaunchStatus = "";
        Dirty();
        BuildTab();
    }

    void ShowOverviewTarget()
    {
        if (overviewTargetEditor == null) { CardTarget(); flow.InvalidateMeasure(); ApplyTips(); }
        overviewTargetEditor.BringIntoView();
    }

    string DescribeTarget(RunTarget target, IEnumerable<TrafficRule> rules = null)
    {
        if (target.FlowRules.Count > 0)
        {
            int enabled = (rules ?? target.FlowRules).Count(r => r.Enabled && (r.FollowScenario ? E.Current.Enabled : r.Effects.Enabled));
            return UI("Точные правила", "Exact flow rules") + $" · {enabled}/{target.FlowRules.Count} " +
                UI("включено", "enabled") + " · " + string.Join(", ", target.FlowRules.Take(2).Select(r => r.Flow.ToString())) +
                (target.FlowRules.Count > 2 ? $" (+{target.FlowRules.Count - 2})" : "");
        }
        var parts = new List<string>();
        if (!target.All && !string.IsNullOrWhiteSpace(target.Process))
            parts.Add(UI("Процессы (оценка по портам): ", "Processes (port estimate): ") + target.Process + (target.Tree ? UI(" и дочерние", " and children") : ""));
        if (!string.IsNullOrWhiteSpace(target.Ip)) parts.Add("IP " + target.Ip);
        if (!string.IsNullOrWhiteSpace(target.Port)) parts.Add(UI("Порт ", "Port ") + target.Port);
        if (parts.Count == 0) parts.Add(target.All
            ? UI("ШИРОКИЙ ОХВАТ · весь трафик ПК в выбранных протоколах и направлении",
                "BROAD SCOPE · all PC traffic within the selected protocols and direction")
            : UI("Цель не выбрана", "No target selected"));
        parts.Add(string.Join("/", new[] { target.Tcp ? "TCP" : "", target.Udp ? "UDP" : "", target.Icmp && target.Feedback ? "ICMP" : "" }.Where(p => p.Length > 0)));
        parts.Add(L.T("dir" + target.Direction));
        parts.Add(target.Loop ? UI("включая loopback", "including loopback") : UI("без loopback", "excluding loopback"));
        return string.Join(" · ", parts.Where(p => p.Length != 0));
    }

    string DescribeProfile(NetworkConfig config)
    {
        string Effects(EffectProfile p)
        {
            var labels = new List<string>();
            if (p.DelayOn) labels.Add(UI("Задержка", "Delay") + $" {p.Delay:0.#} ± {p.Jitter:0.#} ms");
            if (p.LossOn) labels.Add(UI("Потери", "Loss") + $" {p.Loss:0.#}%");
            if (p.BwOn) labels.Add($"{p.Kbps:0.#} KiB/s");
            if (p.FreezeOn) labels.Add($"Freeze {(p.FreezeMs == 0 ? "∞" : $"{p.FreezeMs:0.#} ms")}");
            if (p.SpikeOn) labels.Add(UI("Всплески", "Spikes"));
            if (p.DupOn) labels.Add(UI("Дубли", "Duplicate"));
            if (p.ReOn) labels.Add(UI("Перестановка", "Reorder"));
            if (p.OutageEvery > 0 && p.OutageDuration > 0) labels.Add(UI("Обрывы", "Outages"));
            return labels.Count == 0 ? UI("без искажений", "no impairment") : string.Join(", ", labels);
        }
        if (!config.Enabled) return UI("без искажений", "no impairment");
        string inbound = Effects(config.Inbound), outbound = Effects(config.Outbound);
        return inbound == outbound ? inbound : $"↓ {inbound}  |  ↑ {outbound}";
    }

    bool CanRepeatManual()
    {
        var result = E.LastManualRun;
        if (result == null || E.On || busy || startingScenario || stoppingAll || runner.Running || (!S.UseLocalTestScope && S.TrafficRules.Count != 0) || result.Target.FlowRules.Count != 0) return false;
        var profile = E.Current;
        if (evaluatedRepeat != result || evaluatedRepeatRevision != settingsRevision || evaluatedRepeatProfile != profile)
        {
            evaluatedRepeat = result;
            evaluatedRepeatProfile = profile;
            evaluatedRepeatRevision = settingsRevision;
            repeatSettingsMatch = JsonSerializer.Serialize(result.Target, ModelJson.Options) == JsonSerializer.Serialize(RunTarget.From(S, "", snapshotRules: false), ModelJson.Options) &&
                JsonSerializer.Serialize(result.Profile, ModelJson.Options) == JsonSerializer.Serialize(profile, ModelJson.Options);
        }
        return repeatSettingsMatch;
    }

    string ManualTotals(Engine.ManualRunResult result) => UI("Сетевой сеанс остановлен", "Network session stopped") +
        $" · {UI("захвачено", "captured")} {result.Seen:N0} · {UI("совпало", "matched")} {result.Matched:N0}" +
        $" · {UI("отправлено", "reinjected")} {result.Reinjected:N0} · {UI("отброшено", "dropped")} {result.Dropped:N0}" +
        $" · {UI("ошибки отправки", "send failures")} {result.SendErrors:N0}";

    void UpdateRunGuide()
    {
        UpdateGlobalEffectStatus();
        if (runGuide == null) return;
        var active = E.ActiveTarget;
        var target = active ?? RunTarget.From(S, "", snapshotRules: false);
        var rules = active == null ? target.FlowRules.AsEnumerable() : E.ActiveRules;
        string TargetHeading() => UI("1  Цель", "1  Target") + (active == null ? " · " : UI(" захвата · ", " in use · "));
        SetGuideText(guideTarget, TargetHeading() + DescribeTarget(target, rules));
        var preset = S.Presets.Find(p => p.Id == S.ActivePreset);
        string profile = DescribeProfile(E.Current);
        if (target.FlowRules.Count > 0)
            profile = rules.Any(r => r.Enabled && r.FollowScenario)
                ? UI("Собственные параметры правил · общий профиль для связанных правил: ", "Per-rule settings · shared profile for linked rules: ") + profile
                : UI("Собственные параметры правил соединений", "Per-connection rule profiles");
        if (runner.Running) profile = UI("Сценарий · ", "Scenario · ") + profile;
        else if (preset != null && target.FlowRules.All(r => r.FollowScenario))
            profile = PName(preset) + UI(" · текущие параметры: ", " · current settings: ") + profile;
        SetGuideText(guideProfile, UI("2  Профиль · ", "2  Profile · ") + profile);
        bool locked = busy || startingScenario || stoppingAll;
        guideLocal.IsEnabled = !locked && !E.On;
        guideLocal.ToolTip = UI("Выбирает 127.0.0.1 и временно исключает сохранённые правила из охвата.", "Selects 127.0.0.1 and takes saved rules out of scope.");
        bool usesGlobalProfile = target.FlowRules.Count == 0 || rules.Any(r => r.Enabled && r.FollowScenario);
        guidePreset.IsEnabled = !locked && !E.On && usesGlobalProfile;
        guideApply.IsEnabled = guidePreset.IsEnabled && guidePreset.SelectedIndex >= 0;
        bool valid = target.FlowRules.Count > 0 || Engine.BuildFilter(S, out _) != null;
        guideStart.IsEnabled = !locked && (E.On || valid);
        guideStart.Content = E.On ? UI("Остановить воздействие", "Stop effects") : UI("Запустить воздействие", "Start effects");
        string state = locked ? UI("Переход…", "Working…") : E.On
            ? UI("Движок запущен · остановка здесь или «Стоп всё»", "Engine running · stop here or use Stop all")
            : valid ? UI("Движок выключен · можно запускать", "Engine off · ready to start")
                : UI("Выберите корректную цель и протокол", "Choose a valid target and protocol");
        if (runner.Running) state += runner.Paused ? UI(" · сценарий на паузе", " · scenario paused") : UI(" · сценарий выполняется", " · scenario running");
        if (recording) state += UI(" · изменения записываются в сценарий", " · recording settings changes");
        SetGuideText(guideState, UI("3  Запуск · ", "3  Start · ") + state +
            (string.IsNullOrEmpty(runLaunchStatus) ? "" : "\n" + runLaunchStatus));
        var manual = E.LastManualRun;
        var scenario = runner.CompletedSummary();
        string result = manual == null ? "" : ManualTotals(manual);
        if (scenario != null) result += (result.Length == 0 ? "" : "\n") + DescribeCompletedScenario(scenario);
        SetGuideText(guideResult, UI("4  Результат · ", "4  Result · ") + (result.Length == 0
            ? UI("появится после остановки теста.", "available after the test stops.") : result));
        guideResults.Visibility = manual != null || scenario != null ? Visibility.Visible : Visibility.Collapsed;
        guideRepeat.Visibility = CanRepeatManual() ? Visibility.Visible : Visibility.Collapsed;
    }

    static void SetGuideText(TextBlock block, string text) { if (block.Text != text) block.Text = text; }

    void UpdateShellRunTarget()
    {
        if (shellRunTarget == null) return;
        shellRunTarget.Visibility = S.Tab == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (S.Tab == 0) return;
        var target = E.ActiveTarget;
        var label = target == null ? UI("Цель следующего запуска · ", "Next run target · ")
            : UI("Цель активного движка · ", "Active engine target · ");
        SetGuideText(shellRunTarget, label + (target == null ? DescribeTarget(RunTarget.From(S, "", snapshotRules: false))
            : DescribeTarget(target, E.ActiveRules)));
    }

    string DescribeCompletedScenario(ScenarioHistoryEntry result)
    {
        string outcome = result.Result switch {
            "completed" => UI("завершён", "completed"), "stopped" => UI("остановлен", "stopped"),
            "emergency" => UI("аварийная остановка", "emergency stop"), "failed" => UI("ошибка", "failed"),
            "transport-stopped" => UI("движок остановился", "engine stopped"), _ => result.Result
        };
        string engineState = UI(E.On ? "сейчас движок включён" : "сейчас движок выключен", E.On ? "engine currently on" : "engine currently off");
        if (E.On) engineState += " · " + (E.ActiveTarget?.FlowRules.Count > 0
            ? UI("параметры см. в правилах соединений", "see Connection rules for active settings")
            : DescribeProfile(E.Current));
        return UI("Сценарий ", "Scenario ") + $"{result.Name} · {outcome} · " + engineState;
    }

    void CardManualResult()
    {
        if (E.LastManualRun is not { } result) return;
        var card = Card(UI("Последний ручной тест", "Last manual test"));
        card.Children.Add(Tx(DescribeTarget(result.Target), 12));
        card.Children.Add(Tx(ManualTotals(result), 12, false, "Sub"));
    }
}
