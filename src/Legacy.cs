// dock.txt. Legacy.cs — уборка за 0.7.x. Тогда док умел прятать панель задач Windows (taskbar.txt — её прежнее
// состояние), держать у себя окно трея «Shell_TrayWnd» (tray.txt) и, пока стояли оба, опускать рабочую область до низа
// экрана. Если 0.7.x упал или его закрыли силой, всё это могло остаться. 0.8 так больше не делает: при запуске (а если
// панели Проводника ещё нет — когда он поднимет её: TaskbarCreated или сторож панели задач, Pending) Undo один раз за
// запуск дока возвращает как было — только то, что доказывает отметка, — и стирает отметки. Чужое не трогается: панель
// показывается, только если её прятал док.
// Своё место внизу (appbar.txt) и вверху (topbar.txt) отдают AppBar.Recover и TopAppBar.Recover — это обычная уборка
// после падения, она остаётся и дальше.
// Ответ на вопрос 0.7.5 «dock.txt закрыт на доработку» (rework-asked.txt): «Вернуть как было» (restore) — это «нет»
// компактной панели, он переносится в compact-asked.txt (ConsentRules); сам файл стирается.
// TabletPostureTaskbar здесь не пишется никогда; compact.txt не трогается (он для core.txt, см. TaskbarMode).
// Файл живёт два выпуска (0.8 и 0.9) и потом удаляется целиком. Только здесь разрешены ABM_SETSTATE и SPI_SETWORKAREA
// (сборка на GitHub проверяет это, см. .github/workflows/build.yml).
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace DevTxt.DockApp
{
    // Что сделать с остатками — без Windows, только по отметкам (проверяет --selftest)
    static class LegacyRules
    {
        public const string TaskbarMarker = "taskbar.txt", TrayMarker = "tray.txt", ReworkMarker = "rework-asked.txt";

        // Прежнее состояние панели задач из taskbar.txt (флаги ABM_GETSTATE); −1 — не записано или не число
        public static int Previous(string text)
        {
            int v;
            if (text == null || !int.TryParse(text.Trim(), out v) || v < 0 || v > 3) return -1;
            return v;
        }

        // Шаги уборки по порядку. taskbar/tray — есть отметки; previous — Previous(taskbar.txt); shellUp — панель задач
        // Проводника есть. Пока её нет, ничего не делаем: Проводник поднимет её и сам разошлёт TaskbarCreated — тогда снова.
        //   state  — вернуть прежнее состояние (автоскрытие, «поверх окон»): его ставил док;
        //   show   — показать панель задач на всех мониторах: её прятал док;
        //   work   — попросить Проводник посчитать рабочую область заново: док опускал её, только пока панель была
        //            спрятана и окно трея было у него — то есть когда есть обе отметки;
        //   icons  — разослать TaskbarCreated: значки трея, которые программы отдавали доку, — снова в панель Проводника.
        public static List<string> Steps(bool taskbar, int previous, bool tray, bool shellUp)
        {
            var steps = new List<string>();
            if (!shellUp || (!taskbar && !tray)) return steps;
            if (taskbar && previous >= 0) steps.Add("state");
            if (taskbar) steps.Add("show");
            if (taskbar && tray) steps.Add("work");
            if (tray) steps.Add("icons");
            return steps;
        }

        // Ответ из rework-asked.txt в вопрос про компактную панель: «Вернуть как было» — «no»; остальное — не ответ (null)
        public static string Consent(string reworkText)
        {
            string t = (reworkText ?? "").Trim();
            return t.StartsWith("restore", StringComparison.OrdinalIgnoreCase) ? ConsentRules.No : null;
        }
    }

    static class Legacy
    {
        [StructLayout(LayoutKind.Sequential)]
        struct APPBARDATA { public int Size; public IntPtr Hwnd; public uint Callback, Edge; public int L, T, R, B; public IntPtr Param; }
        [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd, int cmd);   // без ожидания: занятый Проводник не держит док
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool SendNotifyMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);

        const uint ABM_SETSTATE = 10, WM_SETTINGCHANGE = 0x1A, SPI_SETWORKAREA = 0x2F;
        const int SW_SHOW = 5;
        static readonly IntPtr HWND_BROADCAST = new IntPtr(0xFFFF);
        static readonly object gate = new object();
        // Папки, где шаги с Windows уже сделаны в этом процессе. Второй раз — никогда: шаг «icons» рассылает TaskbarCreated,
        // оно приходит и самому доку (TaskbarBack → Undo), и отметка, которую не удалось стереть (только чтение,
        // её держит антивирус), иначе запускала бы рассылку снова и снова. Не стёртая отметка подождёт следующего запуска.
        static readonly HashSet<string> settled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Убрать остатки 0.7.x в папке настроек dir. Ответ — сделанные шаги (LegacyRules.Steps и «consent no»), для журнала
        // и проверок. С Windows говорит только настоящий док (TaskbarMode.Live); иначе — лишь отметки в dir.
        public static List<string> Undo(string dir)
        {
            var done = new List<string>();
            if (string.IsNullOrEmpty(dir)) return done;
            lock (gate)
            {
                try
                {
                    string rework = Path.Combine(dir, LegacyRules.ReworkMarker);
                    if (File.Exists(rework))
                    {
                        string answer = LegacyRules.Consent(File.ReadAllText(rework));
                        string consent = Path.Combine(dir, ConsentRules.Marker);
                        if (answer != null && !File.Exists(consent))
                        {
                            File.WriteAllText(consent, ConsentRules.Line(false, DateTime.Now, ConsentRules.Rework));
                            done.Add("consent no");
                        }
                        File.Delete(rework);
                    }
                }
                catch { }

                string key = Key(dir);
                if (settled.Contains(key)) return done;
                string taskbarFile = Path.Combine(dir, LegacyRules.TaskbarMarker), trayFile = Path.Combine(dir, LegacyRules.TrayMarker);
                bool taskbar = File.Exists(taskbarFile), tray = File.Exists(trayFile);
                if (!taskbar && !tray) return done;
                int previous = -1;
                if (taskbar) try { previous = LegacyRules.Previous(File.ReadAllText(taskbarFile)); } catch { }
                IntPtr bar = TaskbarMode.Live ? ShellWindows.Tray() : IntPtr.Zero;
                bool shellUp = !TaskbarMode.Live || bar != IntPtr.Zero;
                foreach (string step in LegacyRules.Steps(taskbar, previous, tray, shellUp))
                {
                    done.Add(step);
                    if (!TaskbarMode.Live) continue;
                    try
                    {
                        if (step == "state")
                        {
                            var d = new APPBARDATA { Size = Marshal.SizeOf(typeof(APPBARDATA)), Hwnd = bar, Param = new IntPtr(previous) };
                            SHAppBarMessage(ABM_SETSTATE, ref d);
                        }
                        else if (step == "show") ShowTaskbars(bar);
                        // Проводник на это сообщение считает рабочую область сам — по своим полосам, без пустого места внизу
                        else if (step == "work") SendNotifyMessage(bar, WM_SETTINGCHANGE, new IntPtr(SPI_SETWORKAREA), IntPtr.Zero);
                        else if (step == "icons" && TaskbarMode.TaskbarCreated != 0) SendNotifyMessage(HWND_BROADCAST, TaskbarMode.TaskbarCreated, IntPtr.Zero, IntPtr.Zero);
                    }
                    catch { }
                }
                if (shellUp)
                {
                    settled.Add(key);
                    try { if (taskbar) File.Delete(taskbarFile); } catch { }
                    try { if (tray) File.Delete(trayFile); } catch { }
                }
                return done;
            }
        }

        // Ждёт ли уборка в dir панели задач Проводника: отметки 0.7.x есть, а шаги с Windows в этом процессе ещё не
        // сделаны. Дёшево и без Windows: сторож панели задач спрашивает раз в секунду, пока ответ «да» (DockWindow).
        // TaskbarCreated могло прийти раньше, чем окно дока стало его слушать (вход в Windows), — тогда Undo зовёт он.
        public static bool Pending(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return false;
            lock (gate)
            {
                try
                {
                    if (settled.Contains(Key(dir))) return false;
                    return File.Exists(Path.Combine(dir, LegacyRules.TaskbarMarker)) || File.Exists(Path.Combine(dir, LegacyRules.TrayMarker));
                }
                catch { return false; }
            }
        }

        static string Key(string dir)
        {
            try { return Path.GetFullPath(dir); } catch { return dir; }
        }

        // Панель задач на главном мониторе и на остальных — как её показывал 0.7.x, возвращая её
        static void ShowTaskbars(IntPtr main)
        {
            if (main != IntPtr.Zero && !IsWindowVisible(main)) ShowWindowAsync(main, SW_SHOW);
            IntPtr other = IntPtr.Zero;
            for (int n = 0; n < 16; n++)
            {
                other = FindWindowEx(IntPtr.Zero, other, "Shell_SecondaryTrayWnd", null);
                if (other == IntPtr.Zero) break;
                if (!IsWindowVisible(other)) ShowWindowAsync(other, SW_SHOW);
            }
        }
    }
}
