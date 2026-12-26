using System;
using System.Linq;
using System.Buffers.Binary;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

partial class Win
{
    static void RenderComparisonFixture(Window window, string file)
    {
        RenderWorkflowScreenshot((FrameworkElement)window.Content, new Size(window.Width, window.Height), file, window.Background);
        window.Close();
    }

    static void RenderWorkflowScreenshot(FrameworkElement panel, Size size, string file, System.Windows.Media.Brush background)
    {
        panel.Measure(size);
        panel.Arrange(new Rect(size));
        panel.UpdateLayout();
        var render = new System.Windows.Media.Imaging.RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        var backdrop = new System.Windows.Media.DrawingVisual();
        using (var drawing = backdrop.RenderOpen()) drawing.DrawRectangle(background, null, new Rect(size));
        render.Render(backdrop);
        render.Render(panel);
        var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(new System.Windows.Media.Imaging.FormatConvertedBitmap(render, System.Windows.Media.PixelFormats.Bgr24, null, 0)));
        using var output = File.Create(Path.Combine(Settings.Dir_, file));
        png.Save(output);
    }

    void Screenshot(string file)
    {
        var previousStatus = status.Visibility;
        status.Visibility = Visibility.Collapsed;
        var previousFeed = feedUi.Visibility;
        feedUi.Visibility = Visibility.Collapsed;
        try { RenderWorkflowScreenshot((FrameworkElement)Content, new Size(IsVisible ? Width : 1500, 920), file, ResourceBrush("Bg")); }
        finally
        {
            feedUi.Visibility = previousFeed;
            status.Visibility = previousStatus;
        }
    }

    internal void CheckWorkflowMvp(StudioTests.MemoryTransport transport)
    {
        static void Check(bool passed, string description)
        {
            if (!passed) throw new InvalidOperationException("Workflow failure: " + description);
            Console.WriteLine("PASS workflow: " + description);
        }

        OpenGuidePage(5);
        OpenScenario(S.Scenarios.Items.Single(plan => plan.Tags.Contains("example-mobile", StringComparison.Ordinal)));
        foreach (var (theme, file) in new[] { ("Network Studio", "mobile-uplink.png"), ("Dark Fantasy", "dark-fantasy.png"),
            ("Hacker", "hacker.png"), ("Midnight Pink", "midnight-pink.png") })
        {
            S.Theme = theme;
            ApplyTheme();
            Screenshot(file);
        }
        S.Theme = "Network Studio";
        ApplyTheme();

        var preset = new Preset { Id = NewId(), Name = "Offline preset fixture",
            Snapshot = new NetworkConfig { Inbound = new EffectProfile { DelayOn = true, Delay = 170 }, Outbound = new EffectProfile { LossOn = true, Loss = 9 } } };
        S.Presets.Add(preset);
        sel = preset;
        S.Tab = 1;
        BuildTab();
        pmName.Text = "Renamed fixture";
        Check(preset.Name == "Offline preset fixture" && HasPresetEdits(preset) && !applySavedPreset.IsEnabled, "preset input stages changes until Save");
        savePresetEdits.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(preset.Name == "Renamed fixture" && !HasPresetEdits(preset) && applySavedPreset.IsEnabled, "preset Save commits the draft");
        applySavedPreset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(!E.On && S.ActivePreset == preset.Id && S.DelayOn && S.Delay == 170 && S.Outbound.Loss == 9, "applying directional settings leaves the engine stopped");
        copyPreset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(sel != preset && sel.Snapshot.Inbound.Delay == 170 && sel.B1.Empty && sel.B2.Empty, "copy preserves effects without duplicating hotkeys");

        S.Tab = 0;
        S.All = true;
        BuildTab();
        Check(guideTarget.Text.Contains("BROAD SCOPE"), "dashboard identifies unrestricted target");
        guideLocal.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(!S.All && S.Loop && guideTarget.Text.Contains("127.0.0.1"), "local target button replaces broad scope");
        guidePreset.SelectedIndex = S.Presets.IndexOf(preset);
        guideApply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(!E.On && guideProfile.Text.Contains(preset.Name), "dashboard applies preset without starting effects");
        OpenGuidePage(8);
        Check(globalEffectStatus.Text.Contains("Engine off") && S.DelayOn, "network settings distinguish configured effects from a stopped engine");
        OpenGuidePage(0);
        using var listener = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var receiver = (IPEndPoint)listener.Client.LocalEndPoint;
        var payload = new byte[] { 17, 0, 255 };
        client.Send(payload, receiver);
        IPEndPoint sender = null;
        listener.Client.ReceiveTimeout = 2000;
        var received = listener.Receive(ref sender);
        transport.FirstPacket = StudioTests.Udp(received, sender.Port, receiver.Port);
        Screenshot("dashboard.png");
        Pump(ToggleEffectsAsync);
        Check(E.On && E.ActiveTarget.Ip == "127.0.0.1" && guideState.Text.Contains("Engine running"), "explicit dashboard launch uses selected scope");
        OpenGuidePage(8);
        Check(globalEffectStatus.Text.Contains("Engine on") && globalEffectStatus.Text.Contains("Delay"), "network settings show the active target profile");
        OpenGuidePage(0);
        Check(System.Threading.SpinWait.SpinUntil(() => E.Hit == 1, TimeSpan.FromSeconds(2)), "test transport sees controlled loopback fixture");
        Pump(ToggleEffectsAsync);
        Check(!E.On && guideResult.Text.Contains("captured 1") && guideResults.Visibility == Visibility.Visible &&
            guideRepeat.Visibility == Visibility.Visible, "stop reveals actual totals and enables repeat for the same target and settings");
        guideResults.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(S.Tab == 6 && E.LastManualRun.Seen == 1, "Open results points to measurements with the last manual run");
        transport.FirstPacket = null;

        var recordingFixture = new EffectTimelineRecorder("Timing fixture", 1, "");
        var effects = new NetworkConfig { Inbound = new EffectProfile { DelayOn = true, Delay = 80 } };
        recordingFixture.Capture(effects, false, 0, "Off");
        recordingFixture.Capture(effects, false, .2, "Off");
        recordingFixture.Capture(effects, true, .75, "On");
        effects.Inbound.Delay = 150;
        recordingFixture.Capture(effects, true, .755, "Tuned");
        var recorded = recordingFixture.Finish(2);
        recorded.Validate();
        Check(recorded.Clips.Count == 2 && !recorded.Clips[0].Effects.Enabled && recorded.Clips[0].End == .75 &&
            recorded.Clips[1].Effects.Inbound.Delay == 150 && recorded.Length == 2, "recording deduplicates snapshots, coalesces sub-10 ms changes and preserves timing");
        Check(recorded.Measurements.Count == 0, "settings recording contains no probe samples");

        S.Tab = 5;
        BuildTab();
        SetScenarioDraft(new Scenario { Name = "Offline recording source" });
        StartRecording();
        Check(recording && scenarioRecord.Content.ToString().Contains(L.I == 1 ? "Finish" : "Завершить"), "recording state is visible in the editor");
        StopRecording();
        Check(!recording && editing.Id == recordingPreviewId && editing.Clips.Count > 0 && !E.On, "finish opens preview without starting the engine");
        string recordingId = editing.Id;
        editing.Name = "Offline recording saved";
        SaveScenario();
        var saved = S.Scenarios.Items.Single(p => p.Id == recordingId);
        S.Save();
        var restored = Settings.Load().Scenarios.Items.SingleOrDefault(p => p.Id == recordingId);
        Check(restored != null && restored.Name == saved.Name && restored.Clips.Count == saved.Clips.Count, "saved recording survives a settings reload");
        SetScenarioDraft(new Scenario { Name = "Other draft" });
        OpenScenario(saved);
        Check(editing.Id == recordingId && editing.Name == "Offline recording saved" && recordingPreviewId == null && editing.Clips.Count > 0,
            "recorded scenario saves to the library and reopens from its saved snapshot");
        runner.ProbeHost = "127.0.0.1";
        Pump(StartScenarioFromUiAsync);
        Check(E.On && runner.Report.Scenario.Id == recordingId, "reopened recording starts over the test transport");
        Pump(() => StopScenarioFromUiAsync(true));
        Check(!E.On && !runner.Running, "Stop all leaves the reopened recording and engine stopped");
        Pump(ToggleEffectsAsync);
        transport.FailOpenNumber = transport.OpenCount + 1;
        Pump(StartScenarioFromUiAsync);
        Check(!E.On && !runner.Running && scenarioStatus.Text.Contains("The previous session stopped. Effects are off."),
            "scenario page explains failed replacement and final engine state");
        statT.Stop();
        status.Text = "";
        status.Visibility = Visibility.Collapsed;

        var comparisonFixture = ScenarioLibrary.Example("Comparison fixture", 45, 0, 0);
        runner.ProbeHost = "127.0.0.1";
        runLaunchStatus = "";
        SetScenarioDraft(comparisonFixture);
        BuildTab();
        UpdateScenarioStatus();
        var comparisonPacket = StudioTests.Udp(received, sender.Port, receiver.Port);
        transport.FirstPacket = comparisonPacket;
        Pump(StartScenarioFromUiAsync);
        Check(SpinWait.SpinUntil(() => traffic.Packets().Any(p => p.Time >= runner.Report.StartedUtc), TimeSpan.FromSeconds(3)),
            "first scenario capture contains the controlled loopback packet");
        Check(SpinWait.SpinUntil(() => runner.ProbeSnapshot().Any(p => p.Rtt >= 0), TimeSpan.FromSeconds(3)), "baseline records a real loopback RTT measurement");
        Pump(() => StopScenarioFromUiAsync(true));
        var baseline = LoadComparison(S.RunHistory.Last());
        Check(baseline?.Packets.Length > 0 && baseline.Marks.Any(m => m.Enabled) && baseline.Marks.Any(m => !m.Enabled),
            "comparison persists loopback packets and real ON/OFF events");
        Pump(StartScenarioFromUiAsync);
        for (int i = 0; i < 150; i++) traffic.Record(comparisonPacket, comparisonPacket.Length, new Addr { Flags = 0x20000 });
        Check(SpinWait.SpinUntil(() => traffic.Packets().Count(p => p.Time >= runner.Report.StartedUtc) >= 150, TimeSpan.FromSeconds(3)),
            "comparison fixture fills retention beyond its per-run export limit");
        Check(SpinWait.SpinUntil(() => runner.ProbeSnapshot().Any(p => p.Rtt >= 0), TimeSpan.FromSeconds(3)), "followup records a real loopback RTT measurement");
        Pump(() => StopScenarioFromUiAsync(true));
        var followup = LoadComparison(S.RunHistory.Last());
        Check(followup != null && ComparisonRun.Differences(baseline, followup).Length == 0 && followup.Unavailable > 0 &&
            followup.Packets.Length == 128 && baseline.Report.Probes.Any(p => p.Rtt >= 0) && followup.Report.Probes.Any(p => p.Rtt >= 0),
            "matching conditions, bounded partial retention, and loopback measurements are represented explicitly");
        new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle();
        Check(ComparisonDelta(5, 2, "pp", true) == "-3 pp" &&
            ComparisonDelta(0, 2, "ms", false) == "+2 ms" &&
            ComparisonDelta(8, 2, "s", false) == "-6 s (-75%)",
            "comparison uses percentage points, handles a zero baseline and shows relative changes");
        var compareWindow = CreateComparisonWindow();
        RenderComparisonFixture(compareWindow, "comparison-same.png");
        var selectedEvent = new ComparisonEvent(0, baseline.Report.StartedUtc, "Start");
        var eventWindow = CreateComparisonEventWindow(baseline, selectedEvent);
        RenderComparisonFixture(eventWindow, "comparison-event.png");
        using (var capture = new MemoryStream())
        {
            PcapNg.Write(capture, baseline.Around(selectedEvent.Utc));
            Check(capture.Length > 48, "start event resolves to a nonempty PCAPNG export");
        }

        transport.FirstPacket = null;
        var changed = ModelJson.Clone(comparisonFixture);
        changed.Name = "Changed comparison fixture";
        changed.Seed++;
        changed.ReplayMeasurements = true;
        changed.Clips[1].Effects.Inbound.Delay += 50;
        SetScenarioDraft(changed);
        S.Port = receiver.Port.ToString();
        Pump(StartScenarioFromUiAsync);
        Pump(() => StopScenarioFromUiAsync(true));
        var noCapture = LoadComparison(S.RunHistory.Last());
        Check(noCapture != null && noCapture.Packets.Length == 0 && noCapture.Unavailable == 0 && noCapture.Report.Probes.Count == 0 &&
            ComparisonRun.Differences(followup, noCapture).Order().SequenceEqual(new[] { "execution", "phases", "scenario", "target" }),
            "comparison detects changed target, scenario, effects and seed without inventing a capture");
        RenderComparisonFixture(CreateComparisonWindow(), "comparison-changed.png");
        RenderComparisonFixture(CreateComparisonEventWindow(noCapture, new(0, noCapture.Report.StartedUtc, "Start")), "comparison-no-capture.png");
        var history = CreateRunHistoryWindow();
        history.Show();
        var historyScroll = LogicalTreeHelper.GetChildren((DependencyObject)history.Content).OfType<ScrollViewer>().Single();
        var historyPanel = (StackPanel)historyScroll.Content;
        var historyTable = historyPanel.Children.OfType<DataGrid>().Single();
        var compareSelected = historyPanel.Children.OfType<WrapPanel>().Single().Children.OfType<Button>().First();
        Check(historyTable.SelectedItems.Count == 2 && compareSelected.IsEnabled,
            "run history selects the newest comparable pair by default");
        historyTable.SelectedItems.Clear();
        historyTable.SelectedItems.Add(followup.Summary);
        Check(!compareSelected.IsEnabled, "one history row cannot launch comparison");
        historyTable.SelectedItems.Add(baseline.Summary);
        bool correctPair = false;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            var comparison = history.OwnedWindows.OfType<Window>().SingleOrDefault();
            if (comparison == null) return;
            var scroll = LogicalTreeHelper.GetChildren((DependencyObject)comparison.Content).OfType<ScrollViewer>().Single();
            var selectorGrid = ((StackPanel)scroll.Content).Children.OfType<Grid>().First();
            var selectors = selectorGrid.Children.OfType<StackPanel>().Select(p => p.Children.OfType<ComboBox>().Single()).ToArray();
            correctPair = selectors[0].SelectedIndex == 2 && selectors[1].SelectedIndex == 1;
            comparison.Close();
        }), DispatcherPriority.Normal);
        compareSelected.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(correctPair, "history opens the selected non-default pair in chronological order");
        RenderComparisonFixture(history, "comparison-history.png");

        S.Port = "";

        using var tcpServer = new TcpListener(IPAddress.Loopback, 0);
        tcpServer.Start();
        using var tcpClient = new TcpClient();
        tcpClient.Connect((IPEndPoint)tcpServer.LocalEndpoint);
        using var tcpPeer = tcpServer.AcceptTcpClient();
        var localTcp = (IPEndPoint)tcpClient.Client.LocalEndPoint;
        var remoteTcp = (IPEndPoint)tcpClient.Client.RemoteEndPoint;
        var key = new FlowKey(6, "127.0.0.1", localTcp.Port, "127.0.0.1", remoteTcp.Port);
        var connection = new ConnectionDisplay(new FlowView(key, Environment.ProcessId, "Loopback fixture", "Established",
            "", 0, 0, 0, 0, 0, 0, false), true, null);
        void SelectConnection()
        {
            OpenGuidePage(9);
            connectionTable.ItemsSource = new[] { connection };
            connectionTable.SelectedItem = connection;
        }
        SelectConnection();
        Screenshot("connections.png");
        Check(connectionRule.IsEnabled && connectionMonitor.IsEnabled && connectionActionHint.Text.Contains("once captured"),
            "selected loopback connection shows actions and explains empty packets");
        connectionPackets.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(S.Tab == 10 && selectedFlow == key && packetScope.Text == key.ToString(), "Flow packets retains the selected endpoints");
        var capturePanel = (StackPanel)captureOptions.Content;
        var captureField = capturePanel.Children.OfType<TextBox>().Single();
        Check(captureField.Text == "tcp or udp" && DriverChecks.Compile(captureField.Text, out _),
            "packet view does not narrow the default capture to loopback or the selected flow");
        var filterPresets = capturePanel.Children.OfType<WrapPanel>().First();
        ((Button)filterPresets.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(captureField.Text == "tcp", "capture presets fill the editable filter");
        ((Button)filterPresets.Children[4]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(captureField.Text == key.Filter && DriverChecks.Compile(captureField.Text, out _) &&
            !DriverChecks.Compile("tcp.DstPort ==", out _), "flow preset and invalid filter checked without capture");
        SelectConnection();
        connectionRule.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(S.Tab == 11 && S.TrafficRules.Single().Flow == key, "flow rule is created for the selected endpoints");
        SelectConnection();
        Check(connectionRule.Content.ToString() == "Open flow rule", "existing rule is identified next to the flow");
        connectionRule.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(S.Tab == 11 && S.TrafficRules.Count == 1, "opening the rule does not create a duplicate");
        OpenGuidePage(8);
        Check(globalEffectStatus.Text.Contains("No enabled exact rule uses the global profile"), "network settings explain why an exact rule ignores the global profile");
        OpenGuidePage(0);
        Check(guideLocal.IsEnabled, "dashboard allows switching away from a saved exact-flow scope");
        guideLocal.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(S.UseLocalTestScope && S.TrafficRules.Count == 1 && guideTarget.Text.Contains("127.0.0.1") &&
            RunTarget.From(S, "").FlowRules.Count == 0, "local test keeps the saved rule and selects a fresh loopback scope");
        Pump(ToggleEffectsAsync);
        Check(E.On && E.ActiveTarget.FlowRules.Count == 0 && E.ActiveTarget.Ip == "127.0.0.1",
            "dashboard starts loopback instead of intercepting the old connection");
        Pump(ToggleEffectsAsync);

        SelectConnection();
        connectionProxy.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(S.Tab == 12 && !streamProxy.Running && selectedFlow == key, "local proxy setup preserves connection context and waits for explicit start");

        S.Lang = "roflan"; L.Set(S.Lang); S.Save();
        Check(Settings.Load().Lang == "roflan" && UI("Обзор", "Dashboard") == "Сетевой обзор" &&
            L.T("proc.tip").Contains("Изич") && L.T("fx.freeze.tip").Contains("Фризыч") &&
            L.T("kill.feed") != "Kill feed", "Roflan language persists and uses its own labels and tooltips");
        L.Set("en");
        CheckTcpCopyWorkflow(Check);

        void Pump(Func<Task> work)
        {
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher));
            try
            {
                var task = work();
                if (!task.IsCompleted)
                {
                    var frame = new DispatcherFrame();
                    _ = task.ContinueWith(_ => Dispatcher.BeginInvoke(new Action(() => frame.Continue = false)));
                    Dispatcher.PushFrame(frame);
                }
                task.GetAwaiter().GetResult();
            }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }
        }
    }

    void CheckTcpCopyWorkflow(Action<bool, string> check)
    {
        var ack = new byte[40];
        ack[0] = 0x45; ack[3] = 40; ack[8] = 64; ack[9] = 6;
        ack[12] = ack[16] = 127; ack[15] = ack[19] = 1;
        BinaryPrimitives.WriteUInt16BigEndian(ack.AsSpan(20), 24001);
        BinaryPrimitives.WriteUInt16BigEndian(ack.AsSpan(22), 24002);
        BinaryPrimitives.WriteUInt32BigEndian(ack.AsSpan(28), 33);
        ack[32] = 0x50; ack[33] = 0x10;
        if (!PacketCodec.TryParse(ack, out var header)) throw new InvalidOperationException("Invalid ACK fixture");
        PacketCodec.Recalculate(ack, header);

        ShowActivated = false;
        Show();
        S.Theme = "Dark Fantasy";
        ApplyTheme();
        selectedFlow = null;
        OpenGuidePage(10);
        traffic.ClearPacketHistory();
        ClearCaptureMarks();
        traffic.Record(ack, ack.Length, new Addr { Flags = 0x20000 });
        if (!SpinWait.SpinUntil(() => traffic.Packets().Any(p => p.Header.Ack == 33), TimeSpan.FromSeconds(3)))
            throw new InvalidOperationException("ACK fixture was not retained");
        UpdateTrafficTables(true);
        var sample = packetTable.Items.OfType<PacketSample>().Single(p => p.Header.Ack == 33);
        packetTable.SelectedItem = sample;
        S.Theme = "Network Studio";
        ApplyTheme();
        Screenshot("packets.png");
        S.Theme = "Dark Fantasy";
        ApplyTheme();
        check(packetEdit.IsEnabled && packetDecode.Text.Contains("Application data: 0 B"), "Packets enables Edit copy on a zero-data TCP ACK");
        bool timelineOpened = false;
        RecordCaptureEffectMark("engine.start seed=1");
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            var timeline = OwnedWindows.OfType<Window>().FirstOrDefault(w => Equals(w.Tag, "capture-timeline"));
            if (timeline == null) return;
            try
            {
                var panel = (DockPanel)timeline.Content;
                var history = panel.Children.OfType<DataGrid>().Single();
                timelineOpened = history.Items.Count == 2 &&
                    panel.Children.OfType<StackPanel>().Single().Children.OfType<TextBlock>()
                        .Any(t => t.Text.Contains("Initial SYN is missing"));
            }
            finally { timeline.Close(); }
        }));
        packetTrace.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(timelineOpened, "Follow flow opens the retained packet and effect mark with a missing SYN hint");
        string file = Path.Combine(Settings.Dir_, "ack-copy.bin");
        tcpCopyExportOverride = file;
        Exception operationError = null;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            var editor = OwnedWindows.OfType<Window>().FirstOrDefault(w => w.Title == "TCP copy editor");
            try
            {
                if (editor == null) throw new InvalidOperationException("TCP editor did not open");
                var root = (Grid)editor.Content;
                var bar = root.Children.OfType<Grid>().Single();
                var titleRow = bar.Children.OfType<DockPanel>().Single();
                var captionControls = titleRow.Children.OfType<StackPanel>().Single();
                check(editor.WindowStyle == WindowStyle.None &&
                    captionControls.Children.OfType<Button>().All(b => ReferenceEquals(b.Template, Resources["FantasyButtonTemplate"])),
                    "TCP copy editor uses Dark Fantasy caption controls");
                var body = (StackPanel)root.Children.OfType<ScrollViewer>().Single().Content;
                var fields = body.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>().Single();
                var ackField = fields.Children.OfType<StackPanel>().SelectMany(p => p.Children.OfType<TextBox>())
                    .Single(t => Equals(t.Tag, "ACK"));
                ackField.Text = "115";
                body.Children.OfType<WrapPanel>().SelectMany(p => p.Children.OfType<Button>())
                    .Single(b => Equals(b.Tag, "export-tcp-copy")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            catch (Exception error) { operationError = error; }
            finally { editor?.Close(); }
        }));
        try { packetEdit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
        finally { tcpCopyExportOverride = null; }
        if (operationError != null) throw operationError;
        var exported = File.ReadAllBytes(file);
        var expectedChecksum = (byte[])exported.Clone();
        var metadata = new Addr();
        check(sample.Data.SequenceEqual(ack) && PacketCodec.TryParse(exported, out var edited) &&
            edited.Ack == 115 && edited.PayloadOffset == exported.Length &&
            N.WinDivertHelperCalcChecksums(expectedChecksum, (uint)expectedChecksum.Length, ref metadata, 0) &&
            expectedChecksum.SequenceEqual(exported), "TCP editor exports edited ACK with correct checksums and unchanged original");
    }
}
