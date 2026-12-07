// dock.txt — док в духе macOS для Windows, часть dev.txt: закреплённые и запущенные приложения на стеклянной полосе внизу экрана.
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
//   --topbar            вместе с --shot: нарисовать верхнюю полосу (данные всегда выдуманные); --hover N — курсор над значком N,
//                       --open family|menu|quick|calendar|preview|apps|tray — под ней открыто меню семьи, меню значка (Браузер),
//                       быстрые настройки, календарь, окна Браузера, значки за «…» или значки трея за «^»;
//                       --open weather|bin — панель погоды или меню корзины;
//                       --island open — остров kapsula.txt раскрыт: выдвинут из полосы вниз (360 × 120)
//                       --light — светлая тема (как у светлой панели задач Windows 11)
//                       --at N — то, что открыто (--open), застыло через N мс после начала открытия: кадр движения;
//                       --swap — открытие переходом с соседнего меню (без выезда и роста)
//   --panel             вместе с --shot: нарисовать «Панель» (данные выдуманные): свёрнутую полосу с ручкой; --expanded —
//                       развёрнутую; --open quick|weather|calendar|bin|preview|menu|tray — развёрнутую и над ней открытое;
//                       --light — светлая тема; --at N — без --open кадр разворачивания через N мс, с --open — открытое через N мс
//   --dockview          вместе с --shot: вид «Док» (выдуманный); --magnify — с увеличением под курсором (--hover N),
//                       --open preview|menu — над значком окна Браузера или его меню
//   --rework            вместе с --shot: нарисовать окошко «dock.txt закрыт на доработку» (вопрос при запуске)
//   --record папка      записать короткую сцену (3–6 с) в кадры PNG 0001.png, 0002.png… (25 в секунду) для GIF и выйти;
//                       всегда с выдуманными данными (как --demo), на экран ничего не выходит: окно записи — за краем экрана,
//                       без фокуса. Прежние кадры вида 0001.png в папке удаляются. --scene hero|bin|menu|topbar|attention
//                       (по умолчанию hero): hero — вид «Док» с увеличением, курсор по значкам и запуск с прыжками;
//                       bin — файл летит в корзину и её меню; menu — меню приложений и поиск; topbar — меню core.txt
//                       на верхней полосе и переход наведением на «…»; attention — значок просит внимания
//   --selftest          проверить сборку значков из окон, закрепление, увеличение, настройки, виджеты, счётчики, названия и поиск в меню,
//                       пункты для трея и клавиши core.txt и уход из-под игры на весь экран; код выхода 0 — всё в порядке
//   --probe [файл]      запуститься по-настоящему, провести по доку выдуманный курсор, записать, что док увидел, и выйти
//   --headless          работать, не показывая окна (для проверок с хабом); --seconds N — выйти через N секунд
//   --testhook          принимать из хаба проверочные команды test.act, test.state и test.quit
//   --state папка       хранить state.json в этой папке, а не в %APPDATA%\dev.txt\dock (для проверок)
// Переменная DOCK_HUB_PORT — хаб на другом порту, рядом с настоящим core.txt (тоже для проверок).
using System;
using System.Collections.Generic;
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
            // Так же — компактная панель в реестре и перезапуск Проводника
            TaskbarSwap.Live = Autostart.Live;

            bool created = true;
            Mutex mutex = null;
            if (shot == null && record == null && !headless) mutex = new Mutex(true, "devtxt_dock_single_instance", out created);   // без окна второй док первому не мешает
            if (!created) return 0;   // док уже на экране

            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Ui.Styles(app.Resources);   // общие подсказки и тонкие полосы прокрутки из kit.txt
            // Выключение, перезагрузка, сон и блокировка из меню приложений работают только в настоящем доке
            Session.Armed = !demo && !headless && !probe && shot == null;
            if (record != null) return Recorder.Run(app, record, Arg(args, "--scene"));
            if (shot != null && Array.IndexOf(args, "--rework") >= 0) { ReworkView.Shot(shot); return 0; }
            // Верхняя полоса — всегда с выдуманными данными: окна, хаб и Windows не трогаются
            if (shot != null && Array.IndexOf(args, "--topbar") >= 0)
            {
                TopBarView.Shot(shot, over, Arg(args, "--open"), Arg(args, "--island"), Array.IndexOf(args, "--light") >= 0, Arg(args, "--at"), Array.IndexOf(args, "--swap") >= 0);
                return 0;
            }
            // «Панель»: свёрнутая, развёрнутая (--expanded) или с открытым над ней (--open), тоже с выдуманными данными
            if (shot != null && Array.IndexOf(args, "--panel") >= 0)
            {
                TopBarView.PanelShot(shot, Array.IndexOf(args, "--expanded") >= 0, Arg(args, "--open"), Array.IndexOf(args, "--light") >= 0, Arg(args, "--at"));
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

            // Прошлый запуск не вернул панель задач (упал или его закрыли силой), а замена выключена — возвращаем сразу.
            // И не отдал своё место внизу экрана — отдаём за него (своё займём заново, когда окно появится).
            if (!demo && !headless && shot == null && !store.ReplaceTaskbar) TaskbarSwap.Recover(store.Dir);
            if (!demo && !headless && shot == null) { AppBar.Recover(store.Dir); TopAppBar.Recover(store.Dir); TrayHost.Recover(store.Dir); }
            if (!demo && !headless && shot == null)
            {
                // Док падает или сеанс кончается: место внизу и вверху экрана освобождается раньше, чем возвращается панель задач
                AppDomain.CurrentDomain.UnhandledException += delegate { WinKey.Stop(); WorkArea.Release(); TopAppBar.Remove(); AppBar.Remove(); TrayHost.Stop(); TaskbarSwap.Give(store.Dir); };
                app.SessionEnding += delegate { WinKey.Stop(); WorkArea.Release(); TopAppBar.Remove(); AppBar.Remove(); TrayHost.Stop(); TaskbarSwap.Give(store.Dir); };
            }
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
            GC.KeepAlive(mutex);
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
                bool reworkBar = false;
                try { a.Apply("bar", "dock"); } catch (Exception e) { reworkBar = e.Message == Store.Rework; }
                Check(reworkBar, "the dock in place of the taskbar is on rework: settings.set bar=dock is refused with «" + Store.Rework + "»");
                a.Bar = "dock"; a.Save();   // а записанное прежней версией читается как есть
                a.Apply("winKey", false);
                var b = new Store(dir);
                Check(b.Load(), "state file is read back");
                Check(b.Pins.Count == 2 && b.Pins[0].Name == "Чат" && b.Pins[0].Link == @"C:\l\Chat.lnk" && b.Pins[0].Args == "--processStart Chat.exe" && b.Pins[0].Icon == @"C:\Chat\app.ico,0", "a pin keeps its name, link, arguments and icon");
                Check(b.Pins.Count == 2 && b.Pins[1].Path == @"C:\Tools\term.exe" && b.Pins[1].Name == "name:term.exe", "pinning a running app once adds it once; a Store frame is not pinned");
                Check(b.AutoHide && !b.Magnify && b.ShowRunning && b.Size == 61, "settings are read back");
                Check(b.Bar == "dock" && !b.WinKey, "the bottom bar choice and the Windows key setting are read back");
                Check(b.Compact && !b.ReplaceTaskbar && b.LiveBar == "modern", "…but in the «compact» view a stored bar=dock does not bring the dock in place of the taskbar back");
                bool badBar = false;
                try { b.Apply("bar", "left"); } catch { badBar = true; }
                Check(badBar && b.Bar == "dock", "an unknown bottom bar is refused");
                File.WriteAllText(Path.Combine(dir, "state.json"), "{\"settings\":{\"replaceTaskbar\":true}}");
                var old = new Store(dir);
                old.Load();
                Check(old.Bar == "dock", "the old on/off setting becomes the choice «dock.txt»");
                Check(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(b.Describe()).Contains("\"view\""), "core.txt sees the taskbar settings");
                Check(!TaskbarSwap.Active && !WinKey.Installed, "a self-test never hides the taskbar or hooks the Windows key");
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

            // ── Настройки для core.txt ──
            var s = new Store(null);
            var d = s.Describe();
            var groups = d["groups"] as object[];
            var list = groups != null && groups.Length == 3 ? ((Dictionary<string, object>)groups[0])["items"] as object[] : null;
            Check(list != null && list.Length == 4, "the first group has four settings");
            var tgroup = groups != null && groups.Length == 3 ? (Dictionary<string, object>)groups[1] : null;
            var tlist = tgroup != null ? tgroup["items"] as object[] : null;
            Check(tgroup != null && (string)tgroup["title"] == "Вид и панель задач" && tlist != null && tlist.Length == 3, "the second group is «Вид и панель задач»: the view, the Explorer restart button and «Вернуть панель задач Windows»");
            var top = tlist != null && tlist.Length == 3 ? (Dictionary<string, object>)tlist[0] : null;
            string viewOptions = "";
            if (top != null && top["options"] is object[]) foreach (Dictionary<string, object> o in (object[])top["options"]) viewOptions += o["value"] + "=" + o["label"] + "|";
            Check(top != null && (string)top["key"] == "view" && (string)top["type"] == "choice" && (string)top["label"] == "Вид" && (string)top["value"] == "compact" && !top.ContainsKey("section")
                && viewOptions == "compact=Компактная панель Windows|topbar=Верхняя полоса — на доработке|panel=Панель — на доработке|dock=Док — на доработке|",
                "…«Вид»: four options, the compact Windows taskbar first and for a new install, the rest on rework, got " + viewOptions);
            Check(((string)top["hint"]).Contains("на доработке"), "the view hint says the other views are on rework");
            Check(!new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(d).Contains("\"key\":\"bar\""), "the old bottom-bar choice (dock.txt over the Windows taskbar, the compact Windows taskbar) is no longer offered");
            string hiddenKeys = "";
            foreach (object g in groups) foreach (Dictionary<string, object> it in (object[])((Dictionary<string, object>)g)["items"])
                if (Array.IndexOf(new[] { "autoHide", "magnify", "winKey", "topBarAutoHide" }, (string)it["key"]) >= 0) hiddenKeys += it["key"] + " ";
            Check(hiddenKeys == "", "settings only the views on rework need (auto-hide, magnification, the Windows key, top bar auto-hide) are not on the page, got " + hiddenKeys);
            var restartBtn = tlist != null && tlist.Length == 3 ? (Dictionary<string, object>)tlist[1] : null;
            Check(restartBtn != null && (string)restartBtn["key"] == Store.RestartKey && Store.RestartKey == "restartExplorer" && (string)restartBtn["type"] == "action" && (string)restartBtn["label"] == "Перезапустить Проводник"
                && (string)restartBtn["button"] == "Перезапустить" && ((string)restartBtn["hint"]).Length > 0 && !restartBtn.ContainsKey("value"), "…and «Перезапустить Проводник», an action button (settings.run restartExplorer)");
            bool buttonRefused = false;
            try { s.Apply(Store.RestartKey, true); } catch { buttonRefused = true; }
            Check(buttonRefused, "the restart button is not a setting: settings.set refuses it");
            var restoreBtn = tlist != null && tlist.Length == 3 ? (Dictionary<string, object>)tlist[2] : null;
            Check(restoreBtn != null && (string)restoreBtn["key"] == Store.RestoreKey && Store.RestoreKey == "restoreWindows" && (string)restoreBtn["type"] == "action" && (string)restoreBtn["label"] == "Вернуть панель задач Windows"
                && (string)restoreBtn["button"] == "Вернуть" && (string)restoreBtn["hint"] == "Обычная панель задач Windows, как по умолчанию. Док выключится и не будет запускаться с Windows" && !restoreBtn.ContainsKey("value"),
                "…and «Вернуть панель задач Windows», an action button (settings.run restoreWindows)");
            bool restoreRefused = false;
            try { s.Apply(Store.RestoreKey, true); } catch { restoreRefused = true; }
            Check(restoreRefused, "the restore button is not a setting: settings.set refuses it");
            // Док закрыт на доработку: вопрос при запуске — только у настоящего дока и пока на него не ответили
            Check(ReworkRules.Ask(true, false) && !ReworkRules.Ask(true, true) && !ReworkRules.Ask(false, false) && !ReworkRules.Ask(false, true), "the rework question is asked once, only by the real dock (never in --demo, --shot, --headless, --selftest)");
            Check(ReworkRules.Marker == "rework-asked.txt", "the answer is a marker file next to the settings, not the registry");
            Check(ReworkRules.Restart(true, true) && ReworkRules.Restart(false, false) && ReworkRules.Restart(true, false) && !ReworkRules.Restart(false, true),
                "restore restarts Explorer only when TabletPostureTaskbar really changed or the Explorer taskbar is missing");
            Check(ReworkRules.RestartWaitMs >= 8000, "the dock waits for the Explorer restart (up to 5 s kill + 3 s for the shell) before it exits");
            var wgroup = groups != null && groups.Length == 3 ? (Dictionary<string, object>)groups[2] : null;
            var wlist = wgroup != null ? wgroup["items"] as object[] : null;
            Check(wgroup != null && (string)wgroup["title"] == "Виджеты" && wlist != null && wlist.Length == 7, "the third group is «Виджеты» with six widgets and the unread counters");
            if (wlist != null && wlist.Length == 7)
            {
                string wkeys = "";
                foreach (Dictionary<string, object> it in wlist) { wkeys += it["key"] + " "; Check((string)it["type"] == "switch" && it["value"] is bool && (bool)it["value"] == Store.DefaultOn((string)it["key"]) && ((string)it["label"]).Length > 0 && !it.ContainsKey("section"), "every widget setting is a switch with a label and stays on the dock's own page"); }
                Check(wkeys == "widgetMusic widgetCalendar widgetWeather widgetVolume widgetBattery widgetClock badges ", "widget keys, got " + wkeys);
                Check((string)((Dictionary<string, object>)wlist[6])["label"] == "Счётчики непрочитанного", "the counters switch is named «Счётчики непрочитанного»");
                string offByDefault = "", islandHints = "", fromKapsula = "";
                foreach (Dictionary<string, object> it in wlist)
                {
                    string hint = (string)it["hint"];
                    if (!(bool)it["value"]) offByDefault += it["key"] + " ";
                    if (hint.Contains("То же показывает остров kapsula.txt — включите, если остров спрятан")) islandHints += it["key"] + " ";
                    if (hint.Contains("по данным kapsula.txt")) fromKapsula += it["key"] + " ";
                }
                Check(offByDefault == "widgetMusic widgetCalendar widgetWeather " && islandHints == offByDefault, "music, calendar and weather are off by default and their hints say the island kapsula.txt shows the same; volume, battery, clock and badges stay on, got " + offByDefault + "/ " + islandHints);
                Check(fromKapsula == "widgetMusic widgetCalendar widgetWeather badges ", "the hints still say these widgets need data from kapsula.txt (without it they stay empty), got " + fromKapsula);
            }
            if (list != null && list.Length == 4)
            {
                string keys = "", types = "";
                foreach (Dictionary<string, object> it in list) { keys += it["key"] + " "; types += it["type"] + " "; Check(it.ContainsKey("label") && it.ContainsKey("value"), "every setting has a label and a value"); }
                Check(keys == "showRunning bin size autostart " && types == "switch switch slider switch ", "two switches (the bin among them), the size slider and autostart, got " + keys + "/ " + types);
                var size = (Dictionary<string, object>)list[2];
                Check((int)size["min"] == 36 && (int)size["max"] == 72 && (int)size["value"] == 48, "icon size runs from 36 to 72 and starts at 48");
                var auto = (Dictionary<string, object>)list[3];
                Check((string)auto["label"] == "Запускать вместе с Windows" && (string)auto["section"] == "startup" && !(bool)auto["value"], "«Запускать вместе с Windows» goes to «Общие» → «Запуск и обновления» in core.txt and is off by default");
            }
            string json = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(d);
            Check(json.StartsWith("{\"groups\":[{\"title\":\"\",\"items\":[{\"key\":\"showRunning\",\"type\":\"switch\""), "the description serialises the way the protocol shows it");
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
            var after = (object[])((Dictionary<string, object>)((object[])s.Describe()["groups"])[2])["items"];
            Check((bool)((Dictionary<string, object>)after[0])["value"] && !(bool)((Dictionary<string, object>)after[2])["value"] && !(bool)((Dictionary<string, object>)after[3])["value"] && !(bool)((Dictionary<string, object>)after[6])["value"] && (bool)((Dictionary<string, object>)after[5])["value"], "the description shows the new widget values");
            string sections = "";
            foreach (object g in (object[])s.Describe()["groups"])
                foreach (Dictionary<string, object> it in (object[])((Dictionary<string, object>)g)["items"]) if (it.ContainsKey("section")) sections += it["key"] + ":" + it["section"] + " ";
            Check(sections == "autostart:startup ", "only autostart moves to a shared page of core.txt, got " + sections);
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
            // ── Виды: открыт только «compact», остальные на доработке ──
            Check(s.View == "compact" && s.Compact && !s.TopBar && !s.BarView && !s.ReplaceTaskbar && s.LiveBar == "modern",
                "«compact»: no top bar, no panel, no dock in place of the taskbar; at the bottom only the compact Windows taskbar");
            Check(Presence.Away(false, s.LiveBar, false), "…so the dock window stays away");
            foreach (string closed in new[] { "topbar", "panel", "dock" })
            {
                string message = null;
                try { s.Apply("view", closed); } catch (Exception e) { message = e.Message; }
                Check(message == "Этот вид пока на доработке" && s.View == "compact", "settings.set view=" + closed + " is refused: «Этот вид пока на доработке», got " + message);
            }
            refused = false;
            try { s.Apply("view", "bottom"); } catch { refused = true; }
            Check(refused && s.View == "compact", "an unknown view is refused");
            s.Apply("view", "compact");
            Check(s.View == "compact", "settings.set view=compact is accepted");
            refused = false;
            try { s.Apply("topBar", true); } catch (Exception e) { refused = e.Message == Store.Rework; }
            Check(refused && s.View == "compact", "the old topBar switch cannot turn the top bar on either");
            s.Apply("topBar", false);
            Check(s.View == "compact", "the old topBar switch turned off changes nothing");
            refused = false;
            try { s.Apply("topBar", "yes"); } catch { refused = true; }
            Check(refused, "the top bar switch does not take text");
            refused = false;
            try { s.Apply("bar", "both"); } catch (Exception e) { refused = e.Message == Store.Rework; }
            Check(refused, "settings.set bar=both is on rework too");
            s.Apply("bar", "modern");
            Check(s.Bar == "modern" && s.LiveBar == "modern" && !s.ReplaceTaskbar, "settings.set bar=modern is accepted");
            Check(Store.Views.Length == 4 && Store.Views[0] == "compact" && Store.OpenViews.Length == 1 && Store.IsOpen("compact") && !Store.IsOpen("panel"), "four views, only «compact» open");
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
                Check(a.View == "compact", "a file with the old top bar switched on opens in «compact» (the top bar is on rework)");
                File.WriteAllText(f, "{\"settings\":{\"topBar\":false,\"bar\":\"both\"}}");
                var b = new Store(dir); b.Load();
                Check(b.View == "compact", "a file from before the views (the bottom dock) opens in «compact»: the old dock is not brought back by itself");
                foreach (string stored in new[] { "topbar", "panel", "dock", "nonsense" })
                {
                    File.WriteAllText(f, "{\"settings\":{\"view\":\"" + stored + "\",\"bar\":\"dock\"}}");
                    var r = new Store(dir); r.Load();
                    Check(r.View == "compact" && !r.ReplaceTaskbar && r.LiveBar == "modern", "a stored view «" + stored + "» is read as «compact» for now, and bar=dock does not bring the dock back");
                }
                b.Save();
                var c = new Store(dir); c.Load();
                Check(c.View == "compact", "the chosen view is read back");
                Check(File.ReadAllText(f).Contains("\"view\":\"compact\"") && File.ReadAllText(f).Contains("\"topBar\":false"), "state.json keeps the view and, for older versions, the topBar switch");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
            Check(new Store(null).View == "compact" && !new Store(null).Magnify, "a new install starts in «compact» (the native compact Windows taskbar); magnification in «Док» is off until asked for");

            // ── «Панель»: развернуть и свернуть ──
            Check(!PanelRules.Expanded(false, false, false, false, false, 9999), "collapsed and the cursor elsewhere: stays collapsed");
            Check(PanelRules.Expanded(false, true, true, false, false, 0), "the cursor reaches the strip: expands");
            Check(PanelRules.Expanded(false, false, false, false, true, 0), "files dragged onto the strip: expands");
            Check(PanelRules.Expanded(true, false, true, false, false, 0), "over the expanded panel: stays");
            Check(PanelRules.Expanded(true, false, false, false, false, PanelRules.LeaveMs - 1) && !PanelRules.Expanded(true, false, false, false, false, PanelRules.LeaveMs),
                "the cursor left: it waits " + PanelRules.LeaveMs + " ms before collapsing (no flicker on accidental moves)");
            Check(PanelRules.LeaveMs >= 400 && PanelRules.LeaveMs <= 600, "the delay is 400–600 ms");
            Check(PanelRules.Expanded(true, false, false, true, false, 99999), "a menu, panel, preview or dragged icon is open: never collapses");
            Check(!PanelRules.Expanded(false, false, false, true, false, 0), "…and a busy panel does not expand by itself either");
            Check(PanelRules.ExpandMs == 250 && PanelRules.CollapseMs == 167 && PanelRules.HandleMs == 167 && PanelRules.CollapseMs < PanelRules.ExpandMs, "expands in 250 ms, the handle fades in 167, collapses faster in 167");

            // Движение: от того, где сейчас, без скачков
            var m = new PanelMotion(0);
            m.Go(1, 0, PanelRules.ExpandMs);
            double mid = m.Value(60);
            Check(mid > 0.3 && mid < 1, "expanding: well on the way after 60 ms (cubic-bezier(0,0,0,1) starts fast), got " + mid);
            Check(Math.Abs(m.Value(PanelRules.ExpandMs) - 1) < 1e-9 && !m.Running(PanelRules.ExpandMs + 1), "…and there after 250 ms, no overshoot");
            m = new PanelMotion(0);
            m.Go(1, 0, PanelRules.ExpandMs);
            double at = m.Value(40);
            m.Go(0, 40, PanelRules.CollapseMs);
            Check(Math.Abs(m.Value(40) - at) < 1e-9, "interrupted midway: the reverse starts from the current value, not from the end");
            Check(m.Value(41) < at && m.Value(41) > 0, "…and moves smoothly from there");
            double peak = 0;
            for (int t = 40; t <= 400; t += 5) { double v = m.Value(t); if (v > at + 1e-9) peak = v; }
            Check(peak == 0 && Math.Abs(m.Value(400)) < 1e-9, "…straight down to collapsed, no bounce back up");
            m.Go(1, 400, 0);
            Check(m.Value(400) == 1, "reduce motion: shows at once");

            double surf, lift, content, handle;
            PanelRules.Pose(0, out surf, out lift, out content, out handle);
            Check(surf == 24 && content == 0 && handle == 1 && lift == PanelRules.Lift, "collapsed: a 24-point strip with the handle, content hidden below");
            PanelRules.Pose(1, out surf, out lift, out content, out handle);
            Check(surf == 48 && content == 1 && handle == 0 && lift == 0, "expanded: 48 points, content in place, no handle");
            PanelRules.Pose(PanelRules.HandleMs / (double)PanelRules.ExpandMs, out surf, out lift, out content, out handle);
            Check(handle == 0 && content < 1, "the handle is gone before the content is fully in");
            Check(PanelRules.PassThrough(10, 0) && !PanelRules.PassThrough(30, 0) && !PanelRules.PassThrough(10, 1), "above the collapsed strip clicks go to the windows below; the strip and the expanded panel take them");
            Check(PanelRules.HandleW >= 96 && PanelRules.HandleW <= 120 && PanelRules.HandleH == 4, "the handle is a 96–120 × 4 pill");

            // ── Место у Windows: 24, а не 48 ──
            Check(PanelRules.Height(PanelRules.CollapsedDip, 1) == 24 && PanelRules.Height(PanelRules.CollapsedDip, 1.5) == 36 && PanelRules.Height(PanelRules.ExpandedDip, 1) == 48, "24 / 48 points at 100 %, 36 at 150 %");
            Check(PanelRules.Reserve(24) == 24, "the work area keeps only the collapsed height — the expanded panel lies over windows, as Windows does");
            PxRect mon = new PxRect(0, 0, 2560, 1440), tb = new PxRect(0, 1368, 2560, 1440);
            Check(StripRules.Claim(mon, new PxRect(0, 0, 2560, 1416), tb, 24).Same(new PxRect(0, 0, 2560, 1416)), "Explorer's hidden compact taskbar already holds 24: nothing changes, the total stays 24, not 48");
            Check(StripRules.Claim(mon, new PxRect(0, 0, 2560, 1368), tb, 24).Same(new PxRect(0, 0, 2560, 1416)), "the hidden taskbar holds its full 72 (no auto-hide): the bottom comes down to 1440 − 24");
            Check(StripRules.Claim(mon, new PxRect(0, 0, 2560, 1440), tb, 24).Same(new PxRect(0, 0, 2560, 1416)), "nothing held (auto-hide took): the bottom goes up to 1440 − 24");
            Check(StripRules.Claim(mon, new PxRect(0, 0, 2560, 1300), tb, 24).Same(new PxRect(0, 0, 2560, 1300)), "someone else's bar taller than both: left alone");
            Check(StripRules.Claim(mon, new PxRect(0, 0, 2560, 1416), tb, 0).Same(new PxRect(0, 0, 2560, 1440)), "the top bar (keep 0) still takes the whole bottom back");
            Check(StripRules.Claim(new PxRect(0, 0, 3840, 2160), new PxRect(0, 0, 3840, 2052), new PxRect(0, 2052, 3840, 2160), 36).Same(new PxRect(0, 0, 3840, 2124)), "at 150 %: 36 px kept");

            // ── Полоска под значком ──
            Check(PanelRules.Dash(false, false) == 0 && PanelRules.Dash(true, false) == 6 && PanelRules.Dash(true, true) == 16 && PanelRules.Dash(false, true) == 0,
                "the dash: none when not running, short when running, long (and accent) for the active window");
            Check(PanelRules.Dash(true, true) == TopBarRules.Pill(true, true) && PanelRules.Dash(true, false) == TopBarRules.Pill(true, false), "the same dash rule as the top bar: one logic, two layouts");
            Check(TopBarRules.PanelPressScale >= 0.86 && TopBarRules.PanelPressScale <= 0.9 && TopBarRules.PanelCellW == 44 && TopBarRules.PanelIconPx == 24, "panel cells 44 wide with 24-point icons, pressed to 0.88");
            Check(DockWindow.ViewLabel("compact") == "Компактная панель Windows" && DockWindow.ViewLabel("topbar") == "Верхняя полоса — на доработке" && DockWindow.ViewLabel("panel") == "Панель — на доработке" && DockWindow.ViewLabel("dock") == "Док — на доработке", "the dock menu names the views like core.txt");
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
            // Место у Windows и автоскрытие
            Check(AppBarRules.Wanted(true, new Store(null) { View = "dock" }.ReplaceTaskbar, false, true), "the dock reserves its height by default (maximized windows stop above it)");
            Check(!AppBarRules.Wanted(true, true, true, true), "with auto-hide it reserves nothing");
            Check(Presence.Away(false, "dock", false) == false && Presence.Away(true, "dock", false), "fullscreen: the dock is hidden");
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
            Check(TopBarRules.Island(null, 200) == 200 && TopBarRules.Island(Parse("{\"width\":236,\"expanded\":false}"), 200) == 236 && TopBarRules.Island(Parse("{\"width\":\"wide\"}"), 210) == 210, "kapsula.island gives the notch width; no state or a bad one keeps what was there (200 by default)");
            Check(TopBarRules.Island(Parse("{\"width\":420,\"expanded\":true}"), 236) == 236 && TopBarRules.Island(Parse("{\"width\":240}"), 200) == 240, "an expanded island is only for a moment: the notch keeps its resting width");
            Check(TopBarRules.Notch(200, 1440) == 200 && TopBarRules.Notch(10, 1440) == TopBarRules.IslandMin && TopBarRules.Notch(5000, 1000) == 600 && TopBarRules.Notch(double.NaN, 1440) == 200, "the notch is kept between 60 points and 60 % of the bar");
            Check(TopBarRules.Time(new DateTime(2026, 11, 27, 12, 40, 0)) == "12:40" && TopBarRules.Time(new DateTime(2026, 5, 3, 9, 5, 0)) == "9:05" && TopBarRules.Date(new DateTime(2026, 5, 3, 9, 5, 0)) == "03.05.2026", "the clock is two lines, as on the Windows 11 taskbar: «12:40» over «27.11.2026»");
            Check(TopBarRules.DockShows("widgetClock", false) && !TopBarRules.DockShows("widgetClock", true) && !TopBarRules.DockShows("widgetVolume", true) && !TopBarRules.DockShows("widgetBattery", true)
                && TopBarRules.DockShows("widgetMusic", true) && TopBarRules.DockShows("badges", true), "with the top bar on, the clock, volume and battery move out of the dock; the rest stays");
            var st = new Store(null);
            Func<string, bool> on = delegate(string k) { return st.On(k) && TopBarRules.DockShows(k, true); };
            Check(WidgetList.Visible(on, false, false, false, true, true).Count == 0 && string.Join(",", WidgetList.Visible(st.On, false, false, false, true, true).ToArray()) == "volume,battery,clock", "…so the dock shows none of them; without the bar it shows all three as before");
            string topics = string.Join(" ", TopBarRules.Topics());
            Check(topics.StartsWith("kapsula.island ") && topics.Contains("maska.menu") && topics.Contains("arkada.menu") && topics.Contains("metla.menu"), "the dock listens to kapsula.island and every family app's <app>.menu (the hub has no «*.menu» pattern), got " + topics);

            // Разделы меню из хаба — как в hub/PROTOCOL.md
            MenuSection maska = TopBarRules.Section(Parse("{\"processes\":[\"Discord\",\"DiscordPTB.exe\",\"\"],\"items\":[{\"key\":\"-\"},{\"key\":\"theme\",\"label\":\"Тема «Острова»\",\"check\":true},{\"key\":\"plugins\",\"label\":\"Плагины…\"},{\"key\":\"-\"},{\"key\":\"-\"},{\"key\":\"off\",\"label\":\"Выключить Maska\",\"danger\":true},{\"key\":\"x\",\"label\":\"Нельзя\",\"enabled\":false},{\"key\":\"-\"}]}"), "maska");
            Check(maska != null && maska.Title == "maska.txt" && maska.Processes.Count == 2 && maska.Processes[1] == "DiscordPTB", "a section knows its app and its processes (without .exe, empty ones dropped)");
            Check(maska != null && maska.Items.Count == 5 && !maska.Items[0].Line && maska.Items[2].Line && !maska.Items[4].Line, "lines: none at the start or end, never two in a row");
            Check(maska != null && maska.Items[0].Check && maska.Items[0].Act == "menu:maska:theme" && maska.Items[3].Confirm != null && maska.Items[1].Confirm == null && !maska.Items[4].Enabled && maska.Items[0].Enabled, "check marks, danger (second press) and disabled items come through");
            string app, key;
            Check(TopBarRules.HubAct("menu:maska:theme", out app, out key) && app == "maska" && key == "theme" && !TopBarRules.HubAct("hide", out app, out key) && !TopBarRules.HubAct("menu::x", out app, out key), "a hub item sends menu.run with its key to its own app");
            var many = new List<object>();
            for (int i = 0; i < 12; i++) many.Add(HubLink.Msg("key", "k" + i, "label", new string('я', 60)));
            MenuSection big = TopBarRules.Section(HubLink.Msg("processes", new object[] { "Metla" }, "items", many.ToArray()), "metla");
            Check(big != null && big.Items.Count == TopBarRules.MaxHubItems && big.Items[0].Label.Length == TopBarRules.MaxLabel && big.Items[0].Label.EndsWith("…"), "no more than eight items, long labels cut with «…»");
            Check(TopBarRules.Section(null, "maska") == null && TopBarRules.Section(Parse("{\"processes\":[],\"items\":[{\"key\":\"a\",\"label\":\"A\"}]}"), "maska") == null && TopBarRules.Section(Parse("{\"processes\":[\"X\"],\"items\":[{\"key\":\"-\"}]}"), "maska") == null, "no state, no processes or no items — no section");
            MenuSection arkada = TopBarRules.Section(Parse("{\"processes\":[\"discord\"],\"items\":[{\"key\":\"a\",\"label\":\"A\"}]}"), "arkada");
            var secs = new List<MenuSection> { maska, arkada };
            Check(TopBarRules.For(secs, "DISCORD") == arkada && TopBarRules.For(secs, "DiscordPTB") == maska && TopBarRules.For(secs, "notepad") == null && TopBarRules.For(secs, "") == null, "the section is picked by the foreground process, without case; two claims — the first app by name");

            // Меню кнопки семьи и плитки питания
            List<BarRow> core = TopBarRules.CoreRows(false, true);
            string acts = "";
            foreach (BarRow r in core) acts += (r.Line ? "-" : r.Act) + " ";
            Check(acts == "apps metla - settings taskmgr ", "the family menu: dev.txt apps, cleanup, Windows settings, task manager; got " + acts);
            Check(!core[0].Enabled && core[1].Enabled && !TopBarRules.CoreRows(true, false)[1].Enabled, "«Приложения dev.txt…» needs core.txt, «Уборка компьютера…» needs metla.txt online");
            List<BarRow> power = TopBarRules.PowerTiles();
            acts = "";
            foreach (BarRow r in power) acts += r.Act + ":" + r.Label + " ";
            Check(acts == "session:lock:Блокировка session:sleep:Сон session:restart:Перезагрузка session:shutdown:Выключение ", "power tiles under the family menu: lock, sleep, restart, shut down; got " + acts);
            Check(power[2].Confirm == "Точно перезагрузить?" && power[3].Confirm == "Точно выключить?" && power[0].Confirm == null && power[1].Confirm == null && power.TrueForAll(delegate(BarRow r) { return !string.IsNullOrEmpty(r.Glyph); }),
                "restart and shut down need a second press, as in the dock's apps menu; lock and sleep do not; every tile has an icon");

            // Правый щелчок по значку: раздел из хаба сверху, окна, потом пункты дока
            var info = new BarItemInfo { Name = "Discord", CanPin = true, Pinned = true, Running = true, Active = 1 };
            info.Titles.Add("Друзья"); info.Titles.Add("");
            List<BarRow> rows = TopBarRules.ItemRows(info, maska);
            acts = "";
            foreach (BarRow r in rows) acts += (r.Line ? "-" : r.Caption ? "[" + r.Label + "]" : r.Act) + " ";
            Check(acts == "[maska.txt] menu:maska:theme menu:maska:plugins - menu:maska:off menu:maska:x - [Окна] win:0 win:1 - new reveal unpin closeall ",
                "the icon menu merges the app's hub items (<app>.menu) on top, then its windows, then the dock's own items; got " + acts);
            Check(rows[1].Check && rows[4].Confirm != null && !rows[5].Enabled && rows[9].Check && !rows[8].Check && rows[9].Label == "Discord" && rows[11].Label == "Новое окно" && rows[13].Label == "Открепить от панели",
                "hub check marks, danger and disabled items survive the merge; the window ahead is checked; an untitled window shows the app name");
            var one = new BarItemInfo { Name = "Заметки", CanPin = true, Store = true };
            List<BarRow> plain = TopBarRules.ItemRows(one, null);
            acts = "";
            foreach (BarRow r in plain) acts += r.Act + " ";
            Check(acts == "new pin " && plain[0].Label == "Открыть" && plain[1].Label == "Закрепить на панели", "not running, a Store app, no hub section: «Открыть» and «Закрепить на панели» only; got " + acts);
            one.Titles.Add("Список");
            one.Running = true;
            List<BarRow> single = TopBarRules.ItemRows(one, TopBarRules.For(secs, "notepad"));
            Check(single[single.Count - 1].Act == "close" && single[0].Label == "Новое окно" && !single.Exists(delegate(BarRow r) { return r.Caption; }), "one window — «Закрыть окно», no window list and no foreign section");
            var cantPin = TopBarRules.ItemRows(new BarItemInfo { Name = "x" }, null);
            Check(cantPin.Count == 1 && cantPin[0].Act == "pin" && !cantPin[0].Enabled, "an app that cannot be pinned — only a disabled «Закрепить на панели»");

            // Полоска под значком, как у Windows 11
            Check(TopBarRules.Pill(false, false) == 0 && TopBarRules.Pill(false, true) == 0 && TopBarRules.Pill(true, false) == 6 && TopBarRules.Pill(true, true) == 16, "indicator: none when not running, 6 points when running, 16 when its window is ahead");
            System.Windows.Media.Color accent = BarAccent.Brush.Color;
            BarAccent.Brush.Color = BarAccent.Fallback;
            var it = new BarItem { Key = "k", Name = "Notes", Pinned = true };
            var cell = new AppCell(it, new System.Windows.Controls.Border());
            Check(cell.PillWidth == 0 && !cell.Pulsing && (string)cell.Root.ToolTip == "Notes", "a pinned app that is not running: no indicator, its name as the tooltip");
            cell.Set(new BarItem { Key = "k", Name = "Notes", Running = true }, true);
            Check(cell.PillWidth == 6 && cell.PillColor == Ui.Alpha(System.Windows.Media.Colors.White, TopBarRules.PillGrey) && cell.Root.ToolTip == null, "running: a 6-point grey pill (white 55 %), no tooltip (the windows preview instead)");
            cell.Set(new BarItem { Key = "k", Name = "Notes", Running = true, Active = true }, true);
            Check(cell.PillWidth == 16 && cell.PillColor == BarAccent.Fallback, "its window ahead: a 16-point pill in the accent colour (#4CC2FF without one)");
            cell.Set(new BarItem { Key = "k", Name = "Notes", Running = true, Flashing = true }, true);
            Check(cell.Pulsing && cell.PillWidth == 6, "asking for attention: the cell's orange tint is on");
            cell.Set(new BarItem { Key = "k", Name = "Notes", Running = true, Active = true }, true);
            Check(!cell.Pulsing, "…and it stops once the window is brought forward");
            BarAccent.Brush.Color = accent;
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
            Check(TopBarRules.HoverSwitch("family", "system") && TopBarRules.HoverSwitch("clock", "weather") && !TopBarRules.HoverSwitch("family", "family") && !TopBarRules.HoverSwitch("app", "family")
                && !TopBarRules.HoverSwitch("family", "bin") && !TopBarRules.HoverSwitch(null, "clock") && !TopBarRules.HoverSwitch("bar", "clock") && !TopBarRules.HoverSwitch("binmenu", "tray"),
                "with a bar menu open, hovering another bar button opens its menu instead (as in the Mac menu bar); app, bin and bar menus do not switch");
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
            var steady = new AppCell(new BarItem { Key = "s", Name = "S", Running = true }, new System.Windows.Controls.Border());
            steady.Set(new BarItem { Key = "s", Name = "S", Running = true, Unread = 3 }, true);
            Check(steady.PillWidth == 6 && steady.BadgeText == "3", "an unread count arriving keeps the indicator where it is");
            steady.Set(new BarItem { Key = "s", Name = "S", Running = true }, true);
            Check(steady.BadgeText == null && steady.Badge == null, "read — the count is gone");

            // Сколько значков до острова; остальные — за «…»
            Check(TopBarRules.Split(5, 500, 36, 36) == 5 && TopBarRules.Split(10, 360, 36, 36) == 10 && TopBarRules.Split(11, 360, 36, 36) == 9 && TopBarRules.Split(3, 20, 36, 36) == 0 && TopBarRules.Split(0, 100, 36, 36) == 0,
                "all icons that fit stand in the bar; one too many — the last ones go under «…», which takes a place itself");
            var bar = new TopBarView(1, null);
            bar.Root.Width = 1440;
            bar.Apply(new TopBarState { Island = 200, Now = new DateTime(2026, 11, 27, 12, 40, 0) });
            var thirty = new List<BarItem>();
            for (int i = 0; i < 30; i++) thirty.Add(new BarItem { Key = "a" + i, Name = "App " + i, Pinned = i < 4, Running = i >= 2 });
            bar.SetApps(thirty, false);
            int room = TopBarRules.Split(30, 620 - 4 - 38 - 12, 36, 36);
            Check(bar.Inline == room && bar.Inline == 14 && bar.Hidden.Count == 16 && bar.Hidden[0].Key == "a14" && bar.AppsMore.Visibility == Visibility.Visible,
                "on a 1440-point bar with a 200-point island, 14 icons fit on the left; the other 16 are under «…», in order; got " + bar.Inline + "+" + bar.Hidden.Count);
            // Стекло — одно во всю ширину, и за островом тоже; содержимое в вырез под остров не заходит
            bar.Root.Measure(new Size(1440, TopBarRules.HeightDip));
            bar.Root.Arrange(new Rect(0, 0, 1440, TopBarRules.HeightDip));
            bar.Root.UpdateLayout();
            double zFrom, zTo;
            bar.Zone(out zFrom, out zTo);
            double moreR = bar.AppsMore.TranslatePoint(new Point(bar.AppsMore.ActualWidth, 0), bar.Root).X, sysL = bar.Sys.TranslatePoint(new Point(0, 0), bar.Root).X;
            Check(Near(bar.FillWidth, 1440) && Near(zFrom, 620) && Near(zTo, 820) && Near(bar.LeftWidth + (zTo - zFrom) + bar.RightWidth, 1440),
                "one glass strip under the whole 1440-point bar, the island's 200 points included; the notch only reserves the middle; got glass " + bar.FillWidth + ", notch " + zFrom + "–" + zTo);
            Check(moreR <= zFrom + 0.01 && sysL >= zTo - 0.01, "apps and «…» end before the notch, tray and quick settings start after it; got " + moreR + " / " + sysL);
            bar.SetApps(thirty.GetRange(0, 8), false);
            Check(bar.Inline == 8 && bar.Hidden.Count == 0 && bar.AppsMore.Visibility == Visibility.Collapsed && bar.CellOf("a7") != null && bar.CellOf("a8") == null, "fewer apps — all of them in the bar and no «…»");

            // Автоскрытие: места у Windows не занимает; прячется, когда курсор ушёл, и выезжает от верхнего края
            Check(TopBarRules.Reserve(true, 32) == 0 && TopBarRules.Reserve(false, 48) == 48 && TopBarRules.Reserve(false, -1) == 0, "with auto-hide the bar reserves no space at the top (the work area stays full height)");
            Check(!TopBarRules.AutoHide(false, false, true, false, 5000) && !TopBarRules.AutoHide(false, false, false, false, 300) && TopBarRules.AutoHide(false, false, false, false, TopBarRules.HideAfterMs),
                "shown: stays while the cursor is over it or just left it; hides 0.7 s after it left");
            Check(TopBarRules.AutoHide(true, false, true, false, 0) && !TopBarRules.AutoHide(true, true, true, false, 0) && !TopBarRules.AutoHide(false, false, false, true, 99999) && !TopBarRules.AutoHide(true, false, false, true, 0),
                "hidden: comes back only when the cursor touches the top edge; an open menu, panel or a dragged icon keeps it out");
            var s0 = new Store(null);
            Check(!s0.TopBarAutoHide, "auto-hide of the top bar is off by default");
            s0.Apply("topBarAutoHide", true);
            Check(s0.TopBarAutoHide, "settings.set topBarAutoHide=true switches it on");
            Check(Presence.Away(false, "dock", true) && !Presence.Away(false, "dock", false) && Presence.Away(true, "both", false), "with the top bar on the dock is not shown at all (nothing at the bottom of the screen)");

            // Правая часть: значки шрифтом Windows, календарь
            Check(TopBarRules.NetGlyph(true, true) == TopBarRules.GlyphWifi && TopBarRules.NetGlyph(true, false) == TopBarRules.GlyphEthernet && TopBarRules.NetGlyph(false, true) == TopBarRules.GlyphOffline, "network glyph: Wi-Fi, cable or offline");
            Check(TopBarRules.VolumeGlyph(0.5, true) == "" && TopBarRules.VolumeGlyph(0, false) == "" && TopBarRules.VolumeGlyph(0.2, false) == "" && TopBarRules.VolumeGlyph(0.5, false) == "" && TopBarRules.VolumeGlyph(1, false) == "", "volume glyph by level, muted — the crossed speaker");
            Check(TopBarRules.BatteryGlyph(0, false) == "" && TopBarRules.BatteryGlyph(82, false) == "" && TopBarRules.BatteryGlyph(100, false) == "" && TopBarRules.BatteryGlyph(40, true) == "" && TopBarRules.BatteryGlyph(100, true) == "", "battery glyph in tens of percent, charging ones while plugged in");
            DateTime[] month = TopBarRules.Month(2026, 11);
            Check(month.Length == 42 && month[0] == new DateTime(2026, 10, 26) && month[6] == new DateTime(2026, 11, 1) && month[41] == new DateTime(2026, 12, 6) && TopBarRules.Month(2026, 6)[0] == new DateTime(2026, 6, 1),
                "the calendar month: six weeks from Monday (November 2026 starts on a Sunday)");
            Check(Near(TopBarRules.Pixel(1), 1) && Near(TopBarRules.Pixel(1.5) * 1.5, 2) && Near(TopBarRules.Pixel(2) * 2, 3), "icon pixels are whole screen pixels");
            Check(TopBarRules.NetTip(false, true) == "Нет подключения к сети" && TopBarRules.NetTip(true, true) == "Wi-Fi: подключено", "network tips");
            Check(!TopAppBar.Registered, "a self-test never registers the top bar with Windows");
            // Вырез по окну острова (без kapsula.island)
            var row = new int[704];
            for (int x = 144; x < 576; x++) row[x] = unchecked((int)0xFF1C1C1C);
            row[300] = unchecked((int)0xFFF0F0F0);
            int first, last;
            Check(TopBarRules.IslandRun(row, out first, out last) && first == 144 && last == 575, "the island is found in its window's row: the first and last pixel that is neither transparent nor black");
            Check(!TopBarRules.IslandRun(new int[704], out first, out last) && !TopBarRules.IslandRun(null, out first, out last), "an empty (all black) row or no row — no island: the whole window is used instead");
            double iw, ic;
            TopBarRules.IslandFrom(1504, 1936, new PxRect(0, 0, 3440, 26), 1, out iw, out ic);
            Check(Near(iw, 432 + 16) && Near(ic, 0), "the notch from the island window: its width plus 8 points on each side, centred on it");
            TopBarRules.IslandFrom(1500, 1800, new PxRect(0, 0, 2000, 39), 1.5, out iw, out ic);
            Check(Near(iw, 200 + 16) && Near(ic, (1650 - 1000) / 1.5), "the notch in WPF points on a scaled display, shifted where the island is");
            double pl, pr;
            TopBarRules.Panes(1000, 200, 0, out pl, out pr);
            Check(Near(pl, 400) && Near(pr, 400), "room for the content on both sides of a centred notch");
            TopBarRules.Panes(1000, 200, 450, out pl, out pr);
            Check(Near(pl, 800) && Near(pr, 0), "a notch never leaves the bar");
            TopBarRules.Panes(0, 200, 0, out pl, out pr);
            Check(pl == 0 && pr == 0, "no bar yet — no room");
            int gx, gw;
            TopBarRules.GlassSpan(0, 2560, true, true, 12, out gx, out gw);
            Check(gx == -12 && gw == 2560 + 24, "one glass under the whole bar, past the screen edges where no other monitor is");
            TopBarRules.GlassSpan(1920, 4480, false, false, 12, out gx, out gw);
            Check(gx == 1920 && gw == 2560, "a monitor on both sides — the glass is exactly the bar's width, the notch included");
            BarExtraChecks();
            TrayChecks();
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
            var v = new TopBarView(1, null);
            v.Root.Width = 1440;
            v.Apply(new TopBarState { Island = 200, Now = new DateTime(2026, 11, 27, 12, 40, 0) });
            v.SetExtras(new BarExtras());
            Check(v.Weather.Visibility == Visibility.Collapsed && v.Bin.Visibility == Visibility.Collapsed, "kapsula.txt offline or no weather — no weather button; metla.txt nowhere — no bin");
            v.SetExtras(new BarExtras { Weather = w });
            v.Layout();
            Check(v.Weather.Visibility == Visibility.Visible && v.WeatherText == "+3° Облачно" && (string)v.Weather.ToolTip == "облачно · Москва", "with weather: glyph, «+3°» and the word when there is room; got " + v.WeatherText);
            v.Root.Width = 470;
            v.Layout();
            Check(!v.WeatherWordShown && v.WeatherText == "+3°", "a narrow bar — just the temperature; got " + v.WeatherText);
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

            // Счётчики непрочитанного на значках
            Check(TopBarRules.BadgeText(0) == null && TopBarRules.BadgeText(-5) == null && TopBarRules.BadgeText(1) == "1" && TopBarRules.BadgeText(99) == "99" && TopBarRules.BadgeText(100) == "99+" && TopBarRules.BadgeText(-1) == "",
                "badge: the number up to 99, then «99+»; unknown count — a dot; none — no badge");
            UnreadInfo u = UnreadInfo.From(Parse("{\"total\":253,\"apps\":{\"Discord\":3,\"steam\":250}}"));
            Check(TopBarRules.Unread(u, Logic.ExeOf(new DockItem { Path = @"C:\Apps\Discord.exe" }), true) == 3 && TopBarRules.Unread(u, "steamwebhelper.exe", true) == 250 && TopBarRules.Unread(u, "notepad.exe", true) == 0
                && TopBarRules.Unread(u, "discord.exe", false) == 0 && TopBarRules.Unread(null, "discord.exe", true) == 0, "kapsula.unread maps to the app by its file, as the dock did (steamwebhelper is Steam); the badges switch turns them off");
            var bc = new AppCell(new BarItem { Key = "s", Name = "Steam", Running = true, Unread = 250 }, new System.Windows.Controls.Border());
            Check(bc.BadgeText == "99+" && bc.Badge != null && bc.Badge.HorizontalAlignment == HorizontalAlignment.Right && bc.Badge.VerticalAlignment == VerticalAlignment.Bottom, "an icon with 250 unread shows «99+» in the bottom-right corner, as on Windows 11");
            bc.Set(new BarItem { Key = "s", Name = "Steam", Running = true, Unread = 7 }, true);
            Check(bc.BadgeText == "7", "the number changes in place");
            bc.Set(new BarItem { Key = "s", Name = "Steam", Running = true, Unread = -1 }, true);
            Check(bc.BadgeText == "" && bc.Badge != null && Near(bc.Badge.Width, 8), "unknown count — an 8-point dot");
            bc.Set(new BarItem { Key = "s", Name = "Steam", Running = true }, true);
            Check(bc.BadgeText == null && bc.Badge == null, "read everything — the badge goes");
            Check(new BarItem { Key = "a", Unread = 2 }.Sig != new BarItem { Key = "a", Unread = 3 }.Sig, "a new count redraws the icon (it is part of the signature)");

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
            Check(BarTheme.Of("pill", false) == Ui.Alpha(System.Windows.Media.Colors.White, TopBarRules.PillGrey) && BarTheme.Of("pill", true).R == 0 && BarTheme.Of("tint", true).R == 0xF3 && BarTheme.Of("tint", false).R == 0x20
                && BarTheme.Of("glass", true).R == 0xF3 && BarTheme.Of("glass", false).R == 0x20, "running pill grey on either; the bar tint and the glass backdrop switch with the theme");
            System.Windows.Media.SolidColorBrush hv = BarTheme.Hover();
            bool lightWas = BarTheme.Light;
            BarTheme.Set(true);
            Check(BarTheme.Light && BarTheme.Label.Color == Tokens.Light.Label && BarTheme.Menu.Color == menuL && BarTheme.Tint.Color == BarTheme.Of("tint", true) && hv.Color == System.Windows.Media.Colors.Black && hv.Opacity == 0,
                "switching to light repaints the bar's own brushes in place; hover fills turn black and stay hidden");
            Check(!Ui.Light, "the self-test bar is not attached: the shared kit brushes (the dock's) stay dark");
            var lc = new AppCell(new BarItem { Key = "l", Name = "x", Running = true }, new System.Windows.Controls.Border());
            Check(lc.PillColor == BarTheme.Of("pill", true), "light: the running pill is dark grey");
            BarTheme.Set(false);
            Check(!BarTheme.Light && BarTheme.Label.Color == System.Windows.Media.Colors.White && hv.Color == System.Windows.Media.Colors.White && !BarTheme.Set(false), "…and back to dark; the same theme twice changes nothing");
            BarTheme.Set(lightWas);
            BarAccent.Brush.Color = acc;
            var pal = new byte[32];
            pal[4] = 0x4C; pal[5] = 0xC2; pal[6] = 0xFF; pal[16] = 0x00; pal[17] = 0x5A; pal[18] = 0x9E;
            Check(BarAccent.Pick(pal, null, true) == System.Windows.Media.Color.FromRgb(0x00, 0x5A, 0x9E) && BarAccent.Pick(pal, null, false) == System.Windows.Media.Color.FromRgb(0x4C, 0xC2, 0xFF) && BarAccent.Pick(null, null, true) == BarAccent.LightFallback,
                "accent in light: the palette's dark-1 shade (as the light Windows 11 taskbar), #005FB8 without one");

            // Файлы над значком: задержка 500 мс
            var dw = new DragDwell();
            dw.Move("a", 0);
            Check(TopBarRules.DragHoverMs == 500 && dw.Due(499) == null && dw.Due(500) == "a" && dw.Due(2000) == null, "files held over an icon: after 500 ms it fires, once");
            dw.Move("b", 2000); dw.Move("b", 2300);
            Check(dw.Due(2400) == null && dw.Due(2500) == "b", "moving to another icon starts the count again; staying on it does not");
            dw.Move("a", 3000); dw.Move("c", 3400);
            Check(dw.Due(3600) == null && dw.Due(3900) == "c", "passing over an icon on the way does nothing");
            dw.Move(null, 4000);
            Check(dw.Due(99999) == null && dw.Key == null, "off the bar — nothing");
            Check(TopBarRules.DragAction(false, 0) == "none" && TopBarRules.DragAction(true, 1) == "activate" && TopBarRules.DragAction(true, 3) == "preview" && TopBarRules.DragAction(true, 0) == "none",
                "one window comes forward, several open the preview (a card held 500 ms comes forward), not running — nothing");
        }

        // SHELLTRAYDATA, как её присылает shell32: подпись, NIM_*, NOTIFYICONDATA32
        static byte[] TrayData(int nim, int size, uint hwnd, uint id, uint flags, uint callback, string tip, uint state, uint mask, uint version, Guid guid)
        {
            var d = new byte[8 + 956];
            BitConverter.GetBytes(TrayRules.Magic).CopyTo(d, 0);
            BitConverter.GetBytes(nim).CopyTo(d, 4);
            BitConverter.GetBytes(size).CopyTo(d, 8);
            BitConverter.GetBytes(hwnd).CopyTo(d, 12);
            BitConverter.GetBytes(id).CopyTo(d, 16);
            BitConverter.GetBytes(flags).CopyTo(d, 20);
            BitConverter.GetBytes(callback).CopyTo(d, 24);
            System.Text.Encoding.Unicode.GetBytes(tip ?? "").CopyTo(d, 8 + 24);
            BitConverter.GetBytes(state).CopyTo(d, 8 + 280);
            BitConverter.GetBytes(mask).CopyTo(d, 8 + 284);
            BitConverter.GetBytes(version).CopyTo(d, 8 + 800);
            guid.ToByteArray().CopyTo(d, 8 + 936);
            return d;
        }

        static void TrayChecks()
        {
            uint msgTip = TrayRules.NIF_MESSAGE | TrayRules.NIF_TIP | TrayRules.NIF_ICON;
            TrayMsg add = TrayRules.Parse(TrayData(TrayRules.NIM_ADD, 956, 0x1234, 7, msgTip, 0x8001, "Telegram", 0, 0, 0, Guid.Empty));
            Check(add != null && add.Message == TrayRules.NIM_ADD && add.Hwnd == 0x1234 && add.Id == 7 && add.Callback == 0x8001 && add.Tip == "Telegram" && (add.Flags & TrayRules.NIF_GUID) == 0,
                "NOTIFYICONDATA from WM_COPYDATA is read: window, id, callback message and tip");
            Check(TrayRules.Parse(new byte[20]) == null && TrayRules.Parse(null) == null && TrayRules.Parse(TrayData(9, 956, 1, 1, 0, 0, "", 0, 0, 0, Guid.Empty)) == null, "not a tray message (wrong signature, too short, unknown NIM) — refused");
            TrayMsg neg = TrayRules.Parse(TrayData(TrayRules.NIM_ADD, 956, 0xFFFF0010, 1, 0, 0, "", 0, 0, 0, Guid.Empty));
            Check(neg.Hwnd == unchecked((int)0xFFFF0010), "a 32-bit window field is sign-extended, as 64-bit Windows does with window handles");
            TrayMsg old = TrayRules.Parse(TrayData(TrayRules.NIM_ADD, 152, 5, 1, TrayRules.NIF_TIP, 0, new string('x', 100), 1, 1, 4, Guid.Empty));
            Check(old.Tip.Length == 64 && old.State == 0 && old.Version == 0, "the oldest NOTIFYICONDATA (152 bytes): a 64-letter tip and no state or version");
            var g = Guid.NewGuid();
            TrayMsg withGuid = TrayRules.Parse(TrayData(TrayRules.NIM_ADD, 956, 9, 3, TrayRules.NIF_GUID | TrayRules.NIF_STATE, 0, "", TrayRules.NIS_HIDDEN, TrayRules.NIS_HIDDEN, 0, g));
            Check(withGuid.Guid == g && (withGuid.Flags & TrayRules.NIF_GUID) != 0 && withGuid.State == TrayRules.NIS_HIDDEN, "a GUID icon and its hidden state are read");

            var icons = new List<TrayIcon>();
            bool changed;
            Check(TrayRules.Apply(icons, add, null, 1, out changed) && changed && icons.Count == 1 && icons[0].Tip == "Telegram", "NIM_ADD adds an icon");
            TrayMsg modUnknown = TrayRules.Parse(TrayData(TrayRules.NIM_MODIFY, 956, 0x1234, 8, TrayRules.NIF_TIP, 0, "x", 0, 0, 0, Guid.Empty));
            Check(!TrayRules.Apply(icons, modUnknown, null, 2, out changed) && !changed && icons.Count == 1, "NIM_MODIFY of an unknown icon fails (programs then add it again)");
            TrayMsg mod = TrayRules.Parse(TrayData(TrayRules.NIM_MODIFY, 956, 0x1234, 7, TrayRules.NIF_TIP, 0, "Telegram (3)", 0, 0, 0, Guid.Empty));
            Check(TrayRules.Apply(icons, mod, null, 3, out changed) && icons[0].Tip == "Telegram (3)" && icons[0].Callback == 0x8001, "NIM_MODIFY changes only what its flags name");
            TrayMsg ver = TrayRules.Parse(TrayData(TrayRules.NIM_SETVERSION, 956, 0x1234, 7, 0, 0, "", 0, 0, 4, Guid.Empty));
            Check(TrayRules.Apply(icons, ver, null, 4, out changed) && icons[0].Version == 4, "NIM_SETVERSION remembers the version (4 — coordinates in wParam)");
            Check(TrayRules.Apply(icons, withGuid, null, 5, out changed) && icons.Count == 2 && icons[1].HasGuid && icons[1].Hidden, "a GUID icon is its own icon; NIS_HIDDEN hides it");
            Check(TrayRules.Visible(icons).Count == 1 && TrayRules.Visible(icons)[0].Id == 7, "hidden icons are not shown");
            TrayMsg addAgain = TrayRules.Parse(TrayData(TrayRules.NIM_ADD, 956, 0x1234, 7, TrayRules.NIF_TIP, 0, "again", 0, 0, 0, Guid.Empty));
            Check(TrayRules.Apply(icons, addAgain, null, 6, out changed) && icons.Count == 2 && icons[0].Tip == "again", "NIM_ADD of a known icon updates it instead of doubling it");
            TrayMsg del = TrayRules.Parse(TrayData(TrayRules.NIM_DELETE, 956, 0x1234, 7, 0, 0, "", 0, 0, 0, Guid.Empty));
            Check(TrayRules.Apply(icons, del, null, 7, out changed) && changed && icons.Count == 1 && !TrayRules.Apply(icons, del, null, 8, out changed), "NIM_DELETE removes it; twice — fails");

            var many = new List<TrayIcon>();
            for (int i = 0; i < 5; i++) many.Add(new TrayIcon { Hwnd = i + 1, Id = 1, Order = i });
            Check(TrayRules.Visible(many)[0].Order == 4, "the newest icon stands on the left, as in Windows");
            Check(TrayRules.Inline(5, 12) == 5 && TrayRules.Inline(12, 12) == 12 && TrayRules.Inline(13, 12) == 11 && TrayRules.Inline(0, 12) == 0, "up to 12 icons in the bar; more — 11 and the «more» arrow");

            IntPtr w, l;
            TrayRules.Mouse(4, 7, TrayRules.WM_RBUTTONUP, 3000, 12, out w, out l);
            Check(w.ToInt64() == ((12 << 16) | 3000) && l.ToInt64() == ((7 << 16) | TrayRules.WM_RBUTTONUP), "version 4: cursor in wParam, message and id in lParam");
            TrayRules.Mouse(0, 7, TrayRules.WM_LBUTTONUP, 3000, 12, out w, out l);
            Check(w.ToInt64() == 7 && l.ToInt64() == TrayRules.WM_LBUTTONUP, "older versions: id in wParam, message in lParam");
            int[] r4 = TrayRules.Press(MouseButtonKind.Right, true, false, 4), r0 = TrayRules.Press(MouseButtonKind.Right, true, false, 0);
            Check(r4.Length == 2 && r4[1] == TrayRules.WM_CONTEXTMENU && r0.Length == 1 && r0[0] == TrayRules.WM_RBUTTONUP, "right button up: version 3+ also gets WM_CONTEXTMENU");
            int[] l4 = TrayRules.Press(MouseButtonKind.Left, true, false, 4), ld = TrayRules.Press(MouseButtonKind.Left, false, true, 4), lu = TrayRules.Press(MouseButtonKind.Left, true, true, 4);
            Check(l4.Length == 2 && l4[1] == TrayRules.NIN_SELECT && ld[0] == TrayRules.WM_LBUTTONDBLCLK && lu.Length == 1, "left click: NIN_SELECT after the button goes up; a double click sends WM_LBUTTONDBLCLK");

            var q = new byte[36];
            BitConverter.GetBytes(TrayRules.Magic).CopyTo(q, 0); BitConverter.GetBytes(1).CopyTo(q, 4); BitConverter.GetBytes(36).CopyTo(q, 8);
            BitConverter.GetBytes(0x4321).CopyTo(q, 12); BitConverter.GetBytes(9u).CopyTo(q, 16);
            int what; long qh; uint qid; Guid qg;
            Check(TrayRules.RectQuery(q, out what, out qh, out qid, out qg) && what == 1 && qh == 0x4321 && qid == 9, "Shell_NotifyIconGetRect from a 32-bit layout");
            var q64 = new byte[48];
            BitConverter.GetBytes(TrayRules.Magic).CopyTo(q64, 0); BitConverter.GetBytes(2).CopyTo(q64, 4); BitConverter.GetBytes(48).CopyTo(q64, 8);
            BitConverter.GetBytes(0x7777L).CopyTo(q64, 16); BitConverter.GetBytes(3u).CopyTo(q64, 24);
            Check(TrayRules.RectQuery(q64, out what, out qh, out qid, out qg) && what == 2 && qh == 0x7777 && qid == 3, "Shell_NotifyIconGetRect from a 64-bit layout");
            Check(TrayRules.Corner(3000, 12) == ((12 << 16) | 3000), "the icon corner goes back as two 16-bit numbers");
            Check(!TrayHost.Running, "a self-test never creates the tray window");
        }

        // Значение переключателя из первой группы описания
        static bool FirstItem(Store s, string key)
        {
            foreach (Dictionary<string, object> it in (object[])((Dictionary<string, object>)((object[])s.Describe()["groups"])[0])["items"])
                if ((string)it["key"] == key) return it["value"] is bool && (bool)it["value"];
            return false;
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

            // ── Семья: пункты в трее core.txt, горячие клавиши, «Не беспокоить» ──
            int toggled = 0, opened = 0, restarted = 0, restored = 0;
            List<TrayItem> tray = FamilyRules.Tray(false, true, delegate { toggled++; }, delegate { opened++; }, delegate { restarted++; }, delegate { restored++; });
            string trayJson = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(tray.ConvertAll<object>(delegate(TrayItem t) { return t.ToData(); }));
            Check(trayJson == "[{\"key\":\"autoHide\",\"label\":\"Автоскрытие\",\"check\":false},{\"key\":\"settings\",\"label\":\"Настройки\"},{\"key\":\"restartExplorer\",\"label\":\"Перезапустить Проводник\"},{\"key\":\"restoreWindows\",\"label\":\"Вернуть панель задач Windows\"}]", "dock.tray: «Автоскрытие» with a check mark, «Настройки», «Перезапустить Проводник» and «Вернуть панель задач Windows», got " + trayJson);
            Check(tray.Count <= Family.MaxTray && !tray.Exists(delegate(TrayItem t) { return t.Key == "show"; }), "no more than four items and no «Открыть»: the dock has no window of its own");
            bool shared = false;
            foreach (TrayItem t in tray)
            {
                if (t.Key == FamilyRules.TrayRestore) continue;   // «Вернуть панель задач Windows» — про саму панель, не про автозапуск
                string l = t.Label.ToLowerInvariant();
                if (l.Contains("windows") || l.Contains("обновл") || l.Contains("беспокоить") || l.Contains("core.txt") || l.Contains("выход") || l.Contains("dock")) shared = true;
            }
            Check(!shared, "autostart, updates, do-not-disturb, «Открыть core.txt», exit and the app name are left to core.txt's own menu");
            tray[0].Run();
            tray[1].Run();
            tray[2].Run();
            tray[3].Run();
            Check(toggled == 1 && opened == 1 && restarted == 1 && restored == 1, "tray.run autoHide toggles auto-hide, tray.run settings opens core.txt, tray.run restartExplorer restarts Explorer, tray.run restoreWindows gives the Windows taskbar back");
            Check(FamilyRules.Tray(true, true, null, null, null, null)[0].Check == true && FamilyRules.Tray(false, true, null, null, null, null)[0].Check == false && FamilyRules.Tray(true, true, null, null, null, null)[1].Check == null, "the check mark follows the auto-hide setting; «Настройки» is a plain action");
            List<TrayItem> compact = FamilyRules.Tray(true, false, null, null, null, null);
            string compactJson = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(compact.ConvertAll<object>(delegate(TrayItem t) { return t.ToData(); }));
            Check(!compact[0].Enabled && compact[1].Enabled && tray[0].Enabled && compactJson == "[{\"key\":\"autoHide\",\"label\":\"Автоскрытие\",\"check\":true,\"enabled\":false},{\"key\":\"settings\",\"label\":\"Настройки\"},{\"key\":\"restartExplorer\",\"label\":\"Перезапустить Проводник\"},{\"key\":\"restoreWindows\",\"label\":\"Вернуть панель задач Windows\"}]",
                "with the compact Windows bar the dock is not on screen: «Автоскрытие» is shown but greyed out, «Настройки» still work, got " + compactJson);
            Check(FamilyRules.CorePage == "app:dock", "«Настройки» open the dock's own page in core.txt");
            List<KeyInfo> keys = FamilyRules.Keys(true, true);
            Check(keys.Count == 2 && keys[0].Id == "winKey" && keys[0].Label == "Меню приложений" && keys[0].Keys == "Win" && KeyNames.Normal("win") == keys[0].Keys && keys[0].On, "dock.keys: the Windows key opens «Меню приложений»");
            Check(keys[1].Id == "winDigits" && keys[1].Label == "Закреплённое приложение по номеру" && keys[1].Keys == "Win+1…9" && keys[1].On, "dock.keys: Win+1…9 open the pinned apps by number");
            Check(FamilyRules.Keys(true, false)[1].On && !FamilyRules.Keys(false, true)[1].On, "Win+1…9 work whenever dock.txt replaces the taskbar, even with the Windows key setting off");
            Check(!FamilyRules.Keys(false, true)[0].On && !FamilyRules.Keys(true, false)[0].On && !FamilyRules.Keys(false, false)[0].On, "the Windows key is listed as off unless dock.txt replaces the taskbar and the setting is on");
            string keysJson = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(keys[0].ToData());
            Check(keysJson == "{\"id\":\"winKey\",\"label\":\"Меню приложений\",\"keys\":\"Win\",\"on\":true}", "a key serialises as the protocol shows it, got " + keysJson);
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
            // ── Своё место (AppBar) ──
            Check(AppBarRules.Wanted(true, true, false, true), "a visible dock that replaces the taskbar takes its place at the bottom");
            Check(!AppBarRules.Wanted(true, true, true, true), "with auto-hide it takes no place at all");
            Check(!AppBarRules.Wanted(true, false, false, true), "next to the Windows taskbar (or with the compact one) it takes none either");
            Check(!AppBarRules.Wanted(false, true, false, true), "a snapshot, --demo or --headless never registers anything");
            Check(!AppBarRules.Wanted(true, true, false, false), "not before the Windows taskbar is hidden (Take first, then the band): otherwise it lands above the place the taskbar still holds");
            // ── Пустая полоса внизу при верхней полосе (StripRules) ──
            // Числа с живой машины: 3440×1440, 100 %, верхняя полоса 32 точки, спрятанная панель задач (компактная,
            // окно 0,1368–3440,1440, автоскрытия нет) держит внизу 24 точки: рабочая область 0,32–3440,1416
            {
                PxRect sMon = new PxRect(0, 0, 3440, 1440), sBar = new PxRect(0, 1368, 3440, 1440), sNow = new PxRect(0, 32, 3440, 1416);
                Check(StripRules.Wanted(true, true, true), "with the top bar replacing the taskbar the empty strip at the bottom is taken back");
                Check(!StripRules.Wanted(false, true, true) && !StripRules.Wanted(true, false, true) && !StripRules.Wanted(true, true, false),
                    "not without the top bar, not when the taskbar is not swapped out entirely (no tray of our own), not while it is still shown");
                PxRect sGot = StripRules.Claim(sMon, sNow, sBar);
                Check(sGot.Same(new PxRect(0, 32, 3440, 1440)), "the 24 px the hidden taskbar holds go back to windows; only the 32 px top bar stays reserved, got " + sGot);
                Check(StripRules.Claim(sMon, new PxRect(0, 32, 3440, 1368), sBar).Same(new PxRect(0, 32, 3440, 1440)), "the full 72 px a hidden taskbar without auto-hide holds are taken back too");
                Check(StripRules.Claim(sMon, new PxRect(0, 32, 3440, 1300), sBar).Same(new PxRect(0, 32, 3440, 1300)), "a strip taller than the taskbar's place is someone else's bar: left alone");
                Check(StripRules.Claim(sMon, new PxRect(0, 32, 3440, 1440), sBar).Same(new PxRect(0, 32, 3440, 1440)), "nothing held at the bottom: nothing to change");
                Check(StripRules.Claim(sMon, sNow, new PxRect(0, 0, 3440, 72)).Same(sNow) && StripRules.Claim(sMon, sNow, new PxRect()).Same(sNow) && StripRules.Claim(sMon, sNow, new PxRect(-1920, 1008, 0, 1080)).Same(sNow),
                    "a taskbar at the top, not found or on another monitor explains nothing at our bottom: left alone");
                Check(StripRules.Claim(sMon, new PxRect(100, 32, 3340, 1416), sBar).Same(new PxRect(100, 32, 3340, 1440)), "bars on the side edges keep their place: only the bottom moves");
                Check(StripRules.Claim(new PxRect(0, 0, 2880, 1620), new PxRect(0, 48, 2880, 1584), new PxRect(0, 1512, 2880, 1620)).Same(new PxRect(0, 48, 2880, 1620)), "at 150 %: 36 px held under a 108 px taskbar window go back as well");
                Check(StripRules.MayClaim(0) && StripRules.MayClaim(StripRules.MaxClaims - 1) && !StripRules.MayClaim(StripRules.MaxClaims) && StripRules.MaxClaims >= 3 && StripRules.ClaimWindowMs >= 30000,
                    "if Explorer keeps putting the strip back, the dock stops after " + StripRules.MaxClaims + " tries a minute instead of fighting it");
                PxRect sOurs = new PxRect(0, 32, 3440, 1440);
                PxRect? sBack = StripRules.Restore(true, sOurs, sOurs, sNow);
                Check(sBack.HasValue && sBack.Value.Same(sNow), "turning the top bar off (or quitting) puts back the work area Explorer had set");
                Check(!StripRules.Restore(true, new PxRect(0, 0, 3440, 1368), sOurs, sNow).HasValue && !StripRules.Restore(false, sOurs, sOurs, sNow).HasValue && !StripRules.Restore(true, sOurs, sOurs, new PxRect()).HasValue,
                    "Explorer already set its own (or nothing was changed, or nothing to go back to): nothing is touched");
                // Развёрнутые окна вживую: -8,24–3448,1424 при рабочей области 0,32–1416 (рамка 8 точек)
                PxRect? sFit = StripRules.Refit(new PxRect(-8, 24, 3448, 1424), sNow, sOurs);
                Check(sFit.HasValue && sFit.Value.Same(new PxRect(-8, 24, 3448, 1448)), "a maximized window grows down with the work area: -8,24–3448,1424 → …1448, got " + (sFit.HasValue ? sFit.Value.ToString() : "nothing"));
                PxRect? sShrink = StripRules.Refit(new PxRect(-8, 24, 3448, 1448), sOurs, sNow);
                Check(sShrink.HasValue && sShrink.Value.Same(new PxRect(-8, 24, 3448, 1424)), "and shrinks back when the work area is returned");
                Check(!StripRules.Refit(new PxRect(100, 100, 900, 700), sNow, sOurs).HasValue && !StripRules.Refit(new PxRect(-1928, -8, 8, 1048), sNow, sOurs).HasValue
                    && !StripRules.Refit(new PxRect(-8, 24, 3448, 1448), sNow, sOurs).HasValue && !StripRules.Refit(new PxRect(-8, 24, 3448, 1424), sNow, sNow).HasValue,
                    "a normal window, one on another monitor, one already fitted, or no change of the bottom: left alone");
            }
            Check(AppBarRules.RecheckMs >= 200 && AppBarRules.RecheckMs <= 500 && AppBarRules.RecheckTries * AppBarRules.RecheckMs >= 2000 && AppBarRules.RecheckTries * AppBarRules.RecheckMs <= 4000, "the taskbar's auto-hide is asked again and rechecked every " + AppBarRules.RecheckMs + " ms for 2–4 s");
            // Числа с живой машины: экран 3440×1440, 100 %, панель задач 0,1368–3440,1440 спрятана, а автоскрытие Windows не включила
            PxRect wide = new PxRect(0, 0, 3440, 1440), held = new PxRect(0, 1368, 3440, 1440);
            int reserved = AppBarRules.Reserved(wide, held, false), missing = AppBarRules.Missing(77, reserved);
            PxRect small = AppBarRules.Settle(AppBarRules.Ask(wide, missing, reserved), wide, missing);
            int bottom = AppBarRules.BottomPx(wide, small.B, reserved);
            Check(reserved == 72 && missing == 5, "the hidden taskbar without auto-hide still holds 72 px: the dock takes only the missing 5 px, got " + reserved + " and " + missing);
            Check(small.Same(new PxRect(0, 1363, 3440, 1368)), "the 5 px band sits right above the taskbar's place, so the work area ends at 1440 − 77 = 1363, got " + small);
            Check(bottom == 1440 && bottom - 77 == small.T, "the dock stands at the very bottom, 1363–1440, over the taskbar's place, not above an empty strip; got bottom " + bottom);
            Check(AppBarRules.BottomPx(wide, 1368, 72) == 1440 && AppBarRules.BottomPx(wide, 1367, 72) == 1440, "with no band of its own (auto-hide, or the taskbar holds enough) the dock still goes down over the taskbar's place");
            int on = AppBarRules.Reserved(wide, held, true);
            PxRect fullBand = AppBarRules.Settle(AppBarRules.Ask(wide, AppBarRules.Missing(77, on), on), wide, AppBarRules.Missing(77, on));
            Check(on == 0 && fullBand.Same(new PxRect(0, 1363, 3440, 1440)) && AppBarRules.BottomPx(wide, fullBand.B, on) == 1440, "once auto-hide is on: the full 77 px at the very bottom, got " + fullBand);
            Check(AppBarRules.Missing(77, 100) == 0 && AppBarRules.Missing(77, -5) == 77, "a taskbar that holds more than the dock: no band at all; nonsense counts as nothing");
            Check(AppBarRules.Reserved(wide, new PxRect(0, 0, 3440, 72), false) == 0 && AppBarRules.Reserved(wide, new PxRect(0, 0, 72, 1440), false) == 0 && AppBarRules.Reserved(wide, new PxRect(-1920, 1008, 0, 1080), false) == 0 && AppBarRules.Reserved(wide, new PxRect(), false) == 0,
                "a taskbar at the top, at a side, on another monitor or not found holds nothing at our bottom");
            PxRect hi = new PxRect(0, 0, 2880, 1620);   // 150 %: панель 72 × 1,5 = 108, док 77 × 1,5 → 116
            int r150 = AppBarRules.Reserved(hi, new PxRect(0, 1512, 2880, 1620), false), m150 = AppBarRules.Missing(AppBarRules.Height(77, 1.5), r150);
            PxRect b150 = AppBarRules.Settle(AppBarRules.Ask(hi, m150, r150), hi, m150);
            Check(r150 == 108 && m150 == 8 && b150.Same(new PxRect(0, 1504, 2880, 1512)) && AppBarRules.BottomPx(hi, b150.B, r150) == 1620, "at 150 %: 108 held, 8 px band at 1504–1512, the dock at 1504–1620; got " + b150);
            // Числа с живой машины 0.7.1: компактная панель Windows (TabletPostureTaskbar = 1) свёрнута и держит 24 точки
            // (рабочая область 0,0–3440,1416), хотя её окно — 0,1368–3440,1440, автоскрытия нет. Док по окну панели считал
            // 72, просил полосу 1363–1368 посреди рабочей области (Windows её не учитывает) и вставал над полосой в 24 точки.
            PxRect work24 = new PxRect(0, 0, 3440, 1416);
            int old72 = AppBarRules.Reserved(wide, held, false);
            int bad = AppBarRules.BottomPx(wide, work24.B, old72);
            Check(old72 == 72 && bad == 1416, "the old count: 72 from the taskbar's window, so the dock stood at 1416 above an empty 24 px strip; got " + old72 + ", " + bad);
            int h24 = AppBarRules.Held(wide, work24, false, new PxRect()), r24 = AppBarRules.Reserved(wide, held, false, h24), m24 = AppBarRules.Missing(77, r24);
            PxRect b24 = AppBarRules.Settle(AppBarRules.Ask(wide, m24, r24), wide, m24);
            int bottom24 = AppBarRules.BottomPx(wide, b24.B, r24);
            Check(h24 == 24 && r24 == 24 && m24 == 53, "the compact taskbar holds 24 px by the work area: the dock takes the missing 53, got " + h24 + ", " + r24 + ", " + m24);
            Check(b24.Same(new PxRect(0, 1363, 3440, 1416)) && bottom24 == 1440 && bottom24 - 77 == b24.T, "the 53 px band is 1363–1416, the dock stands at 1363–1440 at the very bottom, the work area ends at its top; got " + b24 + ", bottom " + bottom24);
            Check(AppBarRules.BottomPx(wide, work24.B, r24) == 1440, "before the band is taken (or with auto-hide) the dock already goes down to 1440 over the compact taskbar");
            PxRect work1363 = new PxRect(0, 0, 3440, 1363);
            Check(AppBarRules.Held(wide, work1363, true, b24) == 24 && AppBarRules.Reserved(wide, held, false, AppBarRules.Held(wide, work1363, true, b24)) == 24, "with the band taken (work area 1363) it still counts 24 below the band: nothing moves");
            Check(AppBarRules.Held(wide, work24, true, new PxRect(0, 1363, 3440, 1368)) == 24, "a stale band in the middle of the work area (Windows ignores it) counts nothing: 24 by the work area, the band is asked again");
            Check(AppBarRules.Held(wide, new PxRect(0, 0, 3440, 1368), false, new PxRect()) == 72 && AppBarRules.Reserved(wide, held, false, 72) == 72, "the full taskbar that holds its whole 72 px still counts 72");
            Check(AppBarRules.Held(wide, new PxRect(0, 0, 3440, 1363), true, new PxRect(0, 1363, 3440, 1440)) == 0 && AppBarRules.Reserved(wide, held, true, 24) == 0, "the full band at the bottom or a taskbar with auto-hide: nothing held");
            Check(AppBarRules.Held(wide, new PxRect(), false, new PxRect()) == 0 && AppBarRules.Reserved(wide, held, false, -3) == 0, "no work area known: nothing held; nonsense counts as nothing");
            // Виден ли док: при «dock» без игры на весь экран окно спрятанным не остаётся
            Check(!Presence.Away(false, "dock") && !Presence.Away(false, "both") && Presence.Away(false, "modern") && Presence.Away(true, "dock"), "the dock goes away only for a full-screen game or the compact Windows taskbar");
            Check(Presence.Reshow(true, Presence.Away(false, "dock"), false), "bar=dock, auto-hide off, no game, the window hidden: shown again");
            Check(!Presence.Reshow(true, false, true) && !Presence.Reshow(true, true, false) && !Presence.Reshow(false, false, false), "already visible, away, or no real window (--demo, --headless): left alone");
            // Компактная панель Windows: нужна только в «modern»; при «dock» выключается, при «both» — как было до дока
            Check(CompactRules.Want("modern", -1) == 1 && CompactRules.Want("modern", 0) == 1, "modern turns the compact taskbar on");
            Check(CompactRules.Want("dock", 1) == 0 && CompactRules.Want("dock", -1) == 0, "dock turns it off even when Windows had it on before (it holds 24 px and refuses auto-hide)");
            Check(CompactRules.Want("both", 1) == 1 && CompactRules.Want("both", 0) == 0 && CompactRules.Want("both", -1) == -1, "both gives back what was there before the dock; nothing recorded — left alone");
            Check(CompactRules.Target("compact") == "modern" && CompactRules.Want(CompactRules.Target("compact"), -1) == 1 && CompactRules.Want(CompactRules.Target("compact"), 0) == 1,
                "the «compact» view leads the compact taskbar as «modern»: TabletPostureTaskbar = 1");
            Check(CompactRules.Target("topbar") == null && CompactRules.Target("panel") == null && CompactRules.Target("dock") == null && CompactRules.Target(null) == null, "the views on rework (the taskbar hidden whole) never touch the compact taskbar");
            Check(CompactRules.Restart("modern", true), "the compact value had to change — Explorer restarts, at dock start too (no own Shell_TrayWnd to wait for)");
            Check(!CompactRules.Restart("modern", false) && !CompactRules.Restart(null, false) && !CompactRules.Restart(null, true), "nothing changed in the registry (TaskbarCreated after the restart, other settings) — no restart, so no loop");
            Check(!ExplorerRules.MayAskExit(true) && ExplorerRules.MayAskExit(false), "Explorer is never asked to exit while a Shell_TrayWnd of the dock exists");
            Check(!ExplorerRules.MayStartShell(true, false, false), "no new explorer.exe while our tray window exists, even with no shell");
            Check(!ExplorerRules.MayStartShell(false, true, false) && !ExplorerRules.MayStartShell(false, false, true), "Windows brought the shell back itself (a taskbar of Explorer, or a new explorer.exe) — explorer.exe is not started");
            Check(ExplorerRules.MayStartShell(false, false, false), "no shell came back and our tray window is gone — explorer.exe is started");
            // Сторож оболочки: панели задач Проводника нет 15 секунд подряд — перезапуск, следующий не раньше чем через минуту
            var watch = new ShellWatch();
            Check(!watch.Step(0, false) && !watch.Step(ShellWatch.MissingMs - 1, false) && watch.Step(ShellWatch.MissingMs, false), "no Explorer taskbar for 15 s in a row — restart");
            Check(!watch.Step(ShellWatch.MissingMs + 1000, false) && !watch.Step(ShellWatch.MissingMs + ShellWatch.CooldownMs - 1, false) && watch.Step(ShellWatch.MissingMs + ShellWatch.CooldownMs, false),
                "after a restart attempt the next one waits a minute");
            var watch2 = new ShellWatch();
            Check(!watch2.Step(0, false) && !watch2.Step(10000, true) && !watch2.Step(11000, false) && !watch2.Step(25000, false) && watch2.Step(26000, false), "the taskbar came back for a moment — the 15 s start over");
            Check(!watch2.Step(200000, true) && !watch2.Step(300000, true), "the taskbar is there — nothing to do");
            var watch3 = new ShellWatch();
            watch3.Restarted(0);
            Check(!watch3.Step(1000, false) && !watch3.Step(20000, false) && watch3.Step(ShellWatch.CooldownMs + 1000, false), "a restart by the button or for the compact taskbar also starts the minute of quiet (Explorer is coming back)");
            Check(!TaskbarSwap.Live, "a self-test never writes the compact taskbar or restarts Explorer");
            Check(AppBarRules.BottomPx(wide, 1300, 72) == 1300 && AppBarRules.BottomPx(wide, 1368, 0) == 1368, "another bar between the dock and the taskbar's place, or nothing held: the dock stays where it was");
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

            // ── Win+1…9 ──
            Check(WinDigit.Index(0x31, false, false, false) == 0 && WinDigit.Index(0x39, false, false, false) == 8 && WinDigit.Index(0x35, false, false, false) == 4, "Win+1 is the first pin, Win+9 the ninth");
            Check(WinDigit.Index(0x30, false, false, false) == -1 && WinDigit.Index(0x61, false, false, false) == -1 && WinDigit.Index(0x45, false, false, false) == -1, "Win+0, the number pad and Win+E stay with Windows");
            Check(WinDigit.Index(0x31, true, false, false) == -1 && WinDigit.Index(0x31, false, true, false) == -1 && WinDigit.Index(0x31, false, false, true) == -1, "with Shift, Ctrl or Alt the combination stays with Windows");
            var dock = new List<DockItem>
            {
                new DockItem { Key = "a", Name = "A", Path = @"C:\a.exe", Pinned = true },
                new DockItem { Key = "b", Name = "B", Path = @"C:\b.exe", Pinned = true },
                new DockItem { Key = "c", Name = "C", Path = @"C:\c.exe", Pinned = true },
                new DockItem { Key = "r", Name = "R", Path = @"C:\r.exe" }
            };
            dock[1].Windows.Add(new IntPtr(21));
            dock[2].Windows.Add(new IntPtr(31)); dock[2].Windows.Add(new IntPtr(32));
            dock[3].Windows.Add(new IntPtr(41));
            DockItem got;
            Click what;
            IntPtr target;
            Check(WinDigit.Decide(dock, 0, new IntPtr(41), out got, out what, out target) && got == dock[0] && what == Click.Launch, "Win+1, not running: launch");
            Check(WinDigit.Decide(dock, 1, new IntPtr(41), out got, out what, out target) && got == dock[1] && what == Click.Activate && target == new IntPtr(21), "Win+2, running behind another window: bring it forward");
            Check(WinDigit.Decide(dock, 1, new IntPtr(21), out got, out what, out target) && what == Click.Minimize && target == new IntPtr(21), "Win+2 again, its only window ahead: minimise it");
            Check(WinDigit.Decide(dock, 2, new IntPtr(31), out got, out what, out target) && what == Click.Activate && target == new IntPtr(32), "Win+3 with two windows, one ahead: the next window");
            Check(!WinDigit.Decide(dock, 3, IntPtr.Zero, out got, out what, out target) && got == null && !WinDigit.Decide(dock, 8, IntPtr.Zero, out got, out what, out target) && !WinDigit.Decide(dock, -1, IntPtr.Zero, out got, out what, out target) && !WinDigit.Decide(null, 0, IntPtr.Zero, out got, out what, out target),
                "only pinned apps count: Win+4 with three pins does nothing (the running app is not numbered)");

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
            // ── Когда бак в доке ──
            Check(BinRules.Visible(true, true, false) && BinRules.Visible(true, false, true) && BinRules.Visible(true, true, true), "the bin shows when metla.txt is installed or online and the setting is on");
            Check(!BinRules.Visible(false, true, true) && !BinRules.Visible(true, false, false) && !BinRules.Visible(false, false, false), "no bin with the setting off or without metla.txt");
            var st = new Store(null);
            Check(st.Bin && FirstItem(st, "bin"), "«Корзина в доке» is on by default");
            st.Apply("bin", false);
            Check(!st.Bin && !FirstItem(st, "bin"), "settings.set bin=false switches it off");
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
