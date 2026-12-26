using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

// Порядок языков совпадает с порядком в настройках и при первом запуске.
// Строки переопределяются через lang.<код>.txt рядом с программой.
// В zxc и roflan строки q=фраза пополняют список реплик.
static class L {
    public static int I;
    public static readonly string[] Codes = { "ru", "en", "zxc", "roflan" };
    public static readonly string[] Labels = { "Русский", "English", "zxc", "Язык рофланов" };
    public static bool Roflan => I == 3;

    static readonly Random R = new();
    static readonly Dictionary<string, string[]> D = new();
    static readonly Dictionary<string, string>[] Ov = { new(), new(), new(), new() };
    static readonly List<string> Q = new() {
        "ща будет жарко", "изи катка, изи лаг", "это не баг, это фича, чел", "сервер, ты там живой?",
        "хит-рег, не подведи", "гг, лаг вп", "тильт на проводе", "ну такое, зато честно",
        "пинг как у деда на модеме", "ауф, красиво лагает", "1000−7 пакетов", "всё по плану, лагаем дальше",
        "кринж-режим активирован, держись",
    };

    public static void Set(string code) { I = Math.Max(0, Array.IndexOf(Codes, code)); }
    static readonly List<string> RoflanQuotes = new() {
        "Изич. Теперь проверим, не повезло ли нам один раз.",
        "Пакет дошёл. Выдайте ему медаль, он тут один старался.",
        "Так. Цифры на стол. Сказки про «у меня работало» потом.",
        "Рофланыч, где пакеты? А, в очереди. Солидная организация.",
        "Один спайк увидели, уже экспертами стали. Давай ещё прогон.",
        "Пинг был бодрый до тех пор, пока мы его не спросили."
    };
    static readonly Dictionary<string, string> RoflanText = new() {
        ["Обзор"] = "Сетевой обзор",
        ["Соединения"] = "Коннектыч",
        ["Пакеты"] = "Пакетыч",
        ["Пинг"] = "Пингыч",
        ["Сценарии"] = "Сценарич",
        ["Пресеты"] = "Пресетыч",
        ["Правила трафика"] = "Правилыч",
        ["Параметры сети"] = "Крутилки лага",
        ["Редактор потока"] = "Потокыч",
        ["Измерения"] = "Цифрыч",
        ["Журнал"] = "Логыч",
        ["Настройки"] = "Настроеч",
        ["Мониторинг"] = "Пекарыч",
        ["Параметры захвата"] = "Крутилки захвата",
        ["Задержка и джиттер"] = "Лагыч и разброс",
        ["Ограничение скорости"] = "Скоростич",
        ["Дополнительные эффекты"] = "Ещё лагычей",
        ["Выбранный процесс"] = "Процессыч под наблюдением",
        ["Тип соединения"] = "Какой коннектыч",
        ["Удалённый адрес"] = "Куда летит",
        ["Локальный адрес"] = "Откуда летит",
        ["Вероятность, %"] = "Шанс, %",
        ["Состояние"] = "Что с ним",
        ["Время UTC"] = "Когда, UTC",
        ["Библиотека"] = "Запасыч",
        ["Сохранить"] = "Сохраняй",
        ["Применить"] = "Применяй",
        ["Выбрать адрес"] = "Куда пингуем?",
        ["Цель ICMP"] = "Кого пингуем?",
        ["Настройки оверлея"] = "Крутилки оверлеича",
        ["Показывать состояние курсора в оверлеях"] = "Показывать, куда ходит курсорыч",
        ["Настройки сетевого оверлея"] = "Оверлеич отдыхает здесь",
        ["Оформление"] = "Навести красоту",
        ["Первый тест"] = "Прогоныч · от цели до результата",
        ["Локальный тест · 127.0.0.1"] = "Изич · локальный тест 127.0.0.1",
        ["Настроить цель"] = "По кому работаем? · цель",
        ["Применить пресет"] = "Пресетыч · применить",
        ["Запустить воздействие"] = "Так, погнали · запустить эффекты",
        ["Включить эффекты"] = "Запустить эффекты",
        ["▶  Включить эффекты"] = "▶  Погнали · эффекты",
        ["Остановить воздействие"] = "Так, хорош · стоп эффекты",
        ["Открыть результаты"] = "Ну и что вышло? · результаты",
        ["Повторить"] = "Повторыч · ещё прогон",
        ["Движок выключен · можно запускать"] = "Движок выключен. Цель есть, можно начинать.",
        ["Выберите корректную цель и протокол"] = "Рофланыч, кого тестим? Выбери цель и протокол.",
        ["● Записать настройки"] = "● Записыч · пишем настройки",
        ["● Запись"] = "● Записыч",
        ["▶ Запустить сценарий"] = "▶ Прогоныч · запустить сценарий",
        ["■ Завершить запись"] = "■ Записыч, хорош · завершить",
        ["■ Стоп всё"] = "■ Стопыч · остановить всё",
        ["▶ Эффекты"] = "▶ Запустить лагыч",
        ["■ Эффекты"] = "■ Вырубить лагыч",
        ["Начать пассивный захват"] = "Захватыч · начать наблюдение",
        ["Остановить захват"] = "Захватыч, хорош · стоп",
        ["Пауза"] = "Паузыч · подождём",
        ["Пакеты потока"] = "Пакетыч · открыть поток",
        ["Создать правило"] = "Правилыч · создать",
        ["Открыть правило"] = "Правилыч · открыть",
        ["Показатели процесса"] = "Процессыч · показатели",
        ["Показать / скрыть оверлей"] = "Показать / спрятать оверлеич",
        ["Сбор показателей для оверлея"] = "Оверлеичу нужны цифры · сбор показателей",
        ["Мониторинг включён"] = "Пекарыч · собирать показатели",
        ["Движок включён"] = "Лагыч запущен",
        ["Движок выключен · трафик проходит без воздействия LagLab"] = "Лагыч выключен. Трафик идёт своим ходом.",
        ["Обои окна"] = "Своя обоина",
        ["○ Эффекты выключены"] = "○ Лагыч выключен",
        ["Автопрозрачность оверлея"] = "Оверлеич отдыхает · автопрозрачность",
        ["Задержка, с"] = "Через сколько секунд притихнуть",
        ["В простое, % от обычной"] = "Непрозрачность в простое, % от обычной",
        ["В простое оверлей становится прозрачнее. Наведите мышь, чтобы вернуть обычную непрозрачность."] =
            "Отошёл мышкой — оверлеич притих. Навёл обратно — ожил. Цифры всё это время считались."
    };
    static readonly Dictionary<string, string> RoflanKeys = new() {
        ["stats"] = "пакеты {0} · под эффектами {1} · улетело {2} · двойники {3} · ждут {4}",
        ["c.target"] = "Цель · кого проверяем?",
        ["c.fx"] = "Лагыч · эффекты",
        ["c.bind"] = "Биндыч · горячие клавиши",
        ["c.script"] = "Прогоныч · сценарий и запись",
        ["tips"] = "Подсказкич при наведении",
        ["kill.feed"] = "Событыч · лента событий",
        ["smooth.scroll"] = "Скроллыч · плавная прокрутка",
        ["fx.delay"] = "Лагыч · задержка",
        ["fx.freeze"] = "Фризыч · удержание пакетов",
        ["fx.loss"] = "Потеряныч · потери пакетов",
        ["fx.bw"] = "Скоростич · лимит скорости",
        ["fx.dup"] = "Дубли́ч · дубликаты",
        ["fx.re"] = "Перестановыч · порядок пакетов",
        ["p.spike"] = "Спайкич · 300 мс",
        ["p.freeze"] = "Фризыч · 2 с",
        ["p.wifi"] = "Wi-Fi на последних силах",
        ["p.chaos"] = "Рофланыч · хаос",
        ["all.tip"] = "Весь ПК, включая браузер. Подумай секунду: кому лаг нужен, игре или и браузеру за компанию? Для одной программы выбери её процесс.",
        ["proc.tip"] = "Жми ↻ и выбирай запущенный процесс. Можно несколько через запятую. Изич: укажи, кого проверяем, и остальным не мешай.",
        ["ip.tip"] = "Есть тестовый сервер? Пиши IPv4 или IPv6. Оставишь пустым — по адресу ограничений нет.",
        ["loop.tip"] = "Сервер и клиент на одной пекарне? Включай loopback. Пакеты даже до роутера не дойдут, а тест уже идёт.",
        ["pre.tip"] = "Пресет выставляет параметры. Чтобы сеть получила лагыч, отдельно нажми запуск эффектов.",
        ["hdr.tip"] = "Эта кнопка запускает эффекты по выбранной цели. Повторное нажатие останавливает их. Глянь на цель до того, как жать.",
        ["hold.tip"] = "Держишь бинд — работает лагыч. Отпустил — сеть свободна. Без галки одно нажатие включает, второе выключает.",
        ["fx.delay.tip"] = "Пакет дошёл, только с опозданием. Сколько ждать — решаешь здесь, в миллисекундах.",
        ["jitter.tip"] = "Одному пакету повезло, другому нет. Jitter меняет добавленную задержку от пакета к пакету. Ноль — задержка ровная.",
        ["fx.loss.tip"] = "Часть пакетов уходит в небытие. Смотри, сколько процентов задал и как приложение переживёт пропажу.",
        ["burst.tip"] = "Один пакет пропал, сосед уже задумался. Настрой шанс потери следующего пакета после первой потери.",
        ["fx.bw.tip"] = "Скоростич режет пропускную способность. Что не пролезло сразу, ждёт в очереди. Переполнилась очередь — смотри политику отбрасывания.",
        ["fx.freeze.tip"] = "Фризыч держит пакеты в очереди. По окончании удержания движок снова их отправляет. Лимиты очереди всё это время действуют.",
        ["freezeMs.tip"] = "Время удержания начинает идти при включении Freeze. Ноль — держать до отключения эффекта, с учётом срока хранения пакета.",
        ["fx.dup.tip"] = "Один пакет пришёл дважды. Теперь выясняем, умеет ли приложение считать до одного.",
        ["kill.feed.tip"] = "Сюда падают реальные события теста. Если цифра улетела, ищи её причину здесь и в журнале.",
        ["lang.tip"] = "Обычный русский, English, zxc или рофланыч. Выбор меняет кнопки и подсказки интерфейса."
    };
    static readonly Dictionary<string, string> RoflanPhrases = new() {
        ["Выберите"] = "Выбирай", ["выберите"] = "выбирай",
        ["Нажмите"] = "Жми", ["нажмите"] = "жми",
        ["Укажите"] = "Впиши", ["укажите"] = "впиши",
        ["Введите"] = "Впиши", ["введите"] = "впиши",
        ["Откройте"] = "Открывай", ["откройте"] = "открывай",
        ["Включите"] = "Врубай", ["включите"] = "врубай",
        ["Отключите"] = "Вырубай", ["отключите"] = "вырубай",
        ["Проверьте"] = "Глянь", ["проверьте"] = "глянь",
        ["Наведите"] = "Наведи", ["наведите"] = "наведи",
        ["Настройте"] = "Подкрути", ["настройте"] = "подкрути",
        ["Сохраните"] = "Сохрани", ["сохраните"] = "сохрани"
    };
    static readonly Regex RoflanPhrasePattern = new(@"\b(" + string.Join("|", RoflanPhrases.Keys) + @")\b");
    public static string Russian(string text) => !Roflan ? text : RoflanText.TryGetValue(text, out var voice)
        ? voice : RoflanPhrasePattern.Replace(text, m => RoflanPhrases[m.Value]);
    public static string Quote()
    {
        var quotes = Roflan ? RoflanQuotes : Q;
        return quotes[R.Next(quotes.Count)];
    }

