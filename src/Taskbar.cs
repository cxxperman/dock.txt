// dock.txt. Taskbar.cs — док вместо панели задач Windows: своё место внизу экрана (AppBar), меню приложений по кнопке
// Windows и Win+1…9.
// Панель задач не удаляется и не ломается: ей включается автоскрытие (чтобы окна занимали весь экран) и она
// прячется. Как было — записано в файл рядом с настройками: при выходе дока всё возвращается, а если док упал,
// вернёт core.txt (он смотрит на этот же файл) или сам док при следующем запуске.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace DevTxt.DockApp
{
    static class TaskbarSwap
    {
        [StructLayout(LayoutKind.Sequential)]
        struct APPBARDATA { public int Size; public IntPtr Hwnd; public uint Callback, Edge; public int L, T, R, B; public IntPtr Param; }
        [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd, int cmd);   // без ожидания: занятый Проводник не должен останавливать док
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);

        const uint ABM_GETSTATE = 4, ABM_GETTASKBARPOS = 5, ABM_SETSTATE = 10;
        const int ABS_AUTOHIDE = 1, ABS_ALWAYSONTOP = 2;

        public static bool Active;            // панель задач сейчас спрятана доком
        static int before = -1;               // её состояние до нас
        static DateTime peekUntil = DateTime.MinValue;
        public static readonly uint TaskbarCreated = RegisterWindowMessage("TaskbarCreated");   // Проводник перезапустился

        static string Marker(string dir) { return dir == null ? null : Path.Combine(dir, "taskbar.txt"); }

        // Панель Проводника, а не окно трея самого дока (TrayHost.cs — тоже «Shell_TrayWnd», и оно стоит первым)
        static IntPtr Bar() { return TrayHost.ExplorerTray(); }

        static void ShowAll(bool show)
        {
            IntPtr main = Bar();
            if (main != IntPtr.Zero && IsWindowVisible(main) != show) ShowWindowAsync(main, show ? 5 : 0);   // SW_SHOW / SW_HIDE
            // Панели задач на других мониторах
            IntPtr other = IntPtr.Zero;
            while ((other = FindWindowEx(IntPtr.Zero, other, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
                if (IsWindowVisible(other) != show) ShowWindowAsync(other, show ? 5 : 0);
        }

        static int GetState()
        {
            var d = new APPBARDATA { Size = Marshal.SizeOf(typeof(APPBARDATA)), Hwnd = Bar() };
            return SHAppBarMessage(ABM_GETSTATE, ref d).ToInt32();
        }

        static void SetState(int state)
        {
            var d = new APPBARDATA { Size = Marshal.SizeOf(typeof(APPBARDATA)), Hwnd = Bar(), Param = new IntPtr(state) };
            SHAppBarMessage(ABM_SETSTATE, ref d);
        }

        // Прошлый запуск дока не вернул панель задач (упал, его закрыли силой): что было до него
        static int Recorded(string dir)
        {
            try
            {
                string f = Marker(dir);
                int v;
                if (f != null && File.Exists(f) && int.TryParse(File.ReadAllText(f).Trim(), out v)) return v;
            }
            catch { }
            return -1;
        }

        // Спрятать панель задач Windows. Её прежнее состояние записывается до того, как что-то поменяется.
        public static void Take(string dir)
        {
            if (Bar() == IntPtr.Zero) return;   // Проводника нет — прятать нечего
            if (!Active)
            {
                int old = Recorded(dir);
                before = old >= 0 ? old : GetState();
                try { string f = Marker(dir); if (f != null) { Directory.CreateDirectory(dir); File.WriteAllText(f, before.ToString()); } } catch { }
                Active = true;
            }
            if ((GetState() & ABS_AUTOHIDE) == 0) SetState(ABS_AUTOHIDE | (before & ABS_ALWAYSONTOP));   // окна получают весь экран
            ShowAll(false);
        }

        // Своё место доку можно занимать: панель задач уже спрятана им — или её нет вовсе (Проводник не запущен)
        public static bool Taken { get { return Active || Bar() == IntPtr.Zero; } }

        // Ещё раз попросить автоскрытие у спрятанной доком панели задач, если его у неё нет (Windows могла не принять
        // прошлую просьбу или его сбросил кто-то другой). true — оно уже включено; false — попросили, применится не сразу.
        public static bool EnsureAutoHide()
        {
            if (!Active || Bar() == IntPtr.Zero) return true;
            if ((GetState() & ABS_AUTOHIDE) != 0) return true;
            SetState(ABS_AUTOHIDE | (before & ABS_ALWAYSONTOP));
            return false;
        }

        // Где стоит панель задач Windows (точки экрана) и включено ли у неё автоскрытие. Только чтение.
        public static bool Where(out PxRect rect, out bool autoHide)
        {
            rect = new PxRect();
            autoHide = false;
            IntPtr bar = Bar();
            if (bar == IntPtr.Zero) return false;
            var d = new APPBARDATA { Size = Marshal.SizeOf(typeof(APPBARDATA)), Hwnd = bar };
            if (SHAppBarMessage(ABM_GETTASKBARPOS, ref d) != IntPtr.Zero) rect = new PxRect(d.L, d.T, d.R, d.B);
            else
            {
                RECT r;
                if (!GetWindowRect(bar, out r)) return false;
                rect = new PxRect(r.L, r.T, r.R, r.B);
            }
            autoHide = (GetState() & ABS_AUTOHIDE) != 0;
            return true;
        }

        // Вернуть панель задач такой, какой она была
        public static void Give(string dir)
        {
            int old = Active ? before : Recorded(dir);
            Active = false;
            if (old >= 0) SetState(old);
            ShowAll(true);
            try { string f = Marker(dir); if (f != null && File.Exists(f)) File.Delete(f); } catch { }
        }

        // Остался след от прошлого запуска, а замена выключена — возвращаем
        public static void Recover(string dir)
        {
            if (!Active && Recorded(dir) >= 0) Give(dir);
        }

        // Ненадолго показать панель задач — например, ради значков в трее. Спрячется сама, когда курсор уйдёт с неё.
        public static void Peek()
        {
            if (!Active) return;
            peekUntil = DateTime.UtcNow.AddSeconds(6);
            ShowAll(true);
        }

        // Курсор над панелью задач (пока она показана ради трея — не прячем)
        static bool CursorOnTaskbar()
        {
            RECT r; POINT p;
            IntPtr main = Bar();
            return main != IntPtr.Zero && IsWindowVisible(main) && GetWindowRect(main, out r) && GetCursorPos(out p) && p.X >= r.L && p.X < r.R && p.Y >= r.T - 8 && p.Y < r.B;
        }

        // ───────── Компактная панель задач Windows 11 ─────────
        // Тонкая полоса с часами и треем, которая разворачивается, когда нужна. В Windows она задумана для планшетов,
        // включается значением TabletPostureTaskbar в реестре пользователя и применяется после перезапуска Проводника.
        const string ExplorerKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer";

        public static int Compact
        {
            get
            {
                try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(ExplorerKey)) { object v = k != null ? k.GetValue("TabletPostureTaskbar") : null; return v is int ? (int)v : 0; } }
                catch { return 0; }
            }
        }

        static void WriteCompact(int v)
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(ExplorerKey)) k.SetValue("TabletPostureTaskbar", v, Microsoft.Win32.RegistryValueKind.DWord);
        }

        static string CompactMarker(string dir) { return dir == null ? null : Path.Combine(dir, "compact.txt"); }

        // Компактная панель по режиму (CompactRules.Want): «modern» — включить, «dock» — выключить, «both» — вернуть,
        // как было до дока. true — значение изменилось и Проводник нужно перезапустить.
        // Что было до дока, записывается в compact.txt один раз, перед первой переменой, — чтобы потом вернуть именно это.
        // При «both» оно возвращается, и запись стирается. При выходе дока не трогается ничего: новое значение
        // применилось бы только после перезапуска Проводника.
        public static bool CompactFor(string dir, string bar)
        {
            string f = CompactMarker(dir);
            int was = -1;
            try { if (f != null && File.Exists(f) && !int.TryParse(File.ReadAllText(f).Trim(), out was)) was = 0; } catch { return false; }
            int now = Compact, want = CompactRules.Want(bar, was);
            if (bar != "modern" && bar != "dock")
            {
                try { if (was >= 0) File.Delete(f); } catch { return false; }
            }
            if (want < 0 || want == now) return false;
            try
            {
                if (was < 0 && f != null && (bar == "modern" || bar == "dock")) { Directory.CreateDirectory(dir); File.WriteAllText(f, now.ToString()); }
                WriteCompact(want);
            }
            catch { return false; }
            return true;
        }

        // Вернуть панель задач Windows как по умолчанию (DockWindow.RestoreWindows): TabletPostureTaskbar = 0, запись
        // compact.txt стирается. true — значение изменилось и Проводник нужно перезапустить.
        public static bool CompactDefault(string dir)
        {
            string f = CompactMarker(dir);
            try { if (f != null && File.Exists(f)) File.Delete(f); } catch { }
            if (Compact == 0) return false;
            try { WriteCompact(0); } catch { return false; }
            return true;
        }

        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

        // Настоящий док на экране пользователя (не --demo, --headless, --shot, --record и не проверка): только тогда
        // пишется компактная панель и перезапускается Проводник. Ставит Program.
        public static bool Live;

        static System.Diagnostics.Process[] Explorers()
        {
            int session = System.Diagnostics.Process.GetCurrentProcess().SessionId;
            return Array.FindAll(System.Diagnostics.Process.GetProcessesByName("explorer"), delegate(System.Diagnostics.Process p) { try { return p.SessionId == session; } catch { return false; } });
        }

        // Перезапуск Проводника — надёжно, как «taskkill /f /im explorer.exe && start explorer.exe»: бережный выход
        // (WM_USER + 436) оставлял у людей живой Проводник без панели задач. Проводник с настоящей «Shell_TrayWnd»
        // завершается силой; её нет (панель пропала) — завершаются все explorer.exe этого сеанса. Потом до 3 секунд ждём,
        // не поднимет ли Windows оболочку сама (своя панель задач или хоть новый explorer.exe); нет — запускаем explorer.exe.
        // Работает в фоне; log — что произошло (из фонового потока). Пока стоит хоть одно окно «Shell_TrayWnd» самого дока
        // (TrayHost.OwnWindow), не делается ничего (ExplorerRules). Окно трея на это время не возвращается (Hold).
        public static void RestartExplorer(Action<bool> done, Action<string> log)
        {
            Action<string> say = delegate(string text) { if (log != null) try { log(text); } catch { } };
            if (!Live) { say("Проводник не перезапускается: это не настоящий док"); if (done != null) done(false); return; }
            if (!ExplorerRules.MayAskExit(TrayHost.OwnWindow())) { say("окно трея дока ещё стоит — Проводник не перезапускается"); if (done != null) done(false); return; }
            TrayHost.Hold(true);
            new Thread(delegate()
            {
                bool ok = false;
                try
                {
                    IntPtr bar = Bar();
                    uint pid = 0;
                    if (bar != IntPtr.Zero) GetWindowThreadProcessId(bar, out pid);
                    var victims = new System.Collections.Generic.List<System.Diagnostics.Process>();
                    if (pid != 0) victims.Add(System.Diagnostics.Process.GetProcessById((int)pid));
                    else victims.AddRange(Explorers());
                    // Какие explorer.exe были до нас: новым считается только тот, которого здесь нет (его подняла Windows)
                    var old = new System.Collections.Generic.HashSet<int>();
                    foreach (var p in Explorers()) old.Add(p.Id);
                    Func<bool> fresh = delegate { foreach (var p in Explorers()) if (!old.Contains(p.Id)) return true; return false; };
                    foreach (var p in victims)
                    {
                        try { p.Kill(); p.WaitForExit(5000); say("Проводник (" + p.Id + ") завершён" + (pid != 0 ? "" : " — у него не было панели задач")); }
                        catch (Exception e) { say("Проводник (" + p.Id + ") не завершился: " + e.Message); }
                    }
                    // Windows обычно поднимает оболочку сама. Ждём до 3 секунд: новый explorer.exe поверх живой оболочки
                    // лишь открыл бы папку. Проводника не было вовсе — ждать некого, запускаем сразу.
                    bool start = ExplorerRules.MayStartShell(TrayHost.OwnWindow(), Bar() != IntPtr.Zero, fresh());
                    for (int n = 0; n < 6 && start && victims.Count > 0; n++)
                    {
                        Thread.Sleep(500);
                        start = ExplorerRules.MayStartShell(TrayHost.OwnWindow(), Bar() != IntPtr.Zero, fresh());
                    }
                    if (start)
                    {
                        System.Diagnostics.Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
                        say(victims.Count == 0 ? "Проводника не было — explorer.exe запущен" : "Windows не подняла оболочку за 3 секунды — explorer.exe запущен");
                    }
                    else say(TrayHost.OwnWindow() ? "окно трея дока стоит на дороге — explorer.exe не запущен" : "оболочку Windows подняла сама");
                    ok = true;
                }
                catch (Exception e) { say("перезапуск Проводника не удался: " + e.Message); ok = false; }
                TrayHost.Hold(false);
                if (done != null) done(ok);
            }) { IsBackground = true, Name = "dock explorer" }.Start();
        }

        public static bool Peeking { get { return DateTime.UtcNow < peekUntil; } }

        // Раз в секунду: Проводник любит показывать панель задач сам (после меню «Пуск», смены разрешения, перезапуска)
        public static void Keep(string dir)
        {
            if (!Active) return;
            if (Peeking) { if (CursorOnTaskbar()) peekUntil = DateTime.UtcNow.AddSeconds(2); return; }
            Take(dir);
        }
    }

    // Своё место дока на экране: полоса внизу, которую Windows не отдаёт развёрнутым окнам (AppBar, как у панели задач).
    // Регистрируется, только пока видимый док стоит вместо панели задач (правила — AppBarRules в Habits.cs). Где она
    // сейчас — записано в файл рядом с настройками: если док упал так, что не успел её отдать, следующий запуск
    // отдаёт её за него. При выходе, при необработанной ошибке и при завершении сеанса она отдаётся сразу (Program.cs).
    static class AppBar
    {
        [StructLayout(LayoutKind.Sequential)]
        struct APPBARDATA { public int Size; public IntPtr Hwnd; public uint Callback, Edge; public int L, T, R, B; public IntPtr Param; }
        [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);

        const uint ABM_NEW = 0, ABM_REMOVE = 1, ABM_QUERYPOS = 2, ABM_SETPOS = 3, ABM_WINDOWPOSCHANGED = 9, ABE_BOTTOM = 3;
        public const int ABN_POSCHANGED = 1, ABN_FULLSCREENAPP = 2;

        // Этим сообщением Windows говорит доку, что полосы на краях экрана сдвинулись или что впереди окно на весь экран
        public static readonly uint Callback = RegisterWindowMessage("devtxt_dock_appbar");

        static readonly object gate = new object();
        static IntPtr owner;
        static bool registered, dirty = true;
        static PxRect band, monitorWas;
        static int heightWas, reservedWas;
        static string markerDir;

        public static bool Registered { get { return registered; } }
        public static PxRect Band { get { return band; } }

        static string Marker(string dir) { return dir == null ? null : Path.Combine(dir, "appbar.txt"); }

        static APPBARDATA Data(IntPtr hwnd)
        {
            return new APPBARDATA { Size = Marshal.SizeOf(typeof(APPBARDATA)), Hwnd = hwnd, Callback = Callback, Edge = ABE_BOTTOM };
        }

        // Полосы на краях сдвинулись (ABN_POSCHANGED), сменился экран: в следующий раз спросить Windows заново
        public static void Dirty() { dirty = true; }

        // Проводник перезапустился — он забыл все полосы: зарегистрироваться заново
        public static void Lost() { lock (gate) { registered = false; dirty = true; } }

        // Привести к нужному: want — занимать ли место, monitor — главный монитор, height — высота дока в покое (точки
        // экрана), reserved — сколько внизу монитора ещё держит спрятанная панель задач без автоскрытия (AppBarRules.Reserved).
        // Занимается только недостающее (AppBarRules.Missing): док стоит у самого низа, поверх места панели.
        // true — полоса появилась, ушла или сдвинулась: док ставится заново. Одно и то же второй раз Windows не передаётся.
        public static bool Sync(IntPtr hwnd, string dir, bool want, PxRect monitor, int height, int reserved)
        {
            lock (gate)
            {
                height = AppBarRules.Missing(height, reserved);
                if (!want || hwnd == IntPtr.Zero || height <= 0) return RemoveLocked();
                if (registered && owner != hwnd) RemoveLocked();
                if (registered && !dirty && height == heightWas && reserved == reservedWas && monitor.Same(monitorWas)) return false;
                bool fresh = !registered;
                if (fresh)
                {
                    APPBARDATA n = Data(hwnd);
                    SHAppBarMessage(ABM_NEW, ref n);   // false — окно уже зарегистрировано: тоже годится
                    registered = true;
                    owner = hwnd;
                    markerDir = dir;
                    try { string f = Marker(dir); if (f != null) { Directory.CreateDirectory(dir); File.WriteAllText(f, hwnd.ToInt64().ToString()); } } catch { }
                }
                dirty = false;
                heightWas = height; reservedWas = reserved; monitorWas = monitor;
                PxRect ask = AppBarRules.Ask(monitor, height, reserved);
                APPBARDATA q = Data(hwnd);
                q.L = ask.L; q.T = ask.T; q.R = ask.R; q.B = ask.B;
                SHAppBarMessage(ABM_QUERYPOS, ref q);
                PxRect settled = AppBarRules.Settle(new PxRect(q.L, q.T, q.R, q.B), monitor, height);
                if (!fresh && settled.Same(band)) return false;
                APPBARDATA s = Data(hwnd);
                s.L = settled.L; s.T = settled.T; s.R = settled.R; s.B = settled.B;
                SHAppBarMessage(ABM_SETPOS, ref s);
                band = new PxRect(s.L, s.T, s.R, s.B);
                return true;
            }
        }

        // Окно дока сдвинулось — так просит Windows (для полос с автоскрытием это важно, нашей — просто вежливость)
        public static void Moved()
        {
            lock (gate)
            {
                if (!registered) return;
                APPBARDATA d = Data(owner);
                SHAppBarMessage(ABM_WINDOWPOSCHANGED, ref d);
            }
        }

        // Отдать место. Зовётся и из чужого потока (необработанная ошибка), поэтому под замком.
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

        // Прошлый запуск не отдал место (его закрыли силой): отдаём за него. Окно с тем номером живо — это уже чужое
        // окно (номера окон Windows раздаёт заново), его полосу не трогаем.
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

    // Рабочая область главного монитора без пустой полосы внизу, пока стоит верхняя полоса (правила — StripRules в
    // Habits.cs). Проводнику ничего не посылается: рабочая область ставится самой Windows (SPI_SETWORKAREA без
    // рассылки), о перемене программам — кроме Проводника — сообщается без ожидания (SendNotifyMessage), развёрнутые окна
    // подгоняются (SWP_ASYNCWINDOWPOS). Проводник, посчитав её заново
    // (полосы на краях сдвинулись), сам ставит свою — Keep опускает её снова. Release возвращает прежнюю; если
    // Проводник уже поставил свою, не трогает ничего.
    static class WorkArea
    {
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, ref RECT r, uint winIni);
        [DllImport("user32.dll")] static extern bool SendNotifyMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);

        const uint SPI_SETWORKAREA = 0x2F, WM_SETTINGCHANGE = 0x1A;
        static readonly IntPtr HWND_BROADCAST = new IntPtr(0xFFFF);

        static readonly object gate = new object();
        static bool claimed;
        static PxRect ours, before;
        static readonly System.Collections.Generic.List<DateTime> claims = new System.Collections.Generic.List<DateTime>();

        public static bool Claimed { get { return claimed; } }
        public static PxRect Ours { get { return ours; } }

        static bool Set(PxRect r, PxRect from)
        {
            var rc = new RECT { L = r.L, T = r.T, R = r.R, B = r.B };
            bool ok;
            try { ok = SystemParametersInfo(SPI_SETWORKAREA, 0, ref rc, 0); } catch { ok = false; }
            if (ok) { Notify(); Refit(from, r); }
            return ok;
        }

        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        const uint SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200, SWP_ASYNCWINDOWPOS = 0x4000;

        // Развёрнутые окна — под новую рабочую область (StripRules.Refit), без ожидания: зависшее окно не задержит док
        static void Refit(PxRect from, PxRect to)
        {
            try
            {
                EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    RECT wr;
                    if (!IsWindowVisible(h) || !IsZoomed(h) || !GetWindowRect(h, out wr)) return true;
                    PxRect? fit = StripRules.Refit(new PxRect(wr.L, wr.T, wr.R, wr.B), from, to);
                    if (fit.HasValue) SetWindowPos(h, IntPtr.Zero, fit.Value.L, fit.Value.T, fit.Value.Width, fit.Value.Height, SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_ASYNCWINDOWPOS);
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
        }

        delegate bool EnumProc(IntPtr hwnd, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

        // Программам — что рабочая область сменилась, без ожидания. Проводнику — нет: на это сообщение он считает её
        // заново и тут же возвращает пустую полосу (проверено вживую).
        static void Notify()
        {
            uint shell = 0;
            IntPtr bar = TrayHost.ExplorerTray();
            if (bar != IntPtr.Zero) GetWindowThreadProcessId(bar, out shell);
            try
            {
                EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    uint pid;
                    GetWindowThreadProcessId(h, out pid);
                    if (pid != shell || shell == 0) SendNotifyMessage(h, WM_SETTINGCHANGE, new IntPtr(SPI_SETWORKAREA), IntPtr.Zero);
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
        }

        // Раз в секунду и после перемен (DockWindow): want — StripRules.Wanted. true — рабочая область изменилась.
        public static bool Keep(bool want) { return Keep(want, 0); }

        static int kept;

        // keep — сколько точек внизу оставить своей полосе («Панель», StripRules.Claim с keep); 0 — до самого низа
        public static bool Keep(bool want, int keep)
        {
            if (!want) return Release();
            keep = Math.Max(0, keep);
            if (claimed && keep != kept) Release();   // сменился вид: сначала прежняя рабочая область Проводника, от неё — новая
            lock (gate)
            {
                PxRect mon, work;
                if (!Win.PrimaryMonitor(out mon) || !Win.PrimaryWork(out work)) return false;
                kept = keep;
                if (claimed && work.Same(ours)) return false;
                // Где окно панели Проводника — прямо у Windows, без сообщений: SHAppBarMessage из дока идёт через его же
                // окно трея и вживую иногда отвечал пустым местом (0,0,0,0)
                IntPtr tray = TrayHost.ExplorerTray();
                RECT wr;
                if (tray == IntPtr.Zero || !GetWindowRect(tray, out wr)) return false;
                PxRect bar = new PxRect(wr.L, wr.T, wr.R, wr.B);
                PxRect target = StripRules.Claim(mon, work, bar, keep);
                if (target.Same(work)) return false;
                DateTime now = DateTime.UtcNow;
                claims.RemoveAll(delegate(DateTime t) { return (now - t).TotalMilliseconds > StripRules.ClaimWindowMs; });
                if (!StripRules.MayClaim(claims.Count)) return false;
                if (!Set(target, work)) return false;
                claims.Add(now);
                before = work;   // то, что поставил Проводник: его и вернуть
                ours = target;
                claimed = true;
                return true;
            }
        }

        // Вернуть рабочую область, какой её поставил Проводник. Зовётся и из чужого потока (выход, ошибка), под замком.
        public static bool Release()
        {
            lock (gate)
            {
                if (!claimed) return false;
                claimed = false;
                claims.Clear();
                PxRect now;
                if (!Win.PrimaryWork(out now)) return false;
                PxRect? back = StripRules.Restore(true, now, ours, before);
                return back.HasValue && Set(back.Value, now);
            }
        }
    }

    // Кнопка Windows открывает меню приложений дока вместо «Пуска». Сочетания с ней (Win+E, Win+D, Win+L…) работают как
    // обычно: перехватывается только одиночное нажатие — и Win+1…9, которые ведут к закреплённому в доке приложению
    // (как у панели задач Windows). Перехватчик живёт в своём потоке и делает самое малое.
    static class WinKey
    {
        delegate IntPtr Proc(int code, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)]
        struct MSG { public IntPtr Hwnd; public uint Message; public IntPtr W, L; public uint Time; public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        struct KEYBDINPUT { public ushort Vk, Scan; public uint Flags, Time; public IntPtr Extra; }
        [StructLayout(LayoutKind.Explicit, Size = 40)]   // как в Windows для 64 бит: поле типа и самый большой вариант (мышь)
        struct INPUT { [FieldOffset(0)] public uint Type; [FieldOffset(8)] public KEYBDINPUT Key; }

        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, Proc proc, IntPtr module, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern int GetMessage(out MSG msg, IntPtr hwnd, uint min, uint max);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint thread, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern uint SendInput(uint count, INPUT[] inputs, int size);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

        const int WH_KEYBOARD_LL = 13, WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104, WM_QUIT = 0x12, WM_APP = 0x8000;
        const int LWin = 0x5B, RWin = 0x5C, Mask = 0xE8;   // 0xE8 — клавиши с таким кодом не существует
        static readonly IntPtr Ours = new IntPtr(0x444F434B);   // пометка «это нажатие послали мы сами»

        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);

        static readonly object gate = new object();
        static readonly Proc proc = Callback;
        static Thread thread;
        static uint threadId;
        static volatile IntPtr handle;
        static volatile bool enabled;   // false — перехватчик ещё стоит (его поток заканчивает работу), но уже ничего не делает
        static Dispatcher ui;
        static Action pressed;
        static Action<int> digitPressed;
        static bool winDown, other;
        static int digit;               // цифра, нажатие которой мы забрали у Windows (0 — никакой): её отпускание тоже наше
        static volatile bool menuOn, digitsOn;
        static readonly int[] mouseButtons = { 1, 2, 4, 5, 6 };   // левая, правая, средняя и две боковые кнопки мыши

        // Впереди игра или видео на весь экран (так решил док): Win+цифра остаётся игре и Windows, док её не забирает
        public static volatile bool Game;

        public static bool Installed { get { return enabled && handle != IntPtr.Zero; } }
        public static bool Digits { get { return Installed && digitsOn; } }

        // menu — одиночное нажатие открывает меню дока; digits — Win+1…9 ведут к закреплённым в доке.
        // Перехватчик стоит, пока нужно хоть одно из двух.
        public static void Sync(bool menu, bool digits, Dispatcher dispatcher, Action onPress, Action<int> onDigit)
        {
            ui = dispatcher; pressed = onPress; digitPressed = onDigit;
            menuOn = menu; digitsOn = digits;
            if (menu || digits) Start(); else Stop();
        }

        static void Start()
        {
            lock (gate)
            {
                if (thread != null) return;
                try { System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(typeof(WinKey).GetMethod("Callback", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).MethodHandle); } catch { }
                var ready = new ManualResetEvent(false);
                uint id = 0;
                thread = new Thread(delegate()
                {
                    id = GetCurrentThreadId();
                    // Свой перехватчик поток помнит сам: пока он заканчивает работу, уже может стоять перехватчик нового потока
                    IntPtr mine = SetWindowsHookEx(WH_KEYBOARD_LL, proc, GetModuleHandle(null), 0);
                    handle = mine;
                    ready.Set();
                    if (mine == IntPtr.Zero) return;
                    MSG msg;
                    while (GetMessage(out msg, IntPtr.Zero, 0, 0) > 0)
                    {
                        if (msg.Message != WM_APP) continue;
                        // Свежий перехватчик раньше, чем снят старый: Windows молча снимает медленные перехватчики
                        IntPtr fresh = SetWindowsHookEx(WH_KEYBOARD_LL, proc, GetModuleHandle(null), 0);
                        if (fresh == IntPtr.Zero) continue;
                        IntPtr old = mine;
                        bool current = handle == old;
                        mine = fresh;
                        if (current) handle = fresh;
                        UnhookWindowsHookEx(old);
                    }
                    UnhookWindowsHookEx(mine);
                    if (handle == mine) handle = IntPtr.Zero;
                }) { IsBackground = true, Name = "dock winkey", Priority = ThreadPriority.Highest };
                thread.Start();
                ready.WaitOne(2000);
                threadId = id;
                winDown = false;
                enabled = true;
            }
        }

        public static void Refresh()
        {
            lock (gate) if (thread != null && handle != IntPtr.Zero && !winDown) PostThreadMessage(threadId, WM_APP, IntPtr.Zero, IntPtr.Zero);
        }

        // Не ждёт: потоку перехватчика уходит просьба закончить, и он снимает перехватчик сам, в фоне.
        // Окно дока при этом не замирает (раньше здесь ждали до секунды). С этой же строки перехватчик ничего не делает.
        public static void Stop()
        {
            lock (gate)
            {
                enabled = false;
                if (thread == null) return;
                if (threadId != 0) PostThreadMessage(threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
                thread = null;
                threadId = 0;
                winDown = false;
                digit = 0;
            }
        }

        static INPUT Key(int vk, bool up)
        {
            var i = new INPUT { Type = 1 };
            i.Key.Vk = (ushort)vk; i.Key.Extra = Ours; i.Key.Flags = up ? 2u : 0u;
            if (vk == LWin || vk == RWin) i.Key.Flags |= 1;   // KEYEVENTF_EXTENDEDKEY
            return i;
        }

        // Нажать сочетание с кнопкой Windows от имени человека: Win+A — быстрые настройки, Win+N — уведомления и календарь.
        // Нажатия помечены как свои: перехватчик выше их пропускает.
        public static void Chord(int vk)
        {
            try { SendInput(4, new INPUT[] { Key(LWin, false), Key(vk, false), Key(vk, true), Key(LWin, true) }, Marshal.SizeOf(typeof(INPUT))); } catch { }
        }

        // Кнопки мыши, пока держат Windows: перехватчика мыши у дока нет, поэтому спрашиваем у Windows,
        // нажимали ли их с прошлого вопроса. forget — только сбросить то, что накопилось раньше.
        static bool MouseUsed(bool forget)
        {
            bool used = false;
            foreach (int b in mouseButtons)
            {
                short s = GetAsyncKeyState(b);
                if (!forget && (s & 0x8001) != 0) used = true;
            }
            return used;
        }

        static bool Held(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }

        static IntPtr Callback(int code, IntPtr w, IntPtr l)
        {
            try
            {
                if (enabled && code == 0 && Marshal.ReadIntPtr(l, 16) != Ours)
                {
                    int vk = Marshal.ReadInt32(l, 0) & 0xFF, m = w.ToInt32();
                    bool down = m == WM_KEYDOWN || m == WM_SYSKEYDOWN;
                    bool win = vk == LWin || vk == RWin;
                    if (win && down) { if (!winDown) { winDown = true; other = false; MouseUsed(true); } }
                    else if (down)
                    {
                        if (winDown)
                        {
                            other = true;
                            // Win+цифра: до Windows цифра не доходит — двойного действия нет (её панель задач спрятана, но
                            // сочетание всё равно слушает). Чтобы отпускание кнопки Windows не открыло «Пуск», Windows видит
                            // вместо цифры несуществующую клавишу. Повтор клавиши, пока её держат, — не новое нажатие.
                            int index = digitsOn && !Game ? WinDigit.Index(vk, Held(0x10), Held(0x11), Held(0x12)) : -1;
                            if (index >= 0)
                            {
                                if (digit != vk)
                                {
                                    digit = vk;
                                    SendInput(2, new INPUT[] { Key(Mask, false), Key(Mask, true) }, Marshal.SizeOf(typeof(INPUT)));
                                    Action<int> act = digitPressed;
                                    if (ui != null && act != null) ui.BeginInvoke(DispatcherPriority.Send, act, index);
                                }
                                return new IntPtr(1);
                            }
                        }
                    }
                    else if (!win && digit != 0 && vk == digit) { digit = 0; return new IntPtr(1); }   // отпустили забранную цифру
                    else if (win && winDown)
                    {
                        winDown = false;
                        if (!other && menuOn)
                        {
                            // Одиночное нажатие: перед отпусканием — несуществующая клавиша, тогда Windows считает,
                            // что кнопку нажимали «с чем-то», и «Пуск» не открывает. Само отпускание посылаем от себя.
                            // Win + щелчок или перетаскивание мышью — тоже не одиночное: «Пуск» не открываем, но и своё меню тоже.
                            bool mouse = MouseUsed(false);
                            SendInput(3, new INPUT[] { Key(Mask, false), Key(Mask, true), Key(vk, true) }, Marshal.SizeOf(typeof(INPUT)));
                            if (!mouse && ui != null && pressed != null) ui.BeginInvoke(DispatcherPriority.Send, pressed);
                            return new IntPtr(1);
                        }
                    }
                }
            }
            catch { }
            return CallNextHookEx(IntPtr.Zero, code, w, l);
        }
    }
}
