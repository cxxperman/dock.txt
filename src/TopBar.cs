// dock.txt. TopBar.cs — верхняя полоса, как строка меню на Mac, но по логике Windows. Высота 26 точек, по верху
// главного монитора, тёмное стекло (те же подложки, что у дока, Glass.cs). Занимает своё место у Windows (AppBar сверху):
// развёрнутые окна начинаются под ней. Посередине — вырез под остров kapsula.txt: там полосы нет совсем, щелчки
// проходят к острову. Ширину острова kapsula.txt сообщает через хаб (kapsula.island = { width, expanded }); без неё — 200.
// Слева: значок core.txt (меню системы), жирное название программы впереди (её меню — общие пункты и раздел, который
// прислало наше приложение в <app>.menu), «Окно». Справа налево: дата и время, батарея (если есть), звук, сеть.
// Пока полоса включена, часы, громкость и батарея в доке не показываются. По умолчанию выключена (настройка topBar).
// В снимках, --demo и --headless полосы нет вовсе: ни окна, ни места у Windows, ни системных действий;
// снимок рисует TopBarView.Shot (ключ --topbar). Правила — TopBarRules, их проверяет --selftest.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DevTxt.DockApp
{
    // Строка меню полосы: подпись, что делает (Act), доступна ли; Line — черта, Caption — подпись раздела;
    // Confirm — опасное действие: выполняется со второго нажатия, после первого строка спрашивает Confirm
    class BarRow
    {
        public string Label, Act, Confirm;
        public bool Enabled, Line, Caption, Check;
    }

    // Раздел меню программы впереди, который прислало наше приложение (<app>.menu, hub/PROTOCOL.md):
    // для каких процессов он и его пункты (ключ → menu.run)
    class MenuSection
    {
        public string App, Title;
        public readonly List<string> Processes = new List<string>();
        public readonly List<BarRow> Items = new List<BarRow>();
    }

    // Что знает меню программы впереди
    class BarApp
    {
        public string Name = "";
        public bool CanNew, CanReveal, Pinned, CanPin, HasWindows, CanKill;
    }

    // Что показывает полоса (кроме программы впереди — её полоса узнаёт сама)
    class TopBarState
    {
        public string App = "";
        public bool HasVolume, Muted, NetUp, Wireless;
        public double Volume;
        public BatteryInfo Battery = BatteryInfo.From(0, 255, 255);
        public double Island = TopBarRules.IslandDefault;
        public DateTime Now;

        public string Signature
        {
            get
            {
                return App + "|" + HasVolume + VolumeMath.Bars(Volume, Muted) + VolumeMath.Percent(Volume) + Muted + "|" + NetUp + Wireless + "|" + Battery.Signature
                    + "|" + Island.ToString(CultureInfo.InvariantCulture) + "|" + Now.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);
            }
        }
    }

    // ───────── Правила (без окон и Windows; целиком проверяются --selftest) ─────────
    static class TopBarRules
    {
        public const double HeightDip = 26, IslandDefault = 200, IslandMin = 60, IslandShare = 0.6;
        public const int MaxHubItems = 8, MaxLabel = 48, ConfirmSeconds = 4;
        public const string IslandTopic = "kapsula.island", MenuRun = "menu.run", SmenaSwitch = "switcher.show";
        // Чьи <app>.menu слушает полоса: шаблона «*.menu» у хаба нет, поэтому — все наши приложения по имени
        public static readonly string[] MenuApps = { "core", "kapsula", "aura", "maska", "arkada", "smena", "metla" };
        // Эти виджеты переезжают из дока в полосу: пока она включена, в доке их нет
        public static readonly string[] MovedWidgets = { "widgetClock", "widgetVolume", "widgetBattery" };

        // Пиксельный значок core.txt — из kit.txt, icons/sprites.json («core»): «#» оранжевый, «E» глаз
        public static readonly string[] CoreSprite =
        {
            ".....#....", "....##....", ".########.", "##########", ".########.", "..######..",
            "...##E#...", "...##E#...", "..######..", ".########.", "##########", ".########."
        };

        public static string[] Topics()
        {
            var list = new List<string> { IslandTopic };
            foreach (string a in MenuApps) list.Add(a + ".menu");
            return list.ToArray();
        }

        // Полоса на экране: настоящий док (не снимок, не --demo, не --headless) и она включена в настройках
        public static bool Wanted(bool live, bool setting) { return live && setting; }

        // Показывать ли виджет в доке: пока полоса есть, часы, громкость и батарея — в ней
        public static bool DockShows(string key, bool topBar) { return !topBar || Array.IndexOf(MovedWidgets, key) < 0; }

        // Высота в точках экрана: 26 точек WPF на масштаб, с округлением вверх
        public static int Height(double scale) { return AppBarRules.Height(HeightDip, scale); }

        // Что предложить Windows (ABM_QUERYPOS): полоса этой высоты у верхнего края монитора, во всю его ширину
        public static PxRect Propose(PxRect monitor, int height)
        {
            height = Math.Max(0, Math.Min(height, monitor.Height));
            return new PxRect(monitor.L, monitor.T, monitor.R, monitor.T + height);
        }

        // Что Windows ответила → что занять (ABM_SETPOS): она могла опустить верх под другую полосу на том же краю
        // или сузить её у боковых. Высота наша, отсчитывается от верха, который она дала; за монитор не выходим.
        public static PxRect Settle(PxRect answer, PxRect monitor, int height)
        {
            int top = Math.Max(answer.T, monitor.T);
            if (top + height > monitor.B) top = Math.Max(monitor.T, monitor.B - height);
            int left = Math.Max(monitor.L, answer.L), right = Math.Min(monitor.R, answer.R);
            if (right <= left) { left = monitor.L; right = monitor.R; }
            return new PxRect(left, top, right, top + height);
        }

        // kapsula.island: { width, expanded }. Ширина острова в точках WPF; нет состояния или не тот вид — prev.
        // Раскрытый остров (expanded) временно шире и выступает вниз — вырез под него не меняется, остаётся прежний.
        public static double Island(object data, double prev)
        {
            var d = J.Dict(data);
            double w;
            if (d == null || !J.Num(d, "width", out w) || w < 1) return prev;
            object e;
            if (d.TryGetValue("expanded", out e) && e is bool && (bool)e) return prev;
            return w;
        }

        // Ширина выреза на полосе шириной bar: не уже 60 и не шире 60 % полосы
        public static double Notch(double island, double bar)
        {
            double max = Math.Max(IslandMin, bar * IslandShare);
            if (double.IsNaN(island) || island <= 0) island = IslandDefault;
            return Math.Max(IslandMin, Math.Min(max, island));
        }

        static readonly string[] Days = { "Вс", "Пн", "Вт", "Ср", "Чт", "Пт", "Сб" };
        static readonly string[] Months = { "янв.", "февр.", "мар.", "апр.", "мая", "июн.", "июл.", "авг.", "сент.", "окт.", "нояб.", "дек." };

        // «Ср 25 нояб. 14:05» — как на Mac
        public static string Clock(DateTime t)
        {
            return Days[(int)t.DayOfWeek] + " " + t.Day + " " + Months[t.Month - 1] + " " + t.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        // Подпись под часами: «среда, 25 ноября 2026»
        public static string ClockTip(DateTime t) { return t.ToString("dddd, d MMMM yyyy", new CultureInfo("ru-RU")); }

        static string Cut(string s, int max)
        {
            s = (s ?? "").Trim();
            return s.Length <= max ? s : s.Substring(0, max - 1) + "…";
        }

        // <app>.menu: { processes: [...], items: [{ key, label, check?, enabled?, danger? }] }; { key: "-" } — черта.
        // null — разбирать нечего (состояния нет, нет процессов или пунктов). Пунктов не больше восьми, черты лишними не бывают.
        public static MenuSection Section(object data, string app)
        {
            var d = J.Dict(data);
            if (d == null || string.IsNullOrEmpty(app)) return null;
            var s = new MenuSection { App = app, Title = app + ".txt" };
            object procs, items;
            var plist = d.TryGetValue("processes", out procs) ? procs as System.Collections.IEnumerable : null;
            if (plist != null && !(procs is string))
                foreach (object p in plist)
                {
                    string name = p as string;
                    if (string.IsNullOrEmpty(name) || name.Trim().Length == 0) continue;
                    name = name.Trim();
                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
                    s.Processes.Add(name);
                }
            var ilist = d.TryGetValue("items", out items) ? items as System.Collections.IEnumerable : null;
            int count = 0;
            if (ilist != null && !(items is string))
                foreach (object o in ilist)
                {
                    var i = J.Dict(o);
                    if (i == null) continue;
                    string key = J.Str(i, "key"), label = J.Str(i, "label");
                    if (key == "-")
                    {
                        if (s.Items.Count > 0 && !s.Items[s.Items.Count - 1].Line) s.Items.Add(new BarRow { Line = true });
                        continue;
                    }
                    if (key.Length == 0 || label.Length == 0) continue;
                    if (count == MaxHubItems) break;
                    object c, e, g;
                    i.TryGetValue("check", out c); i.TryGetValue("enabled", out e); i.TryGetValue("danger", out g);
                    label = Cut(label, MaxLabel);
                    s.Items.Add(new BarRow
                    {
                        Label = label, Act = "menu:" + app + ":" + key, Check = c is bool && (bool)c, Enabled = !(e is bool) || (bool)e,
                        Confirm = g is bool && (bool)g ? Cut("Точно? " + label, MaxLabel + 7) : null
                    });
                    count++;
                }
            while (s.Items.Count > 0 && s.Items[s.Items.Count - 1].Line) s.Items.RemoveAt(s.Items.Count - 1);
            if (s.Processes.Count == 0 || count == 0) return null;
            return s;
        }

        // Раздел для процесса впереди (имя без .exe); null — ничей. Если на процесс претендуют двое — по имени приложения.
        public static MenuSection For(IEnumerable<MenuSection> sections, string process)
        {
            if (sections == null || string.IsNullOrEmpty(process)) return null;
            MenuSection found = null;
            foreach (MenuSection s in sections)
            {
                if (s == null || !s.Processes.Exists(delegate(string p) { return string.Equals(p, process, StringComparison.OrdinalIgnoreCase); })) continue;
                if (found == null || string.CompareOrdinal(s.App, found.App) < 0) found = s;
            }
            return found;
        }

        // «menu:maska:theme» → приложение и ключ; false — не пункт из хаба
        public static bool HubAct(string act, out string app, out string key)
        {
            app = key = null;
            if (act == null || !act.StartsWith("menu:")) return false;
            int colon = act.IndexOf(':', 5);
            if (colon <= 5 || colon == act.Length - 1) return false;
            app = act.Substring(5, colon - 5);
            key = act.Substring(colon + 1);
            return true;
        }

        static BarRow Row(string label, string act, bool enabled) { return new BarRow { Label = label, Act = act, Enabled = enabled }; }
        static BarRow Line() { return new BarRow { Line = true }; }

        // Меню значка core.txt. core — core.txt откроется (на связи с командой show или установлен), metla — metla.txt
        // на связи и понимает show. Перезагрузка и выключение — со второго нажатия, как в меню приложений дока.
        public static List<BarRow> CoreRows(bool core, bool metla)
        {
            return new List<BarRow>
            {
                Row("Приложения dev.txt…", "apps", core),
                Row("Уборка компьютера…", "metla", metla),
                Line(),
                Row("Параметры Windows", "settings", true),
                Row("Диспетчер задач", "taskmgr", true),
                Line(),
                Row("Заблокировать", "session:lock", true),
                Row("Сон", "session:sleep", true),
                new BarRow { Label = "Перезагрузка", Act = "session:restart", Enabled = true, Confirm = SessionRules.Confirm("restart") },
                new BarRow { Label = "Выключение", Act = "session:shutdown", Enabled = true, Confirm = SessionRules.Confirm("shutdown") }
            };
        }

        // Меню программы впереди: общие пункты, между ними — раздел нашего приложения (если он есть)
        public static List<BarRow> AppRows(BarApp app, MenuSection section)
        {
            var rows = new List<BarRow>
            {
                Row("Новое окно", "new", app.CanNew),
                Row("Показать в папке", "reveal", app.CanReveal),
                app.Pinned ? Row("Открепить", "unpin", true) : Row("Закрепить в доке", "pin", app.CanPin)
            };
            if (section != null && section.Items.Count > 0)
            {
                rows.Add(Line());
                rows.Add(new BarRow { Caption = true, Label = section.Title });
                rows.AddRange(section.Items);
            }
            rows.Add(Line());
            rows.Add(Row("Скрыть", "hide", app.HasWindows));
            rows.Add(Row("Закрыть все окна", "close", app.HasWindows));
            rows.Add(new BarRow { Label = "Завершить принудительно", Act = "kill", Enabled = app.CanKill, Confirm = "Точно завершить?" });
            return rows;
        }

        // Меню «Окно» для окна впереди. «На другой монитор» — только если их больше одного; «Все окна» есть всегда.
        public static List<BarRow> WindowRows(bool window, bool maximized, bool topmost, int monitors)
        {
            var rows = new List<BarRow>
            {
                Row("Свернуть", "min", window),
                maximized ? Row("Восстановить", "restore", window) : Row("Развернуть", "max", window),
                Row("Левая половина экрана", "left", window),
                Row("Правая половина экрана", "right", window),
                new BarRow { Label = "Поверх всех окон", Act = "topmost", Enabled = window, Check = window && topmost }
            };
            if (monitors > 1) rows.Add(Row("На другой монитор", "monitor", window));
            rows.Add(Line());
            rows.Add(Row("Все окна", "all", true));
            return rows;
        }

        // Половина рабочей области монитора
        public static PxRect Half(PxRect work, bool left)
        {
            int mid = work.L + work.Width / 2;
            return left ? new PxRect(work.L, work.T, mid, work.B) : new PxRect(mid, work.T, work.R, work.B);
        }

        // То же окно на другом мониторе: тот же отступ от угла рабочей области, не больше её самой
        public static PxRect Moved(PxRect window, PxRect from, PxRect to)
        {
            int w = Math.Min(window.Width, to.Width), h = Math.Min(window.Height, to.Height);
            int x = to.L + Math.Max(0, window.L - from.L), y = to.T + Math.Max(0, window.T - from.T);
            if (x + w > to.R) x = to.R - w;
            if (y + h > to.B) y = to.B - h;
            return new PxRect(x, y, x + w, y + h);
        }

        public static int Next(int count, int current) { return count <= 0 ? -1 : (Math.Max(0, current) + 1) % count; }

        // Сколько делений батареи из cells закрашено: хоть одно, пока заряд не ноль
        public static int Cells(int percent, int cells)
        {
            percent = Math.Max(0, Math.Min(100, percent));
            if (percent == 0) return 0;
            return Math.Max(1, (int)Math.Round(cells * percent / 100.0, MidpointRounding.AwayFromZero));
        }

        // Размер пикселя значков, в точках WPF: целое число точек экрана, чтобы пиксели были ровными
        public static double Pixel(double scale)
        {
            if (double.IsNaN(scale) || scale <= 0) scale = 1;
            return Math.Max(1, Math.Round(scale * 1.4, MidpointRounding.AwayFromZero)) / scale;
        }

        public static string NetTip(bool up, bool wireless) { return !up ? "Нет подключения к сети" : wireless ? "Wi-Fi: подключено" : "Сеть: подключено"; }
    }

    // ───────── Пиксельные значки полосы ─────────
    // Белые — системные (сеть, звук, батарея), оранжевый зверёк — наше приложение (core.txt). Пиксели крупные, без фона.
    // Цифры в рисунке звука — дуги: светлые, если громкость до них доходит, иначе приглушённые.
    static class BarGlyphs
    {
        static readonly Brush eye = Ui.Solid(Color.FromRgb(0x1A, 0x1A, 0x1E)), brand = Ui.Solid(Tokens.Palette.Brand),
            red = Ui.Solid(Tokens.Palette.Red), green = Ui.Solid(Tokens.Palette.Green);

        static readonly string[] Speaker =
        {
            "...#.......", "..##.....3.", "####...2.3.", "####.1.2.3.", "####.1.2.3.", "####.1.2.3.", "####...2.3.", "..##.....3.", "...#......."
        };
        static readonly string[] SpeakerMuted =
        {
            "...#.......", "..##.......", "####.#...#.", "####..#.#..", "####...#...", "####..#.#..", "####.#...#.", "..##.......", "...#......."
        };
        static readonly string[] Wifi =
        {
            "..#######..", ".#.......#.", "#..#####..#", "..#.....#..", "....###....", "...#...#...", "...........", ".....#....."
        };
        static readonly string[] Wired =
        {
            "..#####..", "..#...#..", "..#####..", "....#....", ".#######.", ".#.....#.", "###...###", "#.#...#.#", "###...###"
        };
        // Батарея: «0» — деления заряда слева направо (их 9)
        static readonly string[] Cell =
        {
            "############.", "#..........#.", "#.000000000.##", "#.000000000.##", "#.000000000.##", "#.000000000.##", "#..........#.", "############."
        };

        public static FrameworkElement Pixels(string[] rows, double px, Func<char, Brush> paint)
        {
            var parts = new Dictionary<Brush, StringBuilder>();
            int width = 0;
            for (int y = 0; y < rows.Length; y++)
            {
                width = Math.Max(width, rows[y].Length);
                for (int x = 0; x < rows[y].Length; )
                {
                    char c = rows[y][x];
                    int end = x;
                    while (end < rows[y].Length && rows[y][end] == c) end++;
                    Brush b = c == '.' ? null : paint(c);
                    if (b != null)
                    {
                        StringBuilder sb;
                        if (!parts.TryGetValue(b, out sb)) { sb = new StringBuilder("F1"); parts[b] = sb; }
                        sb.Append(string.Format(CultureInfo.InvariantCulture, " M{0},{1}h{2}v{3}h{4}z", x * px, y * px, (end - x) * px, px, -(end - x) * px));
                    }
                    x = end;
                }
            }
            var canvas = new Canvas { Width = width * px, Height = rows.Length * px, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, SnapsToDevicePixels = true };
            foreach (var kv in parts) canvas.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse(kv.Value.ToString()), Fill = kv.Key });
            RenderOptions.SetEdgeMode(canvas, EdgeMode.Aliased);   // пиксели — квадратами, без размытых краёв
            return canvas;
        }

        public static FrameworkElement Core(double px) { return Pixels(TopBarRules.CoreSprite, px, delegate(char c) { return c == 'E' ? eye : brand; }); }

        public static FrameworkElement Volume(int bars, bool muted, double px)
        {
            if (muted) return Pixels(SpeakerMuted, px, delegate(char c) { return Ui.Label2; });
            return Pixels(Speaker, px, delegate(char c) { return char.IsDigit(c) ? (c - '0' <= bars ? Ui.Label : Ui.Label3) : Ui.Label; });
        }

        public static FrameworkElement Net(bool up, bool wireless, double px)
        {
            return Pixels(wireless || !up ? Wifi : Wired, px, delegate(char c) { return up ? Ui.Label : Ui.Label3; });
        }

        // Мало заряда — красная, заряжается — зелёная
        public static FrameworkElement Battery(int percent, bool charging, double px)
        {
            int filled = TopBarRules.Cells(percent, 9);
            var rows = new string[Cell.Length];
            for (int y = 0; y < Cell.Length; y++)
            {
                var sb = new StringBuilder(Cell[y]);
                int n = 0;
                for (int x = 0; x < sb.Length; x++)
                    if (sb[x] == '0') sb[x] = n++ < filled ? '0' : '.';
                rows[y] = sb.ToString();
            }
            Brush fill = charging ? green : percent <= 20 ? red : Ui.Label;
            return Pixels(rows, px, delegate(char c) { return c == '0' ? fill : Ui.Label2; });
        }
    }

    // ───────── Вид полосы (без окна: его же рисует снимок) ─────────
    class TopBarView
    {
        public const double FontPx = 13;   // как строка меню на Mac
        static readonly Brush solidFill = Ui.Solid(Tokens.Dark.Bg), glassFill = Ui.Solid(Ui.Alpha(Tokens.Dark.Bg, 0.45));

        public readonly Grid Root = new Grid { Height = TopBarRules.HeightDip, SnapsToDevicePixels = true };
        readonly ColumnDefinition notch = new ColumnDefinition { Width = new GridLength(TopBarRules.IslandDefault) };
        readonly Border left, right;
        public readonly Border Core, App, Window, Net, Volume, Battery, Clock;
        readonly TextBlock appText, clockText, batteryText;
        readonly Border netIcon, volIcon, batIcon;
        readonly double px;
        string netMark, volMark, batMark, sig;
        Border open;   // кнопка, чьё меню сейчас открыто

        public Action<string, Border> Pressed;   // core, app, window, net, volume, battery, clock
        public Action<int> Wheel;
        public Action Middle;

        public TopBarView(double px)
        {
            this.px = px;
            Root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Root.ColumnDefinitions.Add(notch);
            Root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var lrow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            var rrow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 6, 0) };
            left = Pane(lrow);
            right = Pane(rrow);
            Grid.SetColumn(right, 2);
            Root.Children.Add(left);
            Root.Children.Add(right);

            Core = Button("core", BarGlyphs.Core(px));
            Core.ToolTip = "core.txt";
            appText = Text("", FontWeights.Bold);
            appText.MaxWidth = 260;
            App = Button("app", appText);
            Window = Button("window", Text("Окно", FontWeights.Normal));
            lrow.Children.Add(Core);
            lrow.Children.Add(App);
            lrow.Children.Add(Window);

            netIcon = new Border { VerticalAlignment = VerticalAlignment.Center };
            volIcon = new Border { VerticalAlignment = VerticalAlignment.Center };
            batIcon = new Border { VerticalAlignment = VerticalAlignment.Center };
            batteryText = Text("", FontWeights.Normal);
            batteryText.Margin = new Thickness(0, 0, 6, 0);
            clockText = Text("", FontWeights.Normal);
            Net = Button("net", netIcon);
            Volume = Button("volume", volIcon);
            Battery = Button("battery", new StackPanel { Orientation = Orientation.Horizontal, Children = { batteryText, batIcon } });
            Clock = Button("clock", clockText);
            rrow.Children.Add(Net);
            rrow.Children.Add(Volume);
            rrow.Children.Add(Battery);
            rrow.Children.Add(Clock);
            Volume.MouseWheel += delegate(object s, MouseWheelEventArgs e) { e.Handled = true; if (Wheel != null) Wheel(e.Delta); };
            SetGlass(false);
        }

        static Border Pane(UIElement row)
        {
            return new Border { ClipToBounds = true, BorderBrush = Ui.Separator, BorderThickness = new Thickness(0, 0, 0, 1), Child = row };
        }

        static TextBlock Text(string text, FontWeight weight)
        {
            TextBlock t = Ui.T(text, FontPx, Ui.Label, weight);
            t.VerticalAlignment = VerticalAlignment.Center;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.Margin = new Thickness(0, 0, 0, 1);
            return t;
        }

        Border Button(string what, UIElement child)
        {
            var b = new Border
            {
                Height = TopBarRules.HeightDip - 4, Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(1, 0, 1, 0), CornerRadius = new CornerRadius(Tokens.Radius.Control),
                Background = Brushes.Transparent, Child = child, VerticalAlignment = VerticalAlignment.Center
            };
            b.MouseEnter += delegate { b.Background = Ui.GlassHover; };
            b.MouseLeave += delegate { if (open != b) b.Background = Brushes.Transparent; };
            b.MouseDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (e.ChangedButton == MouseButton.Middle && what == "volume" && Middle != null) Middle();
            };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; if (Pressed != null) Pressed(what, b); };
            return b;
        }

        // Меню кнопки открыто — она подсвечена, пока его не закроют
        public void Opened(Border b) { Closed(); open = b; if (b != null) b.Background = Ui.GlassHover; }
        public void Closed()
        {
            Border was = open;
            open = null;
            if (was != null && !was.IsMouseOver) was.Background = Brushes.Transparent;
        }

        // Стекло под полосой есть — фон полупрозрачный; нет (Windows 10, «Эффекты прозрачности» выключены, снимок) — сплошной
        public void SetGlass(bool on)
        {
            left.Background = on ? glassFill : solidFill;
            right.Background = on ? glassFill : solidFill;
        }

        public double NotchWidth { get { return notch.Width.Value; } }

        public void SetNotch(double width) { if (Math.Abs(notch.Width.Value - width) > 0.01) notch.Width = new GridLength(width); }

        // Меняется только то, что изменилось
        public void Apply(TopBarState s)
        {
            string now = s.Signature;
            if (now == sig) return;
            sig = now;
            appText.Text = s.App;
            App.Visibility = s.App.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            clockText.Text = TopBarRules.Clock(s.Now);
            Clock.ToolTip = TopBarRules.ClockTip(s.Now);
            Volume.Visibility = s.HasVolume ? Visibility.Visible : Visibility.Collapsed;
            int bars = VolumeMath.Bars(s.Volume, s.Muted);
            string vm = bars + (s.Muted ? "m" : "");
            if (vm != volMark) { volMark = vm; volIcon.Child = BarGlyphs.Volume(bars, s.Muted, px); }
            Volume.ToolTip = VolumeMath.Tip(s.Volume, s.Muted);
            bool has = s.Battery != null && s.Battery.Has;
            Battery.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            if (has)
            {
                string bm = TopBarRules.Cells(s.Battery.Percent, 9) + (s.Battery.Charging ? "c" : "") + (s.Battery.Percent <= 20 ? "l" : "");
                if (bm != batMark) { batMark = bm; batIcon.Child = BarGlyphs.Battery(s.Battery.Percent, s.Battery.Charging, px); }
                batteryText.Text = s.Battery.Percent + "%";
                Battery.ToolTip = s.Battery.Tip;
            }
            string nm = (s.NetUp ? "u" : "d") + (s.Wireless ? "w" : "");
            if (nm != netMark) { netMark = nm; netIcon.Child = BarGlyphs.Net(s.NetUp, s.Wireless, px); }
            Net.ToolTip = TopBarRules.NetTip(s.NetUp, s.Wireless);
            SetNotch(TopBarRules.Notch(s.Island, Root.ActualWidth > 0 ? Root.ActualWidth : Root.Width));
        }

        // ───────── Снимок (--shot файл.png --topbar [--hover core|app|window]) ─────────
        // Только выдуманные данные: окна, хаб и Windows не трогаются. Под полосой — меню той кнопки, над которой «курсор».
        public static void Shot(string file, string over)
        {
            const double w = 1440, scale = 2;
            var view = new TopBarView(TopBarRules.Pixel(scale));
            view.Root.Width = w;
            view.Root.VerticalAlignment = VerticalAlignment.Top;
            var state = new TopBarState
            {
                App = "Браузер", HasVolume = true, Volume = 0.4, NetUp = true, Wireless = true, Battery = BatteryInfo.From(0, 0, 82),
                Island = TopBarRules.Island(HubLink.Msg("width", 220, "expanded", false), TopBarRules.IslandDefault), Now = new DateTime(2026, 11, 25, 14, 5, 0)
            };
            view.Apply(state);
            List<BarRow> rows = null;
            Border anchor = null;
            string header = null;
            if (over == "core") { rows = TopBarRules.CoreRows(true, true); anchor = view.Core; }
            else if (over == "app")
            {
                MenuSection section = TopBarRules.Section(HubLink.Msg("processes", new object[] { "Browser" }, "items", new object[]
                {
                    HubLink.Msg("key", "dark", "label", "Тёмные страницы", "check", true), HubLink.Msg("key", "-"), HubLink.Msg("key", "off", "label", "Выключить расширение", "danger", true)
                }), "aura");
                rows = TopBarRules.AppRows(new BarApp { Name = state.App, CanNew = true, CanReveal = true, Pinned = true, CanPin = true, HasWindows = true, CanKill = true }, section);
                anchor = view.App;
                header = state.App;
            }
            else if (over == "window") { rows = TopBarRules.WindowRows(true, false, true, 2); anchor = view.Window; }
            FrameworkElement box = null;
            if (rows != null)
            {
                var menu = new PopMenu();
                TopBarMenus.Fill(menu, rows, over == "core", header, null);
                box = (FrameworkElement)menu.Content;
                menu.Content = null;
                box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                view.Opened(anchor);
            }
            double h = TopBarRules.HeightDip + (box != null ? box.DesiredSize.Height - TopBarMenus.Shadow + 8 : 0);
            var root = new Grid { Width = w, Height = h, ClipToBounds = true };
            // Будто обои и остров kapsula.txt в вырезе: полоса вокруг него
            var wall = new LinearGradientBrush(Ui.Alpha(Tokens.Palette.Blue, 0.55), Ui.Alpha(Tokens.Palette.Purple, 0.55), 20) { };
            root.Background = new SolidColorBrush(Tokens.Dark.Surface);
            root.Children.Add(new Border { Background = wall });
            var island = new Border { Width = view.NotchWidth, Height = TopBarRules.HeightDip, CornerRadius = new CornerRadius(0, 0, 13, 13), Background = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
            root.Children.Add(island);
            root.Children.Add(view.Root);
            root.Measure(new Size(w, h));
            root.Arrange(new Rect(0, 0, w, h));
            root.UpdateLayout();
            island.Width = view.NotchWidth;
            if (box != null)
            {
                Point at = anchor.TranslatePoint(new Point(0, 0), root);
                box.HorizontalAlignment = HorizontalAlignment.Left;
                box.VerticalAlignment = VerticalAlignment.Top;
                // Своё поле под тень (Margin) меню здесь заменяется местом в снимке: видимый край — у кнопки, под полосой
                box.Margin = new Thickness(Math.Max(4, at.X), TopBarRules.HeightDip + 2, 0, 0);
                root.Children.Add(box);
            }
            System.Windows.Documents.TextElement.SetFontFamily(root, Ui.TextFont);
            Program.Save(root, w, h, scale, file);
        }
    }

    // ───────── Меню полосы — общее PopMenu из kit.txt ─────────
    static class TopBarMenus
    {
        public const double Shadow = 18;   // поле под тень вокруг PopMenu (как в Ui.cs)
        static readonly Brush armedText = Ui.Solid(Tokens.Palette.Brand);

        // Строки — в меню. run — что сделать по пункту (null — снимок: пункты ничего не делают).
        // core — шапка с зверьком core.txt; header — подпись сверху (название программы).
        public static void Fill(PopMenu menu, List<BarRow> rows, bool core, string header, Action<string> run)
        {
            if (core) menu.Brand(TopBarRules.CoreSprite, "core");
            else if (!string.IsNullOrEmpty(header)) menu.Header(Ui.T(header, Tokens.Size.Body, Ui.Label2, FontWeights.SemiBold));
            foreach (BarRow r in rows)
            {
                if (r.Line) { menu.Line(); continue; }
                if (r.Caption) { menu.Caption(r.Label); continue; }
                string act = r.Act;
                if (!r.Enabled) { menu.Item(r.Label, r.Check, null); continue; }
                if (r.Confirm != null) { Danger(menu, r, run); continue; }
                menu.Item(r.Label, r.Check, delegate { if (run != null) run(act); });
            }
        }

        // Строки PopMenu — в его StackPanel (Ui.cs: рамка → рамка → прокрутка → список). Не нашлось — null.
        static Panel ListOf(PopMenu menu)
        {
            try
            {
                var box = menu.Content as Border;
                var inner = box != null ? box.Child as Border : null;
                var scroll = inner != null ? inner.Child as ScrollViewer : null;
                return scroll != null ? scroll.Content as Panel : null;
            }
            catch { return null; }
        }

        // Опасный пункт: первое нажатие (щелчок или Enter) не выполняет его, а спрашивает «Точно…?», меню остаётся
        // открытым; второе — выполняет. Через несколько секунд вопрос сам возвращается к прежней подписи.
        static void Danger(PopMenu menu, BarRow r, Action<string> run)
        {
            bool armed = false;
            string act = r.Act;
            menu.Item(r.Label, false, delegate { if (armed && run != null) run(act); });
            Panel list = ListOf(menu);
            Border row = list != null && list.Children.Count > 0 ? list.Children[list.Children.Count - 1] as Border : null;
            TextBlock text = null;
            var dock = row != null ? row.Child as DockPanel : null;
            if (dock != null) foreach (UIElement e in dock.Children) { var t = e as TextBlock; if (t != null && t.Text == r.Label) text = t; }
            if (row == null || text == null) return;   // строение меню другое: пункт так и не выполнится (безопасно)
            Brush rest = text.Foreground;
            var back = new DispatcherTimer { Interval = TimeSpan.FromSeconds(TopBarRules.ConfirmSeconds) };
            Action disarm = delegate { back.Stop(); armed = false; text.Text = r.Label; text.Foreground = rest; };
            Action arm = delegate { armed = true; text.Text = r.Confirm; text.Foreground = armedText; back.Stop(); back.Start(); };
            back.Tick += delegate { disarm(); };
            row.PreviewMouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { if (!armed) { e.Handled = true; arm(); } };
            menu.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if ((e.Key == Key.Enter || e.Key == Key.Space) && !armed && row.Background == Ui.Fill) { e.Handled = true; arm(); }
            };
            menu.Closed += delegate { back.Stop(); };
        }

        // Меню под кнопкой полосы: левый край — по кнопке, верх — по низу полосы (всё в точках WPF экрана)
        public static void ShowBelow(PopMenu menu, double x, double top)
        {
            var box = (FrameworkElement)menu.Content;
            box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = box.DesiredSize.Width;
            Rect work = SystemParameters.WorkArea;
            menu.Left = Math.Max(work.Left - Shadow + 4, Math.Min(work.Right + Shadow - 4 - w, x - Shadow));
            menu.Top = top - Shadow + 2;
            menu.Show();
            Motion.GrowFrom(box, new Point(0, 0));   // вырастает из кнопки
            menu.Activate();
        }
    }

    // ───────── Своё место сверху у Windows ─────────
    // Как AppBar дока (Taskbar.cs), только у верхнего края. Где она — в файле topbar.txt рядом с настройками: если док
    // упал, не успев её отдать, следующий запуск отдаёт её за него. При выходе, ошибке и конце сеанса — сразу (Program.cs).
    static class TopAppBar
    {
        [StructLayout(LayoutKind.Sequential)]
        struct APPBARDATA { public int Size; public IntPtr Hwnd; public uint Callback, Edge; public int L, T, R, B; public IntPtr Param; }
        [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);

        const uint ABM_NEW = 0, ABM_REMOVE = 1, ABM_QUERYPOS = 2, ABM_SETPOS = 3, ABM_WINDOWPOSCHANGED = 9, ABE_TOP = 1;

        public static readonly uint Callback = RegisterWindowMessage("devtxt_dock_topbar");

        static readonly object gate = new object();
        static IntPtr owner;
        static bool registered, dirty = true;
        static PxRect band, monitorWas;
        static int heightWas;
        static string markerDir;

        public static bool Registered { get { return registered; } }
        public static PxRect Band { get { return band; } }

        static string Marker(string dir) { return dir == null ? null : System.IO.Path.Combine(dir, "topbar.txt"); }

        static APPBARDATA Data(IntPtr hwnd) { return new APPBARDATA { Size = Marshal.SizeOf(typeof(APPBARDATA)), Hwnd = hwnd, Callback = Callback, Edge = ABE_TOP }; }

        public static void Dirty() { dirty = true; }
        public static void Lost() { lock (gate) { registered = false; dirty = true; } }

        // true — полоса появилась или сдвинулась: окно ставится заново. Одно и то же второй раз Windows не передаётся.
        public static bool Sync(IntPtr hwnd, string dir, PxRect monitor, int height)
        {
            lock (gate)
            {
                if (hwnd == IntPtr.Zero || height <= 0) return RemoveLocked();
                if (registered && owner != hwnd) RemoveLocked();
                if (registered && !dirty && height == heightWas && monitor.Same(monitorWas)) return false;
                bool fresh = !registered;
                if (fresh)
                {
                    APPBARDATA n = Data(hwnd);
                    SHAppBarMessage(ABM_NEW, ref n);
                    registered = true;
                    owner = hwnd;
                    markerDir = dir;
                    try { string f = Marker(dir); if (f != null) { Directory.CreateDirectory(dir); File.WriteAllText(f, hwnd.ToInt64().ToString()); } } catch { }
                }
                dirty = false;
                heightWas = height; monitorWas = monitor;
                PxRect ask = TopBarRules.Propose(monitor, height);
                APPBARDATA q = Data(hwnd);
                q.L = ask.L; q.T = ask.T; q.R = ask.R; q.B = ask.B;
                SHAppBarMessage(ABM_QUERYPOS, ref q);
                PxRect settled = TopBarRules.Settle(new PxRect(q.L, q.T, q.R, q.B), monitor, height);
                if (!fresh && settled.Same(band)) return false;
                APPBARDATA s = Data(hwnd);
                s.L = settled.L; s.T = settled.T; s.R = settled.R; s.B = settled.B;
                SHAppBarMessage(ABM_SETPOS, ref s);
                band = new PxRect(s.L, s.T, s.R, s.B);
                return true;
            }
        }

        public static void Moved()
        {
            lock (gate)
            {
                if (!registered) return;
                APPBARDATA d = Data(owner);
                SHAppBarMessage(ABM_WINDOWPOSCHANGED, ref d);
            }
        }

        public static bool Remove() { lock (gate) return RemoveLocked(); }

        static bool RemoveLocked()
        {
            if (!registered) return false;
            APPBARDATA d = Data(owner);
            try { SHAppBarMessage(ABM_REMOVE, ref d); } catch { }
            registered = false;
            dirty = true;
            band = new PxRect();
            try { string f = Marker(markerDir); if (f != null && File.Exists(f)) File.Delete(f); } catch { }
            return true;
        }

        // Прошлый запуск не отдал место (его закрыли силой): отдаём за него, если того окна уже нет
        public static void Recover(string dir)
        {
            string f = Marker(dir);
            try
            {
                long v;
                if (f == null || !File.Exists(f)) return;
                if (long.TryParse(File.ReadAllText(f).Trim(), out v) && v != 0)
                {
                    IntPtr old = new IntPtr(v);
                    if (!IsWindow(old))
                    {
                        APPBARDATA d = Data(old);
                        SHAppBarMessage(ABM_REMOVE, ref d);
                    }
                }
                File.Delete(f);
            }
            catch { }
        }
    }

    // ───────── Окно впереди и что с ним можно сделать ─────────
    static class BarWin
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }
        delegate bool MonitorProc(IntPtr mon, IntPtr dc, ref RECT r, IntPtr data);

        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder text, int max);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO info);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc proc, IntPtr data);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT value, int size);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);

        const uint GA_ROOTOWNER = 3, SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;
        const int SW_MAXIMIZE = 3, SW_RESTORE = 9, GWL_EXSTYLE = -20, WS_EX_TOPMOST = 0x8, DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        static readonly IntPtr HWND_TOPMOST = new IntPtr(-1), HWND_NOTOPMOST = new IntPtr(-2);
        public static readonly uint Self = (uint)Process.GetCurrentProcess().Id;

        public static IntPtr Root(IntPtr hwnd)
        {
            try { IntPtr r = GetAncestor(hwnd, GA_ROOTOWNER); return r != IntPtr.Zero ? r : hwnd; } catch { return hwnd; }
        }

        public static uint Pid(IntPtr hwnd) { uint pid = 0; try { GetWindowThreadProcessId(hwnd, out pid); } catch { } return pid; }

        public static string Class(IntPtr hwnd)
        {
            var sb = new StringBuilder(128);
            try { GetClassName(hwnd, sb, sb.Capacity); } catch { }
            return sb.ToString();
        }

        // Рабочий стол и панель задач: у них нет окна, с которым что-то делать
        public static bool IsDesktop(IntPtr hwnd)
        {
            string c = Class(hwnd);
            return c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd";
        }

        public static string PathOf(uint pid)
        {
            if (pid == 0) return null;
            IntPtr h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
            }
            finally { CloseHandle(h); }
        }

        public static bool Alive(IntPtr h) { try { return h != IntPtr.Zero && IsWindow(h); } catch { return false; } }
        public static bool Maximized(IntPtr h) { try { return IsZoomed(h); } catch { return false; } }
        public static bool Topmost(IntPtr h) { try { return (GetWindowLongPtr(h, GWL_EXSTYLE).ToInt64() & WS_EX_TOPMOST) != 0; } catch { return false; } }

        public static void Maximize(IntPtr h) { ShowWindowAsync(h, SW_MAXIMIZE); }
        public static void Restore(IntPtr h) { ShowWindowAsync(h, SW_RESTORE); }

        public static void SetTopmost(IntPtr h, bool on)
        {
            SetWindowPos(h, on ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        // Рабочие области мониторов, по порядку Windows
        public static List<PxRect> Monitors()
        {
            var list = new List<PxRect>();
            try
            {
                EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr mon, IntPtr dc, ref RECT r, IntPtr data)
                {
                    var info = new MONITORINFO { Size = Marshal.SizeOf(typeof(MONITORINFO)) };
                    if (GetMonitorInfo(mon, ref info)) list.Add(new PxRect(info.Work.L, info.Work.T, info.Work.R, info.Work.B));
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return list;
        }

        static bool WorkOf(IntPtr h, out PxRect work)
        {
            work = new PxRect();
            var info = new MONITORINFO { Size = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!GetMonitorInfo(MonitorFromWindow(h, 2), ref info)) return false;
            work = new PxRect(info.Work.L, info.Work.T, info.Work.R, info.Work.B);
            return true;
        }

        // Поставить окно так, чтобы его видимая рамка (без невидимых краёв Windows 10/11) заняла r
        static void Put(IntPtr h, PxRect r)
        {
            RECT w, f;
            int dl = 0, dt = 0, dr = 0, db = 0;
            if (GetWindowRect(h, out w) && DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out f, Marshal.SizeOf(typeof(RECT))) == 0)
            {
                dl = f.L - w.L; dt = f.T - w.T; dr = w.R - f.R; db = w.B - f.B;
            }
            SetWindowPos(h, IntPtr.Zero, r.L - dl, r.T - dt, r.Width + dl + dr, r.Height + dt + db, SWP_NOZORDER | SWP_NOACTIVATE);
        }

        // Левая или правая половина своего монитора
        public static void Half(IntPtr h, bool left)
        {
            PxRect work;
            if (!WorkOf(h, out work)) return;
            if (IsZoomed(h) || IsIconic(h)) ShowWindow(h, SW_RESTORE);
            Put(h, TopBarRules.Half(work, left));
        }

        // На следующий монитор: развёрнутое остаётся развёрнутым
        public static void NextMonitor(IntPtr h)
        {
            List<PxRect> all = Monitors();
            PxRect from;
            if (all.Count < 2 || !WorkOf(h, out from)) return;
            int at = all.FindIndex(delegate(PxRect m) { return m.Same(from); });
            PxRect to = all[TopBarRules.Next(all.Count, at)];
            bool zoomed = IsZoomed(h);
            if (zoomed || IsIconic(h)) ShowWindow(h, SW_RESTORE);
            RECT r;
            if (!GetWindowRect(h, out r)) return;
            Put(h, TopBarRules.Moved(new PxRect(r.L, r.T, r.R, r.B), from, to));
            if (zoomed) ShowWindowAsync(h, SW_MAXIMIZE);
        }
    }

    // Подключена ли сеть и через Wi-Fi ли: есть работающее подключение со шлюзом
    static class BarNet
    {
        public static void Read(out bool up, out bool wireless)
        {
            up = wireless = false;
            try
            {
                foreach (var n in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    var t = n.NetworkInterfaceType;
                    if (t == System.Net.NetworkInformation.NetworkInterfaceType.Loopback || t == System.Net.NetworkInformation.NetworkInterfaceType.Tunnel) continue;
                    if (n.GetIPProperties().GatewayAddresses.Count == 0) continue;
                    up = true;
                    if (t == System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211) wireless = true;
                }
            }
            catch { }
        }
    }

    // ───────── Окно полосы ─────────
    // Создаёт и закрывает его DockWindow (SyncTopBar), только у настоящего дока. Не берёт фокус и не видно в Alt+Tab.
    class TopBarWindow : Window
    {
        const int WM_SETTINGCHANGE = 0x1A, WM_DISPLAYCHANGE = 0x7E, WM_DPICHANGED = 0x2E0, WM_WINDOWPOSCHANGED = 0x47, WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3;
        const int ABN_POSCHANGED = 1, ABN_FULLSCREENAPP = 2;

        readonly DockWindow dock;
        readonly Store store;
        readonly DockHub hub;
        readonly TopBarView view;
        readonly TopBarState state = new TopBarState();
        GlassBackdrop glassL, glassR;
        bool glassOn, away, closed, netUp, wireless;
        IntPtr me;
        PxRect band;
        double scale = 1;
        Dictionary<string, MenuSection> menus = new Dictionary<string, MenuSection>();

        // Окно впереди (не наше): к нему относятся меню программы и «Окно»
        IntPtr target;
        uint targetPid;
        string targetPath, targetProcess = "";
        bool desktop;

        public TopBarWindow(DockWindow dock, Store store, DockHub hub)
        {
            this.dock = dock;
            this.store = store;
            this.hub = hub;
            Title = "dock.txt — верхняя полоса";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;   // в вырезе точки совсем прозрачные: щелчки уходят острову
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            FontFamily = Ui.TextFont;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            scale = Win.SystemScale();
            view = new TopBarView(TopBarRules.Pixel(scale));
            Content = view.Root;
            view.Pressed = Pressed;
            view.Wheel = delegate(int d) { dock.BarWheel(d); };
            view.Middle = delegate { dock.BarMute(); };
            BarNet.Read(out netUp, out wireless);
            System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += NetChanged;
            System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += NetAvailable;

            SourceInitialized += delegate
            {
                me = new WindowInteropHelper(this).Handle;
                Win.MakeBar(me);
                if (GlassBackdrop.Supported)
                {
                    try
                    {
                        glassL = new GlassBackdrop(false, IntPtr.Zero);
                        glassR = new GlassBackdrop(false, glassL.Handle);
                        glassL.CloseAsked = glassR.CloseAsked = delegate { if (!closed) dock.Quit(); };
                        new WindowInteropHelper(this).Owner = glassR.Handle;   // полоса всегда над обеими подложками
                    }
                    catch { DropGlass(); }
                }
                HwndSource.FromHwnd(me).AddHook(Hook);
                Place();
                ApplyGlass();
            };
            IsVisibleChanged += delegate { SyncGlass(); };
            // Закрыть полосу снаружи (taskkill без /F, WM_CLOSE) — это закрыть док: иначе он остался бы без полосы,
            // а мягкий taskkill больше не доходил бы до его окна. Сама по себе полоса закрывается только через Dismiss.
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                if (letGo) return;
                e.Cancel = true;
                Dispatcher.BeginInvoke(new Action(dock.Quit));
            };
            Closed += delegate { Cleanup(); };
        }

        bool letGo;

        // Док выключает полосу или уходит сам
        internal void Dismiss() { letGo = true; Close(); }

        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            uint m = (uint)msg;
            if (m == TopAppBar.Callback && m != 0)
            {
                int code = w.ToInt32();
                if (code == ABN_POSCHANGED) { TopAppBar.Dirty(); Dispatcher.BeginInvoke(new Action(Place)); }
                else if (code == ABN_FULLSCREENAPP) Dispatcher.BeginInvoke(new Action(delegate { if (!closed) dock.BarGame(); }));   // правило полного экрана — общее с доком
                return IntPtr.Zero;
            }
            if (m == TaskbarSwap.TaskbarCreated && m != 0) { TopAppBar.Lost(); Dispatcher.BeginInvoke(new Action(Place)); }
            else if (msg == WM_SETTINGCHANGE) Dispatcher.BeginInvoke(new Action(ApplyGlass));
            else if (msg == WM_DPICHANGED || msg == WM_DISPLAYCHANGE) { TopAppBar.Dirty(); Dispatcher.BeginInvoke(new Action(Place)); }
            else if (msg == WM_WINDOWPOSCHANGED) TopAppBar.Moved();
            else if (msg == WM_MOUSEACTIVATE) { handled = true; return new IntPtr(MA_NOACTIVATE); }
            return IntPtr.Zero;
        }

        double Scale
        {
            get
            {
                PresentationSource src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null) return src.CompositionTarget.TransformToDevice.M11;
                return Win.SystemScale();
            }
        }

        // Занять место сверху у Windows и встать в него
        void Place()
        {
            if (closed || me == IntPtr.Zero) return;
            PxRect mon;
            if (!Win.PrimaryMonitor(out mon)) return;
            scale = Scale;
            int h = TopBarRules.Height(scale);
            TopAppBar.Sync(me, store.Dir, mon, h);
            band = TopAppBar.Registered ? TopAppBar.Band : TopBarRules.Propose(mon, h);            Left = band.L / scale; Top = band.T / scale;
            Width = band.Width / scale; Height = band.Height / scale;
            view.Root.Width = Width;
            view.SetNotch(TopBarRules.Notch(state.Island, Width));
            SyncGlass();
        }

        // ───────── Стекло ─────────
        void DropGlass()
        {
            if (glassR != null) { glassR.Dispose(); glassR = null; }
            if (glassL != null) { glassL.Dispose(); glassL = null; }
        }

        void ApplyGlass()
        {
            if (closed) return;
            glassOn = glassL != null && glassR != null && GlassBackdrop.TransparencyOn();
            view.SetGlass(glassOn);
            SyncGlass();
        }

        // Две подложки — слева и справа от выреза: в нём размывать нечего, там остров
        void SyncGlass()
        {
            if (glassL == null || glassR == null) return;
            if (!glassOn || closed || away || !IsVisible || band.Width <= 0) { glassL.Hide(); glassR.Hide(); return; }
            double notch = view.NotchWidth * scale;
            int nl = band.L + (int)Math.Round((band.Width - notch) / 2), nr = band.L + (int)Math.Round((band.Width + notch) / 2);
            glassL.Place(band.L, band.T, nl - band.L, band.Height);
            glassR.Place(nr, band.T, band.R - nr, band.Height);
        }

        // ───────── Что показывать ─────────
        void NetChanged(object s, EventArgs e) { Dispatcher.BeginInvoke(new Action(ReadNet)); }
        void NetAvailable(object s, System.Net.NetworkInformation.NetworkAvailabilityEventArgs e) { Dispatcher.BeginInvoke(new Action(ReadNet)); }

        void ReadNet()
        {
            if (closed) return;
            BarNet.Read(out netUp, out wireless);
            Render();
        }

        // Док присылает раз в секунду и когда что-то изменилось: звук, батарея, остров, разделы меню из хаба
        internal void Feed(bool hasVolume, double level, bool muted, BatteryInfo battery, double island, Dictionary<string, MenuSection> sections)
        {
            if (closed) return;
            state.HasVolume = hasVolume; state.Volume = level; state.Muted = muted;
            state.Battery = battery ?? BatteryInfo.From(0, 255, 255);
            state.Island = island;
            menus = sections ?? new Dictionary<string, MenuSection>();
            Track();
            Render();
        }

        void Render()
        {
            state.NetUp = netUp; state.Wireless = wireless;
            state.Now = DateTime.Now;
            double was = view.NotchWidth;
            view.Apply(state);
            if (Math.Abs(was - view.NotchWidth) > 0.01) SyncGlass();
        }

        // Какое окно впереди. Свои окна (меню, док, сама полоса) не в счёт: остаётся то, что было до них.
        void Track()
        {
            IntPtr f = Win.Foreground();
            if (f == IntPtr.Zero) return;
            IntPtr root = BarWin.Root(f);
            uint pid = BarWin.Pid(root);
            if (pid == 0 || pid == BarWin.Self) return;
            if (root != target || pid != targetPid)
            {
                target = root;
                targetPid = pid;
                desktop = BarWin.IsDesktop(root);
                targetPath = BarWin.PathOf(pid);
                targetProcess = targetPath != null ? System.IO.Path.GetFileNameWithoutExtension(targetPath) : "";
            }
            state.App = AppName();
        }

        DockItem Item { get { return desktop || target == IntPtr.Zero ? null : dock.ItemOf(target); } }

        string AppName()
        {
            if (target == IntPtr.Zero) return "";
            if (desktop) return "Рабочий стол";
            DockItem it = Item;
            if (it != null) return it.Name;
            if (targetPath != null) { try { return Shell.NameOf(targetPath); } catch { } }
            return targetProcess;
        }

        // Процессы, которые завершать силой нельзя: Проводник (на нём рабочий стол и все папки) и рамка приложений Магазина
        bool Shellish
        {
            get { return string.Equals(targetProcess, "explorer", StringComparison.OrdinalIgnoreCase) || string.Equals(targetProcess, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase); }
        }

        BarApp App()
        {
            DockItem it = Item;
            bool window = !desktop && BarWin.Alive(target);
            bool file = targetPath != null && File.Exists(targetPath);
            var a = new BarApp { Name = state.App };
            a.CanNew = !desktop && (it != null || file);
            a.CanReveal = !desktop && file && (it == null || it.App == null) && !string.Equals(targetProcess, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase);
            a.Pinned = it != null ? it.Pinned : file && store.Pins.Exists(delegate(Pin p) { return Logic.PinMatches(p, targetPath); });
            a.CanPin = !desktop && (it != null ? it.CanPin : file);
            a.HasWindows = window;
            a.CanKill = window && targetPid != 0 && !Shellish;
            return a;
        }

        List<IntPtr> Windows()
        {
            DockItem it = Item;
            var list = new List<IntPtr>();
            if (it != null) list.AddRange(it.Windows);
            if (!desktop && BarWin.Alive(target) && !list.Contains(target)) list.Add(target);
            return list;
        }

        // ───────── Меню ─────────
        void Pressed(string what, Border button)
        {
            if (closed) return;
            Track();
            if (what == "clock") { WinKey.Chord('N'); return; }                                    // Win+N — уведомления и календарь
            if (what == "net" || what == "volume" || what == "battery") { WinKey.Chord('A'); return; }   // Win+A — быстрые настройки
            List<BarRow> rows;
            string header = null;
            bool core = false;
            if (what == "core") { rows = TopBarRules.CoreRows(hub.Has("core", "show") || CoreApp.Installed, hub.Has("metla", "show")); core = true; }
            else if (what == "app") { rows = TopBarRules.AppRows(App(), TopBarRules.For(menus.Values, targetProcess)); header = state.App; }
            else if (what == "window")
            {
                bool window = !desktop && BarWin.Alive(target);
                rows = TopBarRules.WindowRows(window, window && BarWin.Maximized(target), window && BarWin.Topmost(target), BarWin.Monitors().Count);
            }
            else return;
            var menu = new PopMenu();
            TopBarMenus.Fill(menu, rows, core, header, Run);
            view.Opened(button);
            menu.Closed += delegate { view.Closed(); };
            Point at = button.PointToScreen(new Point(0, 0));
            TopBarMenus.ShowBelow(menu, at.X / scale, band.B / scale);
        }

        void Run(string act)
        {
            try { Do(act); } catch { }   // программа не ответила или не дала себя тронуть — как у панели задач, ничего не происходит
        }

        void Do(string act)
        {
            string app, key;
            if (TopBarRules.HubAct(act, out app, out key)) { hub.Send(app, TopBarRules.MenuRun, HubLink.Msg("key", key)); return; }
            if (act.StartsWith("session:")) { Session.Run(act.Substring(8)); return; }
            DockItem it = Item;
            switch (act)
            {
                case "apps":
                    if (hub.Has("core", "show")) hub.Send("core", "show", HubLink.Msg("page", "apps"));
                    else if (CoreApp.Installed) using (Process.Start(CoreApp.Path, "--page apps")) { }
                    return;
                case "metla": hub.Send("metla", "show", null); return;
                case "settings": using (Process.Start(new ProcessStartInfo("ms-settings:") { UseShellExecute = true })) { } return;
                case "taskmgr": using (Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true })) { } return;
                case "new":
                    if (it != null) Shell.Launch(it);
                    else if (targetPath != null) using (Process.Start(new ProcessStartInfo(targetPath) { UseShellExecute = true, WorkingDirectory = System.IO.Path.GetDirectoryName(targetPath) })) { }
                    return;
                case "reveal": Shell.Reveal(targetPath); return;
                case "pin":
                    store.PinItem(it ?? new DockItem { Name = state.App, Path = targetPath });
                    dock.BarPinned();
                    return;
                case "unpin":
                    if (it != null) store.UnpinItem(it);
                    else if (targetPath != null) { store.Pins.RemoveAll(delegate(Pin p) { return Logic.PinMatches(p, targetPath); }); store.Save(); }
                    dock.BarPinned();
                    return;
                case "hide": foreach (IntPtr h in Windows()) Win.Minimize(h); return;
                case "close": foreach (IntPtr h in Windows()) Win.Close(h); return;
                case "kill":
                    if (Shellish || targetPid == 0 || targetPid == BarWin.Self) return;
                    using (var p = Process.GetProcessById((int)targetPid)) p.Kill();
                    return;
                case "min": Win.Minimize(target); return;
                case "max": BarWin.Maximize(target); return;
                case "restore": BarWin.Restore(target); return;
                case "left": BarWin.Half(target, true); return;
                case "right": BarWin.Half(target, false); return;
                case "topmost": BarWin.SetTopmost(target, !BarWin.Topmost(target)); return;
                case "monitor": BarWin.NextMonitor(target); return;
                case "all":
                    // Переключатель окон smena.txt, если он на связи; иначе — «Представление задач» Windows (Win+Tab)
                    if (hub.Has("smena", TopBarRules.SmenaSwitch)) hub.Send("smena", TopBarRules.SmenaSwitch, null);
                    else WinKey.Chord(0x09);
                    return;
            }
        }

        // ───────── Видна ли ─────────
        // Игра или видео на весь экран — полосы нет (место у Windows остаётся: развёрнутые окна не прыгают)
        internal void SetAway(bool on)
        {
            if (closed || away == on) return;
            away = on;
            if (on) Hide(); else { Show(); if (me != IntPtr.Zero) Win.ShowQuiet(me); }
            SyncGlass();
        }

        internal Dictionary<string, object> TestState()
        {
            return HubLink.Msg("on", true, "registered", TopAppBar.Registered, "away", away, "glass", glassOn, "rect", new object[] { band.L, band.T, band.R, band.B },
                "notch", view.NotchWidth, "app", state.App, "process", targetProcess);
        }

        void Cleanup()
        {
            if (closed) return;
            closed = true;
            System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged -= NetChanged;
            System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged -= NetAvailable;
            TopAppBar.Remove();   // место сверху отдаётся сразу: развёрнутые окна снова до верха
            if (glassL != null) glassL.Hide();
            if (glassR != null) glassR.Hide();
            DropGlass();
        }
    }
}
