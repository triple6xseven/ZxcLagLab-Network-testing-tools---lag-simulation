using System;
using System.Windows.Controls;
using System.Windows.Threading;

partial class Win
{
    const int CursorLockTag = -1;
    readonly CursorFence cursorFence = new(new WindowsCursorDesktop());
    readonly DispatcherTimer cursorWatch = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
    bool cursorPrevious;
    bool ShowCursorOverlayStatus => S.NetworkOverlay.CursorStatus && cursorFence.MultipleDisplays;

    void InitCursorFence() => cursorWatch.Tick += (_, _) => {
        cursorFence.Check();
        UpdateCursorFence();
    };

    string CursorLockStatus => cursorFence.Monitor is { } monitor
        ? UI("Курсор удерживается на одном экране", "Cursor stays on one display") + (string.IsNullOrEmpty(monitor.Name) ? "" : " · " + monitor.Name.Replace(@"\\.\", ""))
        : !cursorFence.MultipleDisplays ? UI("Курсор · один монитор", "Cursor · one display") :
        cursorFence.RestrictedElsewhere ? UI("Курсор ограничен другой программой", "Cursor confined by another app") :
        UI("Курсор свободен между экранами", "Cursor can cross displays");

    void ToggleCursorFence()
    {
        cursorFence.Check();
        if (cursorFence.Monitor.HasValue) { ReleaseCursorFence(); return; }
        if (!Hotkey.IsRegistered(CursorLockTag))
        {
            Say(UI("Задайте доступный бинд для разблокировки курсора.", "Set an available shortcut to unlock the cursor."), true);
            return;
        }
        var result = cursorFence.Lock();
        if (result == CursorLockResult.Locked) UpdateCursorFence();
        else Say(result switch {
            CursorLockResult.OneDisplay => UI("Нужно два монитора в режиме «Расширить».", "Two displays in Extend mode are required."),
            CursorLockResult.AlreadyClipped => UI("Курсор уже ограничен другим приложением.", "Another app already confines the cursor."),
            _ => UI("Windows не удалось закрепить курсор.", "Windows could not confine the cursor.")
        }, true);
    }

    void ReleaseCursorFence(bool quiet = false)
    {
        if (!cursorFence.Release() && !quiet) Say(UI("Windows не удалось освободить курсор. Повторите бинд.", "Windows could not release the cursor. Try the shortcut again."), true);
        UpdateCursorFence(quiet);
    }

    void UpdateCursorFence(bool quiet = false)
    {
        bool active = cursorFence.Monitor.HasValue;
        if (active) cursorWatch.Start(); else cursorWatch.Stop();
        if (active == cursorPrevious) return;
        cursorPrevious = active;
        if (quiet) return;
        if (S.CursorLockSound) Sfx.Play(active ? 3 : 4, S.SndDev, S.SndVol);
        Say(CursorLockStatus, false);
        UpdBadge();
        RefreshOverlay();
        Refresh();
    }

    void BuildCursorFenceOptions(StackPanel panel)
    {
        panel.Children.Add(Tx(UI("Удержание курсора на одном экране", "Keep cursor on one display"), 15, true));
        var explanation = Tx(UI("Для двух и более экранов в режиме «Расширить». Горячая клавиша удерживает курсор на мониторе под указателем. Нажмите её ещё раз, чтобы снова перемещать курсор между экранами.",
            "For two or more displays in Extend mode. The shortcut confines the cursor to the display under the pointer. Press it again to move between displays."), 11, false, "Sub");
        explanation.TextWrapping = System.Windows.TextWrapping.Wrap;
        panel.Children.Add(explanation);
        var statusLine = Tx("", 11, false, "Sub");
        panel.Children.Add(statusLine);
        Button shortcut = null;
        var actions = Actions(panel,
            (UI("Удерживать курсор на этом экране", "Keep cursor on this display"), ToggleCursorFence),
            ("", () => BeginCap(shortcut, bind => {
                if (bind.Kind != 0 || bind.Mods == 0 || (bind.Vk == 0x1B && bind.Mods == 6))
                {
                    Say(UI("Выберите клавишу с Ctrl, Alt или Shift для блокировки.", "Choose a key with Ctrl, Alt or Shift for cursor lock."), true);
                    return;
                }
                if (Owner(bind, S.CursorLockBind, false) != null)
                {
                    Say(UI("Это сочетание уже занято другим биндом.", "That shortcut is already assigned."), true);
                    return;
                }
                S.CursorLockBind = bind;
                SyncHotkeys(); Dirty();
            })));
        var cursorToggle = (Button)actions.Children[0];
        shortcut = (Button)actions.Children[1];
        Toggle(panel, UI("Отдельный звук блокировки курсора", "Separate cursor lock sound"), S.CursorLockSound, value => { S.CursorLockSound = value; Dirty(); });
        void Update()
        {
            var bind = S.CursorLockBind;
            string display = bind is { Empty: false } ? BindText(bind) : "—";
            cursorToggle.Content = cursorFence.Monitor.HasValue
                ? UI("Разрешить переход между экранами", "Allow cursor across displays")
                : UI("Удерживать курсор на этом экране", "Keep cursor on this display");
            shortcut.Content = cap && capBtn == shortcut ? L.T("bind.press") :
                UI("Изменить горячую клавишу · ", "Change shortcut · ") + display;
            statusLine.Text = CursorLockStatus;
            if (IsLoaded && !Hotkey.IsRegistered(CursorLockTag))
                statusLine.Text += UI(" · выберите доступную горячую клавишу", " · choose an available shortcut");
        }
        Update(); refresh.Add(Update);
    }
}
