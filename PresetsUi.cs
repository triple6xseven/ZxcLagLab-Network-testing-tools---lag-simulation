using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// Обмен пресетами: компактный JSON, без биндов (бинды у каждого свои).
class PackItem { public string Name = "", Desc = ""; public Dictionary<string, double> V = new(); public NetworkConfig Snapshot; }
class Pack { public int Zxc = 1; public List<PackItem> Presets = new(); }

partial class Win {
    Preset sel; bool loading;
    WrapPanel quickWrap; StackPanel pmList; TextBlock activeDesc, presetStatus, presetSummary;
    TextBox quickName, pmName, pmDesc; Button pmB1, pmB2;
    Button savePresetEdits, applySavedPreset, discardPresetEdits, resetPreset, deletePreset, copyPreset, storeCurrentPreset;
    StackPanel presetEffectInspector;
    sealed class PresetDraft { public string Name, Description; public NetworkConfig Config; public bool EffectsChanged; }
    readonly Dictionary<string, PresetDraft> presetDrafts = new();
    readonly Dictionary<Preset, Button> pmChips = new();
    static readonly JsonSerializerOptions PackJo = new() { IncludeFields = true };

    string PName(Preset p) => !string.IsNullOrWhiteSpace(p.Name) ? p.Name : p.Builtin ? L.T("p." + p.Id) : L.T("pm.new.default");
    string PDesc(Preset p) => !string.IsNullOrWhiteSpace(p.Desc) ? p.Desc : p.Builtin ? L.T("pd." + p.Id) : "";
    Preset FindPreset(string id) => S.Presets.FirstOrDefault(p => p.Id == id);
    static string NewId() => Guid.NewGuid().ToString("N").Substring(0, 8);

    string Unique(string name) {
        name = string.IsNullOrWhiteSpace(name) ? L.T("pm.new.default") : name.Trim();
        string r = name; int n = 2;
        while (S.Presets.Any(p => PName(p) == r)) r = name + " (" + n++ + ")";
        return r;
    }

    // ---------- применение и запоминание ----------
    void ApplyPreset(Preset p) {
        if(p.Snapshot!=null){p.Snapshot.Inbound.Copy().Normalize().To(S);S.Outbound=p.Snapshot.Outbound.Copy().Normalize();S.SplitDirections=true;}
        foreach (var f in Builtin.OnF) if (p.V.TryGetValue(f, out var a)) Set(f, a > 0.5);
        foreach (var f in Builtin.NumF) if (p.V.TryGetValue(f, out var b)) { var r = Builtin.Rng[f]; Set(f, Math.Clamp(b, r.min, r.max)); }
        S.ActivePreset = p.Id; Refresh(); Dirty(); AfterPresetChange();
        if (Fx.Fun && Fx.DoConfetti) Fx.Layer?.Confetti(ActualWidth);
        if (Log.On) Log.I("preset applied: " + PName(p));
    }

    void Capture(Preset p) {
        p.Snapshot=NetworkConfig.From(S);
        foreach (var f in Builtin.OnF) p.V[f] = (bool)Get(f) ? 1 : 0;
        foreach (var f in Builtin.NumF) p.V[f] = Convert.ToDouble(Get(f));
    }

    Preset NewPreset(string name) {
        var p = new Preset { Id = NewId(), Name = Unique(name) };
        Capture(p); S.Presets.Add(p); return p;
    }

    // Нажали бинд пресета: включить с ним; повторно тот же пресет — выключить; другой пресет — переключить на лету.
    void Activate(Preset p, bool down) {
        if (busy) { if (!down && Hold) wantOff = true; return; }
        if (Hold) {
            if (down) { ApplyPreset(p); if (!E.On) Flip(); } else if (E.On) Flip();
            return;
        }
        if (!down) return;
        if (E.On && S.ActivePreset == p.Id) { Flip(); return; }
        ApplyPreset(p);
        if (!E.On) Flip(); else Say(string.Format(L.T("msg.preset"), PName(p)), false);
    }

    void AfterPresetChange() { UpdActive(); if (S.Tab == 0) RebuildQuick(); if (S.Tab == 1) { RefreshPmList(); UpdatePresetStatus(); } }

