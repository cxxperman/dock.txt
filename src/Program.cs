// dock.txt — часть dev.txt рядом с родной панелью задач Windows 11: компактная панель задач по слову человека, верхняя полоса
// в духе строки меню Mac и бережный перезапуск Проводника. Док в духе macOS (закреплённые и запущенные приложения на стеклянной
// полосе внизу экрана) вернётся в одной из следующих версий — пока его видно только в --demo и на снимках.
// Ключи для проверки:
//   --demo              выдуманные значки; окна, диск, реестр и хаб не трогаются
//   --nohub             вместе с --demo: без выдуманных данных из хаба — только часы, громкость и батарея
//   --shot файл.png     нарисовать док в файл и выйти (обычно вместе с --demo); --hover N — будто курсор над значком N,
//                       --hover music|calendar|weather|volume|battery|clock|apps — над виджетом или кнопкой меню; --menu — с меню этого значка.
//                       Музыка, календарь и погода по умолчанию выключены (их показывает остров kapsula.txt): с --demo
//                       и --hover над одним из них он в снимке включён — каким его видит тот, кто его включил
//                       --previews — вместе с --demo и --hover N: над значком панель с его окнами (окна нарисованные);
//                       --drag N — вместе с --demo: закреплённый значок N будто бы несут на два места правее; --out — унесли из дока
//   --bin full|empty|offline  вместе с --demo: что в выдуманной корзине; --hover bin — курсор над баком
//   --asking N          вместе с --demo: окно значка N просит внимания (под значком оранжевая точка)
//   --apps              вместе с --shot: нарисовать меню приложений; --query текст — с этим текстом в поиске
//   --topbar            вместе с --shot: нарисовать верхнюю полосу 0.8 (данные всегда выдуманные, ширина 1440 точек, часы
//                       по-русски); --theme dark|light — тема (--light — то же, что --theme light); --scale 1|2 — масштаб
//                       (по умолчанию 2); --no-island — kapsula.txt нет: ни острова, ни выреза; --hover N — курсор над
//                       пунктом N (0 — core.txt, 1 — программа, 2 — «Окно», дальше корзина, погода, состояние, часы);
//                       --open core|app|window|bin|weather|quick|calendar — под ней открыто меню или панель этого пункта;
//                       --at N — то, что открыто, застыло через N мс после начала открытия: кадр движения;
//                       --swap — открытие переходом с соседнего меню (без выезда и роста)
//   --reduced           вместе с --shot или --record: «меньше движения» (как выключенная анимация Windows) — всё сразу
//   --dockview          вместе с --shot: вид «Док» (выдуманный); --magnify — с увеличением под курсором (--hover N),
//                       --open preview|menu — над значком окна Браузера или его меню
//   --consent           вместе с --shot: нарисовать вопрос «Включить компактную панель Windows?» (первый запуск); --light — светлая тема
//   --shellgone         вместе с --shot: нарисовать окно «Панель задач пропала» (сторож панели задач); --light — светлая тема
//                       (у обоих --note «текст» — строка «почему не вышло» под текстом, как после отказа главной кнопки)
//   --record папка      записать короткую сцену (3–6 с) в кадры PNG 0001.png, 0002.png… (25 в секунду) для GIF и выйти;
//                       всегда с выдуманными данными (как --demo), на экран ничего не выходит: окно записи — за краем экрана,
//                       без фокуса. Прежние кадры вида 0001.png в папке удаляются. --scene hero|bin|menu|topbar|attention
//                       (по умолчанию hero): hero — вид «Док» с увеличением, курсор по значкам и запуск с прыжками;
//                       bin — файл летит в корзину и её меню; menu — меню приложений и поиск; topbar — верхняя полоса:
//                       меню программы, переход на «Окно», закрытие, вырез за островом (6 с, --theme dark|light,
//                       рядом timeline.csv — что было в каждом кадре); attention — значок просит внимания
//   --selftest          проверить сборку значков из окон, закрепление, увеличение, настройки, виджеты, счётчики, названия и поиск в меню,
//                       пункты для трея core.txt, уход из-под игры на весь экран, перезапуск Проводника, вопрос про компактную
//                       панель, сторож панели задач и уборку за 0.7.x; реестр и Проводник не трогаются; код выхода 0 — всё в порядке
//   --probe [файл]      запуститься по-настоящему, провести по доку выдуманный курсор, записать, что док увидел, и выйти
//   --headless          работать, не показывая окна (для проверок с хабом); --seconds N — выйти через N секунд
//   --testhook          принимать из хаба проверочные команды test.act, test.state и test.quit
//   --state папка       хранить state.json в этой папке, а не в %APPDATA%\dev.txt\dock (для проверок)
// Переменная DOCK_HUB_PORT — хаб на другом порту, рядом с настоящим core.txt (тоже для проверок).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace DevTxt.DockApp
{
    static class Program
    {
        public static string VersionText
        {
            get { Version v = typeof(Program).Assembly.GetName().Version; return v.Major + "." + v.Minor + "." + v.Build; }
        }

        static string Arg(string[] args, string name)
        {
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == name && !args[i + 1].StartsWith("--")) return args[i + 1];
            return null;
        }

        [STAThread]
        static int Main(string[] args)
        {
            bool demo = Array.IndexOf(args, "--demo") >= 0, probe = Array.IndexOf(args, "--probe") >= 0, headless = Array.IndexOf(args, "--headless") >= 0;
            string shot = Arg(args, "--shot"), probeFile = Arg(args, "--probe"), stateDir = Arg(args, "--state"), over = Arg(args, "--hover"), overWidget = null;
            int hover = -1, seconds = 0;
            if (over != null && !int.TryParse(over, out hover)) { hover = -1; overWidget = over; }
            if (Arg(args, "--seconds") != null) int.TryParse(Arg(args, "--seconds"), out seconds);
            // Снимок вида «Док» — выдуманный док (--demo); --open preview|menu — над значком Браузера его окна или меню
            bool dockView = shot != null && Array.IndexOf(args, "--dockview") >= 0;
            string dockOpen = dockView ? Arg(args, "--open") : null;
            if (dockView) { demo = true; if (hover < 0 && overWidget == null && dockOpen != null) hover = 1; }
            if (Array.IndexOf(args, "--selftest") >= 0) return SelfTest.Run();
            // Запись сцены (Recorder.cs) — только выдуманное, как --demo и --shot
            string record = Arg(args, "--record");
            if (record != null) demo = true;
            DockHub.TestHook = Array.IndexOf(args, "--testhook") >= 0;
            // Запуск вместе с Windows пишется в реестр только настоящим доком; в снимках и проверках — только в памяти
            Autostart.Live = !demo && !headless && shot == null;
            // Так же — компактная панель в реестре, перезапуск Проводника и уборка за 0.7.x
            TaskbarMode.Live = Autostart.Live;

            bool created = true;
            Mutex mutex = null;
            if (shot == null && record == null && !headless) mutex = new Mutex(true, "devtxt_dock_single_instance", out created);   // без окна второй док первому не мешает
            if (!created) return 0;   // док уже на экране

            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Ui.Styles(app.Resources);   // общие подсказки и тонкие полосы прокрутки из kit.txt
            // Выключение, перезагрузка, сон и блокировка из меню приложений работают только в настоящем доке
            Session.Armed = !demo && !headless && !probe && shot == null;
            // Тема и «меньше движения» верхней полосы — для её снимков и записи
            bool lightBar = Arg(args, "--theme") == "light" || Array.IndexOf(args, "--light") >= 0;
            if ((shot != null || record != null) && Array.IndexOf(args, "--reduced") >= 0) Ui.ForceReducedMotion = true;
            if (record != null) { TopBarView.SceneLight = lightBar; return Recorder.Run(app, record, Arg(args, "--scene")); }
            // Окна-вопросы — только нарисовать: ни реестра, ни Проводника
            if (shot != null && Array.IndexOf(args, "--consent") >= 0) { ConsentView.Shot(shot, Array.IndexOf(args, "--light") >= 0, Arg(args, "--note")); return 0; }
            if (shot != null && Array.IndexOf(args, "--shellgone") >= 0) { ShellGoneView.Shot(shot, Array.IndexOf(args, "--light") >= 0, Arg(args, "--note")); return 0; }
            // Верхняя полоса — всегда с выдуманными данными: окна, хаб и Windows не трогаются
            if (shot != null && Array.IndexOf(args, "--topbar") >= 0)
            {
                double barScale;
                if (!double.TryParse(Arg(args, "--scale") ?? "2", NumberStyles.Float, CultureInfo.InvariantCulture, out barScale)) barScale = 2;
                TopBarView.Shot(shot, lightBar, barScale, Array.IndexOf(args, "--no-island") < 0, Arg(args, "--open"), over, Arg(args, "--at"), Array.IndexOf(args, "--swap") >= 0);
                return 0;
            }
            if (shot != null && Array.IndexOf(args, "--apps") >= 0)
            {
                // Меню приложений: выдуманный список или настоящий, собранный прямо сейчас; закреплённые — выдуманные
                // или те, что в state.json (файл только читается)
                List<AppEntry> pinned;
                if (demo) pinned = AppCatalog.DemoPinned();
                else
                {
                    var saved = new Store(stateDir ?? Store.DefaultDir);
                    saved.Load();
                    pinned = AppCatalog.FromDock(Logic.Group(saved.Pins, new List<WinInfo>(), false, Shell.NameOf), true);
                }
                AppMenuView.Shot(shot, demo ? AppCatalog.Demo() : AppCatalog.Scan(), pinned, Arg(args, "--query"));
                return 0;
            }
            var store = new Store(demo ? null : stateDir ?? Store.DefaultDir);
            if (dockView) { store.View = "dock"; store.Magnify = Array.IndexOf(args, "--magnify") >= 0; }
            if (!demo && !store.Load())
            {
                // Первый запуск: начинаем с того, что уже закреплено на панели задач Windows
                store.Pins = Shell.TaskbarPins();
                store.Save();
            }
            // Снимок над музыкой, календарём или погодой: в выдуманном доке этот виджет включён (по умолчанию его нет)
            if (demo && !string.IsNullOrEmpty(overWidget) && Array.IndexOf(Store.IslandKeys, WidgetList.Key(overWidget)) >= 0) store.Flags[WidgetList.Key(overWidget)] = true;
            // Док живёт весь день: случайная ошибка в одном щелчке не должна его ронять — записываем её и работаем дальше
            app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
            {
                e.Handled = true;
                try { if (store.Dir != null) File.AppendAllText(Path.Combine(store.Dir, "dock.log"), DateTime.Now.ToString("s") + " " + e.Exception + "\r\n"); } catch { }
            };

            if (!demo && !headless && shot == null)
            {
                // Прошлый запуск не отдал своё место внизу или вверху экрана (упал, его закрыли силой) — отдаём за него
                // (своё займём заново, когда окно появится)
                AppBar.Recover(store.Dir);
                TopAppBar.Recover(store.Dir);
                // Уборка за 0.7.x (Legacy.cs): спрятанная им панель задач, его окно трея, ответ на вопрос «на доработке».
                // Реестр (TabletPostureTaskbar) не трогается.
                List<string> undone = Legacy.Undo(store.Dir);
                if (undone.Count > 0) try { File.AppendAllText(Path.Combine(store.Dir, "dock.log"), DateTime.Now.ToString("s") + " уборка за 0.7.x: " + string.Join(", ", undone.ToArray()) + "\r\n"); } catch { }
                // Док падает или сеанс кончается: место внизу и вверху экрана освобождается сразу
                AppDomain.CurrentDomain.UnhandledException += delegate { TopAppBar.Remove(); AppBar.Remove(); };
                app.SessionEnding += delegate { TopAppBar.Remove(); AppBar.Remove(); };
            }
            DockWindow.Probing = probe;   // пятисекундный осмотр не задаёт вопрос про компактную панель
            var w = new DockWindow(demo, store, headless, Array.IndexOf(args, "--nohub") < 0);
            if (demo && Arg(args, "--bin") != null) w.DemoBin(Arg(args, "--bin"));
            int asking;
            if (demo && Arg(args, "--asking") != null && int.TryParse(Arg(args, "--asking"), out asking)) w.DemoAsk(asking);
            if (shot != null)
            {
                // Панель с окнами и перетаскивание рисуются только выдуманными: настоящие окна и закреплённое не трогаются
                int dragged = -1;
                if (!demo || Arg(args, "--drag") == null || !int.TryParse(Arg(args, "--drag"), out dragged)) dragged = -1;
                w.Shot(shot, hover, overWidget, Array.IndexOf(args, "--menu") >= 0 || dockOpen == "menu", demo && (Array.IndexOf(args, "--previews") >= 0 || dockOpen == "preview"), dragged, Array.IndexOf(args, "--out") >= 0);
                return 0;
            }

            w.Closed += delegate { app.Shutdown(); };
            if (!headless) w.Show();
            if (seconds > 0)
            {
                var stop = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
                stop.Tick += delegate { stop.Stop(); w.Quit(); };
                stop.Start();
            }
            if (probe)
            {
                // Секунду осматриваемся (окна, хаб), потом репетиция с выдуманным курсором — всего около пяти секунд на экране
                var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
                timer.Tick += delegate
                {
                    timer.Stop();
                    w.Rehearse(delegate(string rehearsal)
                    {
                        string line = w.Probe() + "\r\n" + rehearsal + "\r\n" + w.ProbeNames();
                        try { if (probeFile != null) File.WriteAllText(probeFile, line + "\r\n"); else Console.WriteLine(line); } catch { }
                        w.Quit();
                    });
                };
                timer.Start();
            }
            app.Run();
            // Место второму доку — сразу, даже если поток перезапуска Проводника ещё ждёт оболочку (ShellRestart): процесс
            // дождётся его, а новый док уже может запуститься
            if (mutex != null) { try { mutex.ReleaseMutex(); } catch { } mutex.Close(); }
            return 0;
        }

        // Рисует то, что на экран не выводилось, в файл PNG. scale — во сколько раз крупнее обычного.
        public static void Save(FrameworkElement root, double w, double h, double scale, string file)
        {
            root.Measure(new Size(w, h));
            root.Arrange(new Rect(0, 0, w, h));
            root.UpdateLayout();
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(w * scale), (int)(h * scale), 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
            bmp.Render(root);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using (var f = File.Create(file)) enc.Save(f);
        }
    }

    static class SelfTest
    {
        static int failed;
        static void Check(bool ok, string what) { if (!ok) { failed++; Console.Error.WriteLine("FAIL  " + what); } }
        static bool Near(double a, double b) { return Math.Abs(a - b) < 1e-6; }

        static WinInfo W(int hwnd, string path) { return new WinInfo { Hwnd = new IntPtr(hwnd), Title = "t" + hwnd, Path = path }; }

        public static int Run()
        {
            // ── Окна собираются в значки ──
            var pins = new List<Pin>
            {
                new Pin { Name = "Notes", Path = @"C:\Apps\Notes\notes.exe" },
                new Pin { Name = "Chat", Path = @"C:\Users\u\AppData\Local\Chat\Update.exe", Args = "--processStart Chat.exe" },
                new Pin { Name = "Idle", Path = @"C:\Apps\Idle\idle.exe" },
                new Pin { Name = "Notes again", Path = @"c:\apps\notes\NOTES.EXE" }
            };
            var wins = new List<WinInfo>
            {
                W(1, @"C:\Tools\term.exe"),
                W(2, @"C:\Apps\Notes\Notes.exe"),
                W(3, @"C:\Users\u\AppData\Local\Chat\app-1.0.9\Chat.exe"),
                W(4, @"C:\Tools\TERM.exe"),
                W(5, @"C:\Apps\Notes\notes.exe"),
                new WinInfo { Hwnd = new IntPtr(6), Title = "Calc", Path = @"C:\Windows\System32\ApplicationFrameHost.exe", Key = "frame|calc", Label = "Calc" },
                new WinInfo { Hwnd = new IntPtr(7), Title = "x", Path = null }
            };
            Func<string, string> nameOf = delegate(string p) { return "name:" + Path.GetFileName(p).ToLowerInvariant(); };
            var items = Logic.Group(pins, wins, true, nameOf);
            Check(items.Count == 5, "three pins (duplicate dropped) and two running groups, got " + items.Count);
            Check(items.Count == 5 && items[0].Name == "Notes" && items[0].Pinned && items[0].Windows.Count == 2 && items[0].Windows[0] == new IntPtr(2), "pinned app collects its windows in z-order, path compared without case");
            Check(items.Count == 5 && items[1].Name == "Chat" && items[1].Running, "a pin made through Update.exe --processStart recognises the real program");
            Check(items.Count == 5 && items[2].Name == "Idle" && !items[2].Running, "a pin with no windows is not running");
            Check(items.Count == 5 && !items[3].Pinned && items[3].Name == "name:term.exe" && items[3].Windows.Count == 2 && items[3].CanPin, "two windows of one unpinned program make one item");
            Check(items.Count == 5 && items[4].Name == "Calc" && !items[4].CanPin, "a Store app frame is named by its title and cannot be pinned by file");
            var onlyPins = Logic.Group(pins, wins, false, nameOf);
            Check(onlyPins.Count == 3 && onlyPins[0].Running && onlyPins[1].Running, "with running apps hidden only pins stay, and they still know they run");
            Check(!Logic.PinMatches(pins[1], @"C:\Users\u\AppData\Local\Other\app-1\Chat.exe") && !Logic.PinMatches(pins[1], @"C:\Users\u\AppData\Local\Chat\app-1\Other.exe"), "Update.exe pin does not claim other programs");
            Check(Logic.Signature(items) == Logic.Signature(Logic.Group(pins, wins, true, nameOf)), "same windows — same signature, nothing to redraw");
            wins.RemoveAt(2);
            Check(Logic.Signature(items) != Logic.Signature(Logic.Group(pins, wins, true, nameOf)), "a program closed — signature changes");

            // ── Щелчок ──
            IntPtr target;
            Check(Logic.Decide(items[2], new IntPtr(2), out target) == Click.Launch, "not running — launch");
            Check(Logic.Decide(items[0], new IntPtr(1), out target) == Click.Activate && target == new IntPtr(2), "running, another window ahead — bring the most recent one forward");
            Check(Logic.Decide(items[1], new IntPtr(3), out target) == Click.Minimize && target == new IntPtr(3), "its only window is already ahead — minimise that very window");
            Check(Logic.Decide(items[0], new IntPtr(2), out target) == Click.Activate && target == new IntPtr(5), "two windows, the top one ahead — go to the other one instead of minimising");
            Check(Logic.Decide(items[0], new IntPtr(5), out target) == Click.Activate && target == new IntPtr(2), "two windows, the lower one ahead — go to the other one");
            var many = new DockItem { Key = "m", Name = "Many" };
            foreach (int h in new int[] { 11, 12, 13 }) many.Windows.Add(new IntPtr(h));
            Check(Logic.Decide(many, new IntPtr(99), out target) == Click.Activate && target == new IntPtr(11), "three windows, another app ahead — the most recent one comes forward");
            string round = "";
            for (int i = 0; i < 4; i++)
            {
                // Каждый щелчок выводит окно вперёд: оно встаёт первым в списке, как сделала бы Windows
                Click c = Logic.Decide(many, many.Windows[0], out target);
                round += (c == Click.Activate ? "" : "?") + target + " ";
                many.Windows.Remove(target);
                many.Windows.Insert(0, target);
            }
            Check(round == "13 12 11 13 ", "clicks walk through all three windows in a circle, got " + round);
            Check(Logic.Shorten("  Короткий  ", 20) == "Короткий" && Logic.Shorten("Очень длинный заголовок окна", 12) == "Очень длинн…" && Logic.Shorten(null, 5) == "" && Logic.Shorten("abc def ghi", 5) == "abc…", "a long window title is cut with «…»");
            var players = new List<DockItem>
            {
                new DockItem { Key = "a", Name = "Браузер", Path = @"C:\b\chrome.exe" },
                new DockItem { Key = "b", Name = "Spotify", Path = @"C:\s\Spotify.exe" },
                new DockItem { Key = "c", Name = "Музыка Яндекс", Path = @"C:\y\ym.exe" }
            };
            Check(Logic.Player(players, "Spotify") == null, "a player with no window cannot be brought forward");
            foreach (DockItem p in players) p.Windows.Add(new IntPtr(1));
            Check(Logic.Player(players, "Spotify") == players[1] && Logic.Player(players, "spotify.exe") == players[1] && Logic.Player(players, "CHROME.EXE") == players[0], "the player is found by its name or its file");
            Check(Logic.Player(players, "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify") == players[1] && Logic.Player(players, "музыка") == players[2], "…and by a longer id that contains it, or a part of its name");
            Check(Logic.Player(players, "") == null && Logic.Player(players, null) == null && Logic.Player(players, "Winamp") == null && Logic.Player(null, "x") == null, "no player in the dock — nothing to bring forward");
            // ── Игра или видео на весь экран: общее правило семьи (FullScreen в Family.cs) и когда док уходит ──
            Check(FullScreen.Is(0, 0, 1920, 1080, 0, 0, 1920, 1080, false, false, false), "a borderless window exactly over its monitor is fullscreen");
            Check(!FullScreen.Is(-8, -8, 1928, 1088, 0, 0, 1920, 1080, true, true, true) && !FullScreen.Is(0, 0, 1920, 1080, 0, 0, 1920, 1080, false, true, false), "a maximised window is not, with a caption or without (Discord, Steam when the taskbar is hidden)");
            Check(!FullScreen.Is(0, 0, 1920, 1040, 0, 0, 1920, 1080, false, false, false) && !FullScreen.Is(0, 0, 1920, 1080, 0, 0, 1920, 1080, false, false, true), "a window that leaves the taskbar visible or has a sizing frame is not");
            Check(FullScreen.Is(1920, 0, 4480, 1440, 1920, 0, 4480, 1440, false, false, false), "a game on the second monitor counts by its own monitor");
            Check(FamilyRules.GameAway(false, false, true, -1, true) && !FamilyRules.GameAway(false, true, false, 100, true), "without core.txt the dock follows its own check and ignores a stale word from core.txt");
            Check(FamilyRules.GameAway(true, true, false, -1, true) && FamilyRules.GameAway(true, true, false, 99999, true) && !FamilyRules.GameAway(true, false, false, 10, true), "with core.txt its core.family.game decides");
            Check(FamilyRules.GameAway(true, false, true, 0, true) && FamilyRules.GameAway(true, false, true, FamilyRules.GameGraceMs - 1, true), "right after the foreground window changed the dock steps aside on its own check, before core.txt has spoken");
            Check(!FamilyRules.GameAway(true, false, true, FamilyRules.GameGraceMs, true) && !FamilyRules.GameAway(true, false, true, -1, true) && FamilyRules.GameGraceMs <= 5000, "after a few seconds only core.txt keeps it away; with no switch seen, its word alone");
            Check(!FamilyRules.GameAway(true, true, true, 0, false) && !FamilyRules.GameAway(true, true, false, -1, false) && !FamilyRules.GameAway(false, false, true, -1, false), "a game on another monitor does not move the dock off the main one — with core.txt or without");
            Check(Win.OnDockScreen(IntPtr.Zero), "no window ahead: the monitor check does not stand in the way, the full-screen rule alone decides");

            // ── Закрепление переживает перезапуск ──
            string dir = Path.Combine(Path.GetTempPath(), "dock.txt-test-" + System.Diagnostics.Process.GetCurrentProcess().Id);
            try
            {
                var a = new Store(dir);
                Check(!a.Load(), "no file yet — first run");
                a.Pins.Add(new Pin { Name = "Чат", Path = @"C:\Chat\Update.exe", Link = @"C:\l\Chat.lnk", Args = "--processStart Chat.exe", Icon = @"C:\Chat\app.ico,0" });
                a.PinItem(items[3]);
                a.PinItem(items[3]);
                a.PinItem(items[4]);
                a.Apply("autoHide", true);
                a.Apply("size", 61.4);
                a.Apply("view", "topbar");
                var b = new Store(dir);
                Check(b.Load(), "state file is read back");
                Check(b.Pins.Count == 2 && b.Pins[0].Name == "Чат" && b.Pins[0].Link == @"C:\l\Chat.lnk" && b.Pins[0].Args == "--processStart Chat.exe" && b.Pins[0].Icon == @"C:\Chat\app.ico,0", "a pin keeps its name, link, arguments and icon");
                Check(b.Pins.Count == 2 && b.Pins[1].Path == @"C:\Tools\term.exe" && b.Pins[1].Name == "name:term.exe", "pinning a running app once adds it once; a Store frame is not pinned");
                Check(b.AutoHide && !b.Magnify && b.ShowRunning && b.Size == 61, "settings are read back (the dock's own are kept for its return)");
                Check(b.View == "topbar" && b.TopBar && !b.DockView, "the top bar choice is read back");
                File.WriteAllText(Path.Combine(dir, "state.json"), "{\"settings\":{\"replaceTaskbar\":true,\"bar\":\"dock\",\"winKey\":true,\"view\":\"dock\"}}");
                var old = new Store(dir);
                old.Load();
                Check(old.View == "none" && !old.DockView && !old.TopBar, "settings of 0.7 (dock.txt in place of the taskbar, the Windows key, the dock view) bring nothing back: only the Windows taskbar");
                string bJson = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(b.Describe());
                Check(bJson.Contains("\"view\"") && bJson.Contains("\"taskbar\""), "core.txt sees the view and the Windows taskbar choice");
                b.UnpinItem(new DockItem { Path = @"c:\tools\TERM.exe" });
                var c = new Store(dir);
                c.Load();
                Check(c.Pins.Count == 1 && c.Pins[0].Name == "Чат", "unpinning removes exactly that app");
                File.WriteAllText(Path.Combine(dir, "state.json"), "{ not json");
                Check(!new Store(dir).Load(), "a broken file reads as a first run instead of crashing");
                var none = new Store(null);
                none.PinItem(items[3]);
                none.Save();
                Check(none.Pins.Count == 1 && !none.Load(), "demo store keeps pins in memory and touches no disk");

                // ── Перетаскивание: порядок закреплённого ──
                var order = new List<string> { "a", "b", "c", "d" };
                Check(Logic.Move(order, 0, 2) && string.Join("", order.ToArray()) == "bcad", "moving right puts the item at the new place, got " + string.Join("", order.ToArray()));
                Check(Logic.Move(order, 3, 0) && string.Join("", order.ToArray()) == "dbca", "moving left too");
                Check(!Logic.Move(order, 1, 1) && !Logic.Move(order, 9, 0) && !Logic.Move(order, -1, 0) && !Logic.Move<string>(null, 0, 1) && string.Join("", order.ToArray()) == "dbca", "moving nowhere or from nowhere changes nothing");
                Check(Logic.Move(order, 0, 99) && string.Join("", order.ToArray()) == "bcad", "a place past the end is the last place");
                Check(!Logic.DragStarts(0, 0) && !Logic.DragStarts(4, 4) && !Logic.DragStarts(6, 0) && Logic.DragStarts(7, 0) && Logic.DragStarts(-5, 5), "a press becomes a drag only after about six points of movement");
                Check(!Logic.DragOut(72, 48) && Logic.DragOut(73, 48) && !Logic.DragOut(-20, 48), "an icon is dragged out when the cursor is more than 1.5 icon heights above the dock");
                double[] cellL = { 0, 56, 112, 168 }, cellR = { 56, 112, 168, 224 };
                Check(Logic.DropIndex(cellL, cellR, 30, 0, 6) == 0 && Logic.DropIndex(cellL, cellR, 130, 0, 6) == 2 && Logic.DropIndex(cellL, cellR, -50, 2, 6) == 0 && Logic.DropIndex(cellL, cellR, 999, 0, 6) == 3, "the drop place is the cell under the icon, clamped to the pinned ones");
                Check(Logic.DropIndex(cellL, cellR, 115, 1, 6) == 1 && Logic.DropIndex(cellL, cellR, 119, 1, 6) == 2 && Logic.DropIndex(cellL, cellR, 52, 1, 6) == 1 && Logic.DropIndex(cellL, cellR, 49, 1, 6) == 0, "at a cell border the icon keeps its place until the border is clearly crossed");
                Check(Logic.DropIndex(new double[0], new double[0], 5, 0, 6) == -1 && Logic.DropIndex(null, null, 5, 0, 6) == -1, "nothing pinned — nowhere to drop");
                var mv = new Store(dir);
                mv.Pins.Add(new Pin { Name = "A", Path = @"C:\a\a.exe" });
                mv.Pins.Add(new Pin { Name = "B", Path = @"C:\b\b.exe" });
                mv.Pins.Add(new Pin { Name = "C", Path = @"C:\c\c.exe" });
                Check(mv.Move(2, 0) && !mv.Move(1, 1) && !mv.Move(7, 0), "the store moves a pin and refuses a move that changes nothing");
                var mv2 = new Store(dir);
                mv2.Load();
                Check(mv2.Pins.Count == 3 && mv2.Pins[0].Name == "C" && mv2.Pins[1].Name == "A" && mv2.Pins[2].Name == "B", "the new order of pins survives a restart");
                Check(mv2.AutoHide == mv.AutoHide && mv2.Size == mv.Size, "moving a pin keeps the settings");

                // ── Приложения из Магазина: закрепление по идентификатору ──
                const string calc = "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App";
                var storeWins = new List<WinInfo>
                {
                    new WinInfo { Hwnd = new IntPtr(21), Title = "Калькулятор", Path = @"C:\Program Files\WindowsApps\Microsoft.WindowsCalculator_11.2405.2.0_x64__8wekyb3d8bbwe\CalculatorApp.exe", App = calc, Label = "Калькулятор" },
                    new WinInfo { Hwnd = new IntPtr(22), Title = "Калькулятор", Path = @"C:\Windows\System32\ApplicationFrameHost.exe", App = calc.ToUpperInvariant(), Label = "Калькулятор", Loose = true },
                    new WinInfo { Hwnd = new IntPtr(23), Title = "Unknown", Path = @"C:\Windows\System32\ApplicationFrameHost.exe", Key = "frame|unknown", Label = "Unknown", Loose = true },
                    W(24, @"C:\Tools\term.exe")
                };
                var storeItems = Logic.Group(new List<Pin>(), storeWins, true, nameOf);
                Check(storeItems.Count == 3 && storeItems[0].App == calc && storeItems[0].Windows.Count == 2 && storeItems[0].Name == "Калькулятор" && storeItems[0].CanPin, "windows of a Store app are grouped by its id — a minimised frame included — and it can be pinned");
                Check(storeItems.Count == 3 && storeItems[0].Exe != null && storeItems[0].Exe.EndsWith("CalculatorApp.exe") && Logic.ExeOf(storeItems[0]) == "calculatorapp.exe", "a Store app is known to the unread counters by its real file");
                Check(storeItems.Count == 3 && !storeItems[1].CanPin && storeItems[1].App == null && storeItems[2].App == null && storeItems[2].CanPin, "a frame that names no app still cannot be pinned; ordinary programs are untouched");
                var sp = new Store(dir);
                sp.Load();
                sp.PinItem(storeItems[0]);
                sp.PinItem(storeItems[0]);
                var sp2 = new Store(dir);
                sp2.Load();
                Pin calcPin = sp2.Pins.Find(delegate(Pin p) { return p.App != null; });
                Check(sp2.Pins.Count == 4 && calcPin != null && calcPin.App == calc && calcPin.Path == Logic.AppsFolder + calc && calcPin.Name == "Калькулятор", "a pinned Store app keeps its id and name after a restart, and is pinned once");
                var afterUpdate = new List<WinInfo> { new WinInfo { Hwnd = new IntPtr(31), Title = "Калькулятор", Path = @"C:\Program Files\WindowsApps\Microsoft.WindowsCalculator_12.0.0.0_x64__8wekyb3d8bbwe\CalculatorApp.exe", App = calc } };
                var pinnedStore = Logic.Group(sp2.Pins, afterUpdate, true, nameOf);
                DockItem calcItem = pinnedStore.Find(delegate(DockItem i) { return i.App == calc; });
                Check(pinnedStore.Count == 4 && calcItem != null && calcItem.Pinned && calcItem.Running && calcItem.Key == storeItems[0].Key && calcItem.Name == "Калькулятор", "the pin finds its window after the app was updated (another folder), and keeps the same place in the dock");
                var idle = Logic.Group(sp2.Pins, new List<WinInfo>(), true, nameOf).Find(delegate(DockItem i) { return i.App == calc; });
                Check(idle != null && !idle.Running && idle.Path == Logic.AppsFolder + calc, "a pinned Store app that is not running is launched by its id");
                sp2.UnpinItem(calcItem);
                var sp3 = new Store(dir);
                sp3.Load();
                Check(sp3.Pins.Count == 3 && !sp3.Pins.Exists(delegate(Pin p) { return p.App != null; }), "unpinning a Store app removes exactly it");
                // Файл прежней версии: о приложениях из Магазина он не знает
                File.WriteAllText(Path.Combine(dir, "state.json"), "{\"pins\":[{\"name\":\"Notes\",\"path\":\"C:\\\\Apps\\\\Notes\\\\notes.exe\"},{\"name\":\"Чат\",\"path\":\"C:\\\\Chat\\\\Update.exe\",\"link\":\"C:\\\\l\\\\Chat.lnk\",\"args\":\"--processStart Chat.exe\",\"icon\":\"C:\\\\Chat\\\\app.ico,0\"}],\"settings\":{\"autoHide\":true,\"size\":40,\"bar\":\"both\"}}");
                var legacy = new Store(dir);
                Check(legacy.Load() && legacy.Pins.Count == 2 && legacy.Pins[0].Path == @"C:\Apps\Notes\notes.exe" && legacy.Pins[0].App == null && legacy.Pins[1].Link == @"C:\l\Chat.lnk" && legacy.Pins[1].Args == "--processStart Chat.exe" && legacy.Pins[1].App == null && legacy.AutoHide && legacy.Size == 40, "a state file written before Store apps reads as before");
                legacy.Save();
                Check(!File.ReadAllText(Path.Combine(dir, "state.json")).Contains("\"app\""), "…and ordinary pins are written back without the new field");
                File.WriteAllText(Path.Combine(dir, "state.json"), "{\"pins\":[{\"name\":\"Calc\",\"app\":\"" + calc + "\"},{\"name\":\"Term\",\"path\":\"shell:AppsFolder\\\\Microsoft.WindowsTerminal_8wekyb3d8bbwe!App\"},{\"name\":\"Empty\"}]}");
                var loose = new Store(dir);
                Check(loose.Load() && loose.Pins.Count == 2 && loose.Pins[0].Path == Logic.AppsFolder + calc && loose.Pins[1].App == "Microsoft.WindowsTerminal_8wekyb3d8bbwe!App", "a Store pin is understood from its id alone or from its path alone; a pin with neither is dropped");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }

            // ── Увеличение под курсором ──
            Check(Near(Magnify.Scale(0, 100, 1.5), 1.5), "the icon under the cursor is at full scale");
            Check(Near(Magnify.Scale(100, 100, 1.5), 1) && Near(Magnify.Scale(250, 100, 1.5), 1), "far icons are not scaled");
            Check(Near(Magnify.Scale(-40, 100, 1.5), Magnify.Scale(40, 100, 1.5)), "scale is symmetric");
            Check(Magnify.Scale(20, 100, 1.5) > Magnify.Scale(60, 100, 1.5) && Magnify.Scale(60, 100, 1.5) > 1, "scale falls off with distance");
            double[] rest = { 48, 48, 1, 48, 48 }, ones = { 1, 1, 1, 1, 1 };
            double from, to;
            double[] left = Magnify.Layout(rest, ones, 8, 77, out from, out to);
            Check(Near(from, 0) && Near(to, 4 * 56 + 9) && Near(left[0], 4) && Near(left[1], 60) && Near(left[2], 116) && Near(left[3], 125), "at rest icons stand in a row with even gaps");
            double[] big = { 1.2, 1.5, 1, 1.3, 1 };
            foreach (double u in new double[] { 0, 30, 84, 115, 150, 233 })
            {
                // Точка ряда, которая в покое была под курсором, остаётся под ним
                left = Magnify.Layout(rest, big, 8, u, out from, out to);
                double a = 0, at = double.NaN;
                for (int i = 0; i < rest.Length; i++)
                {
                    double rw = rest[i] + 8;
                    if (u <= a + rw || i == rest.Length - 1) { at = left[i] - 4 + (u - a) / rw * (rest[i] * big[i] + 8); break; }
                    a += rw;
                }
                Check(Near(at, u), "the point under the cursor stays under it (u=" + u + ", got " + at + ")");
                Check(Near(to - from, 48 * 1.2 + 48 * 1.5 + 1 + 48 * 1.3 + 48 + 5 * 8), "the row grows by exactly what the icons gained");
                bool ordered = true;
                for (int i = 1; i < left.Length; i++) if (left[i] < left[i - 1] + rest[i - 1] * big[i - 1] + 8 - 1e-6) ordered = false;
                Check(ordered, "magnified icons never overlap");
            }
            left = Magnify.Layout(new double[0], new double[0], 8, 10, out from, out to);
            Check(left.Length == 0 && Near(to - from, 0), "an empty dock lays out to nothing");
            // ── Значок появляется и уходит: его ячейка растёт от нуля, соседи раздвигаются ──
            double[] cells = Magnify.Cells(new double[] { 56, 0, 56 }, new double[] { 56, 0, 56 }, 56, out from, out to);
            Check(Near(cells[0], 0) && Near(cells[1], 56) && Near(cells[2], 56) && Near(to - from, 112) && !double.IsNaN(from), "a slot that has not grown yet takes no room and breaks nothing");
            cells = Magnify.Cells(new double[] { 56, 28, 56 }, new double[] { 56, 28, 56 }, 0, out from, out to);
            Check(Near(cells[2], 84) && Near(to - from, 140), "a half-grown slot takes half its room");
            cells = Magnify.Cells(new double[] { 0, 0 }, new double[] { 0, 0 }, 5, out from, out to);
            Check(Near(to - from, 0) && !double.IsNaN(cells[0]) && !double.IsNaN(cells[1]), "all slots at zero width lay out without dividing by zero");
            var tw = new Tween(1);
            Check(Near(tw.Value(0), 1) && !tw.Running, "a tween at rest holds its value");
            tw.Go(0.92, 1000, 70);
            Check(tw.Running && Near(tw.Value(1000), 1) && tw.Value(1035) < 0.94 && tw.Value(1035) > 0.92 && Near(tw.Value(1070), 0.92) && !tw.Running, "press: most of the way down in half the time, exactly there at the end");
            tw.Go(1, 2000, 220);
            double mid = tw.Value(2050);
            tw.Go(0.92, 2050, 70);
            Check(Near(tw.Value(2050), mid) && mid > 0.92 && mid < 1, "a tween interrupted half-way continues from where it was, without a jump");
            tw.Set(0.5);
            tw.Go(0.5, 3000, 100);
            Check(!tw.Running && Near(tw.Value(3050), 0.5) && Near(tw.Target, 0.5), "going to where it already is starts nothing");
            Check(Near(Tween.Ease(0), 0) && Near(Tween.Ease(1), 1) && Tween.Ease(0.3) > 0.8 && Tween.Ease(0.2) < Tween.Ease(0.4), "the ease starts fast and brakes softly");
            Check(Near(Tween.Bounce(0, 560), 0) && Near(Tween.Bounce(280, 560), 1) && Tween.Bounce(560, 560) < 1e-9 && Near(Tween.Bounce(840, 560), 1) && Near(Tween.Bounce(-5, 560), 0), "a launch bounce goes up and comes back once per cycle");

            double x = 0, v = 0;
            for (int i = 0; i < 20; i++) Magnify.Spring(ref x, ref v, 1, Tokens.Motion.SpringShapeStiffness, Tokens.Motion.SpringShapeDamping, 1.0 / 60);
            Check(x > 0.6 && x < 1.2, "the spring is most of the way in a third of a second, got " + x);
            double tx = x, tv = v;
            Magnify.Spring(ref tx, ref tv, 0, Tokens.Motion.SpringShapeStiffness, Tokens.Motion.SpringShapeDamping, 1.0 / 60);
            Check(Math.Abs(tx - x) < 0.1, "turning the spring back does not jump");
            for (int i = 0; i < 180; i++) Magnify.Spring(ref x, ref v, 1, Tokens.Motion.SpringShapeStiffness, Tokens.Motion.SpringShapeDamping, 1.0 / 60);
            Check(Math.Abs(x - 1) < 0.001 && Math.Abs(v) < 0.01, "the spring settles");

            // ── Настройки для core.txt: только то, что в 0.8 работает ──
            var s = new Store(null);
            var d = s.Describe();
            var groups = d["groups"] as object[];
            Check(groups != null && groups.Length == 3 && (string)((Dictionary<string, object>)groups[1])["title"] == "Панель задач Windows" && (string)((Dictionary<string, object>)groups[2])["title"] == "Верхняя полоса",
                "three groups: autostart, «Панель задач Windows» and «Верхняя полоса»");
            string described = DescribedKeys(s);
            Check(described == "autostart taskbar restartExplorer view ", "a new install shows exactly autostart, the Windows taskbar, the Explorer restart and the view, got " + described);
            var auto = Described(s, "autostart");
            Check(auto != null && (string)auto["label"] == "Запускать вместе с Windows" && (string)auto["section"] == "startup" && !(bool)auto["value"], "«Запускать вместе с Windows» goes to «Общие» → «Запуск и обновления» in core.txt and is off by default");
            var tb = Described(s, Store.TaskbarKey);
            string tbOptions = Options(tb);
            Check(tb != null && Store.TaskbarKey == "taskbar" && (string)tb["type"] == "choice" && (string)tb["label"] == "Панель задач" && tbOptions == "compact=Компактная|default=Обычная|" && (string)tb["value"] == "default" && !tb.ContainsKey("section"),
                "«Панель задач»: «Компактная» or «Обычная», read from Windows (in a self-test from memory: «default»), got " + tbOptions);
            Check(((string)tb["hint"]).Contains("Проводник перезапустится") && ((string)tb["hint"]).Contains("открытые папки закроются"), "its hint says Explorer restarts and open folders close");
            var restartBtn = Described(s, Store.RestartKey);
            Check(restartBtn != null && Store.RestartKey == "restartExplorer" && (string)restartBtn["type"] == "action" && (string)restartBtn["label"] == "Перезапустить Проводник"
                && (string)restartBtn["button"] == "Перезапустить" && ((string)restartBtn["hint"]).Length > 0 && !restartBtn.ContainsKey("value"), "…and «Перезапустить Проводник», an action button (settings.run restartExplorer)");
            bool buttonRefused = false;
            try { s.Apply(Store.RestartKey, true); } catch { buttonRefused = true; }
            Check(buttonRefused, "the restart button is not a setting: settings.set refuses it");
            var viewItem = Described(s, "view");
            string viewOptions = Options(viewItem);
            Check(viewItem != null && (string)viewItem["type"] == "choice" && (string)viewItem["label"] == "Вид" && (string)viewItem["value"] == "none" && viewOptions == "none=Только панель Windows|topbar=Верхняя полоса|",
                "«Вид»: only the Windows taskbar (the default) or the top bar next to it; the dock is not offered, got " + viewOptions);
            var withBar = new Store(null) { View = "topbar" };
            described = DescribedKeys(withBar);
            Check(described == "autostart taskbar restartExplorer view topBarAutoHide bin ", "with the top bar on: its auto-hide and its bin too, got " + described);
            var binItem = Described(withBar, "bin");
            Check(binItem != null && (string)binItem["label"] == "Корзина на полосе" && ((string)binItem["hint"]).Contains("Нужна metla.txt") && !((string)binItem["hint"]).Contains("брошенные"), "the bin switch describes the top bar's bin (no files dropped on it there)");
            string all = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(d) + new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(withBar.Describe());
            Check(!all.Contains("доработк") && !all.Contains("restoreWindows") && !all.Contains("\"bar\"") && !all.Contains("winKey") && !all.Contains("widget") && !all.Contains("magnify") && !all.Contains("\"size\"") && !all.Contains("..."),
                "nothing «на доработке», no «Вернуть панель задач Windows», no settings of the bottom bar, the Windows key or the dock that is not on screen");
            string sections = "";
            foreach (object g in (object[])withBar.Describe()["groups"])
                foreach (Dictionary<string, object> it in (object[])((Dictionary<string, object>)g)["items"]) if (it.ContainsKey("section")) sections += it["key"] + ":" + it["section"] + " ";
            Check(sections == "autostart:startup ", "only autostart moves to a shared page of core.txt, got " + sections);
            string json = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(d);
            Check(json.StartsWith("{\"groups\":[{\"title\":\"\",\"items\":[{\"key\":\"autostart\",\"type\":\"switch\""), "the description serialises the way the protocol shows it");
            // Настройки дока и его виджетов не показываются, но принимаются и хранятся: пригодятся ему в 0.9
            s.Apply("magnify", false);
            s.Apply("size", 100);
            Check(!s.Magnify && s.Size == 72, "settings.set applies, size is kept within limits");
            s.Apply("size", 40m);
            Check(s.Size == 40, "a number arrives in whatever numeric type the parser picked");
            bool refused = false;
            try { s.Apply("nope", true); } catch { refused = true; }
            Check(refused, "an unknown key is refused");
            refused = false;
            try { s.Apply("autoHide", "yes"); } catch { refused = true; }
            Check(refused && !s.AutoHide, "a switch does not take text");
            refused = false;
            try { s.Apply("size", "big"); } catch { refused = true; }
            Check(refused && s.Size == 40, "a slider does not take text");
            s.Apply("widgetVolume", false);
            s.Apply("badges", false);
            s.Apply("widgetMusic", true);
            Check(!s.On("widgetVolume") && !s.On("badges") && s.On("widgetClock") && s.On("widgetMusic") && !s.On("widgetWeather"), "settings.set switches widgets and the counters off, and an island widget back on");
            refused = false;
            try { s.Apply("widgetClock", 1); } catch { refused = true; }
            Check(refused && s.On("widgetClock"), "a widget switch does not take a number");
            // ── Запуск вместе с Windows: в проверке реестр не трогается ──
            Check(!Autostart.Live, "the self-test never writes the Windows registry");
            Check(Autostart.Command(@"C:\Users\u\dev.txt\dock\Dock.exe") == "\"C:\\Users\\u\\dev.txt\\dock\\Dock.exe\"" && Autostart.Name == "Dock" && Autostart.RunKey == @"Software\Microsoft\Windows\CurrentVersion\Run",
                "the Run entry is «Dock» with the full path in quotes — the form core.txt looks for when it moves the program");
            s.Apply("autostart", true);
            Check(Autostart.IsOn() && FirstItem(s, "autostart"), "settings.set autostart=true switches it on and the description shows it");
            refused = false;
            try { s.Apply("autostart", "yes"); } catch { refused = true; }
            Check(refused && Autostart.IsOn(), "the autostart switch does not take text");
            s.Apply("autostart", false);
            Check(!Autostart.IsOn() && !FirstItem(s, "autostart"), "…and off again");
            // ── Виды: «Только панель Windows» и «Верхняя полоса» рядом с ней; док вернётся позже ──
            Check(s.View == "none" && !s.TopBar && !s.DockView, "a new install: only the Windows taskbar, no top bar, no dock");
            Check(Presence.Away(false, s.DockView), "…so the dock window stays away");
            string message = null;
            try { s.Apply("view", "dock"); } catch (Exception e) { message = e.Message; }
            Check(message == Store.DockLater && message == "Док вернётся в одной из следующих версий" && s.View == "none", "settings.set view=dock is refused with a short reason, got " + message);
            foreach (string gone in new[] { "compact", "panel", "bottom", "" })
            {
                refused = false;
                try { s.Apply("view", gone); } catch { refused = true; }
                Check(refused && s.View == "none", "settings.set view=" + gone + " is refused: not a view of 0.8");
            }
            s.Apply("view", "topbar");
            Check(s.View == "topbar" && s.TopBar && !s.DockView, "settings.set view=topbar turns the top bar on");
            s.Apply("view", "none");
            Check(s.View == "none" && !s.TopBar, "…and view=none turns it off");
            foreach (string gone in new[] { "bar", "winKey", "topBar", "replaceTaskbar", "restoreWindows" })
            {
                message = null;
                try { s.Apply(gone, true); } catch (Exception e) { message = e.Message; }
                Check(message == "такой настройки нет", "settings of 0.7 are gone: settings.set " + gone + " — «такой настройки нет», got " + message);
            }
            Check(Store.Views.Length == 3 && Store.Offered.Length == 2 && Store.Offered[0] == "none" && Store.Offered[1] == "topbar" && Array.IndexOf(Store.Views, "dock") >= 0, "three views known (the dock kept for its return), two offered");
            Check(Store.ViewFrom("compact") == "none" && Store.ViewFrom("panel") == "none" && Store.ViewFrom("dock") == "none" && Store.ViewFrom("topBar") == "none" && Store.ViewFrom(null) == "none" && Store.ViewFrom("nonsense") == "none" && Store.ViewFrom("topbar") == "topbar",
                "a view of 0.7 (compact, panel, dock) or nonsense reads as «none»; topbar stays");
            Check(Store.ViewFrom("topbar", false) == "none" && Store.ViewFrom("topbar", true) == "topbar" && Store.ViewFrom("dock", true) == "none",
                "a stored «topbar» without the 0.8 mark is the 0.7.x bar (a taskbar replacement): it reads as «none»; with the mark it stays");
            TaskbarChecks();
            ShellChecks.Run(Check);
            ViewChecks();
            More();
            TopBarChecks();
            var apps = DockHub.Apps(items);
            Check(apps.Length == 5 && (string)((Dictionary<string, object>)apps[0])["name"] == "Notes" && (bool)((Dictionary<string, object>)apps[0])["running"] && !(bool)((Dictionary<string, object>)apps[2])["running"], "dock.apps lists name, path and running");
            // --record: сцена по имени, без имени — hero, незнакомая — нет; путь курсора идёт от точки к точке
            Check(Recorder.SceneName(null) == "hero" && Recorder.SceneName("bin") == "bin" && Recorder.SceneName("topbar") == "topbar" && Recorder.SceneName("dock") == null, "record scene names");
            Point rp = Recorder.Track(50, 0, 0, 0, 100, 10, 20), rs = Recorder.Track(-5, 0, 0, 0, 100, 10, 20), re = Recorder.Track(500, 0, 0, 0, 100, 10, 20);
            Check(Near(rp.X, 5) && Near(rp.Y, 10) && Near(rs.X, 0) && Near(re.Y, 20), "record cursor track");

            Console.WriteLine(failed == 0 ? "all passed" : failed + " failed");
            return failed == 0 ? 0 : 1;
        }

        // Три вида: настройка и переход с прежнего переключателя; «Панель» — развернуть и свернуть, место у Windows, полоски
        static void ViewChecks()
        {
            // ── Прежние файлы ──
            string dir = Path.Combine(Path.GetTempPath(), "docktest_view_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string f = Path.Combine(dir, "state.json");
                File.WriteAllText(f, "{\"settings\":{\"topBar\":true}}");
                var a = new Store(dir); a.Load();
                Check(a.View == "none", "a file with the old top bar switch (0.6) opens with only the Windows taskbar");
                File.WriteAllText(f, "{\"settings\":{\"topBar\":false,\"bar\":\"both\"}}");
                var b = new Store(dir); b.Load();
                Check(b.View == "none", "a file from before the views opens with only the Windows taskbar: the old dock is not brought back");
                foreach (string stored in new[] { "compact", "panel", "dock", "nonsense" })
                {
                    File.WriteAllText(f, "{\"settings\":{\"view\":\"" + stored + "\",\"bar\":\"dock\"}}");
                    var r = new Store(dir); r.Load();
                    Check(r.View == "none" && !r.DockView && !r.TopBar, "a stored view «" + stored + "» is read as «none», and bar=dock brings nothing back");
                }
                File.WriteAllText(f, "{\"settings\":{\"view\":\"topbar\"}}");
                var t = new Store(dir); t.Load();
                Check(t.View == "none" && !t.TopBar, "a top bar stored by 0.7.x (it replaced the Windows taskbar) comes back off");
                File.WriteAllText(f, "{\"settings\":{\"view\":\"topbar\",\"" + Store.ViewMark + "\":true}}");
                var t8 = new Store(dir); t8.Load();
                Check(t8.View == "topbar" && t8.TopBar, "a top bar stored by 0.8 stays on");
                b.Save();
                var c = new Store(dir); c.Load();
                Check(c.View == "none", "the chosen view is read back");
                string text = File.ReadAllText(f);
                Check(text.Contains("\"view\":\"none\"") && !text.Contains("\"bar\"") && !text.Contains("winKey") && !text.Contains("\"taskbar\"") && !text.Contains("\"topBar\""),
                    "state.json keeps the view and nothing of 0.7; the Windows taskbar choice is kept by Windows itself, not here");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
            Check(new Store(null).View == "none" && !new Store(null).Magnify, "a new install starts with only the Windows taskbar; magnification in «Док» is off until asked for");
            Check(DockWindow.ViewLabel("none") == "Только панель Windows" && DockWindow.ViewLabel("topbar") == "Верхняя полоса" && DockWindow.ViewLabel("dock") == "Док", "the dock menu names the views like core.txt");
            DockViewChecks();
        }

        // «Док»: щелчки как у Windows, прыжки, увеличение поровну в обе стороны, место у Windows и автоскрытие
        static void DockViewChecks()
        {
            Check(DockClicks.Decide(false, 0, false, false, false) == "launch", "not running: launch");
            Check(DockClicks.Decide(true, 1, false, false, false) == "window", "one window: activate it (or minimize it when it is already in front, Logic.Decide)");
            var one = new DockItem { Name = "a" }; one.Windows.Add(new IntPtr(7));
            IntPtr target;
            Check(Logic.Decide(one, new IntPtr(1), out target) == Click.Activate && target == new IntPtr(7) && Logic.Decide(one, new IntPtr(7), out target) == Click.Minimize, "…activate when another window is in front, minimize when it is this one");
            Check(DockClicks.Decide(true, 3, false, false, false) == "preview", "several windows: show the previews first");
            var many = new DockItem { Name = "b" }; many.Windows.Add(new IntPtr(11)); many.Windows.Add(new IntPtr(12)); many.Windows.Add(new IntPtr(13));
            Check(DockClicks.Decide(true, 3, true, false, false) == "window" && Logic.Decide(many, new IntPtr(11), out target) == Click.Activate && target != new IntPtr(11), "…clicking again while they are open cycles to another window");
            Check(DockClicks.Decide(true, 2, false, true, false) == "new" && DockClicks.Decide(true, 2, true, false, true) == "new" && DockClicks.Decide(false, 0, false, true, false) == "new", "middle click or Shift+click: a new instance");
            // Прыжки
            Check(DockClicks.LaunchHops >= 1 && DockClicks.LaunchHops <= 2, "a launch bounces once or twice");
            Check(!DockClicks.Done(0, -1, false) && !DockClicks.Done(1, -1, false) && DockClicks.Done(2, -1, false), "no window yet: stops after two hops, never bounces forever");
            int stop = DockClicks.StopAt(-1, 0, true);
            Check(stop == 1 && !DockClicks.Done(0, stop, false) && DockClicks.Done(1, stop, false), "the first window appears during the first hop: finish it and stop");
            Check(DockClicks.StopAt(1, 1, true) == 1 && DockClicks.StopAt(-1, 1, false) == -1, "the stop, once decided, holds; no window — not decided");
            Check(DockClicks.Done(0, -1, true), "reduce motion: no bounce");
            Check(Attention.Hops == 1 && Attention.Phase(0, 100, false, 560) == AttentionPhase.Bounce && Attention.Phase(0, 600, false, 560) == AttentionPhase.Mark, "a window asking for attention: one gentle hop, then the accent mark");
            // Увеличение — поровну в обе стороны
            double[] rw = { 50, 50, 50, 50, 50 }, mw = { 50, 60, 75, 60, 50 };
            double from, to;
            double[] cells = Magnify.Centered(rw, mw, out from, out to);
            Check(Math.Abs(from + 22.5) < 1e-9 && Math.Abs(to - 272.5) < 1e-9 && Math.Abs((from + to) / 2 - 125) < 1e-9, "magnified, the dock grows by the same amount on both sides and stays centred");
            Check(Math.Abs(cells[0] - from) < 1e-9 && Math.Abs(cells[4] + mw[4] - to) < 1e-9 && Math.Abs(cells[2] - (cells[1] + mw[1])) < 1e-9, "cells follow one another without gaps");
            cells = Magnify.Centered(rw, rw, out from, out to);
            Check(from == 0 && to == 250, "at rest nothing moves");
            Check(DockWindow.MaxScale <= 1.5 && DockWindow.MaxScale > 1.2, "a moderate wave: at most 1.5×");
            Check(Magnify.Scale(0, 100, DockWindow.MaxScale) == DockWindow.MaxScale && Magnify.Scale(30, 100, 1.5) == Magnify.Scale(-30, 100, 1.5), "the wave is symmetric around the cursor");
            // Место у Windows и автоскрытие (вид «Док»; в 0.8 он только в --demo и на снимках)
            Check(AppBarRules.Wanted(true, new Store(null) { View = "dock" }.DockView, false), "the dock reserves its height by default (maximized windows stop above it)");
            Check(!AppBarRules.Wanted(true, true, true) && !AppBarRules.Wanted(true, false, false) && !AppBarRules.Wanted(false, true, false), "with auto-hide, without the dock view or in a snapshot it reserves nothing");
            Check(!Presence.Away(false, true) && Presence.Away(true, true) && Presence.Away(false, false), "fullscreen or another view: the dock is hidden");
        }

        // Верхняя полоса 0.8: вырез под островом, раскладка и ужатие, пружина
        static void CutoutChecks()
        {
            // Вырез — уже острова на 8 с каждой стороны, по целым точкам экрана внутрь
            Check(TopBarRules.Cutout(212, 1440, 1).Same(new PxRect(622, 0, 818, 32)), "cutout for a 212-point island on a 1440-point bar at 100 %: 622–818, full bar height; got " + TopBarRules.Cutout(212, 1440, 1));
            Check(TopBarRules.Cutout(212, 1440, 2).Same(new PxRect(1244, 0, 1636, 64)), "…at 200 %: 1244–1636 × 64; got " + TopBarRules.Cutout(212, 1440, 2));
            Check(TopBarRules.Cutout(211, 1440, 1.25).Same(new PxRect(779, 0, 1021, 40)), "…at 125 % the edges round inwards (778.1 → 779, 1021.9 → 1021), height 40; got " + TopBarRules.Cutout(211, 1440, 1.25));
            Check(TopBarRules.Cutout(212, 1440, 1, 0).Same(new PxRect(614, 0, 826, 32)) && TopBarRules.Cutout(212, 1440, 1, 20).Same(new PxRect(634, 0, 806, 32)), "the inset r is a parameter (8 by default)");
            Check(TopBarRules.Cutout(double.NaN, 1440, 1).Width == 0 && TopBarRules.Cutout(0, 1440, 1).Width == 0 && TopBarRules.Cutout(16, 1440, 1).Width == 0 && TopBarRules.Cutout(212, 0, 1).Width == 0,
                "no island, or one not wider than the two insets — no cutout");
            bool inside = true;
            foreach (double sc in new[] { 1, 1.25, 1.5, 1.75, 2, 2.25 })
                for (double w = 60; w <= 420; w += 3.7)
                {
                    PxRect c = TopBarRules.Cutout(w, 1440, sc);
                    double il = (1440 - w) / 2 * sc, ir = (1440 + w) / 2 * sc;
                    if (c.L < il + TopBarRules.CutR * sc - 1 || c.R > ir - TopBarRules.CutR * sc + 1 || c.L < il || c.R > ir || c.B != TopBarRules.Height(sc)) inside = false;
                }
            Check(inside, "at every width and scale the cutout lies inside the island, about 8 points in from each side");
            Check(TopBarRules.CutoutOn(true, true, 100) && !TopBarRules.CutoutOn(true, true, 99) && !TopBarRules.CutoutOn(false, true, 5000) && !TopBarRules.CutoutOn(true, false, 5000),
                "the cutout opens only while kapsula.txt is online and has sent kapsula.island, 100 ms after the first state; gone at once on bye");
            Check(Near(TopBarRules.Side(1440, 212), 606) && Near(TopBarRules.Side(1440, double.NaN), 712) && Near(TopBarRules.Side(1440, 0), 712) && TopBarRules.Side(0, 212) == 0 && TopBarRules.Side(100, 212) == 0,
                "each side is (bar − island) / 2 − 8; without an island — half the bar less 8");

            // Ужатие по очереди: слово погоды → имя программы (до 80) → дата у часов → корзина
            BarFit f = TopBarRules.Fit(600, 100, 150, 300, 100, 70, 36);
            Check(f.Steps == 0 && f.Word && f.Date && f.Bin && Near(f.Name, 150), "room for everything — nothing shrinks");
            f = TopBarRules.Fit(480, 100, 150, 300, 100, 70, 36);
            Check(f.Steps == 1 && !f.Word && f.Date && f.Bin && Near(f.Name, 150), "1: the weather word goes first");
            f = TopBarRules.Fit(300, 100, 250, 200, 80, 60, 36);
            Check(f.Steps == 2 && !f.Word && f.Date && f.Bin && Near(f.Name, 194), "2: then the app name narrows (from at most 200); got " + f.Name);
            f = TopBarRules.Fit(240, 100, 250, 200, 80, 60, 36);
            Check(f.Steps == 3 && !f.Word && !f.Date && f.Bin && Near(f.Name, 134), "3: then the clock drops the date (the time stays); got " + f.Name);
            f = TopBarRules.Fit(200, 100, 250, 200, 80, 60, 36);
            Check(f.Steps == 4 && !f.Word && !f.Date && !f.Bin && Near(f.Name, 94), "4: the bin goes last; got " + f.Name);
            f = TopBarRules.Fit(170, 100, 250, 100, 0, 0, 0);
            Check(Near(f.Name, 64) && !f.Over, "after all four steps the name narrows on below 80 — to what is left of the side (170 − 100 − 6 = 64); got " + f.Name);
            f = TopBarRules.Fit(10, 100, 250, 200, 80, 60, 36);
            Check(!f.Word && !f.Date && !f.Bin && f.Name == 0 && f.Over, "with no room at all the name goes completely and Over says even that was not enough; core, the app icon, «Окно», the temperature, the status and the time are never hidden; got " + f);
            Check(f.Same(TopBarRules.Fit(10, 100, 250, 200, 80, 60, 36)) && !f.Same(TopBarRules.Fit(600, 100, 150, 300, 100, 70, 36)), "fits compare by what is shown");
            f = TopBarRules.Fit(600, 100, 40, 300, 0, 70, 0);
            Check(f.Steps == 0 && Near(f.Name, 40) && !f.Word && !f.Bin, "a short name stays as is; no weather word or bin — nothing to show");

            // Вид: полоса 1440 с выдуманными данными — всё помещается, часы одной строкой по-русски
            var st = new BarStage(false, 1, true);
            st.Lay(TopBarRules.HeightDip + 24);
            Check(st.View.LastFit.Steps == 0 && st.View.ClockText == "Ср 25 нояб. 14:05" && st.View.WeatherText == "−3° Небольшой снег" && st.View.BinFullShown && st.View.AppText == "Браузер",
                "the demo bar at 1440 points shows everything: «Браузер», «−3° Небольшой снег», the full bin, «Ср 25 нояб. 14:05»; got steps " + st.View.LastFit.Steps + ", clock «" + st.View.ClockText + "»");
            st.View.Root.Width = 900;
            st.View.Layout();
            Check(st.View.LastFit.Steps >= 1 && !st.View.WeatherWordShown && st.View.WeatherText == "−3°", "at 900 points the weather word goes first; got steps " + st.View.LastFit.Steps);
            st.View.Root.Width = 640;
            st.View.Layout();
            Check(st.View.LastFit.Steps >= 3 && st.View.ClockText == "14:05", "at 640 points the clock keeps only the time; got «" + st.View.ClockText + "», steps " + st.View.LastFit.Steps);
            FitGeometryChecks();
            BarTheme.Attach(false);

            // Пружина spring.shape: с места к цели, перелёт меньше 4 %, к концу — на месте
            double x, v, peak = 0;
            TopBarRules.Spring(212, 0, 264, 0, out x, out v);
            Check(Near(x, 212) && Near(v, 0), "a spring at its start is where it was");
            for (double t = 0.01; t < 2; t += 0.01) { TopBarRules.Spring(212, 0, 264, t, out x, out v); peak = Math.Max(peak, x); }
            TopBarRules.Spring(212, 0, 264, 1.5, out x, out v);
            Check(TopBarRules.Settled(x, v, 264) && peak > 264 && peak < 264 + 0.04 * 52, "spring.shape (250, 23) arrives within 1.5 s with a small overshoot (< 4 %); got peak " + peak);
            double xa, va, xb, vb;
            TopBarRules.Spring(212, 0, 264, 0.1, out xa, out va);
            TopBarRules.Spring(xa, va, 264, 0.1, out xb, out vb);
            TopBarRules.Spring(212, 0, 264, 0.2, out x, out v);
            Check(Math.Abs(xb - x) < 1e-6 && Math.Abs(vb - v) < 1e-6, "a spring picked up mid-way (position and speed) goes on exactly as if it had not stopped");

            // Заливка пилюль: тёмная — белый 6,05 / 3,26 / 8,37 %, светлая — чёрный 6 / 4 / 6 %
            Check(BarTheme.Alpha("hover", false) == 0.0605 && BarTheme.Alpha("press", false) == 0.0326 && BarTheme.Alpha("open", false) == 0.0837
                && BarTheme.Alpha("hover", true) == 0.06 && BarTheme.Alpha("press", true) == 0.04 && BarTheme.Alpha("open", true) == 0.09, "pill fills: hover, press and open as on the Windows 11 taskbar (light «open» is #000 at 9 %, denser than hover)");
            Check(BarTheme.Of("tint", false) == Ui.Alpha(Tokens.Dark.Bg, 0.5) && BarTheme.Of("tint", true) == Ui.Alpha(Tokens.Light.Bg, 0.7) && BarTheme.Of("solid", false) == Tokens.Dark.Bg && BarTheme.Of("solid", true) == Tokens.Light.Bg,
                "the bar tint is #202020 at 0.5 / #F3F3F3 at 0.7 over acrylic, solid #202020 / #F3F3F3 without it");
        }

        // Часы одной строкой по языку Windows
        static void ClockChecks()
        {
            DateTime t = new DateTime(2026, 11, 25, 14, 5, 0);
            var ru = new System.Globalization.CultureInfo("ru-RU", false);
            var en = new System.Globalization.CultureInfo("en-US", false);
            Check(TopBarRules.Clock(t, ru, true) == "Ср 25 нояб. 14:05" && TopBarRules.Clock(t, ru, false) == "14:05", "the clock in Russian: «Ср 25 нояб. 14:05», time only «14:05»; got «" + TopBarRules.Clock(t, ru, true) + "»");
            Check(TopBarRules.Clock(t, en, true) == "Wed Nov 25 2:05 PM" && TopBarRules.Clock(t, en, false) == "2:05 PM", "the clock in English: «Wed Nov 25 2:05 PM»; got «" + TopBarRules.Clock(t, en, true) + "»");
            Check(TopBarRules.Clock(new DateTime(2026, 9, 3, 9, 7, 0), ru, true) == "Чт 3 сент. 9:07" && TopBarRules.Clock(new DateTime(2026, 5, 1, 0, 0, 0), ru, true) == "Пт 1 мая 0:00",
                "Russian months as Windows 11 shortens them (сент., мая); got «" + TopBarRules.Clock(new DateTime(2026, 9, 3, 9, 7, 0), ru, true) + "»");
            Check(TopBarRules.ClockTip(t, ru) == "Среда, 25 ноября 2026, 14:05", "the clock tip is the full date: «Среда, 25 ноября 2026, 14:05»; got «" + TopBarRules.ClockTip(t, ru) + "»");
            var uk = new System.Globalization.CultureInfo("uk-UA", false);
            string ukc = TopBarRules.Clock(t, uk, true), ukRest = ukc.Substring(ukc.IndexOf(' ') + 1);
            Check(ukc.Contains("25") && ukRest == ukRest.ToLower(uk), "Ukrainian: the short month is lower case, as the full one is («25 лис», not «25 Лис»); got «" + ukc + "»");
            var gb = new System.Globalization.CultureInfo("en-GB", false);
            string gbt = TopBarRules.ClockTip(t, gb);
            Check(gbt.StartsWith("Wednesday") && gbt.Contains("25 November 2026") && gbt.EndsWith("14:05"), "British English: the tip has the weekday even though its long date has none; got «" + gbt + "»");
            Check(TopBarRules.ClockTip(t, en).StartsWith("Wednesday, November 25, 2026"), "US English tip as Windows writes it; got «" + TopBarRules.ClockTip(t, en) + "»");
        }

        // Вырез и остров: остров начинает пружину раньше, kapsula.island доходит до полосы через d мс. Растёт — вырез идёт
        // той же пружиной позже и всегда уже острова; сужается — с прихода состояния вырез сразу узкий (TopBarRules.NotchJump).
        // До прихода состояния вырез прежний — это опоздание доставки, полоса о сужении ещё не знает.
        static void NotchSpringChecks()
        {
            Check(TopBarRules.NotchJump(264, 212) && !TopBarRules.NotchJump(212, 264) && TopBarRules.NotchJump(0, 212) && TopBarRules.NotchJump(212, 0) && TopBarRules.NotchJump(double.NaN, 212),
                "the cutout jumps when the island narrows, appears or goes; it follows by spring only when the island grows");
            bool inside = true, springWouldLeak = false;
            string where = "";
            double[][] moves = { new double[] { 212, 264 }, new double[] { 212, 400 }, new double[] { 264, 212 }, new double[] { 400, 212 }, new double[] { 320, 212 } };
            foreach (double[] m in moves)
                foreach (double sc in new[] { 1, 1.25, 2 })
                    foreach (int d in new[] { 0, 16, 50, 100 })
                        for (int ms = d; ms <= 1500; ms++)
                        {
                            double isl, iv, cut, cv;
                            TopBarRules.Spring(m[0], 0, m[1], ms / 1000.0, out isl, out iv);
                            if (TopBarRules.NotchJump(m[0], m[1])) cut = m[1];
                            else TopBarRules.Spring(m[0], 0, m[1], (ms - d) / 1000.0, out cut, out cv);
                            PxRect c = TopBarRules.Cutout(cut, 1440, sc);
                            double il = (1440 - isl) / 2 * sc, ir = (1440 + isl) / 2 * sc;
                            if (c.L < il - 0.01 || c.R > ir + 0.01) { inside = false; where = m[0] + "→" + m[1] + " at " + sc + ", d " + d + ", " + ms + " ms"; }
                            if (m[1] < m[0] && d >= 50)
                            {
                                double sp, spv;
                                TopBarRules.Spring(m[0], 0, m[1], (ms - d) / 1000.0, out sp, out spv);
                                PxRect cs = TopBarRules.Cutout(sp, 1440, sc);
                                if (cs.R > ir + 0.01) springWouldLeak = true;
                            }
                        }
            Check(inside, "from the moment kapsula.island arrives (0–100 ms late) the cutout stays inside the island in every frame, growing or narrowing, at 100/125/200 %" + (inside ? "" : "; out at " + where));
            Check(springWouldLeak, "…a cutout narrowing by spring would have been wider than the island (wallpaper in the gap) — that is why it jumps");
        }

        // Меню полосы: подпись раздела приложения знаком семьи, плитки питания одной ширины, опасный пункт держит место
        static void BarMenuChecks()
        {
            System.Windows.Controls.TextBlock cap = TopBarMenus.BrandCaption("aura.txt");
            Check(cap != null && cap.Inlines.Count == 3 && new System.Windows.Documents.TextRange(cap.ContentStart, cap.ContentEnd).Text == "aura.txt™" && TopBarMenus.BrandCaption("Окна") == null && TopBarMenus.BrandCaption("Мои txt") == null,
                "a family app's section caption is its brand (name, dimmed .txt and ™) at caption size; other captions stay plain");
            Check(TopBarMenus.TileWidth(new[] { "a", "bb" }, delegate(string x) { return x.Length * 10; }) == TopBarMenus.TileMin && TopBarMenus.TileWidth(new[] { "a", "bbb" }, delegate(string x) { return x.Length * 30.2; }) == Math.Ceiling(90.6 + 16),
                "power tiles: one width for all — the longest label plus 8 + 8, at least 64");
            var probe = Ui.T("", 12, Ui.Label, FontWeights.Normal);
            var labels = new List<string> { "Точно?" };
            foreach (BarRow r in TopBarRules.PowerTiles()) labels.Add(r.Label);
            double tw = TopBarMenus.TileWidth(labels, delegate(string x) { return TopBarMenus.Width(probe, x); }), widest = 0;
            foreach (string l in labels) widest = Math.Max(widest, TopBarMenus.Width(probe, l));
            Check(tw + TopBarMenus.TileGap - widest >= 16, "…so neighbouring labels are at least 16 points apart («Перезагрузка» and «Выключение» used to touch); got " + (tw + TopBarMenus.TileGap - widest));

            var pm = new PopMenu();
            var app = new BarApp { Name = "Браузер", Exe = "browser", CanNew = true, CanReveal = true, HasWindows = true, CanKill = true };
            TopBarMenus.Fill(pm, TopBarRules.AppRows(app, TopBarView.DemoSection()), false, "Браузер", null);
            System.Windows.Controls.Border dr;
            System.Windows.Controls.TextBlock dt;
            bool found = TopBarMenus.DangerRow(pm, "Завершить задачу", out dr, out dt);
            Check(found && dt.MinWidth >= TopBarMenus.Width(dt, "Точно завершить?") - 0.5 && dt.MinWidth >= TopBarMenus.Width(dt, "Завершить задачу") - 0.5,
                "a two-press item finds its row in kit.txt's PopMenu (if Ui.cs changes, this fails) and keeps room for the longer of its two labels — the menu does not widen when it asks");
            Check(TopBarMenus.DangerRow(pm, "Точно? Выключить расширение", out dr, out dt) == false && TopBarMenus.DangerRow(pm, "Выключить расширение", out dr, out dt), "…a section item with a second press is found by its own label");
            try { pm.Close(); } catch { }

            // Корзина: у полной точка, значок вокруг неё вырезан кольцом
            var v = new TopBarView(1);
            v.Root.Width = 1440;
            v.SetExtras(new BarExtras { Bin = true, BinData = BinInfo.From(Parse("{\"count\":3,\"bytes\":2048}")) });
            bool knocked = v.BinKnockedOut;
            v.SetExtras(new BarExtras { Bin = true, BinData = BinInfo.From(Parse("{\"count\":0,\"bytes\":0}")) });
            Check(knocked && !v.BinKnockedOut, "a full bin's dot sits in a ring cut out of the bin glyph (it no longer touches the lid); an empty bin is whole");
        }

        // Ужатие считается числами: два вызова подряд и любой порядок (данные до ширины или после) дают одно и то же, а
        // после настоящей раскладки видимые ячейки помещаются в свою сторону и каждая пилюля — ровно содержимое и поля
        static void FitGeometryChecks()
        {
            var ru = new System.Globalization.CultureInfo("ru-RU", false);
            foreach (double width in new[] { 820.0, 900, 950, 1000, 1440 })
            {
                BarFit[] fits = new BarFit[2];
                for (int order = 0; order < 2; order++)
                {
                    var tv = new TopBarView(TopBarRules.Pixel(1)) { Culture = ru, Scale = 1 };
                    if (order == 1) tv.Root.Width = width;
                    tv.SetApp("Браузер", null);
                    tv.SetExtras(TopBarView.DemoExtras());
                    tv.Apply(TopBarView.DemoState());
                    if (order == 0) { tv.Root.Width = width; tv.Layout(); }
                    tv.Root.Measure(new Size(width, TopBarRules.HeightDip));
                    tv.Root.Arrange(new Rect(0, 0, width, TopBarRules.HeightDip));
                    tv.Root.UpdateLayout();
                    BarFit a = tv.LastFit;
                    tv.Layout();
                    tv.Layout();
                    Check(a.Same(tv.LastFit), "at " + width + " points two layouts in a row give the same fit (no blinking under the cutout spring); got " + a + " then " + tv.LastFit);
                    double l = tv.CellsWidth(true), r = tv.CellsWidth(false);
                    Check(a.Over || (l <= tv.LeftWidth + 0.5 && r <= tv.RightWidth + 0.5), "at " + width + " points the visible cells fit their side: left " + l + " of " + tv.LeftWidth + ", right " + r + " of " + tv.RightWidth + " (" + a + ")");
                    Check(tv.FacesFit(), "at " + width + " points every pill is its content plus 8 + 8 — no margin counted twice, nothing cut");
                    Check(Near(tv.NotchWidth, 212) && tv.HasCutout, "the island sent before the width still makes its cutout once the width is known; got " + tv.NotchWidth);
                    fits[order] = a;
                }
                Check(fits[0].Same(fits[1]), "at " + width + " points the fit does not depend on whether the data or the width came first; got " + fits[0] + " / " + fits[1]);
            }
            // Вырез: остров пришёл раньше ширины; острова не стало — выреза нет
            var early = new TopBarView(1) { Scale = 1 };
            early.Apply(new TopBarState { Island = 264, Now = new DateTime(2026, 11, 27, 12, 40, 0) });
            Check(!early.HasCutout && early.NotchWidth == 0, "no width yet — no cutout and no clamped guess (it used to stick at 60)");
            early.Root.Width = 1440;
            early.Layout();
            Check(Near(early.NotchWidth, 264) && early.HasCutout, "…and once the bar has its width the cutout is the island's 264; got " + early.NotchWidth);
            early.Root.Width = 400;
            early.Layout();
            Check(Near(early.NotchWidth, 240), "a narrower bar recomputes the cutout from the island (60 % of 400 = 240); got " + early.NotchWidth);
            early.Apply(new TopBarState { Island = TopBarRules.Island(null, 264), Now = new DateTime(2026, 11, 27, 12, 40, 0) });
            Check(!early.HasCutout && early.NotchWidth == 0, "kapsula.txt said bye (null) — the cutout closes at once");
        }

        // Меню программы и «Окно», разделы приложений из хаба
        static void MenuChecks()
        {
            Func<List<BarRow>, string> acts = delegate(List<BarRow> list)
            {
                string a = "";
                foreach (BarRow r in list) a += (r.Line ? "-" : r.Caption ? "[" + r.Label + "]" : r.Act) + " ";
                return a;
            };
            var app = new BarApp { Name = "Браузер", Exe = "browser", CanNew = true, CanReveal = true, HasWindows = true, CanKill = true };
            List<BarRow> rows = TopBarRules.AppRows(app, null);
            Check(acts(rows) == "new reveal - minall close kill ", "the app menu: new window, show in folder, minimize all, close all, end task; got " + acts(rows));
            BarRow kill = rows[rows.Count - 1];
            Check(kill.Label == "Завершить задачу" && kill.Confirm == "Точно завершить?", "«Завершить задачу» needs a second press");
            Check(!rows.Exists(delegate(BarRow r) { return r.Act == "pin" || r.Act == "unpin"; }), "no «Закрепить в доке» in 0.8");
            var explorer = new BarApp { Name = "Проводник", Exe = "explorer.exe", CanNew = true, CanReveal = true, HasWindows = true, CanKill = true };
            rows = TopBarRules.AppRows(explorer, null);
            Check(acts(rows) == "new reveal - minall closefolders " && !rows.Exists(delegate(BarRow r) { return r.Label == "Завершить задачу"; }),
                "Explorer: no «Завершить задачу», and «Закрыть все окна» closes only folder windows; got " + acts(rows));
            Check(new BarApp { Exe = "Explorer" }.Explorer && !new BarApp { Exe = "explorer2" }.Explorer, "Explorer is recognised by its process name");
            MenuSection aura = TopBarView.DemoSection();
            rows = TopBarRules.AppRows(app, aura);
            Check(acts(rows) == "new reveal - [aura.txt] menu:aura:dark - menu:aura:off - minall close kill ", "the app's own section sits between, under its caption; got " + acts(rows));
            Check(rows[4].Check && rows[6].Confirm == "Точно? Выключить расширение", "a section item may carry a check mark or need a second press");
            Check(TopBarRules.AppName("", true) == "Проводник" && TopBarRules.AppName(null, false) == "Проводник" && TopBarRules.AppName(" Браузер ", false) == "Браузер", "the desktop is «Проводник»");

            rows = TopBarRules.WindowRows(true, false, false, 1);
            Check(acts(rows) == "min max - snapleft snapright layouts - topmost - all ", "the window menu: minimize, maximize, snap left / right, snap layouts, always on top, all windows; got " + acts(rows));
            Check(rows[3].Label == "Прикрепить слева" && rows[4].Label == "Прикрепить справа" && rows[5].Label == "Макеты прикрепления…" && rows[9].Label == "Все окна", "window menu labels");
            rows = TopBarRules.WindowRows(true, true, true, 2);
            Check(acts(rows) == "min restore - snapleft snapright layouts - topmost monitor - all " && rows[1].Label == "Восстановить" && rows[7].Check, "maximized — «Восстановить»; always on top is checked; another monitor only with two");
            rows = TopBarRules.WindowRows(false, false, false, 1);
            Check(!rows[0].Enabled && !rows[3].Enabled && rows[rows.Count - 1].Enabled, "no window in front — only «Все окна» works");

            MenuSection sec = TopBarRules.Section(Parse("{\"processes\":[\"Code.exe\",\" \"],\"items\":[{\"key\":\"-\"},{\"key\":\"a\",\"label\":\"А\"},{\"key\":\"-\"},{\"key\":\"-\"},{\"key\":\"b\",\"label\":\"Б\",\"enabled\":false},"
                + "{\"key\":\"c\",\"label\":\"В\"},{\"key\":\"d\",\"label\":\"Г\"},{\"key\":\"e\",\"label\":\"Д\"},{\"key\":\"f\",\"label\":\"Е\"},{\"key\":\"g\",\"label\":\"Ж\"},{\"key\":\"h\",\"label\":\"З\"},{\"key\":\"i\",\"label\":\"И\"},{\"key\":\"-\"}]}"), "maska");
            int items = 0;
            foreach (BarRow r in sec.Items) if (!r.Line) items++;
            Check(sec != null && sec.Title == "maska.txt" && sec.Processes.Count == 1 && sec.Processes[0] == "Code" && items == TopBarRules.MaxHubItems && !sec.Items[0].Line && !sec.Items[sec.Items.Count - 1].Line && !sec.Items[2].Enabled,
                "a hub section: no more than 8 items, no stray lines, .exe dropped from process names");
            Check(TopBarRules.Section(Parse("{\"items\":[{\"key\":\"a\",\"label\":\"А\"}]}"), "maska") == null && TopBarRules.Section(null, "maska") == null, "no processes or no state — no section");
            Check(TopBarRules.For(new[] { sec, aura }, "BROWSER.exe") == aura && TopBarRules.For(new[] { sec, aura }, "code") == sec && TopBarRules.For(new[] { sec, aura }, "notepad") == null, "the section is found by the process in front");
            string ha, hk;
            Check(TopBarRules.HubAct("menu:aura:dark", out ha, out hk) && ha == "aura" && hk == "dark" && !TopBarRules.HubAct("close", out ha, out hk) && !TopBarRules.HubAct("menu::x", out ha, out hk), "hub menu items are «menu:app:key»");
        }

        // Верхняя полоса: место у Windows, вырез под остров, меню, разделы из хаба, что уходит из дока
        static void TopBarChecks()
        {
            Check(!TopBarRules.Wanted(false, true) && !TopBarRules.Wanted(true, false) && TopBarRules.Wanted(true, true), "the top bar exists only in a real dock and only when it is switched on (never in --shot, --demo, --headless)");
            Check(!new Store(null).TopBar, "the top bar is off by default");
            Check(TopBarRules.Height(1) == 32 && TopBarRules.Height(1.5) == 48 && TopBarRules.Height(1.25) == 40 && TopBarRules.Height(double.NaN) == 32, "32 points tall, in screen pixels rounded up for the display scale");
            PxRect mon = new PxRect(0, 0, 1920, 1080), left = new PxRect(-2560, -200, 0, 1240);
            Check(TopBarRules.Propose(mon, 39).Same(new PxRect(0, 0, 1920, 39)) && TopBarRules.Propose(left, 26).Same(new PxRect(-2560, -200, 0, -174)), "asks Windows for a band along the top of the monitor, full width, in that monitor's own coordinates");
            Check(TopBarRules.Settle(new PxRect(0, 30, 1920, 69), mon, 39).Same(new PxRect(0, 30, 1920, 69)), "Windows may push it under another top bar: the height stays ours, from the top it gave");
            Check(TopBarRules.Settle(new PxRect(0, -50, 1920, 0), mon, 39).Same(new PxRect(0, 0, 1920, 39)) && TopBarRules.Settle(new PxRect(500, 0, 400, 39), mon, 39).Same(new PxRect(0, 0, 1920, 39)), "never above the monitor, and a nonsense width falls back to the whole monitor");
            Check(double.IsNaN(TopBarRules.Island(null, 200)) && TopBarRules.Notch(TopBarRules.Island(null, 200), 1440) == 0, "kapsula.island null (kapsula.txt said bye) — no island: the cutout closes, the old width is not kept");
            Check(TopBarRules.Island(Parse("{\"width\":236,\"expanded\":false}"), 200) == 236 && TopBarRules.Island(Parse("{\"width\":\"wide\"}"), 210) == 210 && TopBarRules.Island(Parse("{}"), 210) == 210, "kapsula.island gives the island width; a state of the wrong shape keeps what was there");
            Check(TopBarRules.Island(Parse("{\"width\":420,\"expanded\":true}"), 236) == 236 && TopBarRules.Island(Parse("{\"width\":240}"), 200) == 240, "an expanded island is only for a moment: the notch keeps its resting width");
            Check(TopBarRules.Notch(200, 1440) == 200 && TopBarRules.Notch(10, 1440) == TopBarRules.IslandMin && TopBarRules.Notch(5000, 1000) == 600, "the island is kept between 60 points and 60 % of the bar");
            Check(TopBarRules.Notch(double.NaN, 1440) == 0 && TopBarRules.Notch(0, 1440) == 0 && TopBarRules.Notch(-5, 1440) == 0, "no island (kapsula.txt not there) — 0: no cutout, no default width");
            CutoutChecks();
            ClockChecks();
            string topics = string.Join(" ", TopBarRules.Topics());
            Check(topics == "kapsula.island kapsula.weather kapsula.calendar metla.bin core.family hub.apps core.menu kapsula.menu aura.menu maska.menu arkada.menu smena.menu metla.menu",
                "the top bar listens to the §11 topics: island, weather, calendar, bin, family, apps and every family app's <app>.menu; got " + topics);
            string[] all = DockHub.Topics();
            Check(new HashSet<string>(all).Count == all.Length, "the dock asks the hub for each topic once, even where the top bar's list overlaps its own");
            NotchSpringChecks();
            BarMenuChecks();

            // Меню кнопки семьи и плитки питания
            List<BarRow> core = TopBarRules.CoreRows(false, true);
            string acts = "";
            foreach (BarRow r in core) acts += (r.Line ? "-" : r.Act) + " ";
            Check(acts == "apps metla - settings taskmgr ", "the family menu: dev.txt apps, cleanup, Windows settings, task manager; got " + acts);
            Check(!core[0].Enabled && core[1].Enabled && !TopBarRules.CoreRows(true, false)[1].Enabled, "«Приложения dev.txt…» needs core.txt, «Уборка компьютера…» needs metla.txt online (grey without it)");
            List<BarRow> withK = TopBarRules.CoreRows(true, true, true);
            Check(withK.Count == core.Count + 1 && withK[0].Act == "library" && withK[0].Label == "Программы…" && withK[0].Enabled && TopBarRules.CoreRows(true, true, false)[0].Act == "apps",
                "«Программы…» (kapsula.txt library) is first, and only while kapsula.txt is online");
            MenuChecks();
            List<BarRow> power = TopBarRules.PowerTiles();
            acts = "";
            foreach (BarRow r in power) acts += r.Act + ":" + r.Label + " ";
            Check(acts == "session:lock:Блокировка session:sleep:Сон session:restart:Перезагрузка session:shutdown:Выключение ", "power tiles under the family menu: lock, sleep, restart, shut down; got " + acts);
            Check(power[2].Confirm == "Точно перезагрузить?" && power[3].Confirm == "Точно выключить?" && power[0].Confirm == null && power[1].Confirm == null && power.TrueForAll(delegate(BarRow r) { return !string.IsNullOrEmpty(r.Glyph); }),
                "restart and shut down need a second press, as in the dock's apps menu; lock and sleep do not; every tile has an icon");

            var palette = new byte[32];
            palette[4] = 0x4C; palette[5] = 0xC2; palette[6] = 0xFF;
            Check(BarAccent.Pick(palette, unchecked((int)0xFFD47800)) == System.Windows.Media.Color.FromRgb(0x4C, 0xC2, 0xFF) && BarAccent.Pick(null, unchecked((int)0xFFD47800)) == System.Windows.Media.Color.FromRgb(0x00, 0x78, 0xD4) && BarAccent.Pick(null, null) == BarAccent.Fallback,
                "accent: the palette's light-2 shade (as Windows 11 dark mode draws it), else DWM AccentColor, else #4CC2FF");
            Check(Near(Bezier.Fluent.Ease(0), 0) && Near(Bezier.Fluent.Ease(1), 1) && Math.Abs(Bezier.Fluent.Ease(0.5) - 0.8900) < 0.002 && Bezier.Fluent.Ease(0.1) < Bezier.Fluent.Ease(0.2) && Bezier.Exit.Ease(0.5) < 0.5,
                "cubic-bezier(0,0,0,1): 0 → 0, 1 → 1, half way ≈ 0.89 (fast start, long settle); the exit curve starts slowly");

            // Меню и панели под полосой: растут из кнопки, выезжают и проявляются; переход с соседнего — без выезда;
            // закрытие быстрее открытия
            double po, pdy, ps;
            Fluent.Pose(0, false, out po, out pdy, out ps);
            Check(Near(po, 0) && Near(pdy, -Fluent.Rise) && Near(ps, Fluent.Grow), "a menu starts invisible, 8 points up under the bar and at 96 %; got " + po + " / " + pdy + " / " + ps);
            Fluent.Pose(Fluent.MoveMs, false, out po, out pdy, out ps);
            Check(Near(po, 1) && Near(pdy, 0) && Near(ps, 1), "…and after 250 ms stands in place, whole and opaque");
            double po2, pdy2, ps2;
            Fluent.Pose(60, false, out po, out pdy, out ps);
            Fluent.Pose(120, false, out po2, out pdy2, out ps2);
            Check(po > 0 && po < po2 && po2 <= 1 && pdy < pdy2 && pdy2 <= 0 && ps < ps2 && ps2 <= 1 && ps >= Fluent.Grow, "in between it only moves forward: no bounce, no overshoot");
            Fluent.Pose(0, true, out po, out pdy, out ps);
            Fluent.Pose(Fluent.SwapMs, true, out po2, out pdy2, out ps2);
            Check(Near(po, 0) && Near(pdy, 0) && Near(ps, 1) && Near(po2, 1) && Near(pdy2, 0), "switching from the next menu: no slide and no growth, only an 83 ms fade");
            Fluent.Pose(-5, false, out po, out pdy, out ps);
            Check(Near(po, 0) && Near(ps, Fluent.Grow), "a time before the start is the start");
            int[] steps = { Tokens.Motion.PressMs, Tokens.Motion.FastMs, Tokens.Motion.BaseMs, Tokens.Motion.SlowMs };
            Check(Array.IndexOf(steps, Fluent.MoveMs) >= 0 && Array.IndexOf(steps, Fluent.FadeMs) >= 0 && Array.IndexOf(steps, Fluent.SwapMs) >= 0 && Array.IndexOf(steps, Fluent.OutMs) >= 0
                && Fluent.OutMs < Fluent.FadeMs && Fluent.OutMs < Fluent.MoveMs, "menu timings are Windows 11 steps (83/167/250/333), and closing is faster than opening");
            Check(Near(Fluent.Origin(150, 100, 100), 0.5) && Near(Fluent.Origin(0, 100, 100), 0) && Near(Fluent.Origin(900, 100, 100), 1) && Near(Fluent.Origin(150, 100, 0), 0.5) && Near(Fluent.Origin(double.NaN, 100, 100), 0.5),
                "a menu grows from the middle of its button, within its own width");
            Check(TopBarRules.HoverSwitch("family", "system") && TopBarRules.HoverSwitch("clock", "weather") && TopBarRules.HoverSwitch("app", "window") && TopBarRules.HoverSwitch("window", "family") && TopBarRules.HoverSwitch("family", "bin")
                && !TopBarRules.HoverSwitch("family", "family") && !TopBarRules.HoverSwitch(null, "clock") && !TopBarRules.HoverSwitch("bar", "clock") && !TopBarRules.HoverSwitch("binmenu", "tray"),
                "with a bar menu open, hovering another item opens its menu instead (as in a Win32 menu bar): core, app, window, bin, weather, status, clock; the right-click bar menu does not switch");
            Check(BarFlyout.Room.Top == BarFlyout.Gap && BarFlyout.Room.Left == BarFlyout.Shadow && BarFlyout.Room.Bottom == BarFlyout.Shadow,
                "menu windows start at the bar's lower edge: shadow room on the sides and below only, so they never cover the bar's buttons");
            bool pSlide;
            double pFrom;
            int pMs;
            PreviewRules.Entry(false, 0, false, out pSlide, out pFrom, out pMs);
            Check(pSlide && pFrom == 0 && pMs == Tokens.Motion.FastMs, "window previews open sliding 8 points and fading in over 167 ms");
            PreviewRules.Entry(true, 1, false, out pSlide, out pFrom, out pMs);
            Check(!pSlide && pFrom == 1 && pMs == 0, "moving to the next icon swaps the previews in place, without fading out and in again");
            PreviewRules.Entry(false, 0.4, false, out pSlide, out pFrom, out pMs);
            Check(!pSlide && Near(pFrom, 0.4) && pMs == Tokens.Motion.PressMs, "back on the icon while the previews are still fading out: they come back from where they are, no new slide");
            PreviewRules.Entry(false, 0, true, out pSlide, out pFrom, out pMs);
            Check(!pSlide && pFrom == 1 && pMs == 0, "with animations off in Windows, previews just appear");

            // Стекло — одно во всю ширину, и за островом тоже; содержимое в вырез под остров не заходит
            var bar = new TopBarView(1);
            bar.Root.Width = 1440;
            bar.SetApp("Браузер", null);
            bar.Apply(new TopBarState { Island = 200, Now = new DateTime(2026, 11, 27, 12, 40, 0) });
            bar.Root.Measure(new Size(1440, TopBarRules.HeightDip));
            bar.Root.Arrange(new Rect(0, 0, 1440, TopBarRules.HeightDip));
            bar.Root.UpdateLayout();
            double zFrom, zTo;
            bar.Zone(out zFrom, out zTo);
            double winR = bar.Window.TranslatePoint(new Point(bar.Window.ActualWidth, 0), bar.Root).X, sysL = bar.Sys.TranslatePoint(new Point(0, 0), bar.Root).X;
            Check(Near(bar.FillWidth, 1440) && Near(zFrom, 628) && Near(zTo, 812) && Near(bar.LeftWidth, 612) && Near(bar.RightWidth, 612) && bar.HasCutout,
                "the bar background spans all 1440 points; the cutout is the island less 8 on each side (628–812); each side is (1440 − 200) / 2 − 8 = 612; got " + zFrom + "–" + zTo + ", sides " + bar.LeftWidth + " / " + bar.RightWidth);
            Check(winR <= 620 - 8 + 0.01 && sysL >= 820 + 8 - 0.01, "the content stays 8 points away from the island on both sides; got " + winR + " / " + sysL);
            Rect famB = bar.Bounds(bar.Family), clkB = bar.Bounds(bar.Clock);
            Check(Near(famB.Left, TopBarRules.EdgePad) && Near(famB.Height, TopBarRules.PillH) && Near(famB.Top, 4) && Near(1440 - clkB.Right, TopBarRules.EdgePad) && Near(clkB.Height, 24),
                "pills are 24 tall with 4 above and below, 6 from the screen edges; got core at " + famB + ", clock at " + clkB);
            var none = new TopBarView(1);
            none.Root.Width = 1440;
            none.Apply(new TopBarState { Now = new DateTime(2026, 11, 27, 12, 40, 0) });
            double nFrom, nTo;
            none.Zone(out nFrom, out nTo);
            Check(!none.HasCutout && Near(nFrom, nTo) && Near(none.LeftWidth, 712), "without kapsula.txt there is no cutout and no default width: the middle stays solid, each side 1440 / 2 − 8");

            // Автоскрытие: места у Windows не занимает; прячется, когда курсор ушёл, и выезжает от верхнего края
            Check(!TopBarRules.Reveal(349, false, false) && TopBarRules.Reveal(350, false, false) && !TopBarRules.Reveal(5000, true, false) && !TopBarRules.Reveal(5000, false, true),
                "auto-hide: the bar comes back only after the cursor stays at the top edge for 350 ms, with the mouse buttons up and no full-screen app (title bars and close buttons stay usable)");
            Check(!TopBarRules.Conceal(false, false, 699) && TopBarRules.Conceal(false, false, 700) && !TopBarRules.Conceal(true, false, 99999) && !TopBarRules.Conceal(false, true, 99999),
                "…and leaves 700 ms after the cursor left it, never while it is under the cursor or a menu of it is open");
            var s0 = new Store(null);
            Check(!s0.TopBarAutoHide, "auto-hide of the top bar is off by default");
            s0.Apply("topBarAutoHide", true);
            Check(s0.TopBarAutoHide, "settings.set topBarAutoHide=true switches it on");
            Check(Presence.Away(false, new Store(null) { View = "topbar" }.DockView), "with the top bar on the dock is not shown at all: at the bottom stays the Windows taskbar");

            // Правая часть: значки шрифтом Windows, календарь
            Check(TopBarRules.NetGlyph(true, true) == TopBarRules.GlyphWifi && TopBarRules.NetGlyph(true, false) == TopBarRules.GlyphEthernet && TopBarRules.NetGlyph(false, true) == TopBarRules.GlyphOffline, "network glyph: Wi-Fi, cable or offline");
            Check(TopBarRules.VolumeGlyph(0.5, true) == "" && TopBarRules.VolumeGlyph(0, false) == "" && TopBarRules.VolumeGlyph(0.2, false) == "" && TopBarRules.VolumeGlyph(0.5, false) == "" && TopBarRules.VolumeGlyph(1, false) == "", "volume glyph by level, muted — the crossed speaker");
            Check(TopBarRules.BatteryGlyph(0, false) == "" && TopBarRules.BatteryGlyph(82, false) == "" && TopBarRules.BatteryGlyph(100, false) == "" && TopBarRules.BatteryGlyph(40, true) == "" && TopBarRules.BatteryGlyph(100, true) == "", "battery glyph in tens of percent, charging ones while plugged in");
            DateTime[] month = TopBarRules.Month(2026, 11);
            Check(month.Length == 42 && month[0] == new DateTime(2026, 10, 26) && month[6] == new DateTime(2026, 11, 1) && month[41] == new DateTime(2026, 12, 6) && TopBarRules.Month(2026, 6)[0] == new DateTime(2026, 6, 1),
                "the calendar month: six weeks from Monday (November 2026 starts on a Sunday)");
            bool whole = true;
            foreach (double sc in new[] { 1, 1.25, 1.5, 1.75, 2, 2.25, 2.5, 3 })
            {
                double p = TopBarRules.Pixel(sc) * sc;
                if (Math.Abs(p - Math.Round(p)) > 1e-6 || p < 1 || TopBarRules.Pixel(sc) * TopBarRules.CoreSprite.Length > TopBarRules.IconPx + 1e-6 || TopBarRules.Pixel(sc) * TopBarRules.CoreSprite[0].Length > TopBarRules.IconPx + 1e-6) whole = false;
            }
            Check(whole && Near(TopBarRules.Pixel(1), 1) && Near(TopBarRules.Pixel(1.5) * 1.5, 2) && Near(TopBarRules.Pixel(1.25) * 1.25, 1), "core.txt icon pixels are whole screen pixels and the whole sprite fits its 16-point cell at 100–300 % (at 125 % it used to spill out)");
            var spr = BarGlyphs.Core(TopBarRules.Pixel(1.25));
            spr.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Check(spr.DesiredSize.Width <= TopBarRules.IconPx + 0.01 && spr.DesiredSize.Height <= TopBarRules.IconPx + 0.01, "…the drawn sprite too; got " + spr.DesiredSize);
            Check(TopBarRules.NetTip(false, true) == "Нет подключения к сети" && TopBarRules.NetTip(true, true) == "Wi-Fi: подключено", "network tips");
            Check(!TopAppBar.Registered, "a self-test never registers the top bar with Windows");
            // Меню и панели — на мониторе полосы, а не на главном: у монитора слева от главного координаты отрицательные
            double cl = TopBarMenus.Clamp(-100, 336, -2560, 0);
            Check(Near(cl, 0 + TopBarMenus.Shadow - 4 - 336) && Near(TopBarMenus.Clamp(-2600, 336, -2560, 0), -2560 - TopBarMenus.Shadow + 4) && Near(TopBarMenus.Clamp(500, 336, 0, 1920), 500),
                "a menu is kept on the bar's own monitor, 4 points from its edges (a monitor left of the main one too); got " + cl);
            BarExtraChecks();
            BarWindowChecks();
        }

        // Окно верхней полосы: чьё место у Windows, уход окна, остров, полный экран, программа впереди, клавиатура, меню
        static void BarWindowChecks()
        {
            // Место сверху: окно приходит со своим жетоном, закрывающееся отдаёт только своё
            var sent = new List<string>();
            bool answer = true;
            var claim = new BarClaim(delegate(uint msg, IntPtr h) { sent.Add((msg == BarClaim.New ? "new " : "remove ") + h.ToInt64()); return msg != BarClaim.New || answer; });
            IntPtr a = new IntPtr(100), b = new IntPtr(200);
            Check(claim.Claim(1, a) && claim.Registered && claim.Owner == 1 && string.Join(",", sent.ToArray()) == "new 100", "the bar window registers its place once (ABM_NEW) under its own token");
            Check(claim.Claim(1, a) && sent.Count == 1, "registered — the same window does not send ABM_NEW again");
            sent.Clear();
            Check(claim.Claim(2, b) && string.Join(",", sent.ToArray()) == "remove 100,new 200" && claim.Owner == 2,
                "a new bar window (the view switched back on while the old one slides away) takes the place over: the old registration is removed first");
            sent.Clear();
            Check(!claim.Release(1) && sent.Count == 0 && claim.Registered && claim.Owner == 2, "the closing old window releases nothing: the new window keeps its place");
            claim.Lost();
            Check(!claim.Registered && claim.Maybe, "after TaskbarCreated the place is only «maybe registered»");
            Check(claim.Claim(2, b) && string.Join(",", sent.ToArray()) == "remove 200,new 200", "re-registering after TaskbarCreated removes the maybe-registration first (a spurious TaskbarCreated leaves no double bar)");
            sent.Clear();
            Check(claim.Release(2) && string.Join(",", sent.ToArray()) == "remove 200" && !claim.Maybe && claim.Owner == 0, "the owner releases its own place");
            sent.Clear();
            answer = false;
            Check(!claim.Claim(3, a) && !claim.Registered && claim.Maybe, "Windows refused ABM_NEW: the bar does not pretend to be registered, yet counts as maybe-registered");
            Check(!claim.Claim(3, a) && string.Join(",", sent.ToArray()) == "new 100,remove 100,new 100", "a retry after a refusal removes first, then asks again");
            sent.Clear();
            Check(claim.Release(3) && string.Join(",", sent.ToArray()) == "remove 100", "even a refused registration is removed when its window closes (Windows may still hold it)");
            sent.Clear();
            Check(!claim.Drop() && sent.Count == 0, "nothing held — nothing is sent");
            Check(!claim.Claim(0, a) && !claim.Claim(4, IntPtr.Zero) && sent.Count == 0, "no token or no window — no registration");
            Check(TopAppBar.NewToken() != TopAppBar.NewToken(), "every bar window gets its own token");
            Check(TopBarRules.HookSkips(true, false) && !TopBarRules.HookSkips(true, true) && !TopBarRules.HookSkips(false, false) && !TopBarRules.HookSkips(false, true),
                "a bar window leaving for good ignores Windows' messages (TaskbarCreated, ABN_POSCHANGED, display changes belong to the new window), yet a click on it still takes no focus");
            TopAppBarChecks();

            // Уход окна: после Leave новые движения не начинаются, а «потом» самого ухода выполняется всегда
            var moves = new BarMoves();
            int m1 = moves.Start(), m2 = moves.Start();
            Check(m1 != 0 && m2 != 0 && !moves.Done(m1) && moves.Done(m2), "a newer slide cancels the older one's «then»");
            int leave = moves.Leave();
            Check(moves.Start() == 0 && moves.Leaving && moves.Done(leave) && !moves.Done(m2) && !moves.Done(0),
                "once the bar leaves for good no auto-hide or fullscreen slide can start, and the leave's close always runs (no zombie window)");

            // Остров: inBar, окно острова и порядок окон
            Check(double.IsNaN(TopBarRules.Island(Parse("{\"width\":180,\"expanded\":false,\"inBar\":false}"), 180)), "inBar: false — the island is not in the bar: the cutout closes at once");
            Check(Near(TopBarRules.Island(Parse("{\"width\":180,\"expanded\":false,\"inBar\":true}"), double.NaN), 180) && Near(TopBarRules.Island(Parse("{\"width\":180}"), double.NaN), 180),
                "inBar: true or no inBar — the cutout follows the island's width");
            Check(TopBarRules.IslandHwnd(Parse("{\"width\":180,\"hwnd\":132456}")) == 132456 && TopBarRules.IslandHwnd(Parse("{\"width\":180}")) == 0 && TopBarRules.IslandHwnd(Parse("{\"hwnd\":\"12\"}")) == 0
                && TopBarRules.IslandHwnd(null) == 0 && TopBarRules.IslandHwnd(Parse("{\"hwnd\":132456,\"inBar\":false}")) == 0, "the island's window comes from kapsula.island hwnd (a number) while the island is in the bar");
            Check(TopBarRules.IslandExpanded(Parse("{\"expanded\":true}")) && !TopBarRules.IslandExpanded(Parse("{\"expanded\":false}")) && !TopBarRules.IslandExpanded(null)
                && !TopBarRules.IslandExpanded(Parse("{\"expanded\":true,\"inBar\":false}")), "expanded comes from kapsula.island");
            Check(TopBarRules.UnderIsland(true, false, 5) && TopBarRules.UnderIsland(false, true, 5) && !TopBarRules.UnderIsland(false, false, 5) && !TopBarRules.UnderIsland(true, true, 0),
                "z-order: the bar goes right under the island's window when the island expands or the bar was just shown, never without a known window");

            // Полный экран: ABN_FULLSCREENAPP принимается, только если окно правда закрывает монитор
            var mon = new PxRect(0, 0, 2560, 1440);
            var whole = new PxRect(0, 0, 2560, 1440);
            Check(TopBarRules.FullscreenAccept(true, whole, mon, "UnityWndClass"), "ABN_FULLSCREENAPP is taken when the window ahead covers the monitor");
            Check(!TopBarRules.FullscreenAccept(true, new PxRect(0, 0, 2560, 1400), mon, "Chrome_WidgetWin_1"), "…not when it leaves part of the monitor open");
            Check(!TopBarRules.FullscreenAccept(true, whole, mon, "Progman") && !TopBarRules.FullscreenAccept(true, whole, mon, "WorkerW") && !TopBarRules.FullscreenAccept(true, whole, mon, "Shell_TrayWnd"),
                "…nor for the desktop or the taskbar");
            Check(!TopBarRules.FullscreenAccept(false, whole, mon, "UnityWndClass"), "ABN_FULLSCREENAPP(FALSE) — no fullscreen");
            Check(TopBarRules.Covers(new PxRect(-8, -8, 2568, 1448), mon) && !TopBarRules.Covers(whole, new PxRect()), "a window larger than the monitor covers it; an unknown monitor is never covered");
            Check(TopBarRules.FullscreenHolds(true, false, whole, mon) && !TopBarRules.FullscreenHolds(false, false, whole, mon) && !TopBarRules.FullscreenHolds(true, true, whole, mon)
                && !TopBarRules.FullscreenHolds(true, false, new PxRect(0, 0, 1280, 720), mon) && !TopBarRules.FullscreenHolds(true, false, new PxRect(), mon),
                "fullscreen holds only while its window is alive, not minimised and still covers the bar's monitor: a lost ABN_FULLSCREENAPP(FALSE) (Explorer restarted) does not hide the bar for good");
            Check(TopBarRules.FullscreenKept(true, false, whole, mon, true, true) && !TopBarRules.FullscreenKept(true, false, whole, mon, true, false) && TopBarRules.FullscreenKept(true, false, whole, mon, false, false)
                && !TopBarRules.FullscreenKept(false, false, whole, mon, true, true),
                "after TaskbarCreated fullscreen is kept while its window is still in front (a spurious TaskbarCreated does not show the bar over a video), and dropped once another window is in front (a new Explorer may never send FALSE)");
            Check(TopBarRules.FullscreenAhead(7, 7, 7, 7) && TopBarRules.FullscreenAhead(9, 7, 7, 7) && TopBarRules.FullscreenAhead(0, 0, 7, 7) && !TopBarRules.FullscreenAhead(9, 9, 7, 7)
                && !TopBarRules.FullscreenAhead(9, 0, 7, 0), "the fullscreen window or its dialog is in front; nothing in front (switching) counts as still in front");
            Check(TopBarRules.Shown(false, false, true) && !TopBarRules.Shown(true, false, false) && !TopBarRules.Shown(false, true, true) && TopBarRules.Shown(false, true, false),
                "the bar is on screen unless fullscreen, or auto-hide has tucked it away");
            Check(!TopBarRules.Reveal(5000, false, true) && TopBarRules.Reveal(TopBarRules.RevealMs, false, false), "auto-hide: no edge reveal while fullscreen");

            // Программа впереди
            Check(TopBarRules.FrontKind(false, false, false, "Chrome_WidgetWin_1") == "app" && TopBarRules.FrontKind(false, false, false, "Progman") == "desktop" && TopBarRules.FrontKind(false, false, false, "WorkerW") == "desktop",
                "front app: a normal window is an app, the desktop is «Проводник»");
            Check(TopBarRules.FrontKind(false, true, false, "HwndWrapper[Dock.exe;;1]") == "skip" && TopBarRules.FrontKind(false, false, true, "x") == "skip" && TopBarRules.FrontKind(false, false, false, "Shell_TrayWnd") == "skip"
                && TopBarRules.FrontKind(false, false, false, "#32768") == "skip" && TopBarRules.FrontKind(false, false, false, "Windows.UI.Core.CoreWindow") == "skip" && TopBarRules.FrontKind(true, false, false, "") == "skip",
                "the dock's own windows and menus, the island, the taskbar, Start and context menus do not change the front app");
            Check(TopBarRules.FrontName("Google Chrome", "chrome.exe", "x") == "Google Chrome" && TopBarRules.FrontName(null, "notepad.exe", "x") == "notepad" && TopBarRules.FrontName(" ", "Code", null) == "Code"
                && TopBarRules.FrontName("Application Frame Host", "ApplicationFrameHost", "Калькулятор") == "Калькулятор" && TopBarRules.FrontName(null, null, " Диспетчер ") == "Диспетчер" && TopBarRules.FrontName(null, "", null) == "",
                "front app name: FileDescription, else the exe name; Store apps and unreadable processes — the window title; nothing — empty (the bar keeps the previous app)");

            // Клавиатура
            Check(KeyNames.Text(TopBarRules.HotKeyMods, TopBarRules.HotKeyVk) == "Ctrl+Alt+F2", "the bar's keyboard hotkey is Ctrl+Alt+F2 (published in dock.keys)");
            var order = new List<string> { "family", "app", "window", "system", "clock" };
            Check(TopBarRules.Step(order, "family", 1) == "app" && TopBarRules.Step(order, "clock", 1) == "family" && TopBarRules.Step(order, "family", -1) == "clock" && TopBarRules.Step(order, "bin", 1) == "family"
                && TopBarRules.Step(order, null, -1) == "clock" && TopBarRules.Step(new List<string>(), "app", 1) == null, "←/→ walk the visible items in a ring; from a hidden item — from the edge");
            Check(TopBarRules.KeyAct("Left", false) == "prev" && TopBarRules.KeyAct("Right", true) == "next" && TopBarRules.KeyAct("Enter", false) == "open" && TopBarRules.KeyAct("Space", false) == "open"
                && TopBarRules.KeyAct("Down", false) == "open" && TopBarRules.KeyAct("Down", true) == null && TopBarRules.KeyAct("Enter", true) == null && TopBarRules.KeyAct("Escape", true) == "leave" && TopBarRules.KeyAct("Tab", false) == null,
                "keys: ←/→ move (in a menu — to the neighbour's menu), Enter, Space and ↓ open, Esc leaves; ↑↓ and Enter inside a menu stay the menu's");
            Check(string.Join(",", TopBarRules.PillOrder) == "family,app,window,bin,weather,system,clock", "the keyboard order is the bar's left-to-right order");
            Check(TopBarRules.HandsOff("new") && TopBarRules.HandsOff("min") && TopBarRules.HandsOff("minall") && TopBarRules.HandsOff("session:lock") && TopBarRules.HandsOff("taskmgr")
                && TopBarRules.HandsOff("menu:maska:theme") && TopBarRules.HandsOff("docksettings")
                && !TopBarRules.HandsOff("topmost") && !TopBarRules.HandsOff("autohide") && !TopBarRules.HandsOff("maximize") && !TopBarRules.HandsOff("max") && !TopBarRules.HandsOff(null),
                "an item chosen from the keyboard that launches or minimises does not hand focus back to the window it came from");
            Check(TopBarRules.GiveBack(true, true, false, true) && !TopBarRules.GiveBack(false, true, false, true) && !TopBarRules.GiveBack(true, false, false, true)
                && !TopBarRules.GiveBack(true, true, true, true) && !TopBarRules.GiveBack(true, true, false, false),
                "leaving the keyboard mode gives focus back only to a live, not minimised window, and only while the dock still has it");
            Check(TopBarRules.PassFocus(true, false, true) && !TopBarRules.PassFocus(true, true, true) && !TopBarRules.PassFocus(false, false, true) && !TopBarRules.PassFocus(true, false, false),
                "nowhere to give focus back while the dock still has it — it goes to the top window, the bar never keeps it; an item that took focus itself is left alone");
            var view = new TopBarView(1);
            System.Windows.Automation.Peers.AutomationPeer peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(view.Family);
            Check(peer != null && peer.GetAutomationControlType() == System.Windows.Automation.Peers.AutomationControlType.Button && peer.GetName() == "Меню core.txt" && peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke) != null,
                "every bar item is a button for Narrator, with its name and Invoke");
            Check(System.Windows.Automation.AutomationProperties.GetName(view.Root) == "Верхняя полоса dock.txt", "the bar itself is «Верхняя полоса dock.txt»");
            // Левый щелчок по пустому месту полосы — Empty (окно полосы закрывает им открытое меню); по пункту — нет.
            // Нажатие идёт настоящим путём WPF: MouseDown всплывает от ячейки к полосе.
            int empty = 0;
            view.Empty = delegate { empty++; };
            view.Root.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = System.Windows.Input.Mouse.MouseDownEvent });
            var cell = (UIElement)LogicalTreeHelper.GetParent(view.Family);
            cell.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = System.Windows.Input.Mouse.MouseDownEvent });
            Check(empty == 1, "a left click on the empty bar closes the open menu (the bar never takes activation, so the menu's Deactivated never comes); a click on an item does not count; got " + empty);
            view.Stop();

            // Сеть: пачка сообщений Windows — одно чтение за раз и ещё одно после него
            var g = new NetGate();
            Check(g.Ask() && !g.Ask() && !g.Ask() && g.Done() && !g.Done() && g.Ask(),
                "a burst of network changes: one read at a time and exactly one more after it, not one read per message on the UI thread");

            // Меню «Окно» и меню полосы
            int vk;
            bool sh;
            Check(TopBarRules.WindowChord("snapleft", out vk, out sh) && vk == 0x25 && !sh && TopBarRules.WindowChord("snapright", out vk, out sh) && vk == 0x27 && !sh
                && TopBarRules.WindowChord("layouts", out vk, out sh) && vk == 'Z' && TopBarRules.WindowChord("monitor", out vk, out sh) && vk == 0x27 && sh
                && TopBarRules.WindowChord("all", out vk, out sh) && vk == 0x09 && !TopBarRules.WindowChord("topmost", out vk, out sh) && !TopBarRules.WindowChord("min", out vk, out sh),
                "the Window menu: Win+←, Win+→, Win+Z, Win+Shift+→, Win+Tab without smena.txt; minimize, maximize and «on top» are not chords");
            Check(TopBarRules.BinName(BinInfo.From(HubLink.Msg("count", 12, "bytes", 1395864371L))) == "Корзина: 12\u00A0объектов, 1,3\u00A0ГБ" && TopBarRules.BinName(BinInfo.From(HubLink.Msg("count", 0, "bytes", 0L))) == "Корзина: пусто"
                && TopBarRules.BinName(null) == "Корзина", "Narrator name of the bin: «Корзина: 12 объектов, 1,3 ГБ» (no-break spaces as in BinRules), «Корзина: пусто»");
            List<BarRow> br = TopBarRules.BarRows(true);
            Check(br.Count == 3 && br[0].Act == "autohide" && br[0].Check && br[1].Act == "docksettings" && br[1].Label == "Параметры dock.txt…" && br[2].Act == "off" && br[2].Label == "Выключить верхнюю полосу"
                && !TopBarRules.BarRows(false)[0].Check, "right-click on the empty bar: auto-hide (check), the dock's settings in core.txt, turn the bar off");
            Check(TopBarRules.CoreRows(true, true, true)[0].Act == "library" && !TopBarRules.CoreRows(true, true, false).Exists(delegate(BarRow r) { return r.Act == "library"; }),
                "«Программы…» (kapsula library.toggle) only while kapsula.txt is connected");
            Check(TopBarRules.ToNextMinute(new DateTime(2026, 11, 25, 14, 5, 59, 900)) == 150 && TopBarRules.ToNextMinute(new DateTime(2026, 11, 25, 14, 5, 0, 0)) == 60050, "the clock timer fires just after the minute changes");
            BarReviewChecks();
        }

        // После ревью окна полосы: приложения из Магазина, сочетания меню «Окно», панели по правому краю, ←/→ в меню
        // полосы, вырез у суженной полосы, плитки питания с клавиатуры, программа впереди без файла, масштаб
        static void BarReviewChecks()
        {
            // Меню программы для приложений из Магазина: рамку ApplicationFrameHost не завершают и по её файлу окна не ищут
            BarApp host = TopBarRules.AppCaps("Калькулятор", "ApplicationFrameHost", false, null, true, 4242, 1, false);
            List<BarRow> hr = TopBarRules.AppRows(host, null);
            Check(!host.CanKill && !host.CanNew && !host.CanReveal && !host.HasWindows && !hr.Find(delegate(BarRow r) { return r.Act == "kill"; }).Enabled
                && !hr.Find(delegate(BarRow r) { return r.Act == "close"; }).Enabled && !hr.Find(delegate(BarRow r) { return r.Act == "minall"; }).Enabled,
                "a Store-app frame without its app inside (ApplicationFrameHost.exe) is never ended, closed or minimised by its file: that would hit every Store app at once");
            Check(TopBarRules.IsFrameHost("ApplicationFrameHost.exe") && TopBarRules.IsFrameHost("applicationframehost") && !TopBarRules.IsFrameHost("CalculatorApp") && !TopBarRules.IsFrameHost(null),
                "the frame host is recognised by its file name");
            BarApp calc = TopBarRules.AppCaps("Калькулятор", "CalculatorApp", false, "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", true, 4243, 1, true);
            Check(calc.CanKill && calc.CanNew && !calc.CanReveal && calc.HasWindows && calc.Exe == "CalculatorApp",
                "the app inside the frame: its own process can be ended, a new window comes from shell:AppsFolder, no «Show in folder» (WindowsApps is closed)");
            BarApp files = TopBarRules.AppCaps("Проводник", "explorer", false, null, true, 77, 1, true), desk = TopBarRules.AppCaps("Проводник", "explorer", true, null, true, 77, 1, false);
            List<BarRow> er = TopBarRules.AppRows(files, null);
            Check(!files.CanKill && files.Explorer && er.Exists(delegate(BarRow r) { return r.Act == "closefolders"; }) && !er.Exists(delegate(BarRow r) { return r.Act == "kill"; }) && !desk.CanReveal && desk.Explorer,
                "Explorer is never ended; «Close all windows» closes only folder windows; the desktop has no folder to show");
            BarApp note = TopBarRules.AppCaps("Блокнот", "notepad", false, null, true, 88, 1, true), self = TopBarRules.AppCaps("dock.txt", "Dock", false, null, true, 1, 1, true);
            Check(note.CanKill && note.CanNew && note.CanReveal && !self.CanKill && !TopBarRules.AppCaps("x", "x", false, null, false, 0, 1, false).CanNew,
                "an ordinary program: everything; the dock itself is never ended; no file — no new window");
            Check(TopBarRules.KillSame(@"C:\a\app.exe", @"c:\A\APP.EXE", 42, 1) && !TopBarRules.KillSame(@"C:\a\app.exe", @"C:\b\other.exe", 42, 1) && !TopBarRules.KillSame(@"C:\a\app.exe", null, 42, 1)
                && !TopBarRules.KillSame(null, @"C:\a\app.exe", 42, 1) && !TopBarRules.KillSame(@"C:\a\app.exe", @"C:\a\app.exe", 1, 1) && !TopBarRules.KillSame(@"C:\a\app.exe", @"C:\a\app.exe", 0, 1)
                && !TopBarRules.KillSame(@"C:\Windows\explorer.exe", @"C:\Windows\explorer.exe", 42, 1),
                "«Завершить задачу» ends a process only while its number still belongs to the same file: a reused PID, the dock and Explorer are never killed");
            Check(TopBarRules.FrontGone(false, 5, false) && !TopBarRules.FrontGone(false, 5, true) && !TopBarRules.FrontGone(true, 5, false) && !TopBarRules.FrontGone(false, 0, false),
                "a closed front app falls back to «Проводник» even when the taskbar or nothing is in front");
            Check(TopBarRules.FrontRecheck(false, true, true) == "again" && TopBarRules.FrontRecheck(false, false, false) == "desktop" && TopBarRules.FrontRecheck(false, true, false) == "desktop"
                && TopBarRules.FrontRecheck(false, false, true) == null && TopBarRules.FrontRecheck(true, true, false) == null && TopBarRules.FrontRecheck(true, false, true) == null,
                "a Store frame seen before its app moved in is asked again (so «Завершить задачу» gets the app's own process); a closed front app becomes «Проводник»");

            // Программа впереди та же или другая: файл не узнать — по процессу и заголовку
            Check(TopBarRules.SameFront(null, null, "A", 5, false, null, null, "A", 5) && !TopBarRules.SameFront(null, null, "B", 6, false, null, null, "A", 5)
                && !TopBarRules.SameFront(@"C:\a.exe", null, "A", 5, false, null, null, "A", 5),
                "two unreadable processes in a row are two apps: the bar does not keep the first one's name");
            Check(TopBarRules.SameFront(@"C:\b.exe", null, "x", 5, false, @"c:\B.EXE", null, "y", 6) && !TopBarRules.SameFront(@"C:\h.exe", null, "Калькулятор", 5, true, @"C:\h.exe", null, "Параметры", 5)
                && !TopBarRules.SameFront(@"C:\w.exe", "A!App", "x", 5, false, @"C:\w.exe", "B!App", "x", 5),
                "same file — same app (titles change); a frame without its app — by title; two packaged apps of one file — by AUMID");

            // Сочетание меню «Окно» — только окну-цели, вышедшему вперёд
            Check(TopBarRules.ChordTarget(0, 9, 9) && TopBarRules.ChordTarget(5, 5, 5) && TopBarRules.ChordTarget(5, 7, 5) && !TopBarRules.ChordTarget(5, 7, 7) && !TopBarRules.ChordTarget(5, 0, 0),
                "Win+←/→/Z go out only while the target (or its dialog) is in front; «All windows» needs no target");

            // Панели — по правому краю пункта, меню — по левому; в окне полосы и в снимках одно правило
            Check(TopBarRules.RightAligned("weather") && TopBarRules.RightAligned("system") && TopBarRules.RightAligned("clock") && !TopBarRules.RightAligned("family")
                && !TopBarRules.RightAligned("app") && !TopBarRules.RightAligned("window") && !TopBarRules.RightAligned("bin") && !TopBarRules.RightAligned("bar"),
                "panels (weather, quick settings, calendar) open under the right edge of their item, menus under the left edge");
            Check(TopBarRules.IsPill("bin") && TopBarRules.IsPill("clock") && !TopBarRules.IsPill("bar") && !TopBarRules.IsPill(null) && !TopBarRules.HoverSwitch("bar", "clock"),
                "the right-click bar menu is not an item of the bar: ←/→ and hovering do not switch away from it");

            // Вырез у суженной полосы: остров стоит по середине монитора, а не полосы
            var monitor = new PxRect(0, 0, 2560, 1440);
            var narrow = new PxRect(0, 0, 2260, 32);   // справа боковая полоса 300 (например, Edge)
            double center = TopBarRules.IslandCenter(monitor, narrow, 1);
            Check(Near(center, 1280) && TopBarRules.Cutout(212, 2260, 1, TopBarRules.CutR, center).Same(new PxRect(1182, 0, 1378, 32)) && Near(TopBarRules.Side(2260, 212, center), 866)
                && TopBarRules.Cutout(212, 1440, 1, TopBarRules.CutR, double.NaN).Same(TopBarRules.Cutout(212, 1440, 1)),
                "Windows narrowed the bar beside a side bar: the cutout stays under the island at the monitor's middle, both sides keep clear of it; got center " + center);
            Check(Near(TopBarRules.IslandCenter(new PxRect(0, 0, 2560, 1440), new PxRect(0, 0, 2560, 64), 2), 640) && double.IsNaN(TopBarRules.IslandCenter(monitor, new PxRect(), 1)),
                "…at 200 % the middle is in WPF points; no band — no centre");
            var shifted = new TopBarView(1) { Center = 570 };
            shifted.Root.Width = 1440;
            shifted.Apply(new TopBarState { Island = 212, Now = new DateTime(2026, 11, 27, 12, 40, 0) });
            Check(shifted.CutoutPx.Same(new PxRect(472, 0, 668, 32)) && Near(shifted.LeftWidth, 570 - 106 - 8), "the bar view cuts its hole at the given centre; got " + shifted.CutoutPx);
            shifted.Stop();

            // Плитки питания: кнопки для экранного диктора и с клавиатуры
            var ran = new List<string>();
            var fm = new PopMenu();
            TopBarMenus.Family(fm, TopBarRules.CoreRows(true, true, false), delegate(string a) { ran.Add(a); }, null);
            var tiles = new List<PillFace>();
            FindAll(fm.Content as DependencyObject, tiles);
            bool buttons = tiles.Count == 4;
            foreach (PillFace t in tiles)
            {
                var tp = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(t);
                if (tp == null || tp.GetAutomationControlType() != System.Windows.Automation.Peers.AutomationControlType.Button || tp.GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke) == null) buttons = false;
            }
            Check(buttons && System.Windows.Automation.AutomationProperties.GetName(tiles[0]) == "Блокировка", "the power tiles are buttons with names and Invoke for Narrator; got " + tiles.Count);
            System.Windows.Controls.Border taskRow;
            System.Windows.Controls.TextBlock taskText;
            Check(TopBarMenus.DangerRow(fm, "Диспетчер задач", out taskRow, out taskText), "the tiles find the menu's last row («Диспетчер задач») in kit.txt's PopMenu — ↓ from it goes to the tiles (if Ui.cs changes, this fails)");
            if (tiles.Count == 4)
            {
                tiles[2].Act();
                bool armedOnly = ran.Count == 0;
                tiles[2].Act();
                Check(armedOnly && ran.Count == 1 && ran[0] == "session:restart", "restart from the keyboard or Narrator also needs the second press");
            }
            try { fm.Close(); } catch { }
            Check(TopBarRules.TileKey("Down", -1, 4, true) == "enter" && TopBarRules.TileKey("Down", -1, 4, false) == null && TopBarRules.TileKey("Tab", -1, 4, true) == "enter"
                && TopBarRules.TileKey("Right", 1, 4, false) == "right" && TopBarRules.TileKey("Left", 1, 4, false) == "left" && TopBarRules.TileKey("Left", 0, 4, false) == null && TopBarRules.TileKey("Right", 3, 4, false) == null
                && TopBarRules.TileKey("Return", 2, 4, false) == "press" && TopBarRules.TileKey("Space", 2, 4, false) == "press" && TopBarRules.TileKey("Up", 2, 4, false) == "up"
                && TopBarRules.TileKey("Down", 2, 4, false) == "rows" && TopBarRules.TileKey("Home", 0, 4, false) == "rows" && TopBarRules.TileKey("Escape", 1, 4, false) == null && TopBarRules.TileKey("Left", -1, 4, true) == null,
                "power tiles by keyboard: ↓ from the last row onto the tiles, ←/→ between them (from the outer ones — the neighbour's menu), Enter and Space press, ↑ back to the rows");

            // Масштаб главного монитора сменился, пока док работает: только запись в журнал
            string sn = TopBarRules.ScaleNote(120, 96);
            Check(sn != null && sn.Contains("125 %") && sn.Contains("100 %") && TopBarRules.ScaleNote(96, 96) == null && TopBarRules.ScaleNote(0, 96) == null && TopBarRules.ScaleNote(144, 0) == null,
                "a new scale of the main display is written to the log (the dock takes it only after a restart)");
            Check(TopBarRules.AutoHideLabel == "Скрывать полосу автоматически" && TopBarRules.BarRows(false)[0].Label == TopBarRules.AutoHideLabel, "the auto-hide switch has one name in the bar's menu and on the dock's page");
            var withBar = new Store(null) { View = "topbar" };
            Dictionary<string, object> ah = Described(withBar, "topBarAutoHide"), bh = Described(withBar, "bin");
            Check(ah != null && (string)ah["label"] == TopBarRules.AutoHideLabel && bh != null && !((string)bh["hint"]).Contains("правый щелчок") && ((string)bh["hint"]).Contains("меню"),
                "the dock's page in core.txt names the auto-hide switch the same way and no longer promises a right-click bin menu");
        }

        static void FindAll<T>(DependencyObject root, List<T> found) where T : DependencyObject
        {
            if (root == null) return;
            if (root is T) found.Add((T)root);
            foreach (object c in LogicalTreeHelper.GetChildren(root))
            {
                var d = c as DependencyObject;
                if (d != null) FindAll(d, found);
            }
        }

        // TopAppBar целиком, с выдуманной Windows (TopAppBar.Fake): что и в каком порядке уходит, когда полосу выключили и
        // сразу включили снова (новое окно, пока прежнее уезжает), когда Windows отказала и когда Проводник перезапустили
        static void TopAppBarChecks()
        {
            var log = new List<string>();
            var hideAt = new List<string>();   // ABM_SETAUTOHIDEBAREX: включить или снять — и у какого левого края монитора
            bool grant = true;
            TopAppBar.Fake = delegate(uint msg, IntPtr h, ref PxRect r, IntPtr p)
            {
                string n = msg == TopAppBar.MsgNew ? "new" : msg == TopAppBar.MsgRemove ? "remove" : msg == TopAppBar.MsgQueryPos ? "query" : msg == TopAppBar.MsgSetPos ? "setpos"
                    : msg == TopAppBar.MsgMoved ? "moved" : msg == TopAppBar.MsgAutoHide ? "autohide" + p.ToInt64() : "msg" + msg;
                log.Add(n + " " + h.ToInt64());
                if (msg == TopAppBar.MsgAutoHide) hideAt.Add(p.ToInt64() + "@" + r.L);
                return new IntPtr(msg == TopAppBar.MsgNew && !grant ? 0 : 1);
            };
            try
            {
                var pm = new PxRect(0, 0, 2560, 1440);
                long ta = TopAppBar.NewToken(), tb = TopAppBar.NewToken(), tc = TopAppBar.NewToken();
                IntPtr ha = new IntPtr(300), hb = new IntPtr(400);
                bool ok = TopAppBar.Sync(ta, ha, null, pm, 32, true);
                Check(ok && string.Join(",", log.ToArray()) == "new 300,setpos 300,autohide1 300" && TopAppBar.AutoHide,
                    "auto-hide: the bar registers, holds an empty place at the top and asks Windows for an auto-hide bar; got " + string.Join(",", log.ToArray()));
                log.Clear();
                Check(TopAppBar.Sync(ta, ha, null, pm, 32, true) && log.Count == 0, "the same request is not sent to Windows twice");
                ok = TopAppBar.Sync(tb, hb, null, pm, 32, false);
                Check(ok && string.Join(",", log.ToArray()) == "autohide0 300,remove 300,new 400,query 400,setpos 400" && TopAppBar.Owner == tb && TopAppBar.Band.Same(new PxRect(0, 0, 2560, 32)),
                    "the view switched off and on while the old bar slides away: the old window stops being an auto-hide bar, its place is removed, then the new window registers and takes 32 at the top; got "
                    + string.Join(",", log.ToArray()));
                log.Clear();
                TopAppBar.Moved(ta);
                Check(!TopAppBar.Release(ta) && log.Count == 0 && TopAppBar.Registered && TopAppBar.Owner == tb, "the old window moving and closing touches nothing of the new window's place");
                Check(TopAppBar.Release(tb) && string.Join(",", log.ToArray()) == "remove 400" && !TopAppBar.Maybe && TopAppBar.Band.Width == 0, "the new window releases its own place when it closes");
                log.Clear();
                grant = false;
                Check(!TopAppBar.Sync(tc, ha, null, pm, 32, false) && string.Join(",", log.ToArray()) == "new 300" && TopAppBar.Band.Width == 0 && TopAppBar.Maybe && !TopAppBar.Registered,
                    "Windows refused ABM_NEW: no place is set and none is pretended, yet the window counts as maybe-registered");
                log.Clear();
                grant = true;
                Check(TopAppBar.Sync(tc, ha, null, pm, 32, false) && string.Join(",", log.ToArray()) == "remove 300,new 300,query 300,setpos 300",
                    "the retry removes the maybe-registration first, then registers and places the bar; got " + string.Join(",", log.ToArray()));
                log.Clear();
                TopAppBar.Lost(ta);   // TaskbarCreated у старого, уезжающего окна
                Check(TopAppBar.Registered && TopAppBar.Sync(tc, ha, null, pm, 32, false) && log.Count == 0,
                    "TaskbarCreated seen by a closing old bar window does not unregister the new window's place; got " + string.Join(",", log.ToArray()));
                log.Clear();
                TopAppBar.Lost(tc);
                Check(TopAppBar.Sync(tc, ha, null, pm, 32, false) && string.Join(",", log.ToArray()) == "remove 300,new 300,query 300,setpos 300",
                    "after TaskbarCreated the bar registers again, removing first (a spurious TaskbarCreated leaves no second bar)");
                log.Clear();
                Check(TopAppBar.Remove() && string.Join(",", log.ToArray()) == "remove 300" && !TopAppBar.Maybe, "the dock leaving removes whatever is held");

                // Смена раскладки мониторов: скрывающаяся полоса — заново, даже если прямоугольник главного монитора тот же.
                // Мониторы выдуманные: A — главный (pm), B — справа такой же.
                var displays = new Dictionary<string, PxRect> { { "A", pm }, { "B", new PxRect(2560, 0, 5120, 1440) } };
                TopAppBar.FakeDeviceAt = delegate(PxRect r) { foreach (KeyValuePair<string, PxRect> d in displays) if (d.Value.Same(r)) return d.Key; return null; };
                TopAppBar.FakeDeviceRect = delegate(string dev, out PxRect r) { return displays.TryGetValue(dev, out r); };
                long td = TopAppBar.NewToken();
                IntPtr hd = new IntPtr(500);
                log.Clear();
                TopAppBar.Sync(td, hd, null, pm, 32, true);
                log.Clear();
                TopAppBar.Dirty();
                Check(TopAppBar.Sync(td, hd, null, pm, 32, true) && string.Join(",", log.ToArray()) == "setpos 500", "ABN_POSCHANGED does not churn the auto-hide registration; got " + string.Join(",", log.ToArray()));
                log.Clear();
                hideAt.Clear();
                // Главным сделали B: он теперь на месте A, а A ушёл вправо
                displays["A"] = new PxRect(2560, 0, 5120, 1440);
                displays["B"] = pm;
                TopAppBar.Dirty(true);
                Check(TopAppBar.Sync(td, hd, null, pm, 32, true) && string.Join(",", log.ToArray()) == "setpos 500,autohide0 500,autohide1 500",
                    "a display change re-registers the auto-hide bar even when the new primary has the same rectangle (primary swapped between equal monitors); got " + string.Join(",", log.ToArray()));
                Check(string.Join(",", hideAt.ToArray()) == "0@2560,1@0",
                    "…the old auto-hide bar is removed at the old monitor where it is now (not at the old rectangle, which is the new primary's), the new one is set on the new primary; got " + string.Join(",", hideAt.ToArray()));
                log.Clear();
                Check(TopAppBar.Sync(td, hd, null, pm, 32, true) && log.Count == 0, "…once: the next request with nothing changed sends nothing; got " + string.Join(",", log.ToArray()));
                hideAt.Clear();
                displays["B"] = new PxRect(-2560, 0, 0, 1440);   // B ушёл влево, а полоса закрывается раньше, чем узнала об этом
                TopAppBar.Remove();
                Check(string.Join(",", hideAt.ToArray()) == "0@-2560", "the leaving bar removes its auto-hide bar where its monitor is now; got " + string.Join(",", hideAt.ToArray()));
                displays.Clear();
                TopAppBar.Sync(td, hd, null, pm, 32, true);
                hideAt.Clear();
                TopAppBar.Remove();
                Check(string.Join(",", hideAt.ToArray()) == "0@0", "monitor unknown — removed at the rectangle it was set at; got " + string.Join(",", hideAt.ToArray()));
            }
            finally
            {
                TopAppBar.Remove();
                TopAppBar.Fake = null;
                TopAppBar.FakeDeviceAt = null;
                TopAppBar.FakeDeviceRect = null;
            }
        }

        // Верхняя полоса: погода, счётчики непрочитанного, события под календарём, корзина, светлая тема, файлы над значком
        static void BarExtraChecks()
        {
            // Погода — кнопкой справа, пока kapsula.txt её присылает
            WeatherInfo w = WeatherInfo.From(Parse("{\"temp\":2.6,\"text\":\"облачно\",\"icon\":\"cloudy\",\"city\":\"Москва\"}"));
            Check(!TopBarRules.WeatherShown(null) && TopBarRules.WeatherShown(w) && WeatherInfo.From(Parse("{\"text\":\"снег\"}")) == null, "the weather button is there only while kapsula.weather has a temperature");
            Check(TopBarRules.WeatherTemp(w) == "+3°" && TopBarRules.WeatherTemp(WeatherInfo.From(Parse("{\"temp\":-12.4}"))) == "−12°" && TopBarRules.WeatherTemp(WeatherInfo.From(Parse("{\"temp\":0.3}"))) == "0°" && TopBarRules.WeatherTemp(null) == "",
                "temperature on the bar: «+3°», «−12°», «0°»");
            Check(TopBarRules.WeatherWord(w) == "Облачно" && TopBarRules.WeatherWord(WeatherInfo.From(Parse("{\"temp\":1,\"text\":\"сильный ливень с градом\"}"))) == "Сильный ливен…" && TopBarRules.WeatherWord(WeatherInfo.From(Parse("{\"temp\":1}"))) == "",
                "the condition word: capitalised, cut at 14 letters with «…», none without text; got " + TopBarRules.WeatherWord(w));
            var v = new TopBarView(1) { Culture = new System.Globalization.CultureInfo("ru-RU", false) };
            v.Root.Width = 1440;
            v.Apply(new TopBarState { Island = 200, Now = new DateTime(2026, 11, 27, 12, 40, 0) });
            v.SetExtras(new BarExtras());
            Check(v.Weather.Visibility == Visibility.Collapsed && v.Bin.Visibility == Visibility.Collapsed, "kapsula.txt offline or no weather — no weather button; metla.txt nowhere — no bin");
            v.SetExtras(new BarExtras { Weather = w });
            v.Layout();
            Check(v.Weather.Visibility == Visibility.Visible && v.WeatherText == "+3° Облачно" && (string)v.Weather.ToolTip == "облачно · Москва", "with weather: glyph, «+3°» and the word when there is room; got " + v.WeatherText);
            v.Root.Width = 470;
            v.Layout();
            Check(!v.WeatherWordShown && v.WeatherText == "+3°" && v.LastFit.Steps >= 1, "a narrow bar — first the weather word goes, the temperature stays; got " + v.WeatherText);
            v.Root.Width = 1440;
            v.Layout();
            Check(v.WeatherWordShown, "…and the word comes back when there is room again");
            v.SetExtras(new BarExtras());
            Check(v.Weather.Visibility == Visibility.Collapsed, "the weather goes away (kapsula.txt closed) — so does the button");

            // Корзина metla.txt
            v.SetExtras(new BarExtras { Bin = true, BinData = BinInfo.From(Parse("{\"count\":0,\"bytes\":0}")) });
            Check(v.Bin.Visibility == Visibility.Visible && !v.BinFullShown && (string)v.Bin.ToolTip == "Корзина\nпусто", "an empty bin: the bin glyph without the dot, «пусто» in the tip");
            v.SetExtras(new BarExtras { Bin = true, BinData = BinInfo.From(Parse("{\"count\":3,\"bytes\":2048}")) });
            Check(v.BinFullShown && (string)v.Bin.ToolTip == BinRules.Tip(BinInfo.From(Parse("{\"count\":3,\"bytes\":2048}"))) && ((string)v.Bin.ToolTip).StartsWith("Корзина\n3"), "a full bin: the dot, what is in it in the tip; got " + v.Bin.ToolTip);
            v.SetExtras(new BarExtras { Bin = true });
            Check(v.Bin.Visibility == Visibility.Visible && !v.BinFullShown && (string)v.Bin.ToolTip == "Корзина\n" + BinRules.Offline, "metla.txt installed but not running — the bin stays (it opens Explorer's), «не запущена» in the tip");
            Check(!TopBarRules.BinFull(null) && !TopBarRules.BinFull(BinInfo.From(Parse("{\"count\":0,\"bytes\":0}"))) && TopBarRules.BinFull(BinInfo.From(Parse("{\"count\":1,\"bytes\":0}"))), "full means something is in it");

            // События под календарём
            CalendarInfo cal = CalendarInfo.From(Parse("{\"events\":[{\"title\":\"Утро\",\"start\":\"09:00\",\"end\":\"10:00\"},{\"title\":\"ДР\",\"start\":\"00:00\",\"end\":\"23:59\"},{\"title\":\"Созвон\",\"start\":\"13:00\",\"end\":\"13:30\"},"
                + "{\"title\":\"Ревью\",\"start\":\"15:00\",\"end\":\"16:00\"},{\"title\":\"Спорт\",\"start\":\"18:30\",\"end\":\"18:30\"},{\"title\":\"Кино\",\"start\":\"21:00\",\"end\":\"23:00\"}]}"));
            DateTime noon = new DateTime(2026, 11, 27, 12, 40, 0);
            List<CalendarEvent> ag = TopBarRules.Agenda(cal, noon);
            Check(ag.Count == 4 && ag[0].Title == "ДР" && ag[1].Title == "Созвон" && ag[3].Title == "Спорт", "under the month: what is left of today, no more than four (the morning one is over)");
            Check(TopBarRules.AgendaTime(ag[0]) == "весь день" && TopBarRules.AgendaTime(ag[1]) == "13:00–13:30" && TopBarRules.AgendaTime(ag[3]) == "18:30", "event times: «весь день», «13:00–13:30», «18:30»");
            Check(TopBarRules.Agenda(null, noon).Count == 0 && new CalendarView(noon, null).AgendaCount == 0 && new CalendarView(noon, cal).AgendaCount == 4 && TopBarRules.Agenda(cal, new DateTime(2026, 11, 27, 23, 30, 0)).Count == 1,
                "no kapsula.calendar — no list; late at night only the all-day event is left");

            // Светлая и тёмная тема
            System.Windows.Media.Color acc = BarAccent.Brush.Color;
            Check(BarTheme.Of("label", true) == Tokens.Light.Label && BarTheme.Of("label", false) == System.Windows.Media.Colors.White && BarTheme.Of("hover", true) == System.Windows.Media.Colors.Black && BarTheme.Of("hover", false) == System.Windows.Media.Colors.White,
                "palette: near-black text and black hover in light, white in dark");
            System.Windows.Media.Color menuL = BarTheme.Of("menu", true), rimL = BarTheme.Of("rim", true);
            Check(menuL.R == 0xF3 && menuL.G == 0xF3 && menuL.B == 0xF3 && rimL.R == 0 && rimL.A >= 0x0F && rimL.A <= 0x15 && BarTheme.Of("menu", false) == Tokens.Dark.Menu,
                "light flyouts are #F3F3F3 with a black 6–8 % border; dark ones as before");
            Check(BarTheme.Of("tint", true).R == 0xF3 && BarTheme.Of("tint", false).R == 0x20 && BarTheme.Of("glass", true).R == 0xF3 && BarTheme.Of("glass", false).R == 0x20, "the bar tint and the glass backdrop switch with the theme");
            System.Windows.Media.SolidColorBrush hv = BarTheme.Hover();
            bool lightWas = BarTheme.Light;
            BarTheme.Set(true);
            Check(BarTheme.Light && BarTheme.Label.Color == Tokens.Light.Label && BarTheme.Menu.Color == menuL && BarTheme.Tint.Color == BarTheme.Of("tint", true) && hv.Color == System.Windows.Media.Colors.Black && hv.Opacity == 0,
                "switching to light repaints the bar's own brushes in place; hover fills turn black and stay hidden");
            Check(!Ui.Light, "the self-test bar is not attached: the shared kit brushes (the dock's) stay dark");
            BarTheme.Set(false);
            Check(!BarTheme.Light && BarTheme.Label.Color == System.Windows.Media.Colors.White && hv.Color == System.Windows.Media.Colors.White && !BarTheme.Set(false), "…and back to dark; the same theme twice changes nothing");
            BarTheme.Set(lightWas);
            BarAccent.Brush.Color = acc;
            var pal = new byte[32];
            pal[4] = 0x4C; pal[5] = 0xC2; pal[6] = 0xFF; pal[16] = 0x00; pal[17] = 0x5A; pal[18] = 0x9E;
            Check(BarAccent.Pick(pal, null, true) == System.Windows.Media.Color.FromRgb(0x00, 0x5A, 0x9E) && BarAccent.Pick(pal, null, false) == System.Windows.Media.Color.FromRgb(0x4C, 0xC2, 0xFF) && BarAccent.Pick(null, null, true) == BarAccent.LightFallback,
                "accent in light: the palette's dark-1 shade (as the light Windows 11 taskbar), #005FB8 without one");

        }

        // Значение переключателя из первой группы описания
        static bool FirstItem(Store s, string key)
        {
            foreach (Dictionary<string, object> it in (object[])((Dictionary<string, object>)((object[])s.Describe()["groups"])[0])["items"])
                if ((string)it["key"] == key) return it["value"] is bool && (bool)it["value"];
            return false;
        }

        // Ключи всех пунктов описания по порядку
        static string DescribedKeys(Store s)
        {
            string keys = "";
            foreach (object g in (object[])s.Describe()["groups"])
                foreach (Dictionary<string, object> it in (object[])((Dictionary<string, object>)g)["items"]) keys += it["key"] + " ";
            return keys;
        }

        // Пункт описания по ключу (null — его нет)
        static Dictionary<string, object> Described(Store s, string key)
        {
            foreach (object g in (object[])s.Describe()["groups"])
                foreach (Dictionary<string, object> it in (object[])((Dictionary<string, object>)g)["items"]) if ((string)it["key"] == key) return it;
            return null;
        }

        // Варианты выбора: «значение=подпись|…»
        static string Options(Dictionary<string, object> item)
        {
            string text = "";
            if (item != null && item["options"] is object[]) foreach (Dictionary<string, object> o in (object[])item["options"]) text += o["value"] + "=" + o["label"] + "|";
            return text;
        }

        // 0.8: компактная панель Windows по слову человека, один перезапуск Проводника на всех, вопрос при первом запуске,
        // сторож панели задач и уборка за 0.7.x. Реестр и Проводник не трогаются: в проверке TaskbarMode.Live = false.
        static void TaskbarChecks()
        {
            // ── Запись TabletPostureTaskbar — только по слову человека ──
            Check(!TaskbarMode.Live && !Autostart.Live, "a self-test never reads or writes the registry and never restarts Explorer");
            int writes = TaskbarMode.Writes;
            bool was = TaskbarMode.Compact;
            Check(!TaskbarMode.Write(true, null) && !TaskbarMode.Write(true, "start") && !TaskbarMode.Write(true, "TaskbarCreated") && !TaskbarMode.Write(false, "SettingsChanged") && !TaskbarMode.Write(true, "migration")
                && TaskbarMode.Writes == writes && TaskbarMode.Compact == was,
                "the compact taskbar is written only for a setting change or a «Включить»: dock start, TaskbarCreated, SettingsChanged and the migration never write it");
            Check(TaskbarRules.MayWrite(TaskbarRules.BySetting) && TaskbarRules.MayWrite(TaskbarRules.ByConsent) && !TaskbarRules.MayWrite(null) && !TaskbarRules.MayWrite(""), "two reasons only: the setting and the consent");
            Check(TaskbarRules.Value(true) == "compact" && TaskbarRules.Value(false) == "default", "the setting value follows the registry value");
            // Запуск дока: настройки читаются, описываются и сохраняются — в реестр ничего не уходит
            string dir = Path.Combine(Path.GetTempPath(), "docktest_08_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(Path.Combine(dir, "state.json"), "{\"settings\":{\"view\":\"compact\",\"bar\":\"modern\",\"replaceTaskbar\":false}}");
                var st = new Store(dir);
                st.Load();
                st.Describe();
                st.Save();
                Check(TaskbarMode.Writes == writes, "loading, describing and saving the settings of 0.7 «compact» writes nothing to the registry");

                // ── settings.set taskbar: одна запись и один перезапуск ──
                int checks = 0, starts = 0;
                string refuse = null;
                st.RestartCheck = delegate { checks++; return refuse; };
                st.RestartStart = delegate { starts++; return null; };
                st.Apply("taskbar", "compact");
                Check(TaskbarMode.Compact && TaskbarMode.Writes == writes + 1 && starts == 1 && checks == 1, "settings.set taskbar=compact: asked whether Explorer may restart, then one write and one restart");
                st.Apply("taskbar", "compact");
                Check(TaskbarMode.Writes == writes + 1 && starts == 1, "the same value again: nothing written, Explorer left alone");
                refuse = "Проводник перезапускался меньше минуты назад — попробуйте чуть позже";
                string message = null;
                try { st.Apply("taskbar", "default"); } catch (Exception e) { message = e.Message; }
                Check(message == refuse && TaskbarMode.Compact && TaskbarMode.Writes == writes + 1 && starts == 1, "Explorer may not restart now: the value is not written and core.txt gets the reason, got " + message);
                refuse = null;
                st.Apply("taskbar", "default");
                Check(!TaskbarMode.Compact && TaskbarMode.Writes == writes + 2 && starts == 2, "…and back to the usual taskbar: one write, one restart");
                message = null;
                try { st.Apply("taskbar", "tablet"); } catch (Exception e) { message = e.Message; }
                Check(message == "нужно одно из: compact, default" && TaskbarMode.Writes == writes + 2, "an unknown taskbar value is refused");
                Check(st.SetTaskbar(true, "start") == "Не удалось записать настройку Windows" && !TaskbarMode.Compact && starts == 2, "a write for any other reason is refused before Explorer is touched");
                Check(st.SetTaskbar(true, TaskbarRules.ByConsent) == null && TaskbarMode.Compact && starts == 3, "«Включить» in the question: the same one write and one restart");
                st.Apply("taskbar", "default");
                Check(!TaskbarMode.Compact && starts == 4, "(the self-test puts the remembered value back)");
                Check(!File.ReadAllText(Path.Combine(dir, "state.json")).Contains("\"taskbar\""), "the Windows taskbar choice never lands in state.json");
                // Выбор в настройках — это и ответ на вопрос про компактную панель: второй раз он не появится
                string asked = Path.Combine(dir, ConsentRules.Marker);
                Check(st.ConsentAnswered && File.Exists(asked) && ConsentRules.Answer(File.ReadAllText(asked)) == ConsentRules.No && File.ReadAllText(asked).Contains(" " + TaskbarRules.BySetting),
                    "settings.set taskbar=default counts as the answer to the compact question: compact-asked.txt says «no … setting»");
                File.Delete(asked);
                st.Apply("taskbar", "default");
                Check(st.ConsentAnswered && starts == 4, "choosing the value the taskbar already has is an answer too, and Explorer is left alone");
                File.Delete(asked);
                // Перезапуск всё же не начался после записи (core.txt как раз остановил Проводник) — значение как было
                int written = TaskbarMode.Writes;
                st.RestartStart = delegate { starts++; return "Проводник сейчас остановлен core.txt ради модов Windhawk — core.txt запустит его сам"; };
                message = null;
                try { st.Apply("taskbar", "compact"); } catch (Exception e) { message = e.Message; }
                Check(message != null && message.StartsWith("Проводник сейчас остановлен") && !TaskbarMode.Compact && TaskbarMode.Writes == written + 2 && !st.ConsentAnswered,
                    "the restart did not start after the write: the value goes back, core.txt gets the reason, and it is no answer to the question");
                st.RestartStart = delegate { starts++; return null; };
                Check(st.SetTaskbar(false, "start") == "Не удалось записать настройку Windows" && !st.ConsentAnswered, "a write for any other reason writes no answer either, even when the value is already so");
                // Вопрос и выход дока: ответ — только то, что сделал человек
                Check(!ConsentRules.RememberNo(false, false) && !ConsentRules.RememberNo(false, true), "the dock exits (core.txt quit or update, logoff) while the question is open: no answer is written, it is asked next time");
                Check(ConsentRules.RememberNo(true, false) && !ConsentRules.RememberNo(true, true), "«Не сейчас», the caption cross, Esc or Alt+F4 — «no»; «Включить» is written by SetTaskbar only once compact is really on");
                Check(st.SetTaskbar(true, TaskbarRules.ByConsent) == null && ConsentRules.Answer(File.ReadAllText(asked)) == ConsentRules.Yes && File.ReadAllText(asked).Contains(" " + TaskbarRules.ByConsent),
                    "«Включить» that worked writes «yes … consent»");
                st.Apply("taskbar", "default");
                File.Delete(asked);
                st.RestartCheck = delegate { return "Проводник перезапускался меньше минуты назад — попробуйте чуть позже"; };
                Check(st.SetTaskbar(true, TaskbarRules.ByConsent) == "Проводник перезапускался меньше минуты назад — попробуйте чуть позже" && !TaskbarMode.Compact && !st.ConsentAnswered,
                    "«Включить» refused (cooldown, core.txt holds Explorer): nothing written, no «yes», the window shows the reason");
                st.RestartCheck = null;
                // Обновились с 0.7.x с уже компактной панелью: вопрос закрыт сразу
                Check(ConsentRules.Settle(true, true, false) && !ConsentRules.Settle(true, true, true) && !ConsentRules.Settle(true, false, false) && !ConsentRules.Settle(false, true, false),
                    "the taskbar is already compact at the first start of 0.8: «yes already» is written without asking, so the question never comes later");
                Check(ConsentRules.Line(true, new DateTime(2026, 12, 15, 10, 0, 0), ConsentRules.Already) == "yes 2026-12-15T10:00:00 already\r\n" && ConsentRules.Answer("yes 2026-12-15T10:00:00 already") == ConsentRules.Yes, "…and that line reads back as «yes»");

                // ── Уборка за 0.7.x ──
                Check(LegacyRules.Previous("1") == 1 && LegacyRules.Previous(" 3\r\n") == 3 && LegacyRules.Previous("0") == 0 && LegacyRules.Previous("7") == -1 && LegacyRules.Previous("x") == -1 && LegacyRules.Previous(null) == -1,
                    "the taskbar state 0.7 saved is a number 0–3, anything else is not trusted");
                Check(string.Join(" ", LegacyRules.Steps(true, 1, true, true).ToArray()) == "state show work icons", "both markers: the old taskbar state back, the taskbar shown, Explorer recounts the work area, tray icons go back to it");
                Check(string.Join(" ", LegacyRules.Steps(true, -1, false, true).ToArray()) == "show", "only the hidden taskbar marker: shown again; the work area was never changed without our tray window");
                Check(string.Join(" ", LegacyRules.Steps(false, -1, true, true).ToArray()) == "icons", "only our old tray window: the icons go back to Explorer");
                Check(LegacyRules.Steps(true, 1, true, false).Count == 0 && LegacyRules.Steps(false, 2, false, true).Count == 0, "Explorer not up yet — wait for its TaskbarCreated; no markers — nothing to undo (never someone else's taskbar)");
                Check(LegacyRules.Consent("restore 2026-11-30T10:00:00") == "no" && LegacyRules.Consent("keep 2026-11-30T10:00:00") == null && LegacyRules.Consent("") == null && LegacyRules.Consent(null) == null,
                    "«Вернуть как было» in 0.7.5 counts as «no» to the compact question; «Оставить» is no answer yet");
                File.WriteAllText(Path.Combine(dir, LegacyRules.TaskbarMarker), "1");
                File.WriteAllText(Path.Combine(dir, LegacyRules.TrayMarker), "1");
                File.WriteAllText(Path.Combine(dir, LegacyRules.ReworkMarker), "restore 2026-11-30T10:00:00");
                File.WriteAllText(Path.Combine(dir, "compact.txt"), "1");
                writes = TaskbarMode.Writes;
                List<string> done = Legacy.Undo(dir);
                Check(string.Join(", ", done.ToArray()) == "consent no, state, show, work, icons", "the migration runs every step once, got " + string.Join(", ", done.ToArray()));
                Check(!File.Exists(Path.Combine(dir, LegacyRules.TaskbarMarker)) && !File.Exists(Path.Combine(dir, LegacyRules.TrayMarker)) && !File.Exists(Path.Combine(dir, LegacyRules.ReworkMarker)) && File.Exists(Path.Combine(dir, "compact.txt")),
                    "the markers of 0.7 are deleted; compact.txt stays (core.txt may read it)");
                Check(ConsentRules.Answer(File.ReadAllText(Path.Combine(dir, ConsentRules.Marker))) == ConsentRules.No, "…and the «restore» answer is now «no» in compact-asked.txt");
                Check(Legacy.Undo(dir).Count == 0 && TaskbarMode.Writes == writes, "a second run has nothing left to do; the migration itself never wrote TabletPostureTaskbar");
                File.Delete(Path.Combine(dir, ConsentRules.Marker));
                File.WriteAllText(Path.Combine(dir, LegacyRules.ReworkMarker), "keep 2026-11-30T10:00:00");
                Check(Legacy.Undo(dir).Count == 0 && !File.Exists(Path.Combine(dir, ConsentRules.Marker)) && !File.Exists(Path.Combine(dir, LegacyRules.ReworkMarker)), "«Оставить» leaves the compact question open");
                Check(Legacy.Undo(null).Count == 0 && Legacy.Undo(Path.Combine(dir, "missing")).Count == 0, "no settings folder (--demo) or an empty one: nothing");
                // Отметку не удалось стереть (только чтение, её держит антивирус): шаги с Windows — всё равно один раз за
                // запуск. Иначе TaskbarCreated от шага «icons» приходит самому доку, и рассылка шла бы по кругу.
                string stuck = Path.Combine(dir, "stuck");
                Directory.CreateDirectory(stuck);
                string stuckTray = Path.Combine(stuck, LegacyRules.TrayMarker);
                File.WriteAllText(stuckTray, "1");
                File.SetAttributes(stuckTray, FileAttributes.ReadOnly);
                List<string> first = Legacy.Undo(stuck), again = Legacy.Undo(stuck);
                Check(string.Join(" ", first.ToArray()) == "icons" && File.Exists(stuckTray) && again.Count == 0,
                    "a marker that cannot be deleted: the steps run once per dock process (no TaskbarCreated storm), the marker waits for the next start, got " + string.Join(" ", first.ToArray()) + " / " + again.Count);
                File.SetAttributes(stuckTray, FileAttributes.Normal);
            }
            finally { try { Directory.Delete(dir, true); } catch { } }

            // ── Перезапуск Проводника: один за раз и не чаще раза в минуту на всех ──
            var gate = new RestartGate();
            Check(gate.Check(0, false, false) == null && gate.Begin(0, false, false) == null && gate.Running, "the first restart starts");
            Check(gate.Begin(100, false, false) == "Проводник уже перезапускается" && gate.Begin(100, false, true) == "Проводник уже перезапускается" && gate.Running, "a second one while it runs is refused: one at a time, even with the taskbar gone");
            gate.Done();
            Check(!gate.Running && gate.Begin(RestartRules.CooldownMs - 1, false, false) == "Проводник перезапускался меньше минуты назад — попробуйте чуть позже", "a minute of quiet after a restart while the taskbar is there or only just coming back (button, tray, setting, question)");
            Check(gate.Begin(RestartRules.CooldownMs, false, false) == null, "after a minute it may start again");
            gate.Done();
            Check(new RestartGate().Begin(0, true, false) == "Проводник сейчас остановлен core.txt ради модов Windhawk — core.txt запустит его сам" && new RestartGate().Begin(0, true, true) != null,
                "nothing at all while core.txt holds Explorer stopped for Windhawk mods");
            // Перезапуск не вернул панель: сторож, его окно и кнопка в нём — без минуты тишины
            {
                var g = new RestartGate();
                var w = new ShellGoneWatch();
                long t0 = 100000;
                Check(g.Begin(t0, false, false) == null, "the owner switches to the compact taskbar: a restart starts at t0");
                Check(!w.Step(t0 + 1000, false, g.Running) && !w.Step(t0 + 3000, false, g.Running) && !w.Gone(t0 + 3000), "while it runs the watchdog does not count");
                g.Done();   // t0 + 4 s: explorer.exe started, but no taskbar
                long t1 = t0 + 4000;
                Check(!w.Step(t1, false, false) && !w.Gone(t1 + ShellGoneWatch.MissingMs - 1) && g.Check(t1 + 5000, false, w.Gone(t1 + 5000)) != null,
                    "a click a moment after the restart, while the new shell may still be coming up: still a minute of quiet");
                Check(w.Step(t1 + ShellGoneWatch.MissingMs, false, false) && w.Gone(t1 + ShellGoneWatch.MissingMs), "15 s later still no taskbar — the window «Панель задач пропала»");
                long click = t1 + ShellGoneWatch.MissingMs + 2000;
                Check(click - t0 < RestartRules.CooldownMs && g.Begin(click, false, w.Gone(click)) == null,
                    "its button works inside the minute: a gone taskbar has nothing to protect");
                Check(!w.Step(click + 1000, false, g.Running) && !w.Gone(click + 1000), "the new restart runs — the watchdog waits again");
                g.Done();
                long t2 = click + 4000;
                Check(!w.Step(t2, false, false) && !w.Step(t2 + ShellGoneWatch.MissingMs - 1, false, false) && w.Step(t2 + ShellGoneWatch.MissingMs, false, false),
                    "that restart did not help either: the window comes back 15 s after it ended (it is not silenced until the taskbar returns)");
                Check(!w.Step(t2 + ShellGoneWatch.MissingMs + 60000, false, false), "«Закрыть» and no restart: the window is not shown again for this outage");
            }
            Check(RestartRules.CooldownMs == 60000 && RestartRules.ShellWaitMs <= 3000 && RestartRules.CheckAfterMs == 10000, "60 s cooldown, 3 s to wait for Windows to bring the shell back (up to 10 s while a new explorer.exe comes up), the taskbar checked 10 s later");
            // Кого завершать: только процесс оболочки
            Func<uint, string> names = delegate(uint pid) { return pid == 10 ? "explorer" : pid == 20 ? "Explorer" : pid == 30 ? "Code" : pid == 99 ? "explorer" : null; };
            Check(RestartRules.Target(10, 20, 20, 500, names) == 10, "the owner of the real Shell_TrayWnd is the one ended");
            Check(RestartRules.Target(0, 20, 10, 500, names) == 20 && RestartRules.Target(0, 0, 10, 500, names) == 10, "no taskbar: the owner of the shell window, then of the desktop (Progman)");
            Check(RestartRules.Target(30, 30, 0, 500, names) == 0 && RestartRules.Target(99, 0, 0, 99, names) == 0 && RestartRules.Target(0, 0, 0, 500, names) == 0 && RestartRules.Target(40, 0, 0, 500, names) == 0,
                "a window of another program, the dock itself, an ended process or nothing: no target — explorer.exe processes are never ended wholesale");
            Check(RestartRules.Plan(10, true) == "kill" && RestartRules.Plan(0, true) == "wait" && RestartRules.Plan(0, false) == "start", "a shell process — end it; no shell but explorer.exe runs — wait; neither — just start explorer.exe");
            Check(RestartRules.StartAfterWait(false, false, RestartRules.ShellWaitMs) == "start" && RestartRules.StartAfterWait(true, false, 0) == "back" && RestartRules.StartAfterWait(false, true, RestartRules.ShellWaitMs) == "wait", "explorer.exe is started only when Windows did not bring the shell back by itself");
            // Отметка core.txt «Проводник остановлен»
            Func<int, string> procs = delegate(int pid) { return pid == 1234 || pid == 5678 ? "Core" : pid == 77 ? "notepad" : null; };
            DateTime marked = new DateTime(2026, 12, 15, 10, 0, 0), soon = marked.AddSeconds(30);
            Check(RestartRules.CoreHolds("2026-12-15T10:00:00 core.txt 1234", soon, procs) && RestartRules.CoreHolds("2026-12-15T10:00:00 core.txt 1234 helper 5678\r\n", soon, delegate(int pid) { return "core"; }),
                "the marker counts while its process lives and is core.txt (Core.exe)");
            Check(!RestartRules.CoreHolds("2026-12-15T10:00:00 core.txt 77", soon, procs) && !RestartRules.CoreHolds("2026-12-15T10:00:00 core.txt 4321", soon, procs) && !RestartRules.CoreHolds("2026-12-15T10:00:00 core.txt x", soon, procs)
                && !RestartRules.CoreHolds("garbage", soon, procs) && !RestartRules.CoreHolds("", soon, procs) && !RestartRules.CoreHolds(null, soon, procs) && !RestartRules.CoreHolds("core.txt 1234", soon, procs),
                "a stale marker (the process is gone or is something else) or a broken one (no time) does not count");
            Check(RestartRules.CoreHolds("2026-12-15T10:00:00 core.txt 1234 helper 5678", marked.AddMinutes(6), procs) && !RestartRules.CoreHolds("2026-12-15T10:00:00 core.txt 1234 helper 5678", marked.AddMilliseconds(RestartRules.CoreMaxMs + 1000), procs),
                "while core.txt's helper still works the marker counts up to 10 minutes (core.txt waits for the helper up to about 7), never longer");
            Check(RestartRules.CoreHolds("2026-12-15T10:00:00 core.txt 1234 helper 999", marked.AddSeconds(90), procs) && !RestartRules.CoreHolds("2026-12-15T10:00:00 core.txt 1234 helper 999", marked.AddMinutes(3), procs)
                && !RestartRules.CoreHolds("2026-12-15T10:00:00 core.txt 1234", marked.AddMinutes(3), procs),
                "the helper is gone and the marker is older than 2 minutes: core.txt could not start Explorer and left it — the watchdog and the buttons work again although Core.exe still runs");
            Check(!RestartRules.CoreHolds("2026-12-15T10:00:00 core.txt 1234", marked.AddMinutes(-5), procs) && RestartRules.CoreHolds("2026-12-15T10:00:00 core.txt 1234", marked.AddSeconds(-20), procs),
                "a marker from the future (clock changed) counts only within a minute");
            Check(!ShellRestart.CoreHolds() && ShellRestart.Check(false) == "Проводник перезапускает только настоящий док" && ShellRestart.Start(null, true) == "Проводник перезапускает только настоящий док" && !ShellRestart.Running,
                "in a self-test the real restart refuses and starts nothing");

            // ── Вопрос при первом запуске ──
            Check(ConsentRules.Ask(true, false, false), "first run of 0.8, the usual taskbar, no answer yet: ask once");
            Check(!ConsentRules.Ask(true, true, false) && !ConsentRules.Ask(true, false, true) && !ConsentRules.Ask(false, false, false), "already compact (upgraders of 0.7.x), already answered, or not the real dock: never");
            Check(ConsentRules.Marker == "compact-asked.txt" && ConsentRules.Line(true, new DateTime(2026, 12, 15, 10, 0, 0)) == "yes 2026-12-15T10:00:00\r\n" && ConsentRules.Line(false, new DateTime(2026, 12, 15, 10, 0, 0)) == "no 2026-12-15T10:00:00\r\n",
                "the answer is a small file next to the settings, not the registry");
            Check(ConsentRules.Answer("yes 2026-12-15T10:00:00") == "yes" && ConsentRules.Answer("no 2026") == "no" && ConsentRules.Answer("") == "no" && ConsentRules.Answer(null) == "no", "only a written «yes» is yes; any other line in the file is «no»");
            Check(ConsentView.Title == "Включить компактную панель Windows?" && ConsentView.YesLabel == "Включить" && ConsentView.NoLabel == "Не сейчас"
                && ConsentView.Body.Contains("Проводник перезапустится") && ConsentView.Body.Contains("открытые папки закроются") && ConsentView.Body.Contains("копирование файлов прервётся"),
                "the question says what happens: Explorer restarts, open folders close, file copying stops");
            // ── Сторож: панели задач нет 15 секунд ──
            var watch = new ShellGoneWatch();
            Check(!watch.Step(0, false, false) && !watch.Step(ShellGoneWatch.MissingMs - 1, false, false) && watch.Step(ShellGoneWatch.MissingMs, false, false) && watch.Missing, "no Explorer taskbar for 15 s in a row — the window «Панель задач пропала», once");
            Check(!watch.Step(ShellGoneWatch.MissingMs + 60000, false, false) && !watch.Step(ShellGoneWatch.MissingMs + 600000, false, false), "…and not again while the taskbar stays away: the dock never restarts Explorer by itself");
            Check(!watch.Step(700000, true, false) && !watch.Missing && !watch.Step(701000, false, false) && !watch.Step(701000 + ShellGoneWatch.MissingMs - 1, false, false) && watch.Step(701000 + ShellGoneWatch.MissingMs, false, false),
                "the taskbar came back once — next time it may be shown again");
            var held = new ShellGoneWatch();
            Check(!held.Step(0, false, true) && !held.Step(60000, false, true) && !held.Missing && !held.Step(61000, false, false) && !held.Step(61000 + ShellGoneWatch.MissingMs - 1, false, false) && held.Step(61000 + ShellGoneWatch.MissingMs, false, false),
                "while core.txt holds Explorer stopped (or a restart runs) the time is not counted");
            Check(ShellGoneWatch.MissingMs == 15000 && ShellGoneView.Title == "Панель задач пропала" && ShellGoneView.YesLabel == "Перезапустить Проводник" && ShellGoneView.NoLabel == "Закрыть", "15 s; «Перезапустить Проводник» or «Закрыть»");
            string texts = ConsentView.Title + ConsentView.Body + ConsentView.YesLabel + ConsentView.NoLabel + ShellGoneView.Title + ShellGoneView.Body + ShellGoneView.YesLabel + ShellGoneView.NoLabel + Store.DockLater;
            Check(!texts.Contains("доработк") && !texts.Contains("...") && !texts.Contains("\""), "dialog texts: nothing «на доработке», no «...», quotes only « »");
        }

        static object Parse(string json) { return new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(json); }
        static AppEntry App(string name, string target, string args) { return new AppEntry { Name = name, Target = target, Args = args, Link = @"C:\l\" + name + ".lnk" }; }

        // Виджеты, счётчики, названия и меню приложений
        static void More()
        {
            // ── Настройки виджетов переживают перезапуск ──
            string dir = Path.Combine(Path.GetTempPath(), "dock.txt-test-w-" + System.Diagnostics.Process.GetCurrentProcess().Id);
            try
            {
                var fresh = new Store(null);
                Check(!fresh.On("widgetMusic") && !fresh.On("widgetCalendar") && !fresh.On("widgetWeather") && fresh.On("widgetVolume") && fresh.On("widgetBattery") && fresh.On("widgetClock") && fresh.On("badges"), "a new dock starts without music, calendar and weather (the island shows them); volume, battery, clock and badges are on");
                var a = new Store(dir);
                a.Apply("widgetMusic", false);
                a.Apply("badges", false);
                a.Apply("widgetWeather", true);
                var b = new Store(dir);
                Check(b.Load() && !b.On("widgetMusic") && !b.On("badges") && b.On("widgetClock") && b.On("widgetVolume") && b.On("widgetWeather") && !b.IslandMigrated, "widget switches are saved and read back; an island widget switched on stays on");
                File.WriteAllText(Path.Combine(dir, "state.json"), "{\"pins\":[],\"settings\":{\"autoHide\":true,\"size\":40,\"widgetMusic\":true,\"widgetClock\":false}}");
                var old = new Store(dir);
                Check(old.Load() && old.IslandMigrated && old.AutoHide && old.Size == 40 && !old.On("widgetMusic") && !old.On("widgetCalendar") && !old.On("widgetWeather") && !old.On("widgetClock") && old.On("badges") && old.On("widgetVolume"), "a state file from the previous version: music, calendar and weather are switched off once, the rest are kept as they were");
                Check(File.ReadAllText(Path.Combine(dir, "state.json")).Contains("\"" + Store.IslandMark + "\":true"), "the one-time switch-off is marked in state.json right away");
                old.Apply("widgetMusic", true);
                var again = new Store(dir);
                Check(again.Load() && !again.IslandMigrated && again.On("widgetMusic") && !again.On("widgetCalendar") && !again.On("widgetClock"), "after that the person can switch them back on: the next start does not switch them off again");
                File.WriteAllText(Path.Combine(dir, "state.json"), "{\"pins\":[]}");
                var bare = new Store(dir);
                Check(bare.Load() && bare.IslandMigrated && !bare.On("widgetMusic") && bare.On("widgetClock"), "an old file without settings is migrated too");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }

            // ── Названия ──
            Check(Logic.DisplayName("Notepad", "Windows", @"C:\n.exe") == "Notepad", "an ordinary description is the name");
            Check(Logic.DisplayName("Acme Crash Helper", "Acme Studio", @"C:\a\helper.exe") == "Acme Studio", "a helper description gives way to the product name");
            Check(Logic.DisplayName("Game LAUNCHER", "Game", @"C:\g.exe") == "Game" && Logic.DisplayName("Runtime Host", "Tool", @"C:\t.exe") == "Tool", "launcher and host too, in any case");
            Check(Logic.DisplayName("", "Zed", @"C:\z\zed.exe") == "Zed" && Logic.DisplayName(null, null, @"C:\z\zed.exe") == "zed", "an empty description: product name, then file name");
            Check(Logic.DisplayName("Steam Client WebHelper", "Steam Client WebHelper", @"C:\Steam\bin\steamwebhelper.exe") == "Steam", "a product named after its helper loses the helper words");
            Check(Logic.DisplayName("Application Frame Host", "Microsoft® Windows® Operating System", @"C:\Windows\System32\ApplicationFrameHost.exe") == "Application Frame Host", "Windows itself is not a product name worth showing");
            Check(Logic.DisplayName("", "Операционная система Microsoft® Windows®", @"C:\Windows\TextInputHost.exe") == "TextInputHost", "no description and a system product: file name");
            Func<string, string> nameOf = delegate(string p) { return "name:" + Path.GetFileName(p).ToLowerInvariant(); };
            Check(Logic.PinName(new Pin { Name = "Steam Client WebHelper", Path = @"C:\Steam\steam.exe", Link = @"C:\l\Steam.lnk" }, nameOf) == "Steam", "a pin saved under a helper name is shown by its shortcut's file name");
            Check(Logic.PinName(new Pin { Name = "Steam Client WebHelper", Path = @"C:\Steam\steam.exe" }, nameOf) == "name:steam.exe", "with no shortcut the name comes from the file");
            Check(Logic.PinName(new Pin { Name = "Мой Steam", Path = @"C:\Steam\steam.exe", Link = @"C:\l\Steam.lnk" }, nameOf) == "Мой Steam", "an ordinary pin name is kept");

            // ── Чьё окно ──
            var steam = new Pin { Name = "Steam", Path = @"C:\Program Files (x86)\Steam\steam.exe", Link = @"C:\l\Steam.lnk" };
            Check(Logic.PinMatches(steam, @"C:\Program Files (x86)\Steam\bin\cef\cef.win64\steamwebhelper.exe"), "Steam's window, held by steamwebhelper.exe, belongs to the Steam pin");
            Check(!Logic.PinMatches(steam, @"C:\Program Files (x86)\Steam\steamapps\common\Game\game.exe") && !Logic.PinMatches(steam, @"C:\Other\steamwebhelper.exe") && !Logic.PinMatches(steam, @"C:\Program Files (x86)\Steam\bin\crashhelper.exe"), "a game in Steam's folder, a helper elsewhere and another program's helper do not");
            var discord = new Pin { Name = "Discord", Path = @"C:\Users\u\AppData\Local\Discord\Update.exe", Args = "--processStart Discord.exe" };
            var group = Logic.Group(new List<Pin> { steam, discord }, new List<WinInfo> { W(1, @"C:\Program Files (x86)\Steam\bin\cef\cef.win64\steamwebhelper.exe"), W(2, @"C:\Tools\term.exe") }, true, nameOf);
            Check(group.Count == 3 && group[0].Running && group[0].Name == "Steam" && !group[1].Running, "the Steam pin shows as running; no separate «WebHelper» icon appears");

            // ── Счётчики непрочитанного ──
            var unread = UnreadInfo.From(Parse("{\"total\":15,\"apps\":{\"discord\":3,\"steam\":12,\"Mail\":1}}"));
            Check(unread != null && unread.Total == 15 && unread.Apps.Count == 3, "kapsula.unread is read");
            Check(Logic.ExeOf(group[1]) == "discord.exe" && unread.For(Logic.ExeOf(group[1])) == 3, "a Discord pin made through Update.exe gets the discord counter");
            Check(Logic.ExeOf(group[0]) == "steam.exe" && unread.For("steam.exe") == 12 && unread.For("steamwebhelper.exe") == 12 && unread.For("Steam.EXE") == 12, "steam.exe and steamwebhelper.exe both get the steam counter");
            Check(unread.For("mail.exe") == 1 && unread.For("term.exe") == 0 && unread.For("") == 0 && unread.For(Logic.ExeOf(group[2])) == 0, "other programs: by their own name or nothing");
            Check(UnreadInfo.Text(0) == null && UnreadInfo.Text(-2) == null && UnreadInfo.Text(1) == "1" && UnreadInfo.Text(9) == "9" && UnreadInfo.Text(10) == "9+" && UnreadInfo.Text(250) == "9+", "badge text: nothing for zero, the number up to nine, «9+» above");
            var nothing = UnreadInfo.From(Parse("{\"total\":0,\"apps\":{\"discord\":0,\"steam\":0}}"));
            Check(nothing != null && UnreadInfo.Text(nothing.For("discord.exe")) == null && UnreadInfo.Text(nothing.For("steam.exe")) == null, "zeros from Kapsula draw no badge");
            Check(UnreadInfo.From(null) == null && UnreadInfo.From("x") == null, "no state — no counters");

            // ── Музыка ──
            var media = MediaInfo.From(Parse("{\"playing\":true,\"title\":\"Midnight City\",\"artist\":\"M83\",\"app\":\"Spotify\"}"));
            Check(media != null && media.Playing && media.Line == "Midnight City — M83" && media.Tip == "Midnight City — M83 · Spotify", "kapsula.media: title — artist, the app in the label");
            var paused = MediaInfo.From(Parse("{\"playing\":false,\"title\":\"Song\",\"artist\":\"\"}"));
            Check(paused != null && !paused.Playing && paused.Line == "Song" && paused.Tip == "Пауза · Song", "paused, no artist, no app");
            Check(MediaInfo.From(null) == null && MediaInfo.From(Parse("{\"playing\":false,\"title\":\"\",\"artist\":\"\"}")) == null && MediaInfo.From(Parse("[1]")) == null, "null, an empty track or a wrong shape — no music widget");

            // ── Погода ──
            var weather = WeatherInfo.From(Parse("{\"temp\":8,\"text\":\"Переменная облачность\",\"icon\":\"cloudy\",\"city\":\"Нью-Йорк\"}"));
            Check(weather != null && weather.TempText == "+8°" && weather.Icon == "cloudy" && weather.Tip == "Переменная облачность · Нью-Йорк", "kapsula.weather as Kapsula sends it");
            Check(WeatherInfo.From(Parse("{\"temp\":-3.4,\"icon\":\"SNOW\"}")).TempText == "−3°" && WeatherInfo.From(Parse("{\"temp\":-3.4,\"icon\":\"SNOW\"}")).Icon == "snow" && WeatherInfo.From(Parse("{\"temp\":0.2}")).TempText == "0°", "temperature is rounded and signed");
            Check(WeatherInfo.From(Parse("{\"temp\":5,\"icon\":\"tornado\"}")).Icon == "cloudy" && WeatherInfo.From(Parse("{\"text\":\"x\"}")) == null && WeatherInfo.From(Parse("{\"temp\":\"8\"}")) == null && WeatherInfo.From(null) == null, "an unknown icon is a cloud; no number — no widget");
            Check(WeatherInfo.Icons.Length == 6, "six weather icons");

            // ── Календарь ──
            var cal = CalendarInfo.From(Parse("{\"events\":[{\"title\":\"Праздник\",\"start\":\"00:00\",\"end\":\"23:59\",\"allDay\":true},{\"title\":\"Созвон\",\"start\":\"14:30\",\"end\":\"15:00\"},{\"title\":\"Напоминание\",\"start\":\"16:00\",\"end\":\"16:00\"},{\"title\":\"A\",\"start\":\"17:00\",\"end\":\"18:00\"},{\"title\":\"B\",\"start\":\"18:00\",\"end\":\"19:00\"},{\"title\":\"C\",\"start\":\"19:00\",\"end\":\"20:00\"},{\"title\":\"D\",\"start\":\"20:00\",\"end\":\"21:00\"}]}"));
            Check(cal != null && cal.Events.Count == 7 && cal.Events[0].AllDay && cal.Events[0].When == "весь день" && !cal.Events[1].AllDay && cal.Events[1].When == "14:30", "kapsula.calendar: an all-day event says «весь день» instead of a time");
            Check(CalendarInfo.Minutes("14:30") == 870 && CalendarInfo.Minutes("7:05") == 425 && CalendarInfo.Minutes("24:00") == -1 && CalendarInfo.Minutes("soon") == -1 && CalendarInfo.Minutes(null) == -1, "HH:mm is read, nonsense is not");
            Check(cal.Remaining(14 * 60 + 5).Count == 7 && cal.Remaining(14 * 60 + 59)[1].Title == "Созвон" && cal.Remaining(15 * 60)[1].Title == "Напоминание", "an event stays until its end");
            Check(cal.Remaining(16 * 60)[1].Title == "Напоминание" && cal.Remaining(16 * 60 + 1)[1].Title == "A", "an event whose start equals its end stays through its own minute");
            Check(cal.Remaining(23 * 60 + 30).Count == 1 && cal.Remaining(23 * 60 + 30)[0].AllDay, "an all-day event stays all day");
            string tip = CalendarInfo.Tip(cal.Remaining(14 * 60 + 5));
            Check(tip.Split('\n').Length == 5 && tip.StartsWith("весь день  Праздник\n14:30–15:00  Созвон\n16:00  Напоминание\n17:00–18:00  A\n"), "the label lists up to five events, got " + tip.Replace("\n", " / "));
            var mirror = CalendarInfo.From(Parse("{\"events\":[{\"title\":\"X\",\"start\":\"00:00\",\"end\":\"23:59\"}]}"));
            Check(mirror.Events[0].AllDay, "00:00–23:59 without the flag is an all-day event too");
            var empty = CalendarInfo.From(Parse("{\"events\":[]}"));
            Check(empty != null && empty.Remaining(0).Count == 0 && CalendarInfo.From(null) == null && CalendarInfo.From(Parse("{\"events\":5}")) == null, "an empty day and no state both leave nothing to show");

            // ── Громкость и батарея ──
            bool muted;
            Check(VolumeMath.Percent(0.404) == 40 && VolumeMath.Percent(1.2) == 100 && VolumeMath.Percent(-1) == 0, "volume in percent");
            Check(Near(VolumeMath.Wheel(0.40, false, 120, out muted), 0.42) && !muted && Near(VolumeMath.Wheel(0.40, false, -240, out muted), 0.36) && !muted, "one wheel notch is two percent");
            Check(Near(VolumeMath.Wheel(0.99, false, 120, out muted), 1) && Near(VolumeMath.Wheel(0.01, false, -120, out muted), 0), "volume stays between 0 and 100");
            Check(Near(VolumeMath.Wheel(0.30, true, 120, out muted), 0.32) && !muted, "wheel up while muted unmutes");
            VolumeMath.Wheel(0.30, true, -120, out muted);
            Check(muted, "wheel down while muted stays muted");
            Check(VolumeMath.Bars(0.5, true) == 0 && VolumeMath.Bars(0, false) == 0 && VolumeMath.Bars(0.2, false) == 1 && VolumeMath.Bars(0.5, false) == 2 && VolumeMath.Bars(0.9, false) == 3, "speaker arcs follow the level");
            Check(VolumeMath.Tip(0.4, false) == "Громкость 40\u00A0%" && VolumeMath.Tip(0.4, true) == "Звук выключен", "volume label");
            var bat = BatteryInfo.From(1, 8, 64);
            Check(bat.Has && bat.Charging && bat.Percent == 64 && bat.Tip == "Заряжается · 64\u00A0%", "a charging battery");
            Check(!BatteryInfo.From(1, 128, 255).Has && !BatteryInfo.From(0, 255, 255).Has && !BatteryInfo.From(1, 128, 100).Has, "a desktop has no battery");
            Check(BatteryInfo.From(0, 0, 17).Tip == "Заряд 17\u00A0%" && BatteryInfo.From(1, 0, 100).Tip == "От сети · 100\u00A0%" && BatteryInfo.From(0, 0, 17).Signature != BatteryInfo.From(0, 0, 18).Signature, "battery label and change detection");

            // ── Какие виджеты в доке ──
            var st = new Store(null);
            Check(string.Join(",", WidgetList.Visible(st.On, true, true, true, true, true).ToArray()) == "volume,battery,clock", "by default the dock does not repeat the island: no music, calendar or weather even with kapsula.txt data");
            foreach (string k in Store.IslandKeys) st.Apply(k, true);
            Check(string.Join(",", WidgetList.Visible(st.On, true, true, true, true, true).ToArray()) == "music,calendar,weather,volume,battery,clock", "all widgets switched on, the clock last");
            Check(string.Join(",", WidgetList.Visible(st.On, false, false, false, true, false).ToArray()) == "volume,clock", "no hub data and no battery: volume and clock");
            Check(string.Join(",", WidgetList.Visible(st.On, false, false, false, false, false).ToArray()) == "clock", "the clock is always available");
            st.Apply("widgetClock", false);
            st.Apply("widgetMusic", false);
            Check(string.Join(",", WidgetList.Visible(st.On, true, false, true, true, false).ToArray()) == "weather,volume", "a widget switched off in settings is gone");
            var state = DockHub.Widgets(new List<string> { "volume", "clock" }, new List<KeyValuePair<string, int>> { new KeyValuePair<string, int>("Steam", 12) });
            string wjson = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(state);
            Check(wjson == "{\"shown\":[\"volume\",\"clock\"],\"badges\":[{\"name\":\"Steam\",\"count\":12,\"text\":\"9+\"}]}", "dock.widgets lists shown widgets and badges, got " + wjson);

            // ── Семья: пункты в трее core.txt, «Не беспокоить» ──
            int opened = 0, restarted = 0;
            List<TrayItem> tray = FamilyRules.Tray(delegate { opened++; }, delegate { restarted++; });
            string trayJson = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(tray.ConvertAll<object>(delegate(TrayItem t) { return t.ToData(); }));
            Check(trayJson == "[{\"key\":\"settings\",\"label\":\"Настройки\"},{\"key\":\"restartExplorer\",\"label\":\"Перезапустить Проводник\"}]", "dock.tray: «Настройки» and «Перезапустить Проводник», got " + trayJson);
            Check(tray.Count <= Family.MaxTray && !tray.Exists(delegate(TrayItem t) { return t.Key == "show" || t.Key == "autoHide" || t.Key == "restoreWindows"; }), "no «Открыть» (the dock has no window of its own), no auto-hide and no «Вернуть панель задач Windows»");
            bool shared = false;
            foreach (TrayItem t in tray)
            {
                string l = t.Label.ToLowerInvariant();
                if (l.Contains("windows") || l.Contains("обновл") || l.Contains("беспокоить") || l.Contains("core.txt") || l.Contains("выход") || l.Contains("dock")) shared = true;
            }
            Check(!shared, "autostart, updates, do-not-disturb, «Открыть core.txt», exit and the app name are left to core.txt's own menu");
            tray[0].Run();
            tray[1].Run();
            Check(opened == 1 && restarted == 1 && tray[0].Key == FamilyRules.TraySettings && tray[1].Key == FamilyRules.TrayRestart, "tray.run settings opens core.txt, tray.run restartExplorer asks for the one Explorer restart");
            Check(FamilyRules.CorePage == "app:dock", "«Настройки» open the dock's own page in core.txt");
            Check(FamilyRules.BadgePops(true, false) && !FamilyRules.BadgePops(true, true) && !FamilyRules.BadgePops(false, false), "a new badge pops out, but not while «Не беспокоить» is on; a changed number never pops");

            // ── Меню приложений ──
            var found = new List<AppEntry>
            {
                App("Zed", @"C:\Apps\Zed\zed.exe", null),
                App("Блокнот", @"C:\Windows\notepad.exe", null),
                App("Notepad", @"c:\windows\NOTEPAD.EXE", ""),
                App("Uninstall Zed", @"C:\Apps\Zed\unins000.exe", null),
                App("Zed Remover", @"C:\Apps\Zed\Uninstall.exe", null),
                App("Удалить Игру", @"C:\Games\g\setup.exe", "/remove"),
                App("Zed Help", @"C:\Apps\Zed\helpviewer.exe", null),
                App("ReadMe", @"C:\Apps\Zed\notes.exe", null),
                App("Zed Website", @"C:\Apps\Zed\open.exe", "https://zed"),
                App("Справка", @"C:\Apps\q\q.exe", null),
                App("Chrome", @"C:\Chrome\chrome.exe", null),
                App("Почта (веб)", @"C:\Chrome\chrome_proxy.exe", "--app-id=mail"),
                App("Карты (веб)", @"C:\Chrome\chrome_proxy.exe", "--app-id=maps"),
                App("Карты ещё раз", @"C:\Chrome\chrome_proxy.exe", " --app-id=maps "),
                App("Visual Studio Code", @"C:\VS\Code.exe", null),
                App("Helper Tool", @"C:\H\helpertool.exe", null),
                App("Ёлка", @"C:\e\e.exe", null),
                App("", @"C:\x\x.exe", null),
                null
            };
            var clean = AppRules.Clean(found);
            string names = "";
            foreach (var e in clean) names += e.Name + "|";
            Check(names == "Chrome|Helper Tool|Visual Studio Code|Zed|Блокнот|Ёлка|Карты (веб)|Почта (веб)|", "uninstallers, help, readme and website links go; duplicates by target and arguments collapse; sorted, got " + names);
            Check(AppRules.IsJunk("Uninstall", @"C:\a\a.exe") && AppRules.IsJunk("App", @"C:\a\unins001.exe") && AppRules.IsJunk("Read Me First", @"C:\a\a.exe") && AppRules.IsJunk("Сайт программы", @"C:\a\a.exe") && !AppRules.IsJunk("Helper Tool", @"C:\a\a.exe") && !AppRules.IsJunk("Удалённый рабочий стол", @"C:\a\mstsc.exe"), "junk rules look at whole words");
            Func<string, string> search = delegate(string q) { string r = ""; foreach (var e in AppRules.Filter(clean, q)) r += e.Name + "|"; return r; };
            Check(search("") == names && search("   ") == names, "an empty query shows everything");
            Check(search("vis") == "Visual Studio Code|" && search("VIS") == "Visual Studio Code|", "typing filters, case does not matter");
            Check(search("stu") == "Visual Studio Code|" && search("code") == "Visual Studio Code|" && search("st co") == "Visual Studio Code|", "any word start matches, several words too");
            Check(search("hrom") == "Chrome|" && search("локн") == "Блокнот|", "a plain substring matches, in Latin and in Cyrillic");
            Check(search("БЛО") == "Блокнот|" && search("елка") == "Ёлка|" && search("ёлка") == "Ёлка|" && search("веб") == "Карты (веб)|Почта (веб)|", "Russian: case and ё/е do not matter; a word in brackets counts as a word");
            Check(search("c") == "Chrome|Visual Studio Code|" && search("h") == "Helper Tool|Chrome|", "names and words that start with the query come before plain matches");
            Check(search("zzz") == "" && AppRules.Filter(null, "a").Count == 0, "nothing found is an empty list");
            // Приложения из Магазина в меню
            Check(AppRules.IsPackaged("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App") && AppRules.IsPackaged("windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel") && AppRules.IsPackaged("Claude_pzs8sxrjxfjjc!Claude"), "a packaged app is known by its id: family_publisher!app");
            Check(!AppRules.IsPackaged(@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\notepad.exe") && !AppRules.IsPackaged("Microsoft.AutoGenerated.{923DD477-5846-686B-A659-0FCCD73851A8}") && !AppRules.IsPackaged("MSEdge") && !AppRules.IsPackaged(@"C:\Apps\Odd!Name_1\app.exe") && !AppRules.IsPackaged("NoFamily!App") && !AppRules.IsPackaged("Family_pub!") && !AppRules.IsPackaged(null) && !AppRules.IsPackaged(""), "ordinary programs in the apps folder are not packaged apps");
            var packaged = new List<AppEntry>
            {
                new AppEntry { Name = "Параметры", App = "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel" },
                new AppEntry { Name = "chrome", App = "Google.Chrome_8wekyb3d8bbwe!App" },
                new AppEntry { Name = "Readme", App = "Some.App_abc!App" },
                new AppEntry { Name = "Not packaged", App = "MSEdge" },
                new AppEntry { Name = "Калькулятор", App = "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App" },
                new AppEntry { Name = "Калькулятор", App = "Other.Calc_abc!App" },
                null
            };
            var merged = AppRules.Merge(clean, packaged);
            Check(merged.Count == clean.Count + 2 && merged.Exists(delegate(AppEntry e) { return e.Name == "Параметры" && e.App != null; }) && merged.FindAll(delegate(AppEntry e) { return e.Name == "Калькулятор"; }).Count == 1, "Store apps join the menu once each; junk and ordinary programs do not, got " + merged.Count + " from " + clean.Count);
            Check(merged.FindAll(delegate(AppEntry e) { return AppRules.Lower(e.Name) == "chrome"; }).Count == 1 && merged.Find(delegate(AppEntry e) { return AppRules.Lower(e.Name) == "chrome"; }).App == null, "an app that already has a shortcut under the same name is not listed twice — the shortcut wins");
            bool sorted = true;
            for (int i = 1; i < merged.Count; i++) if (string.Compare(merged[i - 1].Name, merged[i].Name, StringComparison.CurrentCultureIgnoreCase) > 0) sorted = false;
            Check(sorted && AppRules.Merge(null, null).Count == 0 && AppRules.Merge(clean, null).Count == clean.Count, "the merged list stays in alphabetical order; nothing to add is fine");
            int[] trim = AppRules.Trim(96, 96, 28, 28, 67, 67), whole = AppRules.Trim(96, 96, 6, 8, 90, 88), edge = AppRules.Trim(96, 96, 0, 0, 39, 20);
            Check(trim[2] == trim[3] && trim[2] >= 40 && trim[2] < 60 && trim[0] <= 28 && trim[0] + trim[2] >= 68 && trim[1] <= 28 && trim[1] + trim[3] >= 68, "an icon with wide empty margins is cropped to a square around the drawing");
            Check(whole[0] == 0 && whole[1] == 0 && whole[2] == 96 && whole[3] == 96, "an icon that fills its picture is left whole");
            Check(edge[0] == 0 && edge[1] == 0 && edge[2] == edge[3] && edge[0] + edge[2] <= 96 && AppRules.Trim(0, 0, 0, 0, 0, 0)[2] == 0 && AppRules.Trim(96, 96, 50, 50, 10, 10)[2] == 96, "the crop never leaves the picture; an empty picture is left alone");

            // ── Панель с окнами программы ──
            Size wide = PreviewRules.Thumb(16 / 9.0), tall = PreviewRules.Thumb(0.5), unknown = PreviewRules.Thumb(0), strip = PreviewRules.Thumb(8);
            Check(wide.Width == 200 && Math.Abs(wide.Height - 112.5) <= 0.5 && tall.Height == PreviewRules.ThumbMaxH && tall.Width == PreviewRules.ThumbMinW && unknown.Width == 200 && Near(unknown.Height, 125) && strip.Height == PreviewRules.ThumbMinH, "a window preview is about 200 wide in the window's proportions; tall and very wide windows stay within limits");
            Rect fitWide = PreviewRules.Fit(2, 200, 132), fitTall = PreviewRules.Fit(0.5, 104, 132);
            Check(Near(fitWide.Width, 200) && Near(fitWide.Height, 100) && Near(fitWide.Y, 16) && Near(fitWide.X, 0) && Near(fitTall.Height, 132) && Near(fitTall.Width, 66) && Near(fitTall.X, 19), "the picture keeps the window's proportions and sits in the middle of its place");
            var cardsA = new List<PreviewCard> { new PreviewCard { Hwnd = new IntPtr(1), Title = "a" }, new PreviewCard { Hwnd = new IntPtr(2), Title = "b" } };
            var cardsB = new List<PreviewCard> { new PreviewCard { Hwnd = new IntPtr(1), Title = "other title" }, new PreviewCard { Hwnd = new IntPtr(2), Title = "b" } };
            var cardsC = new List<PreviewCard> { new PreviewCard { Hwnd = new IntPtr(1), Title = "a" }, new PreviewCard { Hwnd = new IntPtr(2), Title = "b", Minimized = true } };
            Check(PreviewRules.SameWindows(cardsA, cardsB) && !PreviewRules.SameWindows(cardsA, cardsC) && !PreviewRules.SameWindows(cardsA, new List<PreviewCard>()) && !PreviewRules.SameWindows(null, cardsA), "a new title does not rebuild the previews; a closed or minimised window does");
            Check(PreviewRules.MaxWindows == 5 && PreviewRules.OpenMs >= 300 && PreviewRules.OpenMs <= 500 && PreviewRules.CloseMs >= 150 && PreviewRules.CloseMs <= 250, "up to five windows; opens after a rest of about 0.4 s and closes about 0.2 s after the cursor left");
            Check(AppRules.Rank("Visual Studio Code", "vis") == 0 && AppRules.Rank("Visual Studio Code", "code") == 1 && AppRules.Rank("Visual Studio Code", "isual") == 2 && AppRules.Rank("Visual Studio Code", "xx") == -1, "ranking: start of name, start of a word, anywhere, nowhere");
            Check(AppRules.Move(0, 10, 4, 1, 0) == 1 && AppRules.Move(0, 10, 4, -1, 0) == 0 && AppRules.Move(1, 10, 4, 0, 1) == 5 && AppRules.Move(5, 10, 4, 0, -1) == 1 && AppRules.Move(1, 10, 4, 0, -1) == 1, "arrows move the selection and stop at the edges");
            Check(AppRules.Move(6, 10, 4, 0, 1) == 9 && AppRules.Move(9, 10, 4, 0, 1) == 9 && AppRules.Move(9, 10, 4, 1, 0) == 9 && AppRules.Move(-1, 10, 4, 0, 1) == 0 && AppRules.Move(0, 0, 4, 1, 0) == -1, "down from above a short last row lands on the last app");
            Check(AppCatalog.Demo().Count == 28, "the demo menu has 28 apps");
            Check(AppRules.Jump(5, 30, 4, 3, "home") == 0 && AppRules.Jump(5, 30, 4, 3, "end") == 29 && AppRules.Jump(-1, 30, 4, 3, "down") == 0 && AppRules.Jump(3, 0, 4, 3, "end") == -1, "Home and End go to the first and the last app");
            // Два раздела — «Закреплённые» (6) и «Все приложения» (10) — в четыре колонки: ряды 4, 2 | 4, 4, 2
            int[] two = { 6, 10 };
            Check(AppRules.Move(5, two, 4, 1, 0) == 6 && AppRules.Move(6, two, 4, -1, 0) == 5 && AppRules.Move(15, two, 4, 1, 0) == 15, "left and right walk across the section border as one list");
            Check(AppRules.Move(1, two, 4, 0, 1) == 5 && AppRules.Move(3, two, 4, 0, 1) == 5 && AppRules.Move(5, two, 4, 0, 1) == 7 && AppRules.Move(4, two, 4, 0, 1) == 6, "down from pinned keeps the column, a short row takes its last app, then into «Все приложения»");
            Check(AppRules.Move(7, two, 4, 0, -1) == 5 && AppRules.Move(9, two, 4, 0, -1) == 5 && AppRules.Move(2, two, 4, 0, -1) == 2 && AppRules.Move(13, two, 4, 0, 1) == 15 && AppRules.Move(15, two, 4, 0, 1) == 15, "up back into pinned, and the edges stop");
            Check(AppRules.Jump(1, two, 4, 2, "down") == 7 && AppRules.Jump(7, two, 4, 2, "up") == 1 && AppRules.Jump(3, two, 4, 2, "end") == 15 && AppRules.Jump(9, two, 4, 2, "home") == 0, "PageDown, PageUp, Home and End go across sections");
            Check(AppRules.Move(-1, two, 4, 0, 1) == 0 && AppRules.Move(0, new int[] { 0, 0 }, 4, 1, 0) == -1 && AppRules.Jump(0, new int[0], 4, 2, "end") == -1, "nothing selected — the first pinned app; nothing shown — nothing to select");
            bool same = true;
            for (int i = -1; i < 10; i++) for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) if (dx * dy == 0 && AppRules.Move(i, new int[] { 10 }, 4, dx, dy) != AppRules.Move(i, 10, 4, dx, dy)) same = false;
            Check(same, "with one section (a search) the arrows work exactly as before");
            var dockItems = new List<DockItem>
            {
                new DockItem { Key = "a", Name = "Alpha", Path = @"C:\a.exe", Pinned = true },
                new DockItem { Key = "r", Name = "Running", Path = @"C:\r.exe" },
                new DockItem { Key = "b", Name = "Beta", Path = @"C:\b.exe", Pinned = true, Pin = new Pin { Name = "Beta", Path = @"C:\b.exe", Args = "--x" } }
            };
            List<AppEntry> pinnedApps = AppCatalog.FromDock(dockItems, false);
            Check(pinnedApps.Count == 2 && pinnedApps[0].Name == "Alpha" && pinnedApps[1].Name == "Beta" && pinnedApps[1].Args == "--x" && pinnedApps[1].Pinned == dockItems[2], "«Закреплённые» in the apps menu are the dock's pins in the dock's order and launch the way the dock does");
            Check(AppCatalog.DemoPinned().Count == DockWindow.DemoPins.Length, "the demo menu shows the demo dock's pins");
            Check(AppRules.Jump(5, 30, 4, 3, "down") == 17 && AppRules.Jump(17, 30, 4, 3, "up") == 5 && AppRules.Jump(5, 30, 4, 3, "up") == 1 && AppRules.Jump(22, 30, 4, 3, "down") == 29 && AppRules.Jump(27, 30, 4, 3, "down") == 29, "PageUp and PageDown move by a screen of rows, keep the column and stop at the ends");

            // ── Питание в меню приложений ──
            string exe, args;
            Check(string.Join(",", SessionRules.Kinds) == "shutdown,restart,sleep,lock", "four power buttons");
            Check(SessionRules.Command("shutdown", out exe, out args) && exe == "shutdown.exe" && args == "/s /t 0", "shutdown is shutdown.exe /s /t 0");
            Check(SessionRules.Command("restart", out exe, out args) && exe == "shutdown.exe" && args == "/r /t 0", "restart is shutdown.exe /r /t 0");
            Check(SessionRules.Command("sleep", out exe, out args) && exe == "rundll32.exe" && args == "powrprof.dll,SetSuspendState 0,1,0", "sleep goes through powrprof");
            Check(SessionRules.Command("lock", out exe, out args) && exe == null && !SessionRules.Command("format", out exe, out args), "lock needs no program; an unknown command is refused");
            Check(SessionRules.Confirm("shutdown") == "Точно выключить?" && SessionRules.Confirm("restart") == "Точно перезагрузить?" && SessionRules.Confirm("sleep") == null && SessionRules.Confirm("lock") == null, "only shutdown and restart ask twice");
            Check(!Session.Armed && !Session.Run("lock") && !Session.Run("shutdown"), "a self-test never locks, sleeps or shuts down the computer");
            Bin();
            Habits();
        }

        // Док по привычкам Windows: своё место внизу экрана, появление от края, Win+1…9, сообщения об окнах,
        // «просит внимания», файлы на значке программы
        static void Habits()
        {
            // ── Своё место (AppBar): только вид «Док» без автоскрытия ──
            Check(AppBarRules.Wanted(true, true, false), "a visible dock takes its place at the bottom, next to the Windows taskbar");
            Check(!AppBarRules.Wanted(true, true, true), "with auto-hide it takes no place at all");
            Check(!AppBarRules.Wanted(true, false, false), "without the dock view (only the Windows taskbar or the top bar) it takes none either");
            Check(!AppBarRules.Wanted(false, true, false), "a snapshot, --demo or --headless never registers anything");
            // Виден ли док: при виде «Док» без игры на весь экран окно спрятанным не остаётся
            Check(!Presence.Away(false, true) && Presence.Away(false, false) && Presence.Away(true, true), "the dock goes away for a full-screen game, and whenever the dock view is not chosen");
            Check(Presence.Reshow(true, Presence.Away(false, true), false), "the dock view, no game, the window hidden: shown again");
            Check(!Presence.Reshow(true, false, true) && !Presence.Reshow(true, true, false) && !Presence.Reshow(false, false, false), "already visible, away, or no real window (--demo, --headless): left alone");
            Check(AppBarRules.Height(77, 1) == 77 && AppBarRules.Height(77, 1.25) == 97 && AppBarRules.Height(77, 1.5) == 116 && AppBarRules.Height(77, 2) == 154, "the band is the dock at rest times the screen scale, rounded up: 77 → 77, 97, 116, 154");
            Check(AppBarRules.Height(76.8, 1.25) == 96 && AppBarRules.Height(0, 1) == 0 && AppBarRules.Height(77, 0) == 77 && AppBarRules.Height(77, double.NaN) == 77, "a whole number of pixels is not rounded up once more; no scale is 100 %");
            PxRect mon = new PxRect(0, 0, 1920, 1080), second = new PxRect(-2560, -200, 0, 1240);
            PxRect ask = AppBarRules.Propose(mon, 77);
            Check(ask.Same(new PxRect(0, 1003, 1920, 1080)), "proposed: the full width of the monitor at its bottom, got " + ask);
            Check(AppBarRules.Propose(second, 116).Same(new PxRect(-2560, 1124, 0, 1240)), "a monitor left of and above the main one keeps its own coordinates");
            Check(AppBarRules.Propose(mon, 5000).Same(new PxRect(0, 0, 1920, 1080)), "never taller than the monitor");
            Check(AppBarRules.Settle(new PxRect(0, 955, 1920, 1032), mon, 77).Same(new PxRect(0, 955, 1920, 1032)), "Windows lifted it over another bar on the same edge: our height from the bottom it gave");
            Check(AppBarRules.Settle(new PxRect(0, 1003, 1920, 1080), mon, 77).Same(ask) && AppBarRules.Settle(new PxRect(60, 1003, 1920, 1100), mon, 77).Same(new PxRect(60, 1003, 1920, 1080)), "nothing in the way — the place asked for; a side bar narrows it; never below the monitor");
            Check(AppBarRules.Settle(new PxRect(0, -50, 1920, 10), mon, 77).Same(new PxRect(0, 0, 1920, 77)) && AppBarRules.Settle(new PxRect(500, 1003, 400, 1080), mon, 77).Same(ask), "an answer that makes no sense is put back on the monitor");
            Check(Near(AppBarRules.BottomDip(new PxRect(0, 1003, 1920, 1080), 1), 1080) && Near(AppBarRules.BottomDip(new PxRect(0, 1044, 2880, 1160), 1.5), 773.3333333333334) && Near(AppBarRules.BottomDip(new PxRect(0, 1, 2, 1080), 0), 1080), "the dock stands on the bottom of its band, in WPF points");

            // ── Появление от края ──
            var edge = new EdgeReveal();
            Check(EdgeReveal.DwellMs >= 300 && EdgeReveal.DwellMs <= 400, "the cursor has to rest at the edge 0.3–0.4 s");
            bool shown = false;
            for (long t = 0; t <= 300; t += 50) shown |= edge.Step(t, true, false);
            Check(!shown && edge.Step(350, true, false), "resting at the edge: nothing for 0.3 s, then at 0.35 s the dock comes out");
            edge = new EdgeReveal();
            shown = false;
            long[] path = { 0, 50, 100, 150, 200, 250, 300, 350, 400, 450, 500 };
            bool[] near = { true, true, true, false, true, true, true, true, false, true, true };   // курсор ездит к прокрутке и обратно
            for (int i = 0; i < path.Length; i++) shown |= edge.Step(path[i], near[i], false);
            Check(!shown, "passing the edge on the way to a scroll bar or a button at the bottom of a window never brings the dock out");
            edge = new EdgeReveal();
            shown = false;
            for (long t = 0; t <= 5000; t += 50) shown |= edge.Step(t, true, true);
            Check(!shown, "a game or a video on the full screen: the cursor may rest at the bottom for seconds, the dock stays away");
            edge = new EdgeReveal();
            edge.Step(0, true, false); edge.Step(300, true, false);
            Check(!edge.Step(320, true, true) && !edge.Step(400, true, false) && edge.Step(750, true, false), "a game that came in the middle starts the wait over");
            Check(edge.Step(0, true, false) == false && edge.Step(400, true, false), "after coming out the next rest is counted afresh");

            // ── Сообщения Windows об окнах ──
            var batch = new ShellBatch();
            Check(!batch.Pending && batch.Add(ShellCodes.Created, new IntPtr(1), 1000) == 1000 + ShellBatch.QuickMs && batch.Pending, "a new window: the batch is read 120 ms later");
            Check(batch.Add(ShellCodes.Redraw, new IntPtr(1), 1010) == 1120 && batch.Add(ShellCodes.Activated, new IntPtr(1), 1050) == 1120, "later messages never push the moment away");
            Check(batch.Add(7, new IntPtr(1), 1060) == -1 && batch.Add(ShellCodes.Activated | 0x100, IntPtr.Zero, 1060) == -1 && batch.Due == 1120, "messages the dock does not need are ignored");
            ShellSummary sum = batch.Take();
            Check(sum.Windows && sum.Titles && sum.Attention.Count == 1 && !sum.Attention[0].Value && !batch.Pending, "one batch: windows re-read once, titles too, the activated window loses its request");
            Check(batch.Add(ShellCodes.Redraw, new IntPtr(5), 2000) == 2000 + ShellBatch.TitleMs && batch.Add(ShellCodes.Redraw, new IntPtr(6), 2500) == 3000, "only titles changing — at most once a second");
            Check(batch.Add(ShellCodes.Destroyed, new IntPtr(5), 2600) == 2720, "…but a closed window brings the moment closer");
            sum = batch.Take();
            Check(sum.Windows && sum.Gone.Count == 1 && sum.Gone[0] == new IntPtr(5), "a closed window is in the batch");
            for (int i = 0; i < 40; i++) batch.Add(i % 2 == 0 ? ShellCodes.Created : ShellCodes.RudeActivated, new IntPtr(100 + i), 3000 + i);
            batch.Add(ShellCodes.Flash, new IntPtr(7), 3050);
            batch.Add(ShellCodes.MonitorChanged, new IntPtr(7), 3060);
            sum = batch.Take();
            Check(sum.Windows && !sum.Titles && sum.Attention.Count == 21 && sum.Attention[20].Key == new IntPtr(7) && sum.Attention[20].Value, "forty messages from a starting program make one re-read; the request for attention keeps its order");
            Check(ShellCodes.Flash == 0x8006 && ShellCodes.RudeActivated == 0x8004 && ShellCodes.Replaced == 13 && ShellCodes.MonitorChanged == 16, "the codes are those of HSHELL_FLASH, HSHELL_RUDEAPPACTIVATED, HSHELL_WINDOWREPLACED, HSHELL_MONITORCHANGED");

            // ── Просит внимания ──
            var att = new Attention();
            var chat = new DockItem { Key = "chat", Name = "Chat", Path = @"C:\chat.exe" };
            chat.Windows.Add(new IntPtr(70)); chat.Windows.Add(new IntPtr(71));
            Check(att.Since(chat) == -1 && Attention.Phase(-1, 0, false, 560) == AttentionPhase.None, "nobody asks: nothing to show");
            Check(!att.Flash(new IntPtr(70), new IntPtr(70), 1000) && att.Count == 0, "the window ahead does not ask (Windows does not flash it either)");
            Check(att.Flash(new IntPtr(71), new IntPtr(1), 1000) && !att.Flash(new IntPtr(71), new IntPtr(1), 1300) && att.Since(chat) == 1000, "a window asks once; asking again does not start the hops over");
            Check(Attention.Hops == 1, "one gentle hop");
            Check(Attention.Phase(att.Since(chat), 1000, false, 560) == AttentionPhase.Bounce && Attention.Phase(att.Since(chat), 1000 + 560 - 1, false, 560) == AttentionPhase.Bounce, "first the icon hops");
            Check(Attention.Phase(att.Since(chat), 1000 + 560, false, 560) == AttentionPhase.Mark && Attention.Phase(att.Since(chat), 99999, false, 560) == AttentionPhase.Mark, "then the accent dot stays");
            Check(Attention.Phase(att.Since(chat), 1000, true, 560) == AttentionPhase.Mark, "with «Меньше движения» (or «Не беспокоить») — no hops, the dot at once");
            Check(att.Clear(new IntPtr(71)) && att.Since(chat) == -1 && !att.Clear(new IntPtr(71)), "the window came forward: the request is gone");
            att.Flash(new IntPtr(70), IntPtr.Zero, 5); att.Flash(new IntPtr(99), IntPtr.Zero, 6);
            att.Keep(delegate(IntPtr h) { return h != new IntPtr(99); });
            Check(att.Count == 1 && att.Since(chat) == 5, "a closed window no longer asks");
            Check(att.Since(null) == -1 && !att.Flash(IntPtr.Zero, IntPtr.Zero, 0), "no window — no request");

            // ── Файлы на значке программы ──
            Func<string, bool> real = delegate(string p) { return p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !p.Contains("gone"); };
            var paint = new DockItem { Key = "p", Name = "Paint", Path = @"C:\Windows\paint.exe", Pinned = true, Pin = new Pin { Name = "Paint", Path = @"C:\Windows\paint.exe" } };
            var pinArgs = new DockItem { Key = "e", Name = "Edge", Path = @"C:\e\msedge.exe", Pinned = true, Pin = new Pin { Name = "Edge", Path = @"C:\e\msedge.exe", Args = "--profile-directory=Default" } };
            var squirrel = new DockItem { Key = "d", Name = "Discord", Path = @"C:\Users\u\AppData\Local\Discord\Update.exe", Pinned = true, Pin = new Pin { Name = "Discord", Path = @"C:\Users\u\AppData\Local\Discord\Update.exe", Args = "--processStart Discord.exe" } };
            var store = new DockItem { Key = "app|calc", Name = "Калькулятор", Path = Logic.AppsFolder + "Calc!App", App = "Calc!App" };
            Check(OpenWith.Accepts(paint, real) && OpenWith.Accepts(pinArgs, real), "an ordinary program takes files dropped on its icon");
            Check(!OpenWith.Accepts(store, real) && !OpenWith.Accepts(squirrel, real) && !OpenWith.Accepts(new DockItem { Path = @"C:\gone\x.exe" }, real) && !OpenWith.Accepts(new DockItem { Path = @"C:\x.lnk" }, real) && !OpenWith.Accepts(null, real),
                "a Store app, a program started through Update.exe, a missing file or not a program — no");
            var files = new List<string> { @"C:\Фото\кот.png", @"D:\a b\c.txt" };
            Check(OpenWith.Arguments(null, files) == "\"C:\\Фото\\кот.png\" \"D:\\a b\\c.txt\"", "the paths go after the program, each in quotes, got " + OpenWith.Arguments(null, files));
            Check(OpenWith.Arguments(" --profile-directory=Default ", files) == "--profile-directory=Default \"C:\\Фото\\кот.png\" \"D:\\a b\\c.txt\"", "the shortcut's own parameters come first");
            Check(OpenWith.Arguments(null, new List<string> { "C:\\bad\"name.txt", "" }) == null && OpenWith.Arguments(null, null) == null && OpenWith.Arguments("--x", new List<string>()) == null, "nothing usable — nothing is started");
            var many = new List<string>();
            for (int i = 0; i < 2000; i++) many.Add(@"C:\very\long\folder\name\for\testing\file-" + i + ".txt");
            string longArgs = OpenWith.Arguments(null, many);
            Check(longArgs != null && longArgs.Length <= OpenWith.MaxArgs && longArgs.EndsWith(".txt\""), "too many files: as many as fit into a Windows command line, none cut in half");
            Check(OpenWith.Tip("Paint") == "Открыть в «Paint»" && OpenWith.Failed == "Не удалось открыть", "the label over the icon: «Открыть в «Paint»»");
            List<string> picked = BinRules.DropPaths(new string[] { @"C:\keep\a.txt", @"C:\" }, delegate(string p) { return true; });
            Check(picked.Count == 1 && OpenWith.Arguments(null, picked) == "\"C:\\keep\\a.txt\"", "the same check as for the bin: full paths that exist, never a drive root");
        }

        static string Menu(List<BinRow> rows)
        {
            string r = "";
            foreach (BinRow b in rows) r += b.Line ? "— | " : b.Label + (b.Act == null ? "" : b.Enabled ? "" : " (off)") + " | ";
            return r;
        }

        // Корзина metla.txt в доке
        static void Bin()
        {
            // ── Спрайт: те же строки, что в kit.txt (glyphs), полный — когда что-то лежит ──
            Check(BinRules.Empty.Length == 12 && BinRules.Full.Length == 12 && Array.TrueForAll(BinRules.Empty, delegate(string r) { return r.Length == 12; }) && Array.TrueForAll(BinRules.Full, delegate(string r) { return r.Length == 12; }), "bin sprites are 12×12");
            Check(BinRules.Empty[0] == "....####...." && BinRules.Empty[5] == ".##E####E##." && BinRules.Full[0] == "...##......." && BinRules.Full[11] == "..########..", "the sprites are the kit.txt glyphs «bin» and «bin-full»");
            Check(BinRules.Sprite(0, false) == BinRules.Empty && BinRules.Sprite(1, false) == BinRules.Full && BinRules.Sprite(500, false) == BinRules.Full && BinRules.Sprite(-1, false) == BinRules.Empty, "an empty bin has its lid shut, anything inside lifts it");
            Check(BinRules.Sprite(0, true) == BinRules.Full, "files carried over the empty bin lift the lid too");
            // ── Размер и склонения ──
            Check(BinRules.Size(0) == "0\u00A0Б" && BinRules.Size(512) == "512\u00A0Б" && BinRules.Size(12 * 1024) == "12\u00A0КБ" && BinRules.Size(3565158) == "3,4\u00A0МБ" && BinRules.Size(500L * 1024 * 1024) == "500\u00A0МБ", "bytes, kilobytes, megabytes, got " + BinRules.Size(3565158));
            Check(BinRules.Size(5 * BinRules.GB) == "5\u00A0ГБ" && BinRules.Size(BinRules.GB * 5 / 4) == "1,25\u00A0ГБ" && BinRules.Size(BinRules.GB * 124 / 10) == "12,4\u00A0ГБ" && BinRules.Size(BinRules.GB * 250) == "250\u00A0ГБ", "gigabytes the way metla.txt writes them, got " + BinRules.Size(BinRules.GB * 124 / 10));
            Check(BinRules.Objects(0) == "0\u00A0объектов" && BinRules.Objects(1) == "1\u00A0объект" && BinRules.Objects(2) == "2\u00A0объекта" && BinRules.Objects(5) == "5\u00A0объектов", "0, 1, 2, 5 objects");
            Check(BinRules.Objects(11) == "11\u00A0объектов" && BinRules.Objects(21) == "21\u00A0объект" && BinRules.Objects(104) == "104\u00A0объекта" && BinRules.Objects(1234) == "1\u00A0234\u00A0объекта", "11, 21, 104 and a thousand-something");
            // ── Сведение и подпись ──
            BinInfo none = BinInfo.From(Parse("{\"count\":0,\"bytes\":0}")), one = BinInfo.From(Parse("{\"count\":1,\"bytes\":12288}")), two = BinInfo.From(Parse("{\"count\":2,\"bytes\":3565158}")), five = BinInfo.From(Parse("{\"count\":5,\"bytes\":1342177280}"));
            Check(none != null && none.Count == 0 && five != null && five.Count == 5 && five.Bytes == 1342177280, "metla.bin is read");
            Check(BinInfo.From(null) == null && BinInfo.From(Parse("{\"count\":\"3\",\"bytes\":1}")) == null && BinInfo.From(Parse("{\"count\":3}")) == null && BinInfo.From(Parse("[1]")) == null, "no state or a wrong shape — metla.txt is not there");
            Check(BinInfo.From(Parse("{\"count\":3,\"bytes\":1.5E10}")).Bytes == 15000000000L, "big byte counts arrive as whatever number the parser picked");
            Check(BinRules.Summary(none) == "Корзина пуста" && BinRules.Summary(one) == "В корзине 1\u00A0объект, 12\u00A0КБ" && BinRules.Summary(two) == "В корзине 2\u00A0объекта, 3,4\u00A0МБ" && BinRules.Summary(five) == "В корзине 5\u00A0объектов, 1,25\u00A0ГБ" && BinRules.Summary(null) == null,
                "menu summary for 0, 1, 2 and 5 objects, got " + BinRules.Summary(two));
            Check(BinRules.Tip(none) == "Корзина\nпусто" && BinRules.Tip(five) == "Корзина\n5\u00A0объектов · 1,25\u00A0ГБ" && BinRules.Tip(null) == "Корзина\nmetla.txt не запущена", "the label: «Корзина» and under it what is inside, «пусто» or that metla.txt is not running");
            // ── Меню ──
            Check(Menu(BinRules.Menu(five, true)) == "В корзине 5\u00A0объектов, 1,25\u00A0ГБ | Открыть корзину | Очистить корзину… | — | Найти, что занимает место… | Автозапуск Windows… | ", "a full bin with metla.txt online, got " + Menu(BinRules.Menu(five, true)));
            Check(Menu(BinRules.Menu(none, true)) == "Корзина пуста | Открыть корзину | Очистить корзину… (off) | — | Найти, что занимает место… | Автозапуск Windows… | ", "an empty bin: nothing to clean");
            Check(Menu(BinRules.Menu(null, false)) == "Открыть корзину | Очистить корзину… (off) | ", "metla.txt not running: only «Открыть корзину» works, cleaning is greyed out, got " + Menu(BinRules.Menu(null, false)));
            Check(BinRules.Menu(five, true)[0].Act == null && !BinRules.Menu(five, true)[0].Enabled, "the summary row is not clickable");
            Check(BinRules.Page("clean") == "bin" && BinRules.Page("scan") == "scan" && BinRules.Page("startup") == "startup" && BinRules.Page("open") == null, "«Очистить корзину…» opens metla.txt's confirmation (show page bin); the dock never empties the bin itself");
            // ── Когда бак на полосе (и в доке) ──
            Check(BinRules.Visible(true, true, false) && BinRules.Visible(true, false, true) && BinRules.Visible(true, true, true), "the bin shows when metla.txt is installed or online and the setting is on");
            Check(!BinRules.Visible(false, true, true) && !BinRules.Visible(true, false, false) && !BinRules.Visible(false, false, false), "no bin with the setting off or without metla.txt");
            var st = new Store(null) { View = "topbar" };
            Check(st.Bin && Described(st, "bin") != null && (bool)Described(st, "bin")["value"], "«Корзина на полосе» is on by default");
            st.Apply("bin", false);
            Check(!st.Bin && !(bool)Described(st, "bin")["value"], "settings.set bin=false switches it off");
            bool refused = false;
            try { st.Apply("bin", "yes"); } catch { refused = true; }
            Check(refused && !st.Bin, "the bin switch does not take text");
            string dir = Path.Combine(Path.GetTempPath(), "dock.txt-test-bin-" + System.Diagnostics.Process.GetCurrentProcess().Id);
            try
            {
                var a = new Store(dir);
                a.Apply("bin", false);
                var b = new Store(dir);
                Check(b.Load() && !b.Bin, "the bin switch survives a restart");
                File.WriteAllText(Path.Combine(dir, "state.json"), "{\"pins\":[],\"settings\":{\"islandWidgets\":true}}");
                var old = new Store(dir);
                Check(old.Load() && old.Bin, "a state file from before the bin: the bin is on");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
            Check(BinRules.MetlaPath.EndsWith(@"\Programs\dev.txt\Metla\Metla.exe"), "metla.txt is looked for where core.txt installs it");
            // ── Перетаскивание: что уйдёт в корзину ──
            Func<string, bool> exists = delegate(string p) { return p.StartsWith(@"C:\keep", StringComparison.OrdinalIgnoreCase); };
            List<string> dropped = BinRules.DropPaths(new string[] { @"C:\keep\a.txt", @"c:\KEEP\A.TXT", @"C:\keep\folder", @"C:\gone\b.txt", "relative.txt", "", null, @"C:\", @"C:\keep\x" + "\0" + "y" }, exists);
            Check(dropped.Count == 2 && dropped[0] == @"C:\keep\a.txt" && dropped[1] == @"C:\keep\folder", "only full paths that exist go to the bin, each once; never a drive root, got " + string.Join(";", dropped.ToArray()));
            Check(BinRules.DropPaths(null, exists).Count == 0 && BinRules.DropPaths(new string[0], exists).Count == 0, "nothing dropped — nothing to do");
            Check(BinRules.FromList(dropped) == "C:\\keep\\a.txt\0C:\\keep\\folder\0", "the list for Windows: paths split by \\0 (the closing second \\0 comes with the string)");
            Check(BinRules.FO_DELETE == 3 && BinRules.RecycleFlags == 0x4040 && (BinRules.RecycleFlags & 0x10) == 0, "delete with undo (to the Recycle Bin) and a warning if something would be deleted for good; Windows is not told to skip its questions");
            Check(!BinRules.Recycle(IntPtr.Zero, new List<string>()) && !BinRules.Recycle(IntPtr.Zero, null), "an empty list never reaches Windows");
        }
    }
}