    public static string T(string k) {
        if(k=="err.driverload")return I==1?"WinDivert is not loaded. Use Load WinDivert in the sidebar. Administrator rights are required.":"WinDivert не загружен. Разрешите загрузку переключателем в боковом меню. Нужны права администратора.";
        string text=Ov[I].TryGetValue(k,out var o)?o:D.TryGetValue(k,out var a)?a[Roflan ? 0 : I]:k;
        if (Roflan && RoflanKeys.TryGetValue(k, out var roflan)) return o ?? roflan;
        if(k is "fun" or "c.fun")return I==1?"Animations":"Анимации";
        if(k=="pd.zxc")text=text.Replace("Мемный режим:","Профиль zxc:").Replace("Meme mode:","zxc profile:");
        if(I==2)return text;
        if(k=="fun.absurd")return I==1?"All animations and color cycle":"Все анимации и смена цветов";
        if(k=="fun.hover")return I==1?"Button hover animation":"Анимация кнопок при наведении";
        if(k=="fun.glow.tip")return I==1?"Changes the activation button brightness periodically.":"Периодически изменяет яркость кнопки включения эффектов.";
        if(k=="fun.tabs.tip")return I==1?"Short opacity transition when switching pages.":"Короткий переход прозрачности при смене раздела.";
        if(k=="fun.tip")return I==1?"Decorative interface animations.":"Декоративные анимации интерфейса.";
        if(k=="layout.tip")return I==1?"Auto selects columns by window width. Portrait uses one column; Landscape uses a denser layout.":"Авто выбирает число колонок по ширине окна. Портрет — одна колонка; альбом — более плотная раскладка.";
        return Russian(text.Replace("тряской","jitter").Replace("тряску","jitter").Replace("тряска","jitter").Replace("Тряска","Jitter").Replace("Фриз (копим пакеты)","Удержание пакетов").Replace("Всё выкл","Отключить эффекты"));
    }

    public static void LoadOverrides() {
        for (int i = 0; i < Codes.Length; i++) {
            try {
                string f = Path.Combine(AppContext.BaseDirectory, "lang." + Codes[i] + ".txt");
                if (!File.Exists(f)) continue;
                foreach (var line in File.ReadAllLines(f)) {
                    var s = line.Trim();
                    if (s.Length == 0 || s[0] == '#') continue;
                    int e = s.IndexOf('=');
                    if (e <= 0) continue;
                    string k = s.Substring(0, e).Trim(), v = s.Substring(e + 1).Trim().Replace("\\n", "\n");
                    if (k == "q") { if (i == 2) Q.Add(v); if (i == 3) RoflanQuotes.Add(v); } else Ov[i][k] = v;
                }
            } catch { }
        }
    }

    static void A(string k, string ru, string en, string zxc) { D[k] = new[] { ru, en, zxc }; }