    void UpdActive() {
        if (activeDesc == null) return;
        var p = FindPreset(S.ActivePreset);
        activeDesc.Text = p == null ? L.T("pre.none") : PName(p) + ": " + PDesc(p);
    }

    NetworkConfig PresetProfile(Preset entry)
    {
        if (entry.Snapshot != null) return entry.Snapshot.Copy();
        var effects = ProfileFromPreset(entry);
        return new() { Inbound = effects.Copy(), Outbound = effects.Copy() };
    }

    PresetDraft DraftPreset(Preset entry)
    {
        if (!presetDrafts.TryGetValue(entry.Id, out var draft))
        {
            draft = new() { Name = PName(entry), Description = PDesc(entry), Config = PresetProfile(entry) };
            presetDrafts[entry.Id] = draft;
        }
        return draft;
    }

    bool HasPresetEdits(Preset entry) => presetDrafts.TryGetValue(entry.Id, out var draft) &&
        (draft.EffectsChanged || draft.Name != PName(entry) || draft.Description != PDesc(entry));

    void SavePresetDraft(Preset entry)
    {
        if (entry == null || !HasPresetEdits(entry)) return;
        var draft = presetDrafts[entry.Id];
        if (string.IsNullOrWhiteSpace(draft.Name)) throw new ArgumentException(UI("Укажите название пресета.", "Enter a preset name."));
        if (draft.Name != PName(entry)) entry.Name = draft.Name.Trim();
        if (draft.Description != PDesc(entry)) entry.Desc = draft.Description;
        if (draft.EffectsChanged) WritePresetProfile(entry, draft.Config);
        presetDrafts.Remove(entry.Id);
        Dirty();
    }

    static void WritePresetProfile(Preset target, NetworkConfig config)
    {
        target.Snapshot = config.Copy();
        foreach (string field in Builtin.OnF)
            target.V[field] = (bool)typeof(EffectProfile).GetField(field).GetValue(config.Inbound) ? 1 : 0;
        foreach (string field in Builtin.NumF)
            target.V[field] = (double)typeof(EffectProfile).GetField(field).GetValue(config.Inbound);
    }

    Preset CopyPreset(Preset entry)
    {
        var draft = DraftPreset(entry);
        var copy = new Preset
        {
            Id = NewId(), Name = Unique((string.IsNullOrWhiteSpace(draft.Name) ? PName(entry) : draft.Name.Trim()) + UI(" — копия", " — copy")),
            Desc = draft.Description, Snapshot = entry.Snapshot?.Copy(), V = new Dictionary<string, double>(entry.V)
        };
        if (draft.EffectsChanged) WritePresetProfile(copy, draft.Config);
        S.Presets.Add(copy);
        Dirty();
        return copy;
    }

    string EffectSummary(EffectProfile config)
    {
        var values = new List<string>();
        if (config.DelayOn) values.Add($"{UI("задержка", "delay")} {config.Delay:0.#} ±{config.Jitter:0.#} {U("ms")}");
        if (config.LossOn) values.Add($"{UI("потери", "loss")} {config.Loss:0.#}%");
        if (config.BwOn) values.Add($"{config.Kbps:0.#} KiB/s");
        if (config.FreezeOn) values.Add($"Freeze {(config.FreezeMs > 0 ? $"{config.FreezeMs:0.#} {U("ms")}" : "∞")}");
        if (config.SpikeOn) values.Add(UI("всплески", "spikes"));
        if (config.DupOn) values.Add(UI("дубликаты", "duplicates"));
        if (config.ReOn) values.Add(UI("перестановка", "reordering"));
        if (config.OutageEvery > 0 && config.OutageDuration > 0) values.Add(UI("обрывы", "outages"));
        return values.Count == 0 ? UI("без эффектов", "no effects") : string.Join(" · ", values);
    }

    bool PresetMatchesCurrent(Preset entry)
    {
        if (entry.Snapshot == null)
            return !S.SplitDirections && entry.V.All(pair =>
            {
                if (Builtin.OnF.Contains(pair.Key)) return (bool)Get(pair.Key) == (pair.Value > .5);
                return !Builtin.Rng.TryGetValue(pair.Key, out var range) || (double)Get(pair.Key) == Math.Clamp(pair.Value, range.min, range.max);
            });
        var current = NetworkConfig.From(S);
        var expected = entry.Snapshot.Copy();
        expected.Inbound.Normalize(); expected.Outbound.Normalize();
        // The legacy field map is still applied over old snapshot formats by ApplyPreset.
        foreach (var pair in entry.V)
        {
            if (Builtin.OnF.Contains(pair.Key)) typeof(EffectProfile).GetField(pair.Key).SetValue(expected.Inbound, pair.Value > .5);
            else if (Builtin.Rng.TryGetValue(pair.Key, out var range)) typeof(EffectProfile).GetField(pair.Key).SetValue(expected.Inbound, Math.Clamp(pair.Value, range.min, range.max));
        }
        expected.Enabled = current.Enabled;
        return JsonSerializer.Serialize(expected, PackJo) == JsonSerializer.Serialize(current, PackJo);
    }

    void UpdatePresetStatus()
    {
        if (presetStatus == null) return;
        var applied = FindPreset(S.ActivePreset);
        string current = applied == null ? UI("Активный пресет не выбран", "No preset applied") :
            $"{UI("Активный", "Applied")}: {PName(applied)}{(PresetMatchesCurrent(applied) ? "" : UI(" · текущие параметры изменены", " · current settings modified"))}";
        bool changed = sel != null && HasPresetEdits(sel);
        presetStatus.Text = current + (changed ? UI(" · черновик не сохранён", " · unsaved draft") : "");
        savePresetEdits.IsEnabled = discardPresetEdits.IsEnabled = changed;
        applySavedPreset.IsEnabled = sel != null && !changed;
        pmName.IsEnabled = pmDesc.IsEnabled = pmB1.IsEnabled = pmB2.IsEnabled = copyPreset.IsEnabled = deletePreset.IsEnabled = storeCurrentPreset.IsEnabled = sel != null;
        resetPreset.IsEnabled = sel?.Builtin == true;
        if (sel == null) { presetSummary.Text = UI("Добавьте или импортируйте пресет.", "Save or import a preset to get started."); return; }
        var draft = DraftPreset(sel);
        presetSummary.Text = $"↓ {UI("Входящие", "Inbound")}  {EffectSummary(draft.Config.Inbound)}\n↑ {UI("Исходящие", "Outbound")}  {EffectSummary(draft.Config.Outbound)}\n{UI("Область: текущая цель движка; правило с собственным профилем использует свои параметры.", "Scope: current engine target. A flow rule with its own profile uses its own settings.")}";
    }

    bool ConfirmWorkflowChange(string title, string message) => MessageBox.Show(this, message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    // ---------- вкладка «Главная»: быстрые пресеты ----------
    void CardQuick() {
        var c = Card("c.pre");
        quickWrap = new WrapPanel { Background = Brushes.Transparent, Margin = new Thickness(0, 2, 0, 4) };
        c.Children.Add(quickWrap); Tip(quickWrap, "pre.tip");
        activeDesc = Tx("", 12, false, "Sub"); activeDesc.Margin = new Thickness(0, 0, 0, 6); c.Children.Add(activeDesc);
        RebuildQuick(); UpdActive();
        c.Children.Add(Cap("pm.new.name", "pm.new.tip", 4));
        var row = new DockPanel { Background = Brushes.Transparent };
        var sb = Btn(L.T("pm.new"), () => {
            var np = NewPreset(quickName.Text); quickName.Text = ""; S.ActivePreset = np.Id;
            AfterPresetChange(); Dirty(); Say(L.T("msg.saved"), false);
        });
        sb.Padding = new Thickness(12, 4, 12, 4); sb.Margin = new Thickness(6, 0, 0, 0); DockPanel.SetDock(sb, Dock.Right);
        quickName = new TextBox(); row.Children.Add(sb); row.Children.Add(quickName); c.Children.Add(row); Tip(row, "pm.new.tip");
    }

    void RebuildQuick() {
        if (quickWrap == null) return;
        quickWrap.Children.Clear();
        foreach (var p in S.Presets.ToList()) {
            var pp = p;
            var b = Btn((S.ActivePreset == p.Id ? "● " : "") + PName(p), () => ApplyPreset(pp));
            Chip(b); quickWrap.Children.Add(b);
        }
    }

    // ---------- вкладка «Пресеты»: менеджер ----------
    void CardPresets()
    {
        var card = Card("c.pm");
        if (sel == null || !S.Presets.Contains(sel)) sel = FindPreset(S.ActivePreset) ?? S.Presets.FirstOrDefault();
        presetStatus = Tx("", 13, true);
        card.Children.Add(presetStatus);
        card.Children.Add(Tx(UI("Применение загружает параметры. Чтобы начать воздействие, включите движок отдельно. При работающем движке изменения вступают в силу сразу.",
            "Apply loads the parameters. Start the engine separately to affect traffic. A running engine uses applied settings immediately."), 12, false, "Sub"));

        var layout = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        double width = double.IsFinite(S.PresetLibraryWidth) ? Math.Clamp(S.PresetLibraryWidth, 128, 320) : 190;
        var libraryColumn = new ColumnDefinition { Width = new GridLength(width), MinWidth = 128, MaxWidth = 320 };
        layout.ColumnDefinitions.Add(libraryColumn);
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        layout.ColumnDefinitions.Add(new ColumnDefinition());
        var library = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
        layout.Children.Add(library);
        library.Children.Add(Tx(UI("Библиотека", "Library"), 14, true));
        pmList = new StackPanel { Margin = new Thickness(0, 5, 0, 0) };
        library.Children.Add(pmList);
        var divider = WorkflowSplitter(false, UI("Ширина библиотеки пресетов", "Preset library width"));
        Grid.SetColumn(divider, 1);
        layout.Children.Add(divider);
        divider.DragCompleted += (_, _) => { S.PresetLibraryWidth = libraryColumn.ActualWidth; Dirty(); };
        var details = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
        Grid.SetColumn(details, 2);
        layout.Children.Add(details);
        card.Children.Add(layout);

        StackPanel metadata = new() { MaxWidth = 510, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
        details.Children.Add(metadata);
        metadata.Children.Add(Cap("pm.name"));
        pmName = new TextBox { MinWidth = 150 };
        pmName.TextChanged += (_, _) =>
        {
            if (loading || sel == null) return;
            DraftPreset(sel).Name = pmName.Text;
            UpdatePresetStatus();
        };
        metadata.Children.Add(pmName);
        metadata.Children.Add(Cap("pm.desc", null, 8));
        pmDesc = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 50, MaxHeight = 130, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        pmDesc.TextChanged += (_, _) =>
        {
            if (loading || sel == null) return;
            DraftPreset(sel).Description = pmDesc.Text;
            UpdatePresetStatus();
        };
        metadata.Children.Add(pmDesc);
        var overview = new Border { Padding = new Thickness(10), CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 8, 0, 0), MaxWidth = 660, HorizontalAlignment = HorizontalAlignment.Left };
        overview.SetResourceReference(Border.BackgroundProperty, "Track");
        overview.Child = presetSummary = Tx("", 12);
        details.Children.Add(overview);

        var primary = Actions(details,
            (UI("Применить параметры", "Apply settings"), () => { if (sel != null && !HasPresetEdits(sel)) ApplyPreset(sel); }),
            (UI("Сохранить правки", "Save edits"), () =>
            {
                try { SavePresetDraft(sel); LoadSel(); RefreshPmList(); UpdActive(); Say(L.T("msg.saved"), false); }
                catch (ArgumentException error) { Say(error.Message, true); }
            }),
            (UI("Отменить правки", "Discard edits"), () => { if (sel != null) { presetDrafts.Remove(sel.Id); LoadSel(); } }),
            (UI("Создать копию", "Create copy"), () => { if (sel != null) { sel = CopyPreset(sel); RefreshPmList(); LoadSel(); } }));
        applySavedPreset = (Button)primary.Children[0];
        savePresetEdits = (Button)primary.Children[1];
        discardPresetEdits = (Button)primary.Children[2];
        copyPreset = (Button)primary.Children[3];

        var storage = Actions(details,
            (UI("Сохранить текущие как новый", "Save current as new"), () => { sel = NewPreset(null); RefreshPmList(); LoadSel(); Dirty(); Say(L.T("msg.saved"), false); }),
            (UI("Заменить текущими", "Replace with current"), () =>
            {
                if (sel == null || !ConfirmWorkflowChange(UI("Заменить пресет", "Replace preset"),
                        UI($"Заменить параметры «{PName(sel)}» текущими параметрами движка? Черновик выбранного пресета будет сброшен.",
                           $"Replace the parameters in “{PName(sel)}” with current engine settings? This discards the selected preset's draft."))) return;
                presetDrafts.Remove(sel.Id); Capture(sel); LoadSel(); Dirty(); Say(L.T("msg.saved"), false);
            }),
            (UI("Импорт…", "Import…"), OpenFile),
            (UI("Экспорт…", "Export…"), SaveFile));
        storeCurrentPreset = (Button)storage.Children[1];

        presetEffectInspector = new StackPanel { MaxWidth = 660 };
        details.Children.Add(new Expander
        {
            Header = UI("Редактирование параметров", "Edit effect settings"), Content = presetEffectInspector, Margin = new Thickness(0, 5, 0, 8)
        });

        var keys = new StackPanel { Margin = new Thickness(0, 4, 0, 4) };
        details.Children.Add(new Expander { Header = UI("Горячие клавиши", "Hotkeys"), Content = keys });
        keys.Children.Add(Tx(UI("Назначение пресета запускает движок существующим сочетанием.", "A preset hotkey starts the engine using its assigned binding."), 12, false, "Sub"));
        pmB1 = Btn("", () => BeginCap(pmB1, b => SetPresetBind(sel, 0, b)));
        pmB2 = Btn("", () => BeginCap(pmB2, b => SetPresetBind(sel, 1, b)));
        pmB1.MouseRightButtonUp += (_, _) => ClearPresetBind(0);
        pmB2.MouseRightButtonUp += (_, _) => ClearPresetBind(1);
        DockPanel BindRow(Button main, int slot)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4), MaxWidth = 310, HorizontalAlignment = HorizontalAlignment.Left };
            var clear = Btn("✕", () => ClearPresetBind(slot));
            clear.Padding = new Thickness(11, 7, 11, 7);
            clear.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(clear, Dock.Right);
            row.Children.Add(clear);
            row.Children.Add(main);
            Tip(clear, "bind.clear");
            Tip(main, "pm.bind.tip");
            return row;
        }
        keys.Children.Add(BindRow(pmB1, 0));
        keys.Children.Add(BindRow(pmB2, 1));
        refresh.Add(UpdPmBinds);
        var more = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        details.Children.Add(new Expander { Header = UI("Ещё действия", "More actions"), Content = more, Margin = new Thickness(0, 6, 0, 0) });
        Actions(more,
            (L.T("pm.copy"), () => { if (sel != null) Clip(Export(new[] { sel })); }),
            (L.T("pm.link"), () => { if (sel != null) Clip(ExportLink(sel)); }),
            (L.T("pm.copyAll"), () => Clip(Export(S.Presets))),
            (L.T("pm.paste"), () => AfterImport(ImportText(ClipText()))));
        var maintenance = Actions(more,
            (L.T("pm.reset"), () =>
            {
                if (sel != null && sel.Builtin && ConfirmWorkflowChange(UI("Сбросить пресет", "Reset preset"), PName(sel))) ResetBuiltin();
            }),
            (L.T("pm.del"), () =>
            {
                if (sel != null && ConfirmWorkflowChange(UI("Удалить пресет", "Delete preset"), PName(sel))) DeletePreset(sel);
            }),
            (L.T("pm.restore"), () => { S.Removed.Clear(); S.Seed(); sel ??= S.Presets.FirstOrDefault(); RefreshPmList(); LoadSel(); Dirty(); }),
            (UI("Сбросить ширину библиотеки", "Reset library width"), () => { S.PresetLibraryWidth = 190; libraryColumn.Width = new GridLength(190); Dirty(); }));
        resetPreset = (Button)maintenance.Children[0];
        deletePreset = (Button)maintenance.Children[1];
        RefreshPmList();
        LoadSel();
    }

