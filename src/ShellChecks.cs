// dock.txt. ShellChecks.cs — проверки (--selftest) перезапуска Проводника и сторожа панели задач: мгновенный перезапуск
// и сторож, отметка core.txt «Проводник остановлен», ожидание оболочки, Проводник, которого не дали завершить, и уборка
// за 0.7.x, которая ждала панели задач. Только правила и файлы во временной папке: реестр и Проводник не трогаются.
using System;
using System.Collections.Generic;
using System.IO;

namespace DevTxt.DockApp
{
    static class ShellChecks
    {
        // check — проверка самотеста: (верно ли, что проверяли)
        public static void Run(Action<bool, string> check)
        {
            Restarts(check);
            Marker(check);
            Wait(check);
            Kill(check);
            LegacyWaits(check);
        }

        // ── Перезапуск, который кончился между двумя взглядами сторожа ──
        static void Restarts(Action<bool, string> check)
        {
            const string Quiet = "Проводник перезапускался меньше минуты назад — попробуйте чуть позже";
            int miss = ShellGoneWatch.MissingMs;
            var g = new RestartGate();
            var w = new ShellGoneWatch();
            check(g.Started == 0 && g.Begin(0, true, false) != null && g.Started == 0, "a refused restart is not counted");
            // Панели задач нет: сторож смотрит раз в секунду
            bool early = false;
            long t = 1000;
            for (; t < 1000 + miss; t += 1000) early |= w.Step(t, false, false, g.Started);
            check(!early && w.Step(t, false, false, g.Started) && w.Gone(t, g.Started), "no Explorer taskbar for 15 s — the window «Панель задач пропала»");
            long click = t + 300;
            check(g.Begin(click, false, w.Gone(click, g.Started)) == null && g.Started == 1, "its button starts a restart at once: a gone taskbar has nothing to protect");
            g.Done();   // план «start»: explorer.exe запущен сразу — перезапуск кончился раньше, чем сторож увидел его идущим
            check(!w.Gone(click + 200, g.Started) && g.Check(click + 200, false, w.Gone(click + 200, g.Started)) == Quiet,
                "a second click while the new explorer.exe is still booting: refused with the minute of quiet (its desktop is not ended again)");
            long tick = t + 1000;
            check(!w.Step(tick, false, false, g.Started) && !w.Gone(tick, g.Started) && w.Missing,
                "the next watchdog tick learns of the instant restart by the counter, although it never saw it running");
            long later = tick + miss - 1000;
            check(g.Check(later, false, w.Gone(later, g.Started)) == Quiet, "for 15 s after it the taskbar is not «gone»: the minute of quiet holds");
            // Запущенный explorer.exe упал, панели так и нет: окно снова через 15 секунд
            bool again = false;
            for (long s = tick + 1000; s < tick + miss; s += 1000) again |= w.Step(s, false, false, g.Started);
            check(!again && w.Step(tick + miss, false, false, g.Started), "the started explorer.exe died: «Панель задач пропала» comes back 15 s later — the watchdog re-arms");
            long second = tick + miss + 300;
            check(w.Gone(second, g.Started) && g.Begin(second, false, w.Gone(second, g.Started)) == null && g.Started == 2, "…and its button works again");
            g.Done();
            check(!w.Step(second + 700, true, false, g.Started) && !w.Missing && !w.Gone(second + 700, g.Started), "the taskbar came back — nothing missing");
            // Долгий перезапуск (завершить и ждать оболочку): сторож видит его идущим и не считает время
            var g2 = new RestartGate();
            var w2 = new ShellGoneWatch();
            check(!w2.Step(0, true, false, g2.Started) && g2.Begin(1000, false, false) == null, "a restart from the settings while the taskbar is there");
            check(!w2.Step(2000, false, g2.Running, g2.Started) && !w2.Step(5000, false, g2.Running, g2.Started) && !w2.Missing, "while it runs the time is not counted");
            g2.Done();
            check(!w2.Step(6000, false, false, g2.Started) && !w2.Step(6000 + miss - 1000, false, false, g2.Started) && w2.Step(6000 + miss, false, false, g2.Started),
                "it ended without a taskbar: the window 15 s after its end");
        }

