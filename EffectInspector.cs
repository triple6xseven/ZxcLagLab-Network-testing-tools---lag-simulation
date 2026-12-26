using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

partial class Win
{
    void EditTrafficDirections(StackPanel parent, NetworkConfig config, Action before, Action after, bool dashboard = false)
    {
        var body = new StackPanel();
        void Render(int direction)
        {
            body.Children.Clear();
            bool inbound = direction != 1, both = direction == 2;
            if (both)
            {
                body.Children.Add(Tx(UI("Показаны входящие значения. Изменённый параметр применяется к обоим направлениям.", "Inbound values are displayed. Each changed parameter is applied to both directions."), 11, false, "Sub"));
                Actions(body, (UI("Скопировать входящие в исходящие", "Copy inbound to outbound"), () =>
                {
                    before();
                    config.Outbound = config.Inbound.Copy();
                    after();
                    Render(2);
                }));
            }
            EffectEditor(body, null, inbound ? config.Inbound : config.Outbound, before, after, both ? config.Outbound : null, dashboard);
        }
        parent.Children.Add(Chips(new[] { UI("↓ Входящие", "↓ Inbound"), UI("↑ Исходящие", "↑ Outbound"), UI("↕ Оба", "↕ Both") }, 0, Render));
        parent.Children.Add(body);
        Render(0);
    }

    void EffectEditor(StackPanel parent, string title, EffectProfile profile, Action before, Action after, EffectProfile mirror = null, bool dashboard = false)
    {
        if (!string.IsNullOrEmpty(title)) parent.Children.Add(Tx(title, 15, true));
        Panel basic = dashboard ? new Flow { MinW = 270, MaxCols = 4, Gap = 10, Anim = false } : parent;
        var advanced = new StackPanel();
        var extraEffects = dashboard ? new Flow { MinW = 270, MaxCols = 3, Gap = 10, Anim = false } : null;
        if (dashboard) { parent.Children.Add(basic); advanced.Children.Add(extraEffects); }
        string[][] fields = {new[]{nameof(profile.Delay),nameof(profile.Jitter)},new[]{nameof(profile.Loss),nameof(profile.Burst)},new[]{nameof(profile.Kbps)},new[]{nameof(profile.FreezeMs)},new[]{nameof(profile.SpikeEvery),nameof(profile.SpikeMs)},new[]{nameof(profile.Dup)},new[]{nameof(profile.Re),nameof(profile.ReMs)}};
        string[] labels = {UI("Задержка и джиттер", "Delay and jitter"), UI("Потери пакетов", "Packet loss"), UI("Ограничение скорости", "Bandwidth limit"), "Freeze", UI("Всплески задержки", "Latency spikes"), UI("Дубликаты", "Duplicates"), UI("Перестановка", "Reorder")};
        void Change(FieldInfo field, object value)
        {
            before();
            field.SetValue(profile, value);
            if (mirror != null) field.SetValue(mirror, value);
            after();
        }
        for (int i = 0; i < labels.Length; i++)
        {
            var group = new StackPanel { Margin = new Thickness(0, 2, 0, 6) };
            (i < 4 ? basic : extraEffects ?? (Panel)advanced).Children.Add(dashboard ? WorkspacePanel(group) : group);
            var enabled = typeof(EffectProfile).GetField(Builtin.OnF[i]);
            bool configured = (bool)enabled.GetValue(profile);
            var profileState = dashboard ? Tx("", 11, false, "Sub") : null;
            void Describe(bool on)
            {
                if (profileState != null) profileState.Text = on ? UI("В профиле · вкл.", "In profile · on") : UI("В профиле · выкл.", "In profile · off");
            }
            var toggle = Toggle(group, labels[i], configured, v => { Change(enabled, v); Describe(v); });
            if (profileState != null)
            {
                Describe(configured);
                group.Children.Add(profileState);
                toggle.ToolTip = enabled.Name == nameof(profile.FreezeOn)
                    ? UI("Freeze удерживает подходящие пакеты в течение заданного времени после активации эффекта. 0 удерживает до выключения Freeze в пределах лимитов очереди.",
                        "Freeze holds matching packets for the configured time after activation. Zero holds until Freeze is switched off, within queue limits.")
                    : UI("Этот переключатель меняет профиль. Фактическое состояние движка показано над настройками.",
                        "This switch changes the profile. Engine status is shown above these settings.");
            }
            var row = new WrapPanel(); group.Children.Add(row);
            foreach (string name in fields[i])
            {
                var field = typeof(EffectProfile).GetField(name);
                var range = Builtin.Rng[name];
                string label = name switch
                {
                    "Delay" => UI("Задержка, мс", "Delay, ms"),
                    "Jitter" => UI("Амплитуда, мс", "Jitter amplitude, ms"),
                    "Loss" or "Dup" or "Re" => UI("Вероятность, %", "Probability, %"),
                    "Burst" => UI("Серийность, %", "Burst correlation, %"),
                    "Kbps" => UI("Скорость, KiB/s", "Rate, KiB/s"),
                    "FreezeMs" => UI("Удержание, мс (0 = ∞)", "Hold, ms (0 = ∞)"),
                    "SpikeEvery" => UI("Интервал, с", "Interval, s"),
                    "SpikeMs" => UI("Длительность, мс", "Duration, ms"),
                    _ => UI("Задержка, мс", "Extra delay, ms")
                };
                Number(CompactField(row, dashboard ? 108 : 117), label, (double)field.GetValue(profile), range.min, range.max, v => Change(field, v));
            }
        }
        parent.Children.Add(new Expander
        {
            Header = UI("Дополнительные эффекты", "Advanced effects"), Content = advanced, Margin = new Thickness(0, 5, 0, 4),
            IsExpanded = dashboard || profile.SpikeOn || profile.DupOn || profile.ReOn || profile.OutageEvery > 0
        });
        var extra = new WrapPanel(); advanced.Children.Add(extra);
        Choice(CompactField(extra, 170), UI("Модель джиттера", "Jitter distribution"), Enum.GetNames<JitterDistribution>(), (int)profile.Distribution, i => Change(typeof(EffectProfile).GetField(nameof(profile.Distribution)), (JitterDistribution)i));
        Number(CompactField(extra), UI("Корреляция джиттера", "Jitter correlation"), profile.Correlation, 0, .99, v => Change(typeof(EffectProfile).GetField(nameof(profile.Correlation)), v));
        Number(CompactField(extra), UI("Период обрыва, с (0 = выкл.)", "Outage period, s (0 = off)"), profile.OutageEvery, 0, 86400, v => Change(typeof(EffectProfile).GetField(nameof(profile.OutageEvery)), v));
        Number(CompactField(extra), UI("Обрыв, с", "Outage duration, s"), profile.OutageDuration, 0, 3600, v => Change(typeof(EffectProfile).GetField(nameof(profile.OutageDuration)), v));
    }