    void RefreshPmList() {
        if (pmList == null) return;
        pmList.Children.Clear(); pmChips.Clear();
        foreach (var p in S.Presets.ToList()) {
            var pp = p;
            var b = Btn("", () => { CancelCap(); sel = pp; LoadSel(); PaintPm(); });
            b.Content = Tx(PName(p) + (p.Id == S.ActivePreset ? UI(" · активный", " · applied") : ""), 12);
            b.HorizontalContentAlignment = HorizontalAlignment.Left;
            Chip(b); pmChips[p] = b; pmList.Children.Add(b);
        }
        PaintPm();
    }

    void PaintPm() {
        foreach (var kv in pmChips) {
            bool on = kv.Key == sel;
            kv.Value.SetResourceReference(Control.BackgroundProperty, on ? "Accent" : "Track");
            kv.Value.SetResourceReference(Control.ForegroundProperty, on ? "OnAccent" : "Text");
            if (kv.Value.Content is TextBlock label) label.SetResourceReference(TextBlock.ForegroundProperty, on ? "OnAccent" : "Text");
        }
    }

    void LoadSel() {
        if (pmName == null) return;
        var draft = sel == null ? null : DraftPreset(sel);
        loading = true;
        pmName.Text = draft?.Name ?? "";
        pmDesc.Text = draft?.Description ?? "";
        loading = false;
        UpdPmBinds();
        presetEffectInspector?.Children.Clear();
        if (draft != null) EditTrafficDirections(presetEffectInspector, draft.Config, () => { }, () => { draft.EffectsChanged = true; UpdatePresetStatus(); });
        UpdatePresetStatus();
    }