    static L() {
        A("err.baseline","Для теста ICMP включите режим обратной связи: базовые ICMP-пробы исключены из эффектов.","Enable feedback mode to impair ICMP; baseline ICMP probes bypass effects.","ICMP в базовом режиме обходит эффекты. Включи обратную связь.");
        // шапка и статусы
        A("stats", "пакетов: {0} • под лагом: {1} • потеряно: {2} • дублей: {3} • в очереди: {4}",
                   "packets: {0} • lagged: {1} • dropped: {2} • dupes: {3} • queued: {4}",
                   "пакетов: {0} • залагано: {1} • сгорело: {2} • клонов: {3} • в очереди: {4}");
        A("st.bound", "Бинд сохранён", "Hotkey saved", "Бинд записан, база");
        A("err.pick", "Выбери процесс игры, укажи IP/порт или включи «Весь трафик».", "Pick the game process, set an IP/port, or turn on “All traffic”.", "Выбери процесс, или IP/порт, или врубай «Весь трафик», иначе лагать нечему.");
        A("err.proto", "Включи TCP, UDP или пинг (ICMP).", "Enable TCP, UDP or ping (ICMP).", "Включи TCP, UDP или пинг, а то лагать нечего.");
        A("err.admin", "Нужны права администратора.", "Administrator rights are required.", "Нужен админ, без него никак.");
        A("err.nodrv", "Не найдены WinDivert.dll / WinDivert64.sys рядом с программой.", "WinDivert.dll / WinDivert64.sys not found next to the program.", "Где WinDivert.dll и WinDivert64.sys? Положи рядом с программой.");
        A("err.code", "Не удалось открыть WinDivert: код {0}. Подробности в журнале.", "Cannot open WinDivert: code {0}. See the event log for details.", "WinDivert не завёлся: {0}. Подробности в журнале.");
        A("err.filter", "Ошибка сетевого фильтра: {0}", "Network filter error: {0}", "Фильтр сломался: {0}");

        // заголовки карточек
        A("c.bind", "Бинд ⌨", "Hotkey ⌨", "Бинд ⌨");
        A("c.target", "Цель 🎯", "Target 🎯", "Цель 🎯");
        A("c.pre", "Пресеты 🎀", "Presets 🎀", "Пресеты 🎀");
        A("c.fx", "Эффекты ✨", "Effects ✨", "Эффекты ✨");
        A("c.ping", "Пинг-тест 📡", "Ping test 📡", "Пинг-тест 📡");
        A("c.set", "Настройки ⚙", "Settings ⚙", "Настройки ⚙");

        // бинд
        A("bind.btn", "Бинд: {0} (нажми, чтобы сменить)", "Hotkey: {0} (click to change)", "Бинд: {0} (тыкни, чтобы сменить)");
        A("bind.press", "жми клавишу или кнопку мыши… (Esc — отмена)", "press a key or a mouse button… (Esc to cancel)", "жми любую кнопку или кнопку мыши… (Esc — отмена)");
        A("hold", "Лаг, пока держишь", "Lag only while held", "Лагаем, пока держишь");
        A("hold.tip", "Лаг работает, пока зажат бинд, и пропадает, когда отпустил. Без галочки бинд — переключатель.", "Lag is on while the hotkey is held and off when you let go. Without this the hotkey is a toggle.", "Держишь — лагает, отпустил — отпустило. Без галочки бинд работает как тумблер.");
        A("beep", "Звук при вкл/выкл", "Beep on/off", "Писк при вкл/выкл");
        A("beep.tip", "Высокий звук — лаг включён, низкий — выключен. Удобно, когда окна не видно.", "High beep = lag on, low beep = off. Handy when the window is hidden behind the game.", "Высокий писк — лаг пошёл, низкий — ушёл. Удобно, когда окна не видно.");
        A("auto", "Авто-выключение (импульс)", "Auto-off (pulse)", "Авто-стоп (импульс)");
        A("auto.tip", "Лаг сам выключается через заданное время после включения. Удобно для коротких спайков.", "Lag turns itself off after the set time. Great for short spikes.", "Лаг сам отваливается через заданное время. Удобно для коротких спайков.");
        A("autoMs", "через", "after", "через");

        // цель
        A("all", "Весь трафик ПК", "All PC traffic", "Весь трафик ПК (бьём по всем)");
        A("all.tip", "Лагает всё подряд, включая браузер. Для быстрой проверки. Для игры лучше выбрать процесс.", "Everything lags, browser included. Good for a quick check. For a game, pick its process instead.", "Лагает вообще всё, даже браузер. Для проверки норм. Для игры лучше выбери процесс, а не бей по своим.");
        A("ip", "IP сервера (необязательно, IPv4 / IPv6)", "Server IP (optional, IPv4 / IPv6)", "IP сервера (по желанию, IPv4 / IPv6)");
        A("ip.tip", "Сузить лаг до одного сервера. IPv4 или IPv6. Пусто — любой IP.", "Narrow the lag down to one server. IPv4 or IPv6. Empty means any IP.", "Бьём только по одному серверу. IPv4 или IPv6. Пусто — по всем.");
        A("port", "Порт (необязательно)", "Port (optional)", "Порт (по желанию)");
        A("port.tip", "Сузить лаг до одного порта игры. Пусто — любой порт.", "Narrow the lag down to one game port. Empty means any port.", "Бьём только по одному порту. Пусто — по любому.");
        A("tcp", "TCP", "TCP", "TCP");
        A("tcp.tip", "Лагать TCP-пакеты: логин, чат, часть игр.", "Lag TCP packets: logins, chat, some games.", "Лагаем TCP: логин, чат, кое-какие игры.");
        A("udp", "UDP", "UDP", "UDP");
        A("udp.tip", "Лагать UDP-пакеты: на них работает почти любой шутер или экшен.", "Lag UDP packets: almost every shooter or action game runs on them.", "Лагаем UDP: на нём сидит почти любой шутер и экшен.");
        A("icmp", "Задевать и пинг (ICMP)", "Also affect ping (ICMP)", "Лагать ещё и пинг (ICMP)");
        A("icmp.tip", "Нужно, чтобы проверить лаг обычным ping. Работает с «Весь трафик» или с заданным IP.", "Lets you verify the lag with a plain ping. Works with “All traffic” or a set IP.", "Чтобы проверить лаг обычным пингом. Работает с «Весь трафик» или с заданным IP.");
        A("loop", "Включая localhost", "Include localhost", "И localhost тоже");
        A("loop.tip", "Для тестов, когда сервер запущен на этом же компьютере.", "For tests where the server runs on this same computer.", "Когда сервер крутится на этом же компе.");
        A("dir", "Направление", "Direction", "Куда бьём");
        A("dir0", "В обе стороны", "Both ways", "В обе стороны");
        A("dir1", "Только исходящий", "Outgoing only", "Только от тебя");
        A("dir2", "Только входящий", "Incoming only", "Только к тебе");
        A("dir.tip", "Исходящий — от клиента к серверу: выстрелы приходят на сервер с опозданием. Входящий — от сервера к клиенту.", "Outgoing goes client → server, so shots reach the server late. Incoming goes server → client.", "Исходящий — от тебя к серверу, выстрелы опаздывают. Входящий — от сервера к тебе.");

        // пресеты
        A("pre.tip", "Быстрые наборы эффектов. Выбор меняет галочки и ползунки ниже.", "Quick effect combos. Picking one sets the switches and sliders below.", "Готовые наборы. Тыкнул — и галочки с ползунками сами встали.");
        A("p.spike", "Лаг-спайк 300 мс", "Lag spike 300 ms", "Спайк 300 мс");
        A("p.wifi", "Плохой Wi-Fi", "Bad Wi-Fi", "Wi-Fi у бабушки");
        A("p.freeze", "Фриз 2 с", "Freeze 2 s", "Фриз 2 с");
        A("p.loss", "Потеря 10%", "10% loss", "Потеря 10%");
        A("p.chaos", "Хаос", "Chaos", "Хаос");
        A("p.off", "Всё выкл", "All off", "Всё выкл");
        A("mine", "Мои пресеты", "My presets", "Мои пресетики");
        A("mine.name", "Название нового пресета", "New preset name", "Как назовём пресет");
        A("mine.save", "Сохранить", "Save", "Сохранить");
        A("mine.tip", "Сохраняет текущие эффекты под своим именем. Правый клик по пресету удаляет его.", "Saves the current effects under your name. Right-click a preset to delete it.", "Запоминает текущие эффекты. Правый клик по пресету — удалить.");

        // эффекты
        A("fx.delay", "⏱ Задержка пакетов", "⏱ Packet delay", "⏱ Задержка (пинг как у деда)");
        A("fx.delay.tip", "Каждый пакет опаздывает на заданное время. Главный тест лаг-компенсации и хит-регистрации.", "Every packet arrives late by the set time. The main test for lag compensation and hit registration.", "Каждый пакет опаздывает. Главный тест на лаг-компенсацию и хит-рег.");
        A("delay", "задержка", "delay", "задержка");
        A("jitter", "джиттер", "jitter", "тряска");
        A("jitter.tip", "Случайная добавка к задержке: пакеты приходят неровно. 0 — ровная задержка.", "A random extra on top of the delay, so packets arrive unevenly. 0 means a steady delay.", "Случайная добавка к задержке, пакеты приходят вразнобой. 0 — ровно.");
        A("fx.loss", "🗑 Потеря пакетов", "🗑 Packet loss", "🗑 Потеря пакетов (в минус)");
        A("fx.loss.tip", "Часть пакетов пропадает бесследно. Проверяет, как сервер переживает дыры в потоке.", "Some packets vanish for good. Checks how the server copes with holes in the stream.", "Часть пакетов сгорает бесследно. Смотрим, как сервер переживает дыры.");
        A("loss", "потеря", "loss", "потеря");
        A("burst", "серийность", "burstiness", "серийность");
        A("burst.tip", "Шанс, что после потери пропадёт и следующий пакет. Чем больше, тем чаще потери идут сериями, как на плохом Wi-Fi.", "Chance that the next packet is lost too after a loss. Higher means losses come in bursts, like bad Wi-Fi.", "Шанс, что вслед за потерянным сгорит и следующий. Чем больше, тем больше серий.");
        A("fx.bw", "🐢 Лимит скорости", "🐢 Speed limit", "🐢 Лимит скорости (черепаха)");
        A("fx.bw.tip", "Канал сужается до заданной скорости. Лишнее копится в очереди, а когда она переполнена — пропадает.", "The pipe narrows to the set speed. The excess queues up and is dropped once the queue overflows.", "Канал сужается. Лишнее копится в очереди, а переполнилась — сгорает.");
        A("kbps", "скорость", "speed", "скорость");
        A("fx.freeze", "🧊 Фриз (копим пакеты)", "🧊 Freeze (hold packets)", "🧊 Фриз (всё встало)");
        A("fx.freeze.tip", "Пакеты копятся и прилетают разом, как после лаг-спайка.", "Packets pile up and arrive all at once, like after a lag spike.", "Пакеты копятся и прилетают пачкой, как после спайка.");
        A("freezeMs", "время (0=∞)", "time (0=∞)", "время (0=∞)");
        A("freezeMs.tip", "Сколько держать пакеты после включения. 0 — пока лаг не выключишь.", "How long to hold packets after switching on. 0 means until you switch off.", "Сколько держим после включения. 0 — пока не выключишь.");
        A("fx.spike", "⚡ Случайные лаг-спайки", "⚡ Random lag spikes", "⚡ Случайные спайки (сюрприз)");
        A("fx.spike.tip", "Пока лаг включён, сеть время от времени замирает на заданное время, как при настоящих сбоях.", "While lag is on, the network now and then freezes for the set time, like real hiccups.", "Пока лаг включён, сеть иногда замирает сама. Как в жизни, только честно.");
        A("spikeEvery", "раз в (примерно)", "every (about)", "раз в (примерно)");
        A("spikeEvery.tip", "Средний интервал между спайками. Реальный интервал случайный.", "Average gap between spikes. The real gap is random.", "Средний интервал между спайками. Реальный — как повезёт.");
        A("spikeMs", "длительность", "duration", "длительность");
        A("fx.dup", "👯 Дублирование пакетов", "👯 Duplicate packets", "👯 Клоны пакетов");
        A("fx.dup.tip", "Часть пакетов приходит дважды. Ловит баги, когда попадание засчитывается два раза.", "Some packets arrive twice. Catches bugs where a hit counts double.", "Часть пакетов приходит дважды. Ловит баги, когда хит считается два раза.");
        A("dup", "дубли", "dupes", "клоны");
        A("fx.re", "🔀 Перемешивание порядка", "🔀 Reorder packets", "🔀 Каша из пакетов");
        A("fx.re.tip", "Часть пакетов опаздывает и приходит после следующих. Проверяет, как обрабатывается порядок событий.", "Some packets run late and arrive after later ones. Tests how event ordering is handled.", "Часть пакетов опаздывает и приходит после следующих. Порядок событий под ударом.");
        A("re", "доля", "share", "доля");
        A("reMs", "сдвиг", "shift", "сдвиг");
        A("reMs.tip", "На сколько опаздывают выбранные пакеты.", "How late the chosen packets run.", "На сколько опаздывают выбранные пакеты.");
        A("u.ms", "мс", "ms", "мс");
        A("u.s", "с", "s", "с");
        A("u.kb", "КБ/с", "KB/s", "КБ/с");

        // пинг-тест
        A("ping.host", "Хост для пинга", "Ping host", "Кого пингуем");
        A("ping.go", "Старт", "Start", "Погнали");
        A("ping.stop", "Стоп", "Stop", "Стоп");
        A("ping.val", "{0} мс • мин {1} • сред {2} • макс {3}", "{0} ms • min {1} • avg {2} • max {3}", "{0} мс • мин {1} • средн {2} • макс {3}");
        A("ping.fail", "нет ответа", "no reply", "тишина");
        A("ping.tip", "Пингует хост раз в секунду. Чтобы увидеть здесь лаг, включи «Задевать и пинг (ICMP)» и «Весь трафик» (или укажи IP хоста).",
                      "Pings the host once a second. To see the lag here, turn on “Also affect ping (ICMP)” plus “All traffic” (or set the host's IP).",
                      "Пингует хост раз в секунду. Чтобы тут был лаг, включи «Лагать ещё и пинг» и «Весь трафик» (или укажи IP).");

        // настройки
        A("lang", "Язык", "Language", "Язык (выбирай базу)");
        A("lang.tip", "Язык интерфейса и подсказок.", "Language of the interface and tips.", "Язык интерфейса и подсказок. zxc — для своих.");
        A("theme", "Тема", "Theme", "Тема");
        A("theme.tip", "Цвета и фон окна. У Хакера и Киберпанка за интерфейсом падают цифры.", "Window colors and background. Hacker and Cyberpunk rain digits behind the interface.", "Цвета и фон. У Хакера и Киберпанка за окном сыплются цифры.");
        A("fun", "Режим бесполезных анимаций", "Pointless animations mode", "Режим рофл-анимаций");
        A("fun.tip", "Брызги при кликах, пружинистые кнопки и ползунки с физикой. Работает так же, только веселее.", "Click splashes, bouncy buttons and sliders with physics. Works the same, just sillier.", "Брызги при кликах, кнопки-желе и ползунки с физикой. Толку ноль, зато кайф.");
        A("bg", "Анимированный фон", "Animated background", "Живой фон");
        A("bg.tip", "Падающие цифры или сердечки за интерфейсом, зависит от темы.", "Falling digits or hearts behind the interface, depending on the theme.", "Падающие цифры или сердечки за окном, зависит от темы.");
        A("tips", "Подсказки при наведении", "Hover tips", "Подсказки (для тех, кто не шарит)");
        A("tips.tip", "Показывает описания, как эта. Выключи, если мешают.", "Shows descriptions like this one. Turn off if they get in the way.", "Показывает такие вот описания. Выключи, если бесят.");
        A("resize", "Плавная адаптация при ресайзе", "Smooth layout when resizing", "Плавное перестроение при ресайзе");
        A("resize.tip", "Карточки плавно переезжают, когда ты тянешь край окна и колонок становится больше или меньше.", "Cards glide to their new places when you drag the window edge and the column count changes.", "Карточки плавно переезжают, когда тянешь край окна и колонок становится больше или меньше.");
        A("layout", "Раскладка", "Layout", "Раскладка");
        A("lay.auto", "Авто", "Auto", "Авто");
        A("lay.port", "Портрет", "Portrait", "Портрет");
        A("lay.land", "Альбом", "Landscape", "Альбом");
        A("layout.tip", "Авто — колонки по ширине окна. Портрет — одна колонка. Альбом — несколько колонок, окно становится шире.", "Auto picks columns by window width. Portrait is a single column. Landscape uses several columns and widens the window.", "Авто — колонки по ширине. Портрет — одна колонка. Альбом — несколько колонок, окно шире.");
        A("remember", "Помнить настройки", "Remember settings", "Запоминать настройки");
        A("remember.tip", "Сохраняет всё в файл в %AppData%\\zxcLagLab. Выключишь — при запуске всё сбросится.", "Saves everything to a file in %AppData%\\zxcLagLab. Turn it off and everything resets on launch.", "Сохраняет всё в файл в %AppData%\\zxcLagLab. Выключишь — при запуске всё сбросится.");
        A("ontop", "Поверх всех окон", "Always on top", "Поверх всего");
        A("ontop.tip", "Окно программы не прячется за другими окнами.", "The program window stays above other windows.", "Окно не прячется за остальными.");
        A("overlay", "Значок «LAG» поверх игры", "“LAG” badge over the game", "Значок «LAG» поверх игры");

        // --- добавлено позже ---
        A("btn.off", "♡ zxc mode OFF ♡", "♡ zxc mode OFF ♡", "♡ zxc mode OFF ♡");
        A("btn.on", "✦ zxc mode ON ✦", "✦ zxc mode ON ✦", "✦ zxc mode ON ✦");
        A("st.on", "zxc mode ON", "zxc mode ON", "zxc mode ON, залагали");
        A("hdr.tip", "Главный выключатель zxc mode. Твой бинд делает то же самое.", "The main zxc mode switch. Your hotkey does the same thing.", "Главная кнопка zxc mode: жмёшь — и пошёл рофл. Бинд делает то же самое.");
        A("proc", "Процессы игры (через запятую, без .exe)", "Game processes (comma separated, without .exe)", "Процессы игры (через запятую, без .exe)");
        A("proc.tip", "Лагает только трафик этих процессов, остальной интернет не страдает. Можно указать несколько (игра, лаунчер). Жми ↻, чтобы выбрать из запущенных.", "Only these processes' traffic lags; the rest of your internet is untouched. You can list several (game, launcher). Click ↻ to pick from running apps.", "Лагает только трафик этих процессов, остальной интернет живёт. Можно несколько (игра, лаунчер). Жми ↻ и выбирай из запущенных.");
        A("bind.tip", "Работает везде, даже поверх игры. Клавиша перехватывается во всей системе, так что не бери ту, которой печатаешь. Подходят CapsLock, F-клавиши и боковые кнопки мыши. Правый клик — очистить. У пресетов свои бинды (вкладка «Пресеты»).", "Works everywhere, even over a game. The key is captured system-wide, so avoid one you type with. CapsLock, F-keys and mouse side buttons work well. Right-click clears it. Presets have their own hotkeys (Presets tab).", "Работает везде, даже в игре. Кнопка глушится по всей системе, так что не бери ту, которой пишешь. Капс, F-шки и боковые кнопки мыши — база. Правый клик — очистить. У пресетов свои бинды (вкладка «Пресеты»).");
        A("tab.0", "Главная", "Main", "Главная");
        A("tab.1", "Пресеты", "Presets", "Пресеты");
        A("tab.2", "Пинг", "Ping", "Пинг");
        A("tab.3", "Настройки", "Settings", "Настройки");
        A("tab.4", "Логи", "Logs", "Логи");
        A("bind.none", "Бинд не задан (нажми, чтобы задать)", "No hotkey (click to set)", "Бинда нет (тыкни, чтобы задать)");
        A("bind.global", "Главный бинд", "Main hotkey", "Главный бинд");
        A("msg.bindused", "Эта клавиша уже занята: {0}", "This key is already used by: {0}", "Эта кнопка уже занята: {0}");
        A("tree", "Включая дочерние процессы", "Include child processes", "И дочерние процессы тоже");
        A("tree.tip", "Лагать и процессы, которые запустила игра: лаунчер, античит и т.п.", "Also lag the processes the game started: launcher, anti-cheat, etc.", "Лагаем и тех, кого запустила игра: лаунчер, античит и прочих.");
        A("p.zxc", "zxc", "zxc", "zxc");
        A("pd.spike", "Один резкий скачок задержки +300 мс. Проверяет, как клиент и сервер переживают внезапный рост пинга. Для мягкой проверки ставь 100–150 мс, для жёсткой 500 мс и больше.", "A single sharp +300 ms delay. Checks how client and server survive a sudden ping jump. Use 100–150 ms for a gentle test and 500 ms or more for a harsh one.", "Резкий скачок +300 мс, как будто сосед включил торренты. Смотрим, как клиент и сервер переживают взлёт пинга. 100–150 мс для лайта, от 500 для хардкора.");
        A("pd.wifi", "Нестабильный Wi-Fi: задержка 60 мс с тряской до 80 мс, потери 3% сериями и редкое перемешивание. Ловит рывки интерполяции и проблемы с потерянными пакетами. Держи тряску 20–100 мс, потери 1–5%.", "Unstable Wi-Fi: 60 ms delay with up to 80 ms jitter, 3% bursty loss and rare reordering. Catches interpolation hitches and lost-packet handling. Keep jitter at 20–100 ms and loss at 1–5%.", "Wi-Fi у бабушки: 60 мс, тряска до 80, 3% потерь пачками и немного каши. Ловит рывки интерполяции и косяки с потерянными пакетами. Тряска 20–100 мс, потери 1–5%.");
        A("pd.freeze", "Сеть замирает на 2 секунды, потом все пакеты прилетают разом. Проверяет «догон» состояния и защиту от двойных попаданий. Для коротких провисаний ставь 200–500 мс.", "The network freezes for 2 seconds, then all packets arrive at once. Tests state catch-up and protection against double hits. Use 200–500 ms for short stalls.", "Всё встало на 2 секунды, потом пакеты прилетают разом. Проверяем догон состояния и защиту от двойных хитов. Для коротких провисаний 200–500 мс.");
        A("pd.loss", "Теряется 10% пакетов, часть сериями. Проверяет повторную отправку и устойчивость ввода. Игры обычно комфортны до 2–3%, заметно ломаются после 10%.", "10% of packets are lost, some in bursts. Tests resending and input robustness. Games usually feel fine up to 2–3% and break noticeably past 10%.", "Сгорает 10% пакетов, часть пачками. Смотрим повторную отправку и живучесть ввода. До 2–3% играть можно, после 10% страдание.");
        A("pd.chaos", "Всё сразу: задержка 150 мс, тряска, потери 8%, спайки, дубли и перемешивание. Жёсткий стресс-тест, а не оценка комфорта.", "Everything at once: 150 ms delay, jitter, 8% loss, spikes, duplicates and reordering. A harsh stress test, not a comfort check.", "Всё сразу и по максимуму: 150 мс, тряска, 8% потерь, спайки, клоны и каша. Жёсткий стресс-тест, не для комфорта.");
        A("pd.zxc", "Мемный режим: задержка 60 мс, тряска 20 мс и короткий фриз 200 мс, без потерь. Лёгкая дёрганость на почти нормальном пинге, хорошо ловит проблемы с интерполяцией и хит-регом.", "Meme mode: 60 ms delay, 20 ms jitter and a short 200 ms freeze, no loss. Light jerkiness on an almost normal ping, good for catching interpolation and hit registration problems.", "Фирменный zxc: 60 мс, тряска 20 и короткий фриз 200 мс, без потерь. Лёгкая дёрганость на почти нормальном пинге, отлично ловит косяки интерполяции и хит-рега.");
        A("pd.off", "Выключает все эффекты и возвращает ползунки к значениям по умолчанию.", "Turns every effect off and resets the sliders to their defaults.", "Вырубает все эффекты и возвращает ползунки на место.");
        A("pre.none", "Пресет не выбран", "No preset selected", "Пресет не выбран");
        A("c.pm", "Менеджер пресетов 🎀", "Preset manager 🎀", "Менеджер пресетов 🎀");
        A("pm.new.name", "Сохранить текущие настройки как новый пресет", "Save the current settings as a new preset", "Сохранить текущие настройки как новый пресет");
        A("pm.new", "Сохранить как новый", "Save as new", "Сохранить как новый");
        A("pm.new.tip", "Создаёт новый пресет из текущих галочек и ползунков.", "Creates a new preset from the current switches and sliders.", "Делает новый пресет из текущих галочек и ползунков.");
        A("pm.new.default", "Новый пресет", "New preset", "Новый пресет");
        A("pm.name", "Название", "Name", "Название");
        A("pm.name.tip", "Переименовать можно любой пресет, даже встроенный.", "Any preset can be renamed, even a built-in one.", "Переименовать можно любой пресет, даже встроенный.");
        A("pm.desc", "Описание и рекомендации", "Description and recommendations", "Описание и советы");
        A("pm.desc.tip", "Свободный текст: что проверяет пресет и какие значения лучше ставить.", "Free text: what the preset tests and which values work best.", "Свободный текст: что проверяет пресет и какие значения лучше ставить.");
        A("pm.binds", "Бинды этого пресета", "Hotkeys of this preset", "Бинды этого пресета");
        A("pm.bind1", "Бинд 1: {0}", "Hotkey 1: {0}", "Бинд 1: {0}");
        A("pm.bind2", "Бинд 2: {0}", "Hotkey 2: {0}", "Бинд 2: {0}");
        A("pm.bind.empty", "пусто", "empty", "пусто");
        A("pm.bind.tip", "Клавиша включает zxc mode сразу с этим пресетом. Повторное нажатие выключает, а нажатие бинда другого пресета переключает на лету. Правый клик очищает. На один пресет можно повесить две разные клавиши.", "The key turns zxc mode on with this preset. Pressing it again turns it off, and another preset's key switches on the fly. Right-click clears it. A preset can have two different keys.", "Кнопка включает zxc mode сразу с этим пресетом. Ещё раз — выключает, а бинд другого пресета переключает на лету. Правый клик очищает. На пресет можно две разные кнопки.");
        A("pm.apply", "Применить", "Apply", "Применить");
        A("pm.save", "Записать текущее в пресет", "Store current settings", "Записать текущее в пресет");
        A("pm.save.tip", "Перезаписывает выбранный пресет текущими галочками и ползунками.", "Overwrites the selected preset with the current switches and sliders.", "Перезаписывает выбранный пресет текущими галочками и ползунками.");
        A("pm.reset", "Сбросить к исходному", "Reset to default", "Сбросить к исходному");
        A("pm.reset.tip", "Только для встроенных: возвращает значения, название и описание.", "Built-in presets only: restores values, name and description.", "Только для встроенных: возвращает значения, название и описание.");
        A("pm.del", "Удалить", "Delete", "Удалить");
        A("pm.del2", "Точно удалить?", "Really delete?", "Точно удалить?");
        A("pm.restore", "Вернуть встроенные", "Restore built-ins", "Вернуть встроенные");
        A("pm.restore.tip", "Возвращает удалённые встроенные пресеты.", "Brings back deleted built-in presets.", "Возвращает удалённые встроенные пресеты.");
        A("pm.exp", "Обмен пресетами", "Sharing presets", "Обмен пресетами");
        A("pm.exp.tip", "Копируй пресет как текст и отправляй друзьям или сохраняй в файл. Файл .zxcpreset можно перетащить на окно программы. Бинды не передаются.", "Copy a preset as text and send it to friends, or save it to a file. A .zxcpreset file can be dropped onto the window. Hotkeys are not shared.", "Копируй пресет текстом и кидай друзьям или сохраняй в файл. Файл .zxcpreset можно перетащить на окно программы. Бинды не передаются.");
        A("pm.copy", "Копировать выбранный", "Copy selected", "Копировать выбранный");
        A("pm.copyAll", "Копировать все", "Copy all", "Копировать все");
        A("pm.file", "В файл…", "To file…", "В файл…");
        A("pm.paste", "Вставить из буфера", "Paste from clipboard", "Вставить из буфера");
        A("pm.open", "Из файла…", "From file…", "Из файла…");
        A("msg.saved", "Сохранено", "Saved", "Сохранено");
        A("msg.deleted", "Пресет удалён", "Preset deleted", "Пресет удалён");
        A("msg.imported", "Импортировано пресетов: {0}", "Presets imported: {0}", "Импортировано пресетов: {0}");
        A("msg.importfail", "Не получилось (проверь текст или файл)", "Failed (check the text or file)", "Не вышло (проверь текст или файл)");
        A("msg.copied", "Скопировано в буфер обмена", "Copied to the clipboard", "Скопировано в буфер");
        A("msg.preset", "Пресет: {0}", "Preset: {0}", "Пресет: {0}");
        A("ping.every", "Интервал", "Interval", "Интервал");
        A("ping.win", "Окно графика", "Chart window", "Окно графика");
        A("ping.i0", "0,5 с", "0.5 s", "0,5 с");
        A("ping.i1", "1 с", "1 s", "1 с");
        A("ping.i2", "2 с", "2 s", "2 с");
        A("ping.w0", "1 мин", "1 min", "1 мин");
        A("ping.w1", "2 мин", "2 min", "2 мин");
        A("ping.w2", "5 мин", "5 min", "5 мин");
        A("ping.row", "{0:0} мс • сред {1:0} • мин {2:0} • макс {3:0} • джиттер {4:0.0} • потери {5:0}%", "{0:0} ms • avg {1:0} • min {2:0} • max {3:0} • jitter {4:0.0} • loss {5:0}%", "{0:0} мс • средн {1:0} • мин {2:0} • макс {3:0} • тряска {4:0.0} • потери {5:0}%");
        A("ping.gw", "Шлюз (роутер)", "Gateway (router)", "Шлюз (роутер)");
        A("ping.srv.tip", "Включай несколько серверов сразу: графики рисуются вместе.", "Turn on several servers at once: their lines are drawn together.", "Включай сразу несколько серверов: линии рисуются вместе.");
        A("ping.del.tip", "Правый клик — удалить этот сервер.", "Right-click to delete this server.", "Правый клик — удалить сервер.");
        A("ping.chart.tip", "Полосы на фоне — моменты, когда zxc mode был включён. Красные чёрточки внизу — потерянные ответы. Наведи мышь, чтобы увидеть значения.", "Background bands mark when zxc mode was on. Red ticks at the bottom are lost replies. Hover the chart to see values.", "Полосы на фоне — когда zxc mode был включён. Красные чёрточки внизу — потерянные ответы. Наведи мышь, чтобы увидеть значения.");
        A("ping.add", "Добавить свой сервер (название и адрес)", "Add your own server (name and address)", "Добавить свой сервер (название и адрес)");
        A("ping.addbtn", "Добавить", "Add", "Добавить");
        A("ping.addhint", "Адрес — IP или домен. Свои серверы удаляются правым кликом.", "The address is an IP or a domain name. Your own servers are deleted with a right-click.", "Адрес — IP или домен. Свои серверы удаляются правым кликом.");
        A("c.look", "Оформление 🎨", "Look 🎨", "Оформление 🎨");
        A("c.input", "Ввод 🖱", "Input 🖱", "Ввод 🖱");
        A("c.sound", "Звук 🔊", "Sound 🔊", "Звук 🔊");
        A("c.window", "Окно 🪟", "Window 🪟", "Окно 🪟");
        A("c.data", "Данные 💾", "Data 💾", "Данные 💾");
        A("c.log", "Логи 🧾", "Logs 🧾", "Логи 🧾");
        A("wheel", "Колесо мыши на ползунках", "Mouse wheel on sliders", "Колесо мыши на ползунках");
        A("wheel.0", "Выкл", "Off", "Выкл");
        A("wheel.1", "Вкл", "On", "Вкл");
        A("wheel.2", "Ctrl + колесо", "Ctrl + wheel", "Ctrl + колесо");
        A("wheel.tip", "Выкл — колесо листает страницу. Вкл — колесо над ползунком меняет значение (Shift — по 1). Ctrl + колесо — только с зажатым Ctrl, страница при этом не мешает.", "Off: the wheel scrolls the page. On: the wheel over a slider changes its value (Shift = step of 1). Ctrl + wheel: only while Ctrl is held, so the page never fights you.", "Выкл — колесо листает страницу. Вкл — колесо над ползунком крутит значение (Shift — по 1). Ctrl + колесо — только с зажатым Ctrl, страница не мешает.");
        A("wheel.hint", "Когда колесо включено, рядом со значением горит ↕, а ручка при наведении становится толще. Кликни по значению, чтобы ввести число вручную.", "When the wheel is enabled, ↕ shows next to the value and the handle gets thicker on hover. Click a value to type a number by hand.", "Когда колесо включено, рядом со значением горит ↕, а ручка при наведении толстеет. Кликни по значению, чтобы вписать число руками.");
        A("val.tip", "Кликни, чтобы ввести значение вручную (Enter — применить, Esc — отмена).", "Click to type a value by hand (Enter applies, Esc cancels).", "Кликни и впиши число руками (Enter — применить, Esc — отмена).");
        A("sndVol", "громкость", "volume", "громкость");
        A("snd.dev", "Куда играть звук", "Where to play the sound", "Куда играть звук");
        A("snd.default", "Устройство по умолчанию", "Default device", "Устройство по умолчанию");
        A("snd.dev.tip", "Сигнал играет только на выбранном устройстве. OBS обычно слышит устройство по умолчанию, поэтому выбери наушники, и в записи сигнала не будет.", "The cue plays only on the chosen device. OBS usually captures the default device, so pick your headphones and the cue stays out of the recording.", "Сигнал играет только на выбранном устройстве. OBS обычно слушает устройство по умолчанию, так что выбери наушники, и в записи сигнала не будет.");
        A("snd.test", "Проверить звук", "Test sound", "Проверить звук");
        A("snd.obs", "OBS слышит «звук рабочего стола» = устройство по умолчанию. Хочешь, чтобы слышал, оставь «по умолчанию». Не хочешь, выбери наушники.", "OBS hears “desktop audio” = the default device. Keep “default” if you want OBS to hear the cue, or pick headphones if you don't.", "OBS слышит «звук рабочего стола» = устройство по умолчанию. Чтобы слышал, оставь «по умолчанию». Не хочешь, выбери наушники.");
        A("data.open", "Открыть папку данных", "Open data folder", "Открыть папку данных");
        A("data.reset", "Сбросить всё", "Reset everything", "Сбросить всё");
        A("data.reset2", "Точно сбросить?", "Really reset?", "Точно сбросить?");
        A("data.tip", "Настройки, пресеты и логи лежат в %AppData%\\zxcLagLab.", "Settings, presets and logs live in %AppData%\\zxcLagLab.", "Настройки, пресеты и логи лежат в %AppData%\\zxcLagLab.");
        A("log.on", "Вести логи", "Keep logs", "Вести логи");
        A("log.on.tip", "Выключено — ничего не записывается и программу это не нагружает.", "Off means nothing is recorded and the program is not slowed down.", "Выключено — ничего не пишется и программу не грузит.");
        A("log.file", "Писать в файл", "Write to a file", "Писать в файл");
        A("log.file.tip", "Дублирует журнал в файл в папке логов (до 2 МБ на файл).", "Also writes the log to a file in the logs folder (up to 2 MB per file).", "Дублирует журнал в файл в папке логов (до 2 МБ на файл).");
        A("log.level", "Подробность", "Detail", "Подробность");
        A("log.level.tip", "Основное — старт, стоп, ошибки. Отладка — ещё фильтры и порты. Подробно — всё, что есть.", "Basic: start, stop, errors. Debug: also filters and ports. Verbose: everything.", "Основное — старт, стоп, ошибки. Отладка — ещё фильтры и порты. Подробно — всё подряд.");
        A("lvl.0", "Основное", "Basic", "Основное");
        A("lvl.1", "Отладка", "Debug", "Отладка");
        A("lvl.2", "Подробно", "Verbose", "Подробно");
        A("log.copy", "Копировать", "Copy", "Копировать");
        A("log.clear", "Очистить", "Clear", "Очистить");
        A("log.open", "Папка логов", "Logs folder", "Папка логов");
        A("log.empty", "Логи выключены. Включи тумблер выше, чтобы видеть, что происходит.", "Logging is off. Turn the switch above on to see what is going on.", "Логи выключены. Врубай тумблер выше, чтобы видеть, что творится.");
        A("log.box.tip", "Последние 400 строк. Включи «Писать в файл», чтобы сохранить всё.", "The last 400 lines. Turn on “Write to a file” to keep everything.", "Последние 400 строк. Включи «Писать в файл», чтобы сохранить всё.");
        A("msg.bindfail", "Не удалось занять: {0} (клавишу уже держит другая программа)", "Could not take: {0} (another program already holds the key)", "Не вышло занять: {0} (кнопку уже держит другая программа)");
        A("bind.std", "Лёгкая сборка: системного хука в программе нет. Мышь, CapsLock/NumLock/ScrollLock и «пока держишь» недоступны.", "Light build: the program has no system hook. Mouse buttons, CapsLock/NumLock/ScrollLock and “while held” are unavailable.", "Лёгкая сборка: хука в программе нет. Мышь, CapsLock/NumLock/ScrollLock и «пока держишь» недоступны.");
        A("msg.noadv", "В лёгкой сборке нет мыши и CapsLock/NumLock/ScrollLock. Если клавиша переключилась, нажми её ещё раз.", "The light build has no mouse buttons or CapsLock/NumLock/ScrollLock. If the key toggled, press it once more.", "В лёгкой сборке нет мыши и CapsLock/NumLock/ScrollLock. Если кнопка переключилась, нажми её ещё раз.");
        A("bind.clear", "Очистить бинд", "Clear hotkey", "Очистить бинд");
        A("msg.capcancel", "Запись бинда отменена", "Hotkey recording cancelled", "Запись бинда отменена");
        A("hook.force", "Системный хук для всех биндов", "System hook for all hotkeys", "Системный хук для всех биндов");
        A("hook.force.tip", "Обычно хук включается сам, когда он нужен (мышь, CapsLock, «пока держишь»). Включи, чтобы все бинды шли через него, например в играх, которые перехватывают клавиши. Некоторые антивирусы к хукам относятся настороженно.", "The hook turns on by itself when needed (mouse, CapsLock, “while held”). Enable it to route all hotkeys through it, for example in games that grab keys. Some antivirus programs are wary of hooks.", "Хук включается сам, когда нужен (мышь, CapsLock, «пока держишь»). Включи, чтобы все бинды шли через него, например в играх, которые перехватывают кнопки. Некоторые антивирусы к хукам относятся настороженно.");
        A("hook.state", "Сейчас: {0}", "Now: {0}", "Сейчас: {0}");
        A("hook.on", "системный хук", "system hook", "системный хук");
        A("hook.off", "обычные горячие клавиши", "plain hotkeys", "обычные горячие клавиши");
        A("overlay.pos", "Угол значка", "Badge corner", "Угол значка");
        A("overlay.pos.tip", "Где на экране показывать значок.", "Where on the screen the badge is shown.", "Где на экране показывать значок.");
        A("overlay.tip", "Маленький значок zxc в углу экрана: серый, пока выключено, розовый, когда включён zxc mode. Виден над играми в оконном режиме и без рамки.", "A small zxc badge in a screen corner: grey while off, pink while zxc mode is on. Shows over windowed and borderless games.", "Маленький значок zxc в углу экрана: серый, пока выключено, розовый, когда включён zxc mode. Виден в оконном режиме и без рамки.");
        A("ping.smooth", "Плавный график", "Smooth chart", "Плавный график (как на бирже)");
        A("ping.smooth.tip", "График едет плавно, а не прыгает при каждом ответе.", "The chart glides continuously instead of jumping on every reply.", "График плывёт плавно, а не дёргается при каждом ответе.");
        A("st.off", "zxc mode OFF", "zxc mode OFF", "zxc mode OFF, отпустило");
        A("c.fun", "Фан-режим 🎉", "Fun mode 🎉", "Фан-режим 🎉");
        A("fun.click", "Брызги и пружинистые нажатия", "Splashes and bouncy clicks", "Брызги и пружинки при кликах");
        A("fun.click.tip", "Круги, искры и пружинка на каждом клике, как в мессенджерах.", "Rings, sparks and a spring on every click, like in messengers.", "Круги, искры и пружинка на каждом клике, как в мессенджерах.");
        A("fun.hover", "Кнопки-желе при наведении", "Jelly buttons on hover", "Кнопки-желе при наведении");
        A("fun.hover.tip", "Кнопки пружинисто подрастают, когда на них наводишь мышь.", "Buttons grow with a spring when the mouse is over them.", "Кнопки пружинисто подрастают, когда наводишь мышь.");
        A("fun.slider", "Ползунки на пружинах", "Sliders on springs", "Ползунки на пружинах");
        A("fun.slider.tip", "Ручка перелетает и растягивается, но значение остаётся точным.", "The handle overshoots and stretches, but the value stays exact.", "Ручка перелетает и растягивается, а значение остаётся точным.");
        A("fun.tabs", "Появление карточек при смене вкладки", "Cards pop in when switching tabs", "Карточки выезжают при смене вкладки");
        A("fun.tabs.tip", "Карточки выезжают по очереди.", "Cards slide in one after another.", "Карточки выезжают по очереди.");
        A("fun.shake", "Встряхивать окно при запуске эффектов", "Shake window when effects start", "Тряхнуть окно при включении zxc mode");
        A("fun.shake.tip", "Окно коротко трясётся в момент включения.", "The window shakes briefly the moment it turns on.", "Окно коротко трясётся в момент включения.");
        A("fun.confetti", "Конфетти (включение и смена пресета)", "Confetti (turning on, changing preset)", "Конфетти (включение и смена пресета)");
        A("fun.confetti.tip", "Сверху сыплется конфетти.", "Confetti falls from the top.", "Сверху сыплется конфетти.");
        A("fun.trail", "Искры за курсором", "Sparks behind the cursor", "Искры за курсором");
        A("fun.trail.tip", "За мышью тянется шлейф из символов темы.", "A trail of theme symbols follows the mouse.", "За мышью тянется шлейф из символов темы.");
        A("fun.wobble", "Качающийся заголовок", "Wobbling title", "Качающийся заголовок");
        A("fun.wobble.tip", "Заголовок покачивается без остановки.", "The title keeps wobbling.", "Заголовок покачивается без остановки.");
        A("fun.glow", "Пульсирующее свечение кнопки", "Pulsing button glow", "Пульсирующее свечение кнопки");
        A("fun.glow.tip", "Пульсирует только неон (opacity), сама кнопка не увеличивается. После режима «Абсурд» больше не залипает.", "Only the neon glow pulses (opacity); the button itself does not scale. No longer sticks after Absurd mode.", "Пульсирует только неон, кнопка не растёт. После «Абсурда» не залипает.");
        A("fun.all", "Все эффекты вкл/выкл", "All effects on/off", "Все эффекты вкл/выкл");
        A("fun.all.tip", "Одним тумблером включает или выключает все fun-эффекты ниже.", "One switch turns every fun effect below on or off.", "Одним тумблером врубает или вырубает все fun-эффекты ниже.");
        A("fun.absurd", "АБСУРД: радуга и всё сразу", "ABSURD: rainbow and everything", "АБСУРД: радуга и всё сразу");
        A("fun.absurd.tip", "Отдельный режим: включает все эффекты поверх текущих настроек + радуга и звёзды. Тумблеры ниже не меняет.", "Separate mode: enables every effect on top of current settings + rainbow and stars. Does not change the toggles below.", "Отдельный режим: всё поверх текущих + радуга и звёзды. Тумблеры ниже не трогает.");

        // плавные графики / прокрутка / live
        A("smooth.charts", "Плавные графики везде", "Smooth charts everywhere", "Плавные графики везде");
        A("smooth.charts.tip", "График пинга и live-latency рисуются без рывков. Выключи, если хочешь классический ступенчатый вид.", "Ping and live-latency charts draw without jumps. Turn off for the classic stepped look.", "График пинга и live-latency без рывков. Выключи — будет ступенчатый.");
        A("smooth.scroll", "Плавная прокрутка", "Smooth scrolling", "Плавная прокрутка");
        A("smooth.scroll.tip", "Пиксельная прокрутка вместо построчной — ощущается дороже и стабильнее.", "Pixel scrolling instead of line-by-line — feels smoother and more premium.", "Пиксельная прокрутка — ощущается дороже и стабильнее.");
        A("live.graph", "Live-график на вкладке эффектов", "Live graph on effects tab", "Live-график на вкладке эффектов");
        A("live.graph.tip", "Показывает текущую задержку и нагрузку очереди прямо над слайдерами эффектов.", "Shows current delay and queue load right above the effect sliders.", "Текущая задержка и очередь прямо над слайдерами эффектов.");
        A("live.title", "Время удержания пакетов (мс)", "Packet residence time (ms)", "Удержание пакетов (мс)");
        A("live.tip", "График обновляется, пока zxc mode включён. Высота — задержка и размер очереди.", "Updates while zxc mode is on. Height = delay + queue size.", "Обновляется, пока zxc mode включён. Высота — задержка + очередь.");

        A("frames", "Рамки карточек", "Card frames", "Рамки карточек");
        A("frames.tip", "Лёгкая цветная обводка вокруг карточек. ", "Light colored border around cards. ", "Лёгкая обводка карточек. ");
        A("glass.enabled", "Прозрачный фон окна", "Transparent window background", "Прозрачный фон окна");
        A("home.layout", "Главная страница", "Home page", "Главная страница");
        A("home.layout.hint", "Что показывать на главной и в каком порядке. Можно добавить любую карточку из программы.", "What to show on the home tab and in which order. You can add any card from the app.", "Что на главной и в каком порядке. Можно добавить любую карточку.");
        A("kill.feed", "Лента событий", "Event feed", "Kill feed");
        A("kill.feed.tip", "В углу всплывают реальные события: dropped ×N, delay, spike.", "Corner popups with real events: dropped ×N, delay, spike.", "В углу: dropped ×N, delay, spike.");
        A("eq.bars", "Эквалайзер пакетов", "Packet equalizer", "Эквалайзер пакетов");
        A("eq.bars.tip", "Неоновые столбики в шапке по активности пакетов.", "Neon bars in the header follow packet activity.", "Неоновые столбики в шапке по пакетам.");
        A("pm.link", "Копировать ссылку", "Copy link", "Копировать ссылку");
        A("c.script", "Сценарий и запись 🎬", "Script & record 🎬", "Сценарий и запись 🎬");
        A("script.help", "Шаги: секунды + режим. Play — проиграть (чисто → спайк → лосс → чисто).", "Steps: seconds + mode. Play runs clean → spike → loss → clean.", "Шаги: секунды + режим. Play — погнали.");
        A("script.clean", "Чисто", "Clean", "Чисто");
        A("script.spike", "Спайк", "Spike", "Спайк");
        A("script.loss", "Лосс", "Loss", "Лосс");
        A("script.cur", "Как сейчас", "Current", "Как сейчас");
        A("script.play", "▶ Play", "▶ Play", "▶ Play");
        A("script.stop", "■ Stop", "■ Stop", "■ Stop");
        A("script.stopped", "Сценарий остановлен", "Script stopped", "Сценарий стоп");
        A("script.done", "Сценарий завершён", "Script finished", "Сценарий готов");
        A("script.pos", "{0:0.0}s / {1:0.0}s", "{0:0.0}s / {1:0.0}s", "{0:0.0}с / {1:0.0}с");
        A("rec.title", "Record & Replay", "Record & Replay", "Record & Replay");
        A("rec.help", "Запиши, как крутил эффекты — потом воспроизведи.", "Record effect tweaks, then replay.", "Запиши крутилки — потом replay.");
        A("rec.start", "● Rec", "● Rec", "● Rec");
        A("rec.stop", "■ Stop", "■ Stop", "■ Stop");
        A("rec.play", "▶ Replay", "▶ Replay", "▶ Replay");
        A("rec.started", "Запись пошла", "Recording started", "Запись пошла");
        A("rec.stopped", "Запись: {0} кадров", "Recorded {0} frames", "Запись: {0} кадров");
        A("rec.empty", "Нечего воспроизводить — сначала Rec", "Nothing to play — hit Rec first", "Сначала Rec");
        A("rec.done", "Replay готов", "Replay done", "Replay готов");
    }
}
