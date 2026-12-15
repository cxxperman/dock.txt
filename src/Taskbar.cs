// dock.txt. Taskbar.cs — панель задач Windows такой, какая она есть: компактная ли она (TabletPostureTaskbar) и где
// Проводник, — и бережный перезапуск Проводника. Док её не прячет, своим окном не подменяет и рабочую область не
// трогает: внизу экрана всегда родная панель Windows. Значение TabletPostureTaskbar док пишет только по слову человека
// (TaskbarRules в Habits.cs); перезапуск — один за раз и не чаще раза в минуту на все поводы вместе (RestartGate).
// Остатки от 0.7.x (спрятанная панель, своё окно трея, опущенная рабочая область) убирает Legacy.cs.
// Здесь же своё место дока внизу экрана (AppBar, для вида «Док») и сочетания с кнопкой Windows от имени человека.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace DevTxt.DockApp
{
    // ───────── Компактная панель задач Windows 11 ─────────
    // Тонкая полоса с ручкой, которая выезжает, когда нужна. В Windows она задумана для планшетов, включается значением
    // TabletPostureTaskbar в реестре пользователя и применяется после перезапуска Проводника.
    // compact.txt рядом с настройками — запись 0.7.x о том, каким было это значение до дока. 0.8 её не пишет, не стирает
    // и ничего по ней не делает: она остаётся для core.txt, который при удалении дока может вернуть панель как было.
    static class TaskbarMode
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);

        // Проводник запустился или перезапустился: его панель задач создана заново
        public static readonly uint TaskbarCreated = RegisterWindowMessage("TaskbarCreated");

        const string ExplorerKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer", ValueName = "TabletPostureTaskbar";

        // Настоящий док на экране пользователя (не --demo, --headless, --shot, --record и не проверка): только тогда
        // читается и пишется реестр и перезапускается Проводник. Иначе значение живёт в памяти. Ставит Program.
        public static bool Live;
        static bool memory;
        static int writes;

        // Для проверок: сколько раз значение записали
        public static int Writes { get { return writes; } }

        public static bool Compact
        {
            get
            {
                if (!Live) return memory;
                try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(ExplorerKey)) { object v = k != null ? k.GetValue(ValueName) : null; return v is int && (int)v == 1; } }
                catch { return false; }
            }
        }

        // Записать значение. why — повод (TaskbarRules.MayWrite): при запуске, после перезапуска Проводника и при
        // любой другой смене настроек не пишется ничего. true — записано.
        public static bool Write(bool compact, string why)
        {
            if (!TaskbarRules.MayWrite(why)) return false;
            writes++;
            if (!Live) { memory = compact; return true; }
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(ExplorerKey))
                    k.SetValue(ValueName, compact ? 1 : 0, Microsoft.Win32.RegistryValueKind.DWord);
                return true;
            }
            catch { return false; }
        }
    }

    // ───────── Окна оболочки Windows ─────────
    // Панель задач, окно оболочки и рабочий стол Проводника — только поиск: своих окон этих классов док не создаёт.
    static class ShellWindows
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);

        const string TrayClass = "Shell_TrayWnd";
        static readonly uint self = (uint)Process.GetCurrentProcess().Id;

        public static uint Self { get { return self; } }

        // Настоящая панель задач Проводника: окно «Shell_TrayWnd» не нашего процесса
        public static IntPtr Tray()
        {
            IntPtr w = IntPtr.Zero;
            for (int n = 0; n < 8; n++)
            {
                w = FindWindowEx(IntPtr.Zero, w, TrayClass, null);
                if (w == IntPtr.Zero) return IntPtr.Zero;
                if (Pid(w) != self) return w;
            }
            return IntPtr.Zero;
        }

        public static IntPtr Shell() { try { return GetShellWindow(); } catch { return IntPtr.Zero; } }
        public static IntPtr Desktop() { try { return FindWindow("Progman", null); } catch { return IntPtr.Zero; } }

        public static uint Pid(IntPtr hwnd)
        {
            uint pid = 0;
            if (hwnd != IntPtr.Zero) try { GetWindowThreadProcessId(hwnd, out pid); } catch { }
            return pid;
        }

        // Окно ещё существует
        public static bool Alive(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            try { return IsWindow(hwnd); } catch { return false; }
        }

        // Имя процесса без .exe; null — такого процесса нет
        public static string NameOf(uint pid)
        {
            if (pid == 0) return null;
            try { using (Process p = Process.GetProcessById((int)pid)) return p.ProcessName; }
            catch { return null; }
        }

        // Номера explorer.exe этого сеанса
        public static List<int> Explorers()
        {
            var list = new List<int>();
            try
            {
                int session;
                using (Process me = Process.GetCurrentProcess()) session = me.SessionId;
                foreach (Process p in Process.GetProcessesByName(RestartRules.Explorer))
                {
                    try { if (p.SessionId == session) list.Add(p.Id); } catch { }
                    p.Dispose();
                }
            }
            catch { }
            return list;
        }
    }

    // ───────── Перезапуск Проводника ─────────
    // Надёжно, как «taskkill /f /pid <оболочка> && start explorer.exe»: бережный выход (WM_USER + 436) оставлял у людей
    // живой Проводник без панели задач. Завершается только процесс оболочки (RestartRules.Target), потом ждём, не поднимет
    // ли Windows оболочку сама: 3 секунды, а пока поднимается новый explorer.exe — до 10 (RestartRules.StartAfterWait).
    // Не подняла — запускаем explorer.exe, если окна оболочки так и нет. Завершить не дали, а Проводник жив — ничего не
    // запускаем. Перед завершением и перед каждым запуском — снова отметка core.txt: остановил он Проводник ради модов
    // Windhawk, пока шёл перезапуск, — дальше не трогаем ничего, он запустит его сам.
    // Работает в своём потоке; log — что произошло (из этого потока). Через 10 секунд в журнал — есть ли панель задач.
    static class ShellRestart
    {
        static readonly object gate = new object();
        static readonly RestartGate state = new RestartGate();
        static readonly Stopwatch clock = Stopwatch.StartNew();

        public static bool Running { get { lock (gate) return state.Running; } }

        // Сколько перезапусков начато (RestartGate.Started): сторож панели задач узнаёт по нему и о мгновенном
        public static int Started { get { lock (gate) return state.Started; } }

        // Отметка core.txt: Проводник остановлен ради модов Windhawk (RestartRules.CoreHolds)
        static string CoreMarker
        {
            get { return Path.Combine(Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "dev.txt"), "core"), "explorer-stopped"); }
        }

        // core.txt остановил Проводник нарочно и сам ещё работает — тогда Проводник не трогаем
        public static bool CoreHolds()
        {
            if (!TaskbarMode.Live) return false;
            string f;
            try { f = CoreMarker; } catch { return false; }
            return CoreHolds(f, DateTime.Now, delegate(int pid) { return ShellWindows.NameOf((uint)pid); }, CoreRunning);
        }

        // То же по файлу отметки file (проверки дают свой). Читается, не мешая core.txt переписать или стереть её.
        // Отметка есть, а прочесть её не дали (занята) или она пуста — core.txt как раз её пишет: держит, только пока она
        // свежая (время файла, RestartRules.CoreBusy) и в этом сеансе запущен Core.exe (coreRunning). Без него отметка
        // не держит никогда — как и прочитанная (RestartRules.CoreHolds).
        internal static bool CoreHolds(string file, DateTime now, Func<int, string> nameOf, Func<bool> coreRunning)
        {
            string text;
            try
            {
                if (string.IsNullOrEmpty(file) || !File.Exists(file)) return false;
                using (FileStream s = OpenShared(file))
                using (var r = new StreamReader(s)) text = r.ReadToEnd();
            }
            catch (FileNotFoundException) { return false; }        // стёрли между проверкой и чтением
            catch (DirectoryNotFoundException) { return false; }
            catch (IOException) { text = null; }                   // занята: core.txt пишет её прямо сейчас
            catch (UnauthorizedAccessException) { text = null; }
            catch { return false; }
            if (text == null || text.Trim().Length == 0)
            {
                // Время файла узнаётся и у занятого. Не узнать — как у старой: не держит.
                DateTime written;
                try { written = File.GetLastWriteTime(file); } catch { return false; }
                if (!RestartRules.CoreBusy(written, now)) return false;
                try { return coreRunning == null || coreRunning(); } catch { return true; }
            }
            try { return RestartRules.CoreHolds(text, now, nameOf); } catch { return false; }
        }

        // Открыть отметку на чтение так, чтобы core.txt мог в это время переписать (File.WriteAllText) или стереть её
        internal static FileStream OpenShared(string file)
        {
            return new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }

        // Запущен ли core.txt (Core.exe) в этом сеансе. Не узнать — считаем, что да: отметку тогда бережём.
        static bool CoreRunning()
        {
            bool found = false;
            try
            {
                int session;
                using (Process me = Process.GetCurrentProcess()) session = me.SessionId;
                foreach (Process p in Process.GetProcessesByName(RestartRules.CoreProcess))
                {
                    try { if (p.SessionId == session) found = true; } catch { }
                    p.Dispose();
                }
            }
            catch { return true; }
            return found;
        }

        // core.txt остановил (или как раз останавливает) Проводник ради модов Windhawk, пока шёл перезапуск: дальше не
        // трогаем ничего — он запустит его сам. text — что сказать в журнал.
        static bool CoreTook(Action<string> say, string text)
        {
            if (!CoreHolds()) return false;
            say(text);
            return true;
        }

        // Можно ли перезапустить сейчас (null — можно), ничего не начиная. gone — панели задач нет уже 15 секунд после
        // прошлого перезапуска (ShellGoneWatch.Gone): тогда минута тишины не нужна (RestartRules.Refuse).
        public static string Check(bool gone)
        {
            if (!TaskbarMode.Live) return "Проводник перезапускает только настоящий док";
            bool holds = CoreHolds();
            lock (gate) return state.Check(clock.ElapsedMilliseconds, holds, gone);
        }

        // Начать перезапуск. null — начат; иначе — почему нет (пока идёт прежний, второй не начинается).
        // Поток перезапуска не фоновый, пока Проводник не поднят или не запущен: док закрывают посреди перезапуска
        // (выход из core.txt) — процесс дождётся, и Проводник не останется завершённым. Проверка через 10 секунд — уже
        // в фоне: выход дока она не держит.
        public static string Start(Action<string> log, bool gone)
        {
            Action<string> say = delegate(string text) { if (log != null) try { log(text); } catch { } };
            if (!TaskbarMode.Live) return "Проводник перезапускает только настоящий док";
            bool holds = CoreHolds();
            string no;
            lock (gate) no = state.Begin(clock.ElapsedMilliseconds, holds, gone);
            if (no != null) { say("Проводник не перезапускается: " + no); return no; }
            new Thread(delegate()
            {
                try { Run(say); }
                catch (Exception e) { say("перезапуск Проводника не удался: " + e.Message); }
                finally { lock (gate) state.Done(); }
                Thread.CurrentThread.IsBackground = true;
                Thread.Sleep(RestartRules.CheckAfterMs);
                say(ShellWindows.Tray() != IntPtr.Zero ? "через 10 секунд после перезапуска панель задач Проводника на месте" : "через 10 секунд после перезапуска панели задач Проводника нет");
            }) { IsBackground = false, Name = "dock explorer" }.Start();
            return null;
        }

        static void Run(Action<string> say)
        {
            IntPtr tray = ShellWindows.Tray(), shell = ShellWindows.Shell(), desktop = ShellWindows.Desktop();
            uint target = RestartRules.Target(ShellWindows.Pid(tray), ShellWindows.Pid(shell), ShellWindows.Pid(desktop), ShellWindows.Self, ShellWindows.NameOf);
            // Окно, по которому нашли процесс оболочки: по нему же видно, жив ли он, если завершить его не дали
            IntPtr sign = target == 0 ? IntPtr.Zero : ShellWindows.Pid(tray) == target ? tray : ShellWindows.Pid(shell) == target ? shell : desktop;
            var before = new HashSet<int>(ShellWindows.Explorers());
            string plan = RestartRules.Plan(target, before.Count > 0);
            const string CoreStarts = "Проводник как раз остановил core.txt ради модов Windhawk — он запустит его сам";
            if (plan == "start")
            {
                if (CoreTook(say, "explorer.exe не запущен: " + CoreStarts)) return;
                StartExplorer();
                say("ни оболочки, ни explorer.exe не было — explorer.exe запущен");
                return;
            }
            if (plan == "kill")
            {
                if (CoreTook(say, "Проводник (" + target + ") не завершён: core.txt как раз останавливает его ради модов Windhawk и сам запустит снова")) return;
                bool killed = false;
                string why = null;
                try
                {
                    using (Process p = Process.GetProcessById((int)target))
                    {
                        // Пока шли проверки, Проводник мог выйти, а его номер — достаться другому процессу: того не трогаем
                        if (!string.Equals(p.ProcessName, RestartRules.Explorer, StringComparison.OrdinalIgnoreCase)) why = "процесс уже не explorer.exe";
                        else
                        {
                            p.Kill();
                            killed = true;
                            try { p.WaitForExit(5000); } catch { }
                        }
                    }
                }
                catch (Exception e) { why = e.Message; }
                // Завершить не дали (Проводник запущен от имени администратора, мешает защита) или он как раз вышел сам
                // (упал, его завершил core.txt). Жив ли он — не открывая процесс (его и открыть не дадут): по списку
                // процессов Windows и по его окну, до 2 секунд (RestartRules.AfterKill). Жив — оболочка на месте: второй
                // explorer.exe лишь открыл бы окно папки. Значение панели задач, если его меняли, в реестре уже есть и
                // применится после следующего перезапуска Проводника или входа в Windows.
                string after = RestartRules.AfterKill(killed,
                    delegate { return RestartRules.StillShell(ShellWindows.NameOf(target), ShellWindows.Alive(sign)); },
                    delegate(int ms) { Thread.Sleep(ms); });
                if (after == "alive")
                {
                    say("Проводник (" + target + ") завершить не удалось: " + why + " — он работает дальше, второй explorer.exe не запускается. "
                        + "Если меняли вид панели задач, он применится после следующего перезапуска Проводника или входа в Windows");
                    return;
                }
                say(after == "killed" ? "Проводник (" + target + ") завершён" : "Проводник (" + target + ") вышел сам");
            }
            else say("explorer.exe запущен, а окон оболочки нет — ждём её до 3 секунд (до 10, пока поднимается новый explorer.exe)");
            // Windows обычно поднимает оболочку сама. Рано кончает ожидание только вернувшаяся оболочка; новый explorer.exe
            // без неё лишь продлевает его (RestartRules.StartAfterWait): он мог упасть или оказаться окном папки.
            Func<bool> back = delegate
            {
                IntPtr now = ShellWindows.Tray();
                return plan == "kill" ? now != IntPtr.Zero && now != tray : now != IntPtr.Zero || ShellWindows.Shell() != IntPtr.Zero;
            };
            Func<bool> fresh = delegate
            {
                foreach (int id in ShellWindows.Explorers()) if (!before.Contains(id)) return true;
                return false;
            };
            Stopwatch waited = Stopwatch.StartNew();
            string end = RestartRules.WaitShell(back, fresh, delegate { return waited.ElapsedMilliseconds; }, delegate(int ms) { Thread.Sleep(ms); });
            if (end == "back") { say("оболочку Windows подняла сама"); return; }
            long secs = (waited.ElapsedMilliseconds + 500) / 1000;
            // Окно оболочки есть (не того, кого завершили), а панели задач нет: Проводник жив и, может быть, ещё поднимает
            // её — новый explorer.exe лишь открыл бы окно папки. Не поднимет — через 15 секунд будет окно «Панель задач пропала».
            IntPtr up = ShellWindows.Shell();
            string last = RestartRules.FinalStart(up != IntPtr.Zero, ShellWindows.Pid(up), target, CoreHolds());
            if (last == "skip")
            {
                say("за " + secs + " с панель задач не появилась, но окно оболочки Windows есть — explorer.exe не запускается");
                return;
            }
            if (last == "core") { say("explorer.exe не запущен: " + CoreStarts); return; }
            StartExplorer();
            say("Windows не подняла оболочку за " + secs + " с — explorer.exe запущен");
        }

        static void StartExplorer()
        {
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            using (Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false })) { }
        }
    }

    // ───────── Своё место дока внизу экрана ─────────
    // Полоса внизу, которую Windows не отдаёт развёрнутым окнам (AppBar, как у панели задач), — только у видимого дока
    // в виде «Док» (AppBarRules.Wanted; в 0.8 его нет). Где Windows её поставит относительно панели задач, решает она сама.
    // Где она — в файле appbar.txt рядом с настройками: если док упал, не успев её отдать, следующий запуск отдаёт её
    // за него (Recover). При выходе, при необработанной ошибке и при завершении сеанса она отдаётся сразу (Program.cs).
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
        static int heightWas;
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
        // экрана). true — полоса появилась, ушла или сдвинулась: док ставится заново. Одно и то же второй раз не передаётся.
        public static bool Sync(IntPtr hwnd, string dir, bool want, PxRect monitor, int height)
        {
            lock (gate)
            {
                if (!want || hwnd == IntPtr.Zero || height <= 0) return RemoveLocked();
                if (registered && owner != hwnd) RemoveLocked();
                if (registered && !dirty && height == heightWas && monitor.Same(monitorWas)) return false;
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
                heightWas = height; monitorWas = monitor;
                PxRect ask = AppBarRules.Propose(monitor, height);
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

    // ───────── Сочетания с кнопкой Windows ─────────
    // Нажать сочетание от имени человека: Win+A — быстрые настройки, Win+N — уведомления и календарь, Win+W — виджеты.
    // Перехватчика клавиатуры у дока нет: кнопка Windows, «Пуск» и Alt+Tab остаются у Windows и модов Windhawk (core.txt).
    static class WinChord
    {
        [StructLayout(LayoutKind.Sequential)]
        struct KEYBDINPUT { public ushort Vk, Scan; public uint Flags, Time; public IntPtr Extra; }
        [StructLayout(LayoutKind.Explicit, Size = 40)]   // как в Windows для 64 бит: поле типа и самый большой вариант (мышь)
        struct INPUT { [FieldOffset(0)] public uint Type; [FieldOffset(8)] public KEYBDINPUT Key; }
        [DllImport("user32.dll")] static extern uint SendInput(uint count, INPUT[] inputs, int size);

        const int LWin = 0x5B, Shift = 0x10;

        static INPUT Key(int vk, bool up)
        {
            var i = new INPUT { Type = 1 };
            i.Key.Vk = (ushort)vk; i.Key.Flags = up ? 2u : 0u;
            if (vk == LWin || Extended(vk)) i.Key.Flags |= 1;   // KEYEVENTF_EXTENDEDKEY
            return i;
        }

        // Стрелки, Home, End, Page Up/Down, Insert, Delete — «расширенные» клавиши: без этого флага Windows приняла бы
        // их за цифровую клавиатуру
        static bool Extended(int vk) { return vk >= 0x21 && vk <= 0x28 || vk == 0x2D || vk == 0x2E; }

        public static void Press(int vk) { Press(vk, false); }

        // Win+vk, с shift — Win+Shift+vk (меню «Окно» верхней полосы: Win+Shift+→ — на другой монитор)
        public static void Press(int vk, bool shift)
        {
            var keys = new List<INPUT> { Key(LWin, false) };
            if (shift) keys.Add(Key(Shift, false));
            keys.Add(Key(vk, false));
            keys.Add(Key(vk, true));
            if (shift) keys.Add(Key(Shift, true));
            keys.Add(Key(LWin, true));
            try { SendInput((uint)keys.Count, keys.ToArray(), Marshal.SizeOf(typeof(INPUT))); } catch { }
        }
    }
}