    string BindLabel(Bind b, int n) => string.Format(L.T(n == 0 ? "pm.bind1" : "pm.bind2"), b == null || b.Empty ? L.T("pm.bind.empty") : BindText(b));

    void UpdPmBinds() {
        if (pmB1 == null || sel == null) return;
        pmB1.Content = cap && capBtn == pmB1 ? L.T("bind.press") : BindLabel(sel.B1, 0);
        pmB2.Content = cap && capBtn == pmB2 ? L.T("bind.press") : BindLabel(sel.B2, 1);
    }

    void SetPresetBind(Preset p, int slot, Bind b) {
        if (p == null) return;
        string o = Owner(b, slot == 0 ? p.B1 : p.B2, false);
        if (o != null) { Say(string.Format(L.T("msg.bindused"), o), true); return; }
        if (slot == 0) p.B1 = b; else p.B2 = b;
        SyncHotkeys(); Dirty(); Say(L.T("st.bound"), false);
    }

    void ClearPresetBind(int slot) {
        if (sel == null) return;
        if (slot == 0) sel.B1 = new Bind(); else sel.B2 = new Bind();
        SyncHotkeys(); UpdPmBinds(); Dirty();
    }

    void ResetBuiltin() {
        if (sel == null || !sel.Builtin) return;
        presetDrafts.Remove(sel.Id);
        var d = Builtin.All.First(x => x.id == sel.Id);
        sel.V = Builtin.Make(d.id, d.mask, d.n).V; sel.Name = ""; sel.Desc = "";
        sel.Snapshot=null;
        LoadSel(); RefreshPmList(); AfterPresetChange(); Dirty();
    }