        // ── Отметка core.txt «Проводник остановлен» ──
        static void Marker(Action<bool, string> check)
        {
            string dir = Path.Combine(Path.GetTempPath(), "docktest_core_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string f = Path.Combine(dir, "explorer-stopped");
                DateTime soon = new DateTime(2026, 12, 15, 10, 0, 30);
                Func<int, string> core = delegate(int pid) { return pid == 1234 ? "Core" : null; };
                Func<int, string> none = delegate(int pid) { return null; };
                Func<bool> running = delegate { return true; }, stopped = delegate { return false; };
                check(!ShellRestart.CoreHolds(f, soon, core, running), "no marker — Explorer is not held");
                File.WriteAllText(f, "2026-12-15T10:00:00 core.txt 1234 helper 5678");
                check(ShellRestart.CoreHolds(f, soon, core, stopped) && !ShellRestart.CoreHolds(f, soon, none, running), "a readable marker counts by its own rules (its core.txt process must live)");
                int busyMs = RestartRules.CoreBusyMs;
                check(busyMs == 10000 && RestartRules.CoreBusy(soon, soon) && RestartRules.CoreBusy(soon.AddMilliseconds(-busyMs), soon) && !RestartRules.CoreBusy(soon.AddMilliseconds(-busyMs - 1), soon)
                    && RestartRules.CoreBusy(soon.AddSeconds(5), soon) && !RestartRules.CoreBusy(soon.AddMinutes(1), soon) && !RestartRules.CoreBusy(DateTime.MinValue, soon),
                    "a marker that cannot be read or is empty counts as being written only within 10 s of its file time");
                bool busy, busyAlone;
                File.SetLastWriteTime(f, soon.AddSeconds(-2));
                using (new FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    busy = ShellRestart.CoreHolds(f, soon, core, running);
                    busyAlone = ShellRestart.CoreHolds(f, soon, core, stopped);
                }
                check(busy && !busyAlone, "a fresh marker that cannot be read (core.txt is writing it right now) holds Explorer while Core.exe runs — never without it");
                File.SetLastWriteTime(f, soon.AddMinutes(-1));
                bool stale;
                using (new FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) stale = ShellRestart.CoreHolds(f, soon, core, running);
                check(!stale, "a marker locked for long (its file time is a minute old) holds nothing, although Core.exe runs — the watchdog and the buttons work");
                File.WriteAllText(f, "");
                File.SetLastWriteTime(f, soon.AddSeconds(-1));
                check(ShellRestart.CoreHolds(f, soon, core, running) && !ShellRestart.CoreHolds(f, soon, core, stopped), "a fresh empty marker (core.txt has just truncated it to write) — the same");
                File.SetLastWriteTime(f, soon.AddMinutes(-1));
                bool oldEmpty = ShellRestart.CoreHolds(f, soon, core, running);
                File.SetLastWriteTime(f, soon.AddHours(1));
                check(!oldEmpty && !ShellRestart.CoreHolds(f, soon, core, running),
                    "an empty marker left behind (an interrupted write a minute ago, or a time far ahead) holds nothing although Core.exe runs");
                File.WriteAllText(f, "2026-12-15T10:00:00 core.txt 1234");
                bool rewritten = false, deleted = false;
                using (ShellRestart.OpenShared(f))
                {
                    try { File.WriteAllText(f, "2026-12-15T10:00:01 core.txt 1234"); rewritten = true; } catch { }
                    try { File.Delete(f); deleted = true; } catch { }
                }
                check(rewritten && deleted && !File.Exists(f) && !ShellRestart.CoreHolds(f, soon, core, running),
                    "while the dock reads the marker core.txt can still rewrite and delete it; deleted — not held");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        // ── Ожидание оболочки после завершения ──
        // С выдуманными часами: shellAt — когда вернулась оболочка (−1 — никогда); новый explorer.exe жил с freshFrom
        // до freshTo (freshFrom −1 — его не было). Ответ — чем кончилось; at — на какой миллисекунде.
        static string Waited(long shellAt, long freshFrom, long freshTo, out long at)
        {
            long t = 0;
            string end = RestartRules.WaitShell(
                delegate { return shellAt >= 0 && t >= shellAt; },
                delegate { return freshFrom >= 0 && t >= freshFrom && t < freshTo; },
                delegate { return t; },
                delegate(int ms) { t += ms; });
            at = t;
            return end;
        }

        static void Wait(Action<bool, string> check)
        {
            int wait = RestartRules.ShellWaitMs, max = RestartRules.ShellWaitMaxMs;
            check(wait == 3000 && max == 10000 && RestartRules.ShellPollMs == 500 && RestartRules.KillWaitMs == 2000, "3 s to wait for the shell, up to 10 s while a new explorer.exe comes up, a look every half second");
            check(RestartRules.StartAfterWait(true, false, 0) == "back" && RestartRules.StartAfterWait(true, true, 500) == "back", "only the shell coming back ends the wait early");
            check(RestartRules.StartAfterWait(false, false, wait - 1) == "wait" && RestartRules.StartAfterWait(false, false, wait) == "start", "no shell and no new explorer.exe: explorer.exe is started after 3 s");
            check(RestartRules.StartAfterWait(false, true, 500) == "wait" && RestartRules.StartAfterWait(false, true, wait) == "wait" && RestartRules.StartAfterWait(false, true, max - 1) == "wait" && RestartRules.StartAfterWait(false, true, max) == "start",
                "a new explorer.exe without a shell only extends the wait, up to 10 s");
            long at;
            check(Waited(1500, -1, 0, out at) == "back" && at == 1500, "Windows brings the taskbar back by itself — nothing is started");
            check(Waited(-1, 400, 1200, out at) == "start" && at == wait, "a new explorer.exe that died before bringing the shell back does not end the wait: explorer.exe is started at 3 s");
            check(Waited(6000, 400, long.MaxValue, out at) == "back" && at == 6000, "a new explorer.exe slowly bringing the shell up: the wait goes past 3 s and no second explorer.exe is started on top");
            check(Waited(-1, 400, long.MaxValue, out at) == "start" && at == max, "a new explorer.exe that never brings up a shell (a folder window): explorer.exe is still started after 10 s");
            check(Waited(-1, -1, 0, out at) == "start" && at == wait && Waited(0, -1, 0, out at) == "back" && at == 0, "nothing at all: started at 3 s; the shell already there: nothing to wait for");
            int looks = 0;
            string stuck = RestartRules.WaitShell(delegate { return false; }, delegate { return true; }, delegate { return 0L; }, delegate(int ms) { looks++; });
            check(stuck == "start" && looks == max / RestartRules.ShellPollMs, "the wait always ends, even with a stopped clock, got " + stuck + " after " + looks);
        }

        // ── Проводник, которого не дали завершить ──
        static void Kill(Action<bool, string> check)
        {
            check(RestartRules.StillShell("explorer", false) && RestartRules.StillShell("Explorer", false) && RestartRules.StillShell(null, true),
                "Explorer may not be ended (it runs elevated, security software): it is alive by the process list or by its window — nothing is started over it");
            check(!RestartRules.StillShell(null, false) && !RestartRules.StillShell("notepad", false), "the process is gone and so is its window: it exited by itself — wait for the shell as usual");
            // После попытки завершить: смотрим с выдуманными часами
            int looks = 0, slept = 0;
            Action<int> sleep = delegate(int ms) { slept += ms; };
            check(RestartRules.AfterKill(true, delegate { looks++; return true; }, sleep) == "killed" && looks == 0 && slept == 0,
                "Kill went through — ended, whatever its window or the process list still say (waiting for its exit does not count)");
            check(RestartRules.AfterKill(false, delegate { looks++; return true; }, sleep) == "alive" && slept == RestartRules.KillWaitMs && looks == RestartRules.KillWaitMs / RestartRules.ShellPollMs + 1,
                "Kill refused and Explorer still alive after 2 s — «alive»: nothing is started over it");
            slept = 0;
            check(RestartRules.AfterKill(false, delegate { return slept < 1000; }, sleep) == "exited" && slept == 1000,
                "Kill refused, but it exits by itself within 2 s — «exited»: wait for the shell as usual");
            slept = 0;
            check(RestartRules.AfterKill(false, delegate { return false; }, sleep) == "exited" && slept == 0, "the process was already gone — no waiting");
            // Ожидание кончилось без оболочки
            check(RestartRules.FinalStart(false, 0, 10, false) == "start" && RestartRules.FinalStart(false, 0, 0, false) == "start",
                "no shell window after the wait — explorer.exe is started");
            check(RestartRules.FinalStart(true, 20, 10, false) == "skip" && RestartRules.FinalStart(true, 20, 10, true) == "skip" && RestartRules.FinalStart(true, 20, 0, false) == "skip",
                "a shell window of another process is there — no explorer.exe on top (it would only open a folder)");
            check(RestartRules.FinalStart(true, 10, 10, false) == "start", "only the ended process's own shell window is left — explorer.exe is started");
            check(RestartRules.FinalStart(false, 0, 10, true) == "core" && RestartRules.FinalStart(true, 10, 10, true) == "core",
                "core.txt stopped Explorer meanwhile — nothing is started: it will start it itself");
        }

        // ── Уборка за 0.7.x ждёт панели задач ──
        static void LegacyWaits(Action<bool, string> check)
        {
            string dir = Path.Combine(Path.GetTempPath(), "docktest_legacy_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                check(!Legacy.Pending(dir) && !Legacy.Pending(null) && !Legacy.Pending("") && !Legacy.Pending(Path.Combine(dir, "missing")), "no markers of 0.7 — nothing waits for the taskbar");
                File.WriteAllText(Path.Combine(dir, LegacyRules.TaskbarMarker), "1");
                File.WriteAllText(Path.Combine(dir, LegacyRules.TrayMarker), "1");
                check(Legacy.Pending(dir), "markers of 0.7 not yet undone: the watchdog runs the cleanup once it sees the taskbar (TaskbarCreated may have come before the dock window listened)");
                List<string> done = Legacy.Undo(dir);
                check(done.Count > 0 && !Legacy.Pending(dir) && Legacy.Undo(dir).Count == 0, "after the cleanup nothing waits, and calling it again does nothing");
                string stuck = Path.Combine(dir, "stuck");
                Directory.CreateDirectory(stuck);
                string tray = Path.Combine(stuck, LegacyRules.TrayMarker);
                File.WriteAllText(tray, "1");
                File.SetAttributes(tray, FileAttributes.ReadOnly);
                bool before = Legacy.Pending(stuck);
                List<string> first = Legacy.Undo(stuck);
                check(before && first.Count == 1 && File.Exists(tray) && !Legacy.Pending(stuck), "a marker that cannot be deleted: done once, and the watchdog does not ask again in this process");
                File.SetAttributes(tray, FileAttributes.Normal);
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }
    }
}