    static StackPanel CompactField(WrapPanel row, double width = 132)
    {
        var field = new StackPanel { Width = width, Margin = new Thickness(0, 0, 8, 2) };
        row.Children.Add(field);
        return field;
    }
    DataTemplate ClipTableTemplate()
    {
        var factory=new FrameworkElementFactory(typeof(ContentControl));factory.SetBinding(ContentControl.ContentProperty,new Binding{Converter=new ClipRowConverter(L.I==1)});return new DataTemplate{VisualTree=factory};
    }
}
class ClipRowConverter : IValueConverter
{
    readonly bool english;
    public ClipRowConverter(bool english){this.english=english;}
    public object Convert(object value,Type targetType,object parameter,CultureInfo culture)
    {
        if(value is not ScenarioClip clip)return null;
        var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(60)});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(60)});grid.ColumnDefinitions.Add(new ColumnDefinition());
        string Effects(EffectProfile p){var list=new System.Collections.Generic.List<string>();if(p.DelayOn)list.Add($"{p.Delay:0.#} ms ±{p.Jitter:0.#}");if(p.LossOn)list.Add($"{p.Loss:0.#}%");if(p.BwOn)list.Add($"{p.Kbps:0} KiB/s");if(p.FreezeOn)list.Add("Freeze");if(p.SpikeOn)list.Add("Spikes");if(p.DupOn)list.Add("Dup");if(p.ReOn)list.Add("Reorder");if(p.OutageEvery>0)list.Add("Outage");return string.Join(" · ",list);}
        string effects=clip.Effects.Enabled?Effects(clip.Effects.Inbound):"";
        string[] cells={clip.Name,$"{clip.Start:0.##} s",$"{clip.Duration:0.##} s",effects.Length==0?(english?"Clean / see outbound":"Чисто / см. исходящие"):effects};
        for(int i=0;i<cells.Length;i++){var text=new TextBlock{Text=cells[i],FontSize=11,Margin=new Thickness(0,2,8,2),TextTrimming=TextTrimming.CharacterEllipsis,ToolTip=cells[i]};text.SetResourceReference(TextBlock.ForegroundProperty,i==0?"Text":"Sub");Grid.SetColumn(text,i);grid.Children.Add(text);}return grid;
    }
    public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture)=>throw new NotSupportedException();
}