    void DeletePreset(Preset p) {
        S.Presets.Remove(p);
        presetDrafts.Remove(p.Id);
        if (p.Builtin && !S.Removed.Contains(p.Id)) S.Removed.Add(p.Id);
        if (S.ActivePreset == p.Id) S.ActivePreset = "";
        sel = S.Presets.FirstOrDefault();
        SyncHotkeys(); RefreshPmList(); LoadSel(); UpdActive(); Dirty(); Say(L.T("msg.deleted"), false);
    }

    // ---------- импорт и экспорт ----------
    string Export(IEnumerable<Preset> ps) {
        var pk = new Pack();
        foreach (var p in ps) pk.Presets.Add(new PackItem { Name = PName(p), Desc = PDesc(p), V = new Dictionary<string, double>(p.V), Snapshot=p.Snapshot?.Copy() });
        return JsonSerializer.Serialize(pk, PackJo);
    }

    // Одна строка для друга: zxc1:<base64>
    string ExportLink(Preset p) {
        string json = Export(new[] { p });
        return "zxc1:" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json));
    }

    int ImportText(string text) {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 300_000) return 0;
        try {
            string t = text.Trim();
            if (t.StartsWith("zxc1:", StringComparison.OrdinalIgnoreCase)) {
                try { t = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(t.Substring(5).Trim())); }
                catch { return 0; }
            }
            var items = t.StartsWith("[") ? JsonSerializer.Deserialize<List<PackItem>>(t, PackJo) : JsonSerializer.Deserialize<Pack>(t, PackJo)?.Presets;
            int n = 0;
            foreach (var it in items ?? new List<PackItem>()) {
                if (it?.V == null) continue;
                var p = new Preset { Id = NewId(), Name = Unique(it.Name), Desc = it.Desc ?? "" };
                if(it.Snapshot!=null){it.Snapshot.Inbound??=new();it.Snapshot.Outbound??=new();it.Snapshot.Inbound.Normalize();it.Snapshot.Outbound.Normalize();p.Snapshot=it.Snapshot.Copy();}
                foreach (var f in Builtin.OnF) if (it.V.TryGetValue(f, out var a)) p.V[f] = a > 0.5 ? 1 : 0;
                foreach (var f in Builtin.NumF) if (it.V.TryGetValue(f, out var b)) { var r = Builtin.Rng[f]; p.V[f] = Math.Clamp(b, r.min, r.max); }
                S.Presets.Add(p); n++;
            }
            return n;
        } catch (Exception e) { if (Log.On) Log.W("import: " + e.Message); return 0; }
    }

    void AfterImport(int n) {
        if (n > 0) { if (S.Tab == 1 && sel == null) { sel = S.Presets.FirstOrDefault(); LoadSel(); } RefreshPmList(); AfterPresetChange(); Dirty(); Say(string.Format(L.T("msg.imported"), n), false); }
        else Say(L.T("msg.importfail"), true);
    }

    new void Clip(string text) {
        try { Clipboard.SetText(text); Say(L.T("msg.copied"), false); } catch (Exception e) { if (Log.On) Log.W("clipboard: " + e.Message); Say(L.T("msg.importfail"), true); }
    }

    string ClipText() { try { return Clipboard.GetText(); } catch { return ""; } }

    void SaveFile() {
        if (sel == null) return;
        var d = new Microsoft.Win32.SaveFileDialog { Filter = "zxc preset (*.zxcpreset)|*.zxcpreset|JSON (*.json)|*.json", FileName = string.Concat(PName(sel).Split(Path.GetInvalidFileNameChars())) };
        if (d.ShowDialog(this) == true) { try { File.WriteAllText(d.FileName, Export(new[] { sel })); Say(L.T("msg.saved"), false); } catch (Exception e) { Log.W("save file: " + e.Message); Say(L.T("msg.importfail"), true); } }
    }

    void OpenFile() {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = "zxc preset (*.zxcpreset;*.json)|*.zxcpreset;*.json|*.*|*.*", Multiselect = true };
        if (d.ShowDialog(this) != true) return;
        int n = 0;
        foreach (var f in d.FileNames) { try { if (new FileInfo(f).Length <= 300_000) n += ImportText(File.ReadAllText(f)); } catch (Exception e) { if (Log.On) Log.W("open file: " + e.Message); } }
        AfterImport(n);
    }

    void OnDrop(object s, DragEventArgs e) {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        int n = 0;
        foreach (var f in (string[])e.Data.GetData(DataFormats.FileDrop)) {
            try { if (new FileInfo(f).Length < 300_000) n += ImportText(File.ReadAllText(f)); } catch (Exception ex) { if (Log.On) Log.W("drop: " + ex.Message); }
        }
        AfterImport(n);
    }
}
