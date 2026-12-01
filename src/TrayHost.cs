// dock.txt. TrayHost.cs — значки уведомлений (трей) в верхней полосе, когда она целиком заменяет панель задач Windows.
// Так же, как это делают RetroBar и ManagedShell: своё невидимое окно класса «Shell_TrayWnd» стоит поверх всех, и
// Shell_NotifyIcon программ (shell32 ищет это окно через FindWindow — первое по порядку окон) приходит к нам как
// WM_COPYDATA. Всё остальное, что шлют «панели задач» (место полос у краёв экрана — SHAppBarMessage, команды), окно
// передаёт настоящей панели Проводника, спрятанной под ним. После появления окна всем рассылается TaskbarCreated —
// программы заново регистрируют свои значки, уже у нас. При выходе окно закрывается и TaskbarCreated рассылается снова:
// значки возвращаются в трей Проводника. Окно живёт в своём потоке: зависшая полоса не задерживает программы.
// Разбор сообщений и раскладка — TrayRules, их проверяет --selftest.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DevTxt.DockApp
{
    // Значок в трее: чей (окно и номер или GUID), куда сообщать о щелчках, подсказка, картинка
    class TrayIcon
    {
        public long Hwnd;
        public uint Id, Callback, Version;
        public Guid Guid;
        public bool HasGuid, Hidden;
        public string Tip = "";
        public ImageSource Image;
        public long Order;
        public int Stamp;   // растёт при каждом изменении: полоса перерисовывает только изменившиеся

        public string Key { get { return HasGuid ? "g" + Guid.ToString("N") : "w" + Hwnd.ToString("X") + ":" + Id; } }

        public TrayIcon Copy() { return (TrayIcon)MemberwiseClone(); }
    }

    // Одно сообщение Shell_NotifyIcon: NIM_* и данные NOTIFYICONDATA
    class TrayMsg
    {
        public int Message;
        public uint Flags, Id, Callback, State, StateMask, Version;
        public long Hwnd;
        public int Icon;
        public string Tip;
        public Guid Guid;
    }

    // ───────── Правила (без окон; проверяются --selftest) ─────────
    static class TrayRules
    {
        public const int NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIM_SETFOCUS = 3, NIM_SETVERSION = 4;
        public const uint NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4, NIF_STATE = 8, NIF_GUID = 0x20;
        public const uint NIS_HIDDEN = 1;
        public const int Magic = 0x34753423;
        public const int MaxInline = 12;   // больше значков — стрелка «ещё» и панель с остальными
        public const int WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_LBUTTONDBLCLK = 0x203,
            WM_RBUTTONDOWN = 0x204, WM_RBUTTONUP = 0x205, WM_MBUTTONDOWN = 0x207, WM_MBUTTONUP = 0x208, WM_CONTEXTMENU = 0x7B, NIN_SELECT = 0x400;

        // NOTIFYICONDATA, как её пересылает shell32 (NOTIFYICONDATA32: окна и значки — 32-битные поля и у 64-битных программ)
        const int OffHwnd = 4, OffId = 8, OffFlags = 12, OffCallback = 16, OffIcon = 20, OffTip = 24, OffState = 280, OffStateMask = 284,
            OffVersion = 800, OffGuid = 936, TipChars = 128, OldSize = 152;

        static int I32(byte[] d, int at) { return BitConverter.ToInt32(d, at); }
        static uint U32(byte[] d, int at) { return BitConverter.ToUInt32(d, at); }

        static string Str(byte[] d, int at, int chars)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < chars && at + 2 * i + 1 < d.Length; i++)
            {
                char c = (char)BitConverter.ToUInt16(d, at + 2 * i);
                if (c == '\0') break;
                sb.Append(c);
            }
            return sb.ToString();
        }

        // Окно из 32-битного поля: в 64-битной Windows номера окон — это 32 бита со знаком
        static long Handle(uint v) { return unchecked((int)v); }

        // SHELLTRAYDATA: { подпись 0x34753423, NIM_*, NOTIFYICONDATA32 }. null — не то сообщение.
        public static TrayMsg Parse(byte[] data)
        {
            if (data == null || data.Length < 8 + OffIcon + 4) return null;
            if (I32(data, 0) != Magic) return null;
            int msg = I32(data, 4);
            if (msg < NIM_ADD || msg > NIM_SETVERSION) return null;
            const int b = 8;
            int size = I32(data, b);
            var m = new TrayMsg
            {
                Message = msg, Hwnd = Handle(U32(data, b + OffHwnd)), Id = U32(data, b + OffId), Flags = U32(data, b + OffFlags),
                Callback = U32(data, b + OffCallback), Icon = I32(data, b + OffIcon)
            };
            m.Tip = Str(data, b + OffTip, size > 0 && size <= OldSize ? 64 : TipChars);
            if (data.Length >= b + OffStateMask + 4 && size > OldSize) { m.State = U32(data, b + OffState); m.StateMask = U32(data, b + OffStateMask); }
            if (data.Length >= b + OffVersion + 4 && size > OldSize) m.Version = U32(data, b + OffVersion);
            if ((m.Flags & NIF_GUID) != 0 && data.Length >= b + OffGuid + 16)
            {
                var g = new byte[16];
                Array.Copy(data, b + OffGuid, g, 0, 16);
                m.Guid = new Guid(g);
            }
            else m.Flags &= ~NIF_GUID;
            return m;
        }

        // Чей это значок среди уже известных: по GUID, если он есть, иначе по окну и номеру
        public static TrayIcon Find(List<TrayIcon> icons, TrayMsg m)
        {
            bool guid = (m.Flags & NIF_GUID) != 0 && m.Guid != Guid.Empty;
            foreach (TrayIcon i in icons)
            {
                if (guid ? i.HasGuid && i.Guid == m.Guid : !i.HasGuid && i.Hwnd == m.Hwnd && i.Id == m.Id) return i;
                if (guid && !i.HasGuid && i.Hwnd == m.Hwnd && i.Id == m.Id) return i;
            }
            return null;
        }

        // Применить сообщение к списку. picture — картинка по номеру значка (null в проверках). Возвращает то, что
        // Shell_NotifyIcon ответит программе; changed — изменилось ли видимое.
        public static bool Apply(List<TrayIcon> icons, TrayMsg m, Func<int, ImageSource> picture, long order, out bool changed)
        {
            changed = false;
            TrayIcon i = Find(icons, m);
            switch (m.Message)
            {
                case NIM_ADD:
                case NIM_MODIFY:
                    if (i == null)
                    {
                        if (m.Message == NIM_MODIFY) return false;   // так ждут программы: на «не нашёл» они добавляют значок заново
                        i = new TrayIcon { Hwnd = m.Hwnd, Id = m.Id, Order = order };
                        if ((m.Flags & NIF_GUID) != 0 && m.Guid != Guid.Empty) { i.HasGuid = true; i.Guid = m.Guid; }
                        icons.Add(i);
                    }
                    if (m.Hwnd != 0) i.Hwnd = m.Hwnd;
                    if ((m.Flags & NIF_MESSAGE) != 0) i.Callback = m.Callback;
                    if ((m.Flags & NIF_TIP) != 0) i.Tip = m.Tip ?? "";
                    if ((m.Flags & NIF_ICON) != 0 && picture != null) { ImageSource p = picture(m.Icon); if (p != null || m.Icon == 0) i.Image = p; }
                    if ((m.Flags & NIF_STATE) != 0 && (m.StateMask & NIS_HIDDEN) != 0) i.Hidden = (m.State & NIS_HIDDEN) != 0;
                    i.Stamp++;
                    changed = true;
                    return true;
                case NIM_DELETE:
                    if (i == null) return false;
                    icons.Remove(i);
                    changed = true;
                    return true;
                case NIM_SETVERSION:
                    if (i == null) return false;
                    i.Version = m.Version;
                    return true;
                case NIM_SETFOCUS:
                    return i != null;
            }
            return false;
        }

        // Что видно в полосе: не спрятанные, новые — левее (как в Windows). inline — сколько в самой полосе, остальные — в «ещё»
        public static List<TrayIcon> Visible(IEnumerable<TrayIcon> icons)
        {
            var list = new List<TrayIcon>();
            foreach (TrayIcon i in icons) if (!i.Hidden) list.Add(i);
            list.Sort(delegate(TrayIcon a, TrayIcon b) { return b.Order.CompareTo(a.Order); });
            return list;
        }

        public static int Inline(int count, int max) { return count <= max ? count : Math.Max(0, max - 1); }

        static IntPtr Pack(int lo, int hi) { return new IntPtr((int)(((uint)(hi & 0xFFFF) << 16) | (uint)(lo & 0xFFFF))); }

        // Что прислать программе о мыши: версия 4 — координаты в wParam, сообщение и номер в lParam; раньше — номер и сообщение
        public static void Mouse(uint version, uint id, int msg, int x, int y, out IntPtr w, out IntPtr l)
        {
            if (version >= 4) { w = Pack(x, y); l = Pack(msg, (int)id); }
            else { w = new IntPtr(unchecked((int)id)); l = new IntPtr(msg); }
        }

        // Сообщения на нажатие и отпускание кнопки. Версия 3 и новее после отпускания получает ещё NIN_SELECT (левая)
        // или WM_CONTEXTMENU (правая) — по ним современные программы и открывают окно или меню.
        public static int[] Press(MouseButtonKind button, bool up, bool dbl, uint version)
        {
            bool modern = version >= 3;
            if (button == MouseButtonKind.Left)
            {
                if (!up) return new[] { dbl ? WM_LBUTTONDBLCLK : WM_LBUTTONDOWN };
                return modern && !dbl ? new[] { WM_LBUTTONUP, NIN_SELECT } : new[] { WM_LBUTTONUP };
            }
            if (button == MouseButtonKind.Right)
            {
                if (!up) return new[] { WM_RBUTTONDOWN };
                return modern ? new[] { WM_RBUTTONUP, WM_CONTEXTMENU } : new[] { WM_RBUTTONUP };
            }
            return new[] { up ? WM_MBUTTONUP : WM_MBUTTONDOWN };
        }

        // Запрос Shell_NotifyIconGetRect (WM_COPYDATA 3): { подпись, 1 — левый верхний угол / 2 — правый нижний, размер,
        // окно, номер, GUID }. У 64-битных программ окно — 8 байт после выравнивания.
        public static bool RectQuery(byte[] d, out int what, out long hwnd, out uint id, out Guid guid)
        {
            what = 0; hwnd = 0; id = 0; guid = Guid.Empty;
            if (d == null || d.Length < 36 || I32(d, 0) != Magic) return false;
            what = I32(d, 4);
            var g = new byte[16];
            if (d.Length >= 44) { hwnd = BitConverter.ToInt64(d, 16); id = U32(d, 24); Array.Copy(d, 28, g, 0, 16); }
            else { hwnd = Handle(U32(d, 12)); id = U32(d, 16); Array.Copy(d, 20, g, 0, 16); }
            guid = new Guid(g);
            return what == 1 || what == 2;
        }

        // Ответ на него: два 16-битных числа в одном
        public static long Corner(int x, int y) { return Pack(x, y).ToInt64(); }
    }

    enum MouseButtonKind { Left, Right, Middle }

    // ───────── Окно «Shell_TrayWnd» ─────────
    static class TrayHost
    {
        delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WNDCLASSEX { public int Size; public uint Style; public WndProc Proc; public int ClsExtra, WndExtra; public IntPtr Instance, Icon, Cursor, Background; public string Menu, Class; public IntPtr IconSm; }
        [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr Hwnd; public uint Message; public IntPtr W, L; public uint Time; public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct COPYDATASTRUCT { public IntPtr Data; public int Size; public IntPtr Ptr; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern ushort RegisterClassEx(ref WNDCLASSEX c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool UnregisterClass(string cls, IntPtr instance);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWindowEx(int ex, string cls, string title, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr DefWindowProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern int GetMessage(out MSG msg, IntPtr hwnd, uint min, uint max);
        [DllImport("user32.dll")] static extern bool TranslateMessage(ref MSG msg);
        [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref MSG msg);
        [DllImport("user32.dll")] static extern void PostQuitMessage(int code);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool SendNotifyMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(uint pid);
        [DllImport("user32.dll")] static extern bool ChangeWindowMessageFilterEx(IntPtr hwnd, uint msg, uint action, IntPtr info);
        [DllImport("user32.dll")] static extern IntPtr CopyIcon(IntPtr icon);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);

        const uint WM_CLOSE = 0x10, WM_DESTROY = 0x2, WM_COPYDATA = 0x4A, WM_COMMAND = 0x111, WM_USER = 0x400;
        const int WS_POPUP = unchecked((int)0x80000000), WS_EX_TOOLWINDOW = 0x80, WS_EX_TOPMOST = 0x8, WS_EX_NOACTIVATE = 0x08000000;
        const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10, SWP_ASYNCWINDOWPOS = 0x4000, SMTO_ABORTIFHUNG = 0x2, MSGFLT_ALLOW = 1;
        static readonly IntPtr HWND_TOPMOST = new IntPtr(-1), HWND_BROADCAST = new IntPtr(0xFFFF);
        const string ClassName = "Shell_TrayWnd";
        // Своё сообщение «закройся» (не WM_CLOSE: его шлёт и taskkill — тогда док выходит целиком, CloseAsked)
        static readonly uint WM_TRAY_QUIT = RegisterWindowMessage("devtxt_dock_tray_quit");
        // Сколько ждать, пока поток окна трея уберёт окно (Close), и сколько — ответа Проводника (Forward)
        const int CloseWaitMs = 2500, ForwardMs = 1000;

        static readonly object gate = new object();
        static readonly WndProc proc = Proc;   // делегат живёт, пока жив процесс: Windows держит на него указатель
        static readonly List<TrayIcon> icons = new List<TrayIcon>();
        static readonly Dictionary<string, PxRect> rects = new Dictionary<string, PxRect>();
        static PxRect fallbackRect;
        static Thread thread;
        static volatile IntPtr host;
        static volatile IntPtr explorerSeen;
        static long order;
        static string markerDir;
        static readonly uint Self = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;

        // Значки поменялись (зовётся из потока окна трея)
        public static Action Changed;
        // Окно трея попросили закрыться (taskkill без /F шлёт WM_CLOSE всем окнам дока) — что сделать вместо этого
        public static Action CloseAsked;

        public static bool Running { get { return host != IntPtr.Zero; } }

        // Трей есть или просто ждёт Проводника: пока Проводник перезапускается, нашего «Shell_TrayWnd» быть не должно —
        // новый Проводник, найдя чужую панель задач, ждёт, пока её процесс уйдёт, и зависает вместе с нашим окном.
        // Окно уходит, как только панели Проводника не стало (или перед его перезапуском), и возвращается через
        // несколько секунд после того, как она появилась снова (Keep).
        public static bool Active { get { return host != IntPtr.Zero || suspended; } }
        static volatile bool suspended;
        static DateTime explorerBack = DateTime.MinValue;
        const int ResumeSeconds = 3;

        // Уйти с дороги Проводника: окно закрывается, значки не возвращаются (Проводник сам разошлёт TaskbarCreated).
        // Ждёт, пока поток окна сам его уберёт (не дольше CloseWaitMs). true — нашего «Shell_TrayWnd» больше нет
        // (по самой Windows, OwnWindow); false — окно ещё стоит, и Проводник трогать нельзя.
        public static bool Suspend()
        {
            bool gone = true, had = host != IntPtr.Zero || hostThread != null;
            if (had) gone = Close(false);
            if (had || suspended) { suspended = true; explorerBack = DateTime.MinValue; }
            if (had) { Action ch = Changed; if (ch != null) try { ch(); } catch { } }
            return gone && !OwnWindow();
        }

        // Есть ли сейчас хоть одно окно «Shell_TrayWnd» этого процесса — по самой Windows, а не по нашим флагам
        public static bool OwnWindow()
        {
            IntPtr w = IntPtr.Zero;
            for (int n = 0; n < 16; n++)
            {
                w = FindWindowEx(IntPtr.Zero, w, ClassName, null);
                if (w == IntPtr.Zero) return false;
                uint pid;
                GetWindowThreadProcessId(w, out pid);
                if (pid == Self) return true;
            }
            return false;
        }

        // Док сам перезапускает Проводник (TaskbarSwap.RestartExplorer): окно трея до конца не возвращается (Keep)
        public static void Hold(bool on) { held = on; }   // пока держим, Keep сам сбрасывает explorerBack: отсчёт начнётся заново
        static volatile bool held;
        public static IntPtr Handle { get { return host; } }

        static string Marker(string dir) { return dir == null ? null : Path.Combine(dir, "tray.txt"); }

        // Настоящая панель задач Проводника: окно «Shell_TrayWnd» не нашего процесса
        public static IntPtr ExplorerTray()
        {
            IntPtr w = IntPtr.Zero;
            for (int n = 0; n < 8; n++)
            {
                w = FindWindowEx(IntPtr.Zero, w, ClassName, null);
                if (w == IntPtr.Zero) return IntPtr.Zero;
                uint pid;
                GetWindowThreadProcessId(w, out pid);
                if (pid != Self) return w;
            }
            return IntPtr.Zero;
        }

        // Всем программам: панель задач создана — зарегистрируйте значки заново (у того, кто теперь первый Shell_TrayWnd)
        public static void Broadcast()
        {
            try { if (TaskbarSwap.TaskbarCreated != 0) SendNotifyMessage(HWND_BROADCAST, TaskbarSwap.TaskbarCreated, IntPtr.Zero, IntPtr.Zero); } catch { }
        }

        // Поднять окно трея. true — оно есть. Не вышло — полоса живёт без трея (и панель задач тогда не прячется).
        public static bool Start(string dir)
        {
            markerDir = dir;
            if (host != IntPtr.Zero || suspended) return true;
            // Проводника сейчас нет (перезапускается) — окно появится, когда его панель вернётся
            if (ExplorerTray() == IntPtr.Zero) { suspended = true; explorerBack = DateTime.MinValue; return true; }
            return Open(dir);
        }

        static bool Open(string dir)
        {
            lock (gate)
            {
                if (host != IntPtr.Zero) return !closing;
                if (thread != null || closing) return false;   // прошлый поток ещё заканчивается
                // Чья панель сейчас: только ей окно будет что-то передавать (Forward) — с первого же сообщения
                explorerSeen = ExplorerTray();
                giveBackPending = false;
                var ready = new ManualResetEvent(false);
                thread = new Thread(delegate()
                {
                    IntPtr me = IntPtr.Zero;
                    try
                    {
                        IntPtr inst = GetModuleHandle(null);
                        var c = new WNDCLASSEX { Size = Marshal.SizeOf(typeof(WNDCLASSEX)), Proc = proc, Instance = inst, Class = ClassName };
                        RegisterClassEx(ref c);   // 0 — класс уже есть с прошлого раза: тоже годится
                        PxRect mon;
                        if (!Win.PrimaryMonitor(out mon)) mon = new PxRect(0, 0, 1, 1);
                        // Невидимое; место — полоска у нижнего края, как у панели задач: кто спросит, где она, не получит угол экрана
                        me = CreateWindowEx(WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE, ClassName, "", WS_POPUP, mon.L, mon.B - 1, mon.Width, 1, IntPtr.Zero, IntPtr.Zero, inst, IntPtr.Zero);
                        if (me != IntPtr.Zero)
                        {
                            try { ChangeWindowMessageFilterEx(me, WM_COPYDATA, MSGFLT_ALLOW, IntPtr.Zero); } catch { }
                            SetWindowPos(me, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                            host = me;
                        }
                    }
                    catch { me = IntPtr.Zero; }
                    ready.Set();
                    if (me == IntPtr.Zero) { lock (gate) thread = null; return; }
                    MSG msg;
                    try
                    {
                        while (GetMessage(out msg, IntPtr.Zero, 0, 0) > 0)
                        {
                            TranslateMessage(ref msg);
                            DispatchMessage(ref msg);
                        }
                    }
                    catch { }
                    if (IsWindow(me)) try { DestroyWindow(me); } catch { }
                    host = IntPtr.Zero;
                    try { UnregisterClass(ClassName, GetModuleHandle(null)); } catch { }
                    lock (gate)
                    {
                        if (thread == Thread.CurrentThread) thread = null;
                        if (hostThread == Thread.CurrentThread) hostThread = null;
                        closing = false;
                    }
                    // Stop не дождался окна — значки Проводнику возвращаются теперь, когда окна правда нет
                    if (giveBackPending) { giveBackPending = false; Broadcast(); try { string f = Marker(markerDir); if (f != null && File.Exists(f)) File.Delete(f); } catch { } }
                }) { IsBackground = true, Name = "dock tray" };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                hostThread = thread;
                ready.WaitOne(3000);
                if (host == IntPtr.Zero) return false;
                try { string f = Marker(dir); if (f != null) { Directory.CreateDirectory(dir); File.WriteAllText(f, "1"); } } catch { }
                explorerSeen = ExplorerTray();
                Raise();
            }
            Broadcast();
            return true;
        }

        static Thread hostThread;

        // Закрыть окно трея и вернуть значки Проводнику. Ждёт поток окна не дольше CloseWaitMs.
        public static void Stop()
        {
            suspended = false;
            Close(true);
            Action ch = Changed;
            if (ch != null) try { ch(); } catch { }
        }

        // Окно убирает свой же поток (DestroyWindow работает только из него): ему посылается WM_TRAY_QUIT, и мы ждём,
        // пока поток закончится. С этой минуты окно ничего не передаёт Проводнику и на всё отвечает сразу (closing) —
        // так оно не задержит ни нас, ни Проводник. true — окна больше нет. Не дождались — состояние честное: окно
        // считается живым (Running), closing остаётся, и поток уберёт окно сам, как только дойдёт до сообщения.
        static bool Close(bool giveBack)
        {
            Thread t;
            IntPtr h;
            lock (gate)
            {
                h = host;
                t = hostThread;
                if (h == IntPtr.Zero && t == null) { if (giveBack) Recover(markerDir); return !OwnWindow(); }
                closing = true;
            }
            bool gone = false;
            try
            {
                if (h != IntPtr.Zero && IsWindow(h)) PostMessage(h, WM_TRAY_QUIT, IntPtr.Zero, IntPtr.Zero);
                if (t == null) gone = h == IntPtr.Zero || !IsWindow(h);
                else if (t == Thread.CurrentThread) gone = false;
                else gone = t.Join(CloseWaitMs) && (h == IntPtr.Zero || !IsWindow(h));
            }
            catch { gone = false; }
            lock (gate)
            {
                if (gone)
                {
                    host = IntPtr.Zero;
                    if (hostThread == t) hostThread = null;
                    closing = false;
                }
                icons.Clear();
                rects.Clear();
            }
            if (!giveBack) return gone;
            if (!gone) { giveBackPending = true; return false; }   // вернёт поток окна, когда оно уйдёт
            Broadcast();
            try { string f = Marker(markerDir); if (f != null && File.Exists(f)) File.Delete(f); } catch { }
            return gone;
        }

        static volatile bool closing, giveBackPending;

        // Прошлый запуск держал значки у себя и не вернул их (упал): просим программы показать их снова
        public static void Recover(string dir)
        {
            try
            {
                string f = Marker(dir);
                if (f == null || !File.Exists(f) || Running) return;
                File.Delete(f);
                Broadcast();
            }
            catch { }
        }

        // Раз в секунду (из окна полосы): окно трея первое среди «Shell_TrayWnd», значки умерших программ убираются,
        // Проводник перезапустился — значки, которые он успел забрать, снова просим к нам
        public static void Keep()
        {
            try
            {
                IntPtr ex = ExplorerTray();
                if (suspended)
                {
                    // Док сам перезапускает Проводник — ждём, пока закончит; прошлое окно ещё уходит — тоже ждём
                    if (held || closing || host != IntPtr.Zero) { explorerBack = DateTime.MinValue; return; }
                    // Ждём панель Проводника и ещё несколько секунд, пока он запустится целиком
                    if (ex == IntPtr.Zero) { explorerBack = DateTime.MinValue; return; }
                    if (explorerBack == DateTime.MinValue) { explorerBack = DateTime.UtcNow; return; }
                    if ((DateTime.UtcNow - explorerBack).TotalSeconds < ResumeSeconds) return;
                    suspended = false;
                    if (!Open(markerDir)) suspended = true;
                    return;
                }
                IntPtr h = host;
                if (h == IntPtr.Zero) return;
                if (closing) return;
                if (ex == IntPtr.Zero) { Suspend(); return; }   // Проводник ушёл (перезапуск) — не мешаем новому
                // Панель задач теперь у другого Проводника (перезапустился, пока мы не смотрели): уходим с его дороги,
                // пока он запускается, и возвращаемся через несколько секунд — значки тогда снова придут к нам
                if (ex != explorerSeen && explorerSeen != IntPtr.Zero) { Suspend(); return; }
                explorerSeen = ex;
                Raise();
                bool dead = false;
                lock (gate) dead = icons.RemoveAll(delegate(TrayIcon i) { return !IsWindow(new IntPtr(i.Hwnd)); }) > 0;
                if (dead) { Action ch = Changed; if (ch != null) ch(); }
            }
            catch { }
        }

        // Окно трея — первым среди «Shell_TrayWnd», панель Проводника — под ним. Без ожидания: окно Проводника может
        // быть занято (запускается), и ждать его в потоке полосы нельзя.
        static void Raise()
        {
            IntPtr h = host;
            if (h == IntPtr.Zero) return;
            SetWindowPos(h, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS);
            IntPtr ex = ExplorerTray();
            if (ex != IntPtr.Zero && FindWindow(ClassName, null) != h) SetWindowPos(ex, h, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS);
        }

        public static List<TrayIcon> Snapshot()
        {
            var list = new List<TrayIcon>();
            lock (gate) foreach (TrayIcon i in icons) list.Add(i.Copy());
            return list;
        }

        // Где значки на экране (точки экрана) — для Shell_NotifyIconGetRect: по нему программы ставят свои окошки у значка
        public static void SetRects(Dictionary<string, PxRect> where, PxRect fallback)
        {
            lock (gate)
            {
                rects.Clear();
                foreach (var kv in where) rects[kv.Key] = kv.Value;
                fallbackRect = fallback;
            }
        }

        // Щелчок по значку: программа получает его своим сообщением; перед этим ей разрешается выйти вперёд (меню, окно)
        public static void Click(TrayIcon icon, MouseButtonKind button, bool up, bool dbl, int x, int y)
        {
            if (icon == null || icon.Callback == 0) return;
            IntPtr hwnd = new IntPtr(icon.Hwnd);
            try
            {
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid != 0) AllowSetForegroundWindow(pid);
                foreach (int m in TrayRules.Press(button, up, dbl, icon.Version))
                {
                    IntPtr w, l;
                    TrayRules.Mouse(icon.Version, icon.Id, m, x, y, out w, out l);
                    PostMessage(hwnd, icon.Callback, w, l);
                }
            }
            catch { }
        }

        // Курсор пришёл на значок — некоторые программы по WM_MOUSEMOVE обновляют подсказку
        public static void Hover(TrayIcon icon, int x, int y)
        {
            if (icon == null || icon.Callback == 0) return;
            try
            {
                IntPtr w, l;
                TrayRules.Mouse(icon.Version, icon.Id, TrayRules.WM_MOUSEMOVE, x, y, out w, out l);
                PostMessage(new IntPtr(icon.Hwnd), icon.Callback, w, l);
            }
            catch { }
        }

        // Картинка значка: копия (программа может удалить свой значок сразу после вызова), из неё — замороженная
        // картинка WPF, годная для окна полосы в другом потоке
        static ImageSource Picture(int handle)
        {
            if (handle == 0) return null;
            IntPtr copy = IntPtr.Zero;
            try
            {
                copy = CopyIcon(new IntPtr(handle));
                if (copy == IntPtr.Zero) return null;
                BitmapSource src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(copy, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                var conv = new FormatConvertedBitmap(src, PixelFormats.Pbgra32, null, 0);
                int w = conv.PixelWidth, h = conv.PixelHeight, stride = w * 4;
                if (w <= 0 || h <= 0 || w > 256 || h > 256) return null;
                var px = new byte[stride * h];
                conv.CopyPixels(px, stride, 0);
                BitmapSource done = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, stride);
                done.Freeze();
                return done;
            }
            catch { return null; }
            finally { if (copy != IntPtr.Zero) DestroyIcon(copy); }
        }

        static byte[] Bytes(IntPtr l)
        {
            var cds = (COPYDATASTRUCT)Marshal.PtrToStructure(l, typeof(COPYDATASTRUCT));
            if (cds.Ptr == IntPtr.Zero || cds.Size <= 0 || cds.Size > 1 << 16) return null;
            var d = new byte[cds.Size];
            Marshal.Copy(cds.Ptr, d, 0, cds.Size);
            return d;
        }

        // Передать Проводнику (полосы у краёв экрана, команды панели задач) и вернуть его ответ. Только той панели,
        // при которой окно открывалось (explorerSeen): другая — это Проводник, который сейчас запускается и сам шлёт
        // нам; ждать его здесь — значит повиснуть вдвоём. Ждём недолго и не ждём зависший (SMTO_ABORTIFHUNG).
        static IntPtr Forward(uint msg, IntPtr w, IntPtr l)
        {
            if (closing) return IntPtr.Zero;
            IntPtr ex = ExplorerTray();
            if (ex == IntPtr.Zero || ex != explorerSeen) return IntPtr.Zero;
            IntPtr result;
            if (SendMessageTimeout(ex, msg, w, l, SMTO_ABORTIFHUNG, ForwardMs, out result) == IntPtr.Zero) return IntPtr.Zero;
            return result;
        }

        static IntPtr Proc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l)
        {
            try
            {
                if (msg == WM_TRAY_QUIT && WM_TRAY_QUIT != 0) { DestroyWindow(hwnd); return IntPtr.Zero; }
                // Окно уходит: значки, полосы и команды не принимаем и ничего не передаём — отвечаем сразу
                if (closing && (msg == WM_COPYDATA || msg == WM_COMMAND || (msg >= WM_USER && msg < 0x8000))) return IntPtr.Zero;
                if (msg == WM_COPYDATA && l != IntPtr.Zero)
                {
                    long kind = ((COPYDATASTRUCT)Marshal.PtrToStructure(l, typeof(COPYDATASTRUCT))).Data.ToInt64();
                    if (kind == 1) return Notify(Bytes(l));
                    if (kind == 3) return Where(Bytes(l));
                    return Forward(msg, w, l);   // 0 — SHAppBarMessage и прочее: это дело Проводника
                }
                if (msg == WM_CLOSE)
                {
                    if (closing) { DestroyWindow(hwnd); return IntPtr.Zero; }
                    Action ask = CloseAsked;
                    if (ask != null) ask();
                    return IntPtr.Zero;
                }
                if (msg == WM_DESTROY) { PostQuitMessage(0); return IntPtr.Zero; }
                if (msg == WM_COMMAND || (msg >= WM_USER && msg < 0x8000)) return Forward(msg, w, l);
            }
            catch { }
            return DefWindowProc(hwnd, msg, w, l);
        }

        static IntPtr Notify(byte[] data)
        {
            TrayMsg m = TrayRules.Parse(data);
            if (m == null) return IntPtr.Zero;
            bool ok, changed;
            lock (gate) ok = TrayRules.Apply(icons, m, Picture, ++order, out changed);
            if (changed) { Action ch = Changed; if (ch != null) try { ch(); } catch { } }
            return new IntPtr(ok ? 1 : 0);
        }

        static IntPtr Where(byte[] data)
        {
            int what; long hwnd; uint id; Guid guid;
            if (!TrayRules.RectQuery(data, out what, out hwnd, out id, out guid)) return IntPtr.Zero;
            PxRect r;
            lock (gate)
            {
                var probe = new TrayMsg { Hwnd = hwnd, Id = id, Guid = guid, Flags = guid != Guid.Empty ? TrayRules.NIF_GUID : 0 };
                TrayIcon i = TrayRules.Find(icons, probe);
                if (i == null) return IntPtr.Zero;
                if (!rects.TryGetValue(i.Key, out r)) r = fallbackRect;
            }
            if (r.Width <= 0) return IntPtr.Zero;
            return new IntPtr(what == 1 ? TrayRules.Corner(r.L, r.T) : TrayRules.Corner(r.R, r.B));
        }
    }
}
