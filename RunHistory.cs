using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

record ScenarioHistoryEntry(DateTime StartedUtc,string Name,string Result,int Seed,double Duration,long Captured,long Reinjected,long Drops,long SendErrors);
partial class Win
{
    void StoreCompletedScenario()
    {
        var summary=runner.CompletedSummary();if(summary==null||S.RunHistory.Any(h=>h.StartedUtc==summary.StartedUtc))return;
        ArchiveComparison(summary); S.RunHistory.Add(summary);while(S.RunHistory.Count>256)S.RunHistory.RemoveAt(0); foreach (var key in S.ComparisonRecoveryMarks.Keys.Where(k => !S.RunHistory.Any(h => h.StartedUtc.Ticks == k)).ToArray()) S.ComparisonRecoveryMarks.Remove(key); Dirty(); SyncMonitoring();
    }
    void ShowRunHistory()
    {
        StoreCompletedScenario();
        CreateRunHistoryWindow().ShowDialog();
    }

    Window CreateRunHistoryWindow()
    {
        var runs = S.RunHistory.AsEnumerable().Reverse().ToArray();
        var available = runs.Where(HasComparisonArchive).ToHashSet();
        var grid = TrafficTable((UI("Начало · UTC", "Start · UTC"), "StartedUtc"), (UI("Сценарий", "Scenario"), "Name"),
            (UI("Итог", "Result"), "Result"), ("Seed", "Seed"), (UI("Секунды", "Seconds"), "Duration"),
            (UI("Захвачено", "Captured"), "Captured"), (UI("Отправлено", "Reinjected"), "Reinjected"),
            (UI("Потери", "Drops"), "Drops"), (UI("Ошибки отправки", "Send errors"), "SendErrors"));
        grid.Name = "RunHistoryTable";
        grid.SelectionMode = DataGridSelectionMode.Extended;
        grid.MaxHeight = 420;
        grid.MinHeight = 200;
        grid.ItemsSource = runs;
        ((Binding)((DataGridTextColumn)grid.Columns[0]).Binding).StringFormat = "yyyy-MM-dd HH:mm:ss.fff";
        ((Binding)((DataGridTextColumn)grid.Columns[4]).Binding).StringFormat = "0.##";
        grid.Columns[0].Width = 205;
        grid.Columns[1].Width = new DataGridLength(1, DataGridLengthUnitType.Star);
        RememberTrafficSorting(grid, "scenario-history");

        var content = new StackPanel { Margin = new Thickness(16) };
        var title = UI("История запусков", "Run history");
        var window = CreatePacketEditorWindow(title, content, 1080, 625);
        content.Children.Add(Tx(title, 20, true));
        var hint = Tx(UI("Выберите строку, затем удерживайте Ctrl и выберите вторую. Более ранний прогон станет базовым.",
            "Select a row, then hold Ctrl and select the second. The earlier run becomes the baseline."), 13);
        hint.TextWrapping = TextWrapping.Wrap;
        content.Children.Add(hint);

        var actions = new WrapPanel { Margin = new Thickness(0, 10, 0, 6) };
        var compare = Btn(UI("Сравнить выбранные прогоны", "Compare selected runs"), () =>
        {
            var pair = grid.SelectedItems.OfType<ScenarioHistoryEntry>().OrderBy(r => r.StartedUtc).ToArray();
            if (pair.Length == 2 && pair.All(HasComparisonArchive))
                CreateComparisonWindow(window, pair[0], pair[1]).ShowDialog();
        });
        compare.Name = "CompareSelectedRuns";
        actions.Children.Add(compare);
        var selectLatest = Btn(UI("Выбрать два последних", "Select latest two"), () =>
        {
            grid.SelectedItems.Clear();
            foreach (var run in runs.Where(available.Contains).Take(2)) grid.SelectedItems.Add(run);
        });
        selectLatest.Margin = new Thickness(8, 0, 0, 0);
        selectLatest.IsEnabled = available.Count >= 2;
        actions.Children.Add(selectLatest);
        content.Children.Add(actions);
        var status = Tx("", 12, false, "Sub");
        status.TextWrapping = TextWrapping.Wrap;
        status.Margin = new Thickness(0, 0, 0, 10);
        content.Children.Add(status);
        content.Children.Add(grid);

        void Refresh()
        {
            var selected = grid.SelectedItems.OfType<ScenarioHistoryEntry>().ToArray();
            compare.IsEnabled = selected.Length == 2 && selected.All(available.Contains);
            status.Text = available.Count < 2
                ? UI("Для сравнения нужны два прогона с сохранёнными подробностями. Запустите и остановите ещё один сценарий, затем откройте историю снова.",
                    "Comparison requires two runs with saved details. Run and stop another scenario, then reopen history.")
                : selected.Any(r => !available.Contains(r))
                ? UI("Для одной из выбранных строк сохранилась только сводка. Выберите два прогона с подробностями.",
                    "A selected row only has a summary. Select two runs with saved details.")
                : compare.IsEnabled
                ? UI("Пара выбрана. Нажмите «Сравнить выбранные прогоны».", "Pair selected. Click Compare selected runs.")
                : UI("Выберите ровно две строки.", "Select exactly two rows.");
        }
        grid.SelectionChanged += (_, _) => Refresh();
        foreach (var run in runs.Where(available.Contains).Take(2)) grid.SelectedItems.Add(run);
        Refresh();
        return window;
    }
}