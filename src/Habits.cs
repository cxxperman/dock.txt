// dock.txt. Habits.cs — док по привычкам Windows, только правила (их целиком проверяет ключ --selftest): своё место
// внизу экрана (AppBar), появление от края при автоскрытии, «просит внимания», пачки сообщений Windows об окнах,
// файлы, брошенные на значок программы, бережный перезапуск Проводника, сторож панели задач и вопрос про компактную
// панель. Разговор с самой Windows — в Taskbar.cs (AppBar, ShellRestart), Win.cs (сообщения об окнах) и DockWindow.cs.
using System;
using System.Collections.Generic;

namespace DevTxt.DockApp
{
    // Прямоугольник в точках экрана (настоящих пикселях), как RECT у Windows
    struct PxRect
    {
        public int L, T, R, B;
        public PxRect(int l, int t, int r, int b) { L = l; T = t; R = r; B = b; }
        public int Width { get { return R - L; } }
        public int Height { get { return B - T; } }
        public bool Same(PxRect o) { return L == o.L && T == o.T && R == o.R && B == o.B; }
        public override string ToString() { return L + "," + T + "," + R + "," + B; }
    }

    // ───────── Своё место на экране ─────────
    // Видимый док занимает у Windows полосу внизу экрана — как панель задач: развёрнутые окна и Snap кончаются над ним,
    // а не уходят под него. Полоса — высотой с док в покое: увеличение значков под курсором и подписи над ними места
    // не занимают, они рисуются поверх окон. Панель задач Windows док не прячет и места за неё не считает: где поставить
    // полосу над ней, решает сама Windows (ABM_QUERYPOS).
    static class AppBarRules
    {
        // Занимать ли место. live — настоящий док на экране (не снимок, не --demo, не --headless); dock — выбран вид
        // «Док» (в 0.8 его нет: внизу только родная панель Windows). С автоскрытием — нет: док уезжает за край и места
        // не занимает.
        public static bool Wanted(bool live, bool dock, bool autoHide) { return live && dock && !autoHide; }

        // Высота полосы в точках экрана: высота дока в покое (в точках WPF) на масштаб экрана, с округлением вверх
        public static int Height(double restDip, double scale)
        {
            if (double.IsNaN(scale) || double.IsInfinity(scale) || scale <= 0) scale = 1;
            if (double.IsNaN(restDip) || restDip <= 0) return 0;
            return (int)Math.Ceiling(restDip * scale - 1e-6);
        }

        // Что предложить Windows (ABM_QUERYPOS): полоса этой высоты у нижнего края монитора, во всю его ширину
        public static PxRect Propose(PxRect monitor, int height)
        {
            height = Math.Max(0, Math.Min(height, monitor.Height));
            return new PxRect(monitor.L, monitor.B - height, monitor.R, monitor.B);
        }

        // Что Windows ответила → что занять (ABM_SETPOS). Windows могла поднять низ над другой полосой на том же краю
        // (над панелью задач) или сузить её у боковых — высота остаётся нашей, отсчитывается от низа, который она дала.
        // Ниже монитора не опускаем.
        public static PxRect Settle(PxRect answer, PxRect monitor, int height)
        {
            int bottom = Math.Min(answer.B, monitor.B);
            if (bottom - height < monitor.T) bottom = Math.Min(monitor.B, monitor.T + height);
            int left = Math.Max(monitor.L, answer.L), right = Math.Min(monitor.R, answer.R);
            if (right <= left) { left = monitor.L; right = monitor.R; }
            return new PxRect(left, bottom - height, right, bottom);
        }

        // Низ дока в точках WPF: по низу занятой полосы
        public static double BottomDip(PxRect band, double scale)
        {
            if (double.IsNaN(scale) || scale <= 0) scale = 1;
            return band.B / scale;
        }
    }

    // ───────── «Док»: щелчки и прыжки по привычкам Windows ─────────
    // Не запущена — запустить. Одно окно — вывести вперёд, а если оно уже впереди — свернуть. Несколько окон — сначала
    // показать их (панель над значком), щелчок при открытой панели — следующее окно. Средняя кнопка или Shift+щелчок —
    // ещё один экземпляр. Ответ: launch, new, preview или window (что именно с окном — Logic.Decide).
    static class DockClicks
    {
        public static string Decide(bool running, int windows, bool previewOpen, bool middle, bool shift)
        {
            if (middle || shift) return "new";
            if (!running || windows <= 0) return "launch";
            if (windows > 1 && !previewOpen) return "preview";
            return "window";
        }

        // Прыжки при запуске: не больше двух, и как только появилось первое окно — допрыгнуть текущий и встать.
        // Окно, просящее внимания, — один мягкий прыжок (Attention.Hops) и точка цветом акцента; бесконечно не прыгает никто.
        public const int LaunchHops = 2;

        // На каком прыжке встать: stopAt — уже решено (−1 — ещё нет), hop — какой идёт, running — окно уже есть
        public static int StopAt(int stopAt, int hop, bool running) { return stopAt < 0 && running ? hop + 1 : stopAt; }

        // Прыжки кончились: hop — какой по счёту идёт сейчас (с нуля); reduced — «Меньше движения»
        public static bool Done(int hop, int stopAt, bool reduced) { return reduced || hop >= (stopAt >= 0 ? Math.Min(LaunchHops, stopAt) : LaunchHops); }
    }

    // ───────── Виден ли док ─────────
    static class Presence
    {
        // Дока не должно быть видно совсем: впереди игра или видео на весь экран, или вид «Док» не выбран (в 0.8 его
        // нет: внизу всегда родная панель Windows, а у dock.txt — верхняя полоса или ничего своего)
        public static bool Away(bool fullscreen, bool dockView) { return fullscreen || !dockView; }

        // Окно дока спрятано (visible — как его видит сама Windows), а ему место на экране — показать снова, кто бы
        // его ни спрятал. live — настоящий док с окном (не снимок, не --demo, не --headless).
        public static bool Reshow(bool live, bool away, bool visible) { return live && !away && !visible; }
    }

    // ───────── Компактная панель задач Windows 11 ─────────
    // TabletPostureTaskbar в реестре пользователя: 1 — тонкая полоса с ручкой, которая выезжает, когда нужна; 0 — обычная
    // панель. Применяется после перезапуска Проводника. Док пишет это значение только по слову человека: он сменил
    // настройку «Панель задач Windows» в core.txt или ответил «Включить» на вопрос при первом запуске. При запуске дока,
    // после перезапуска Проводника (TaskbarCreated) и при любой другой смене настроек значение только читается.
    static class TaskbarRules
    {
        public const string Compact = "compact", Default = "default";
        public const string BySetting = "setting", ByConsent = "consent";

        // Можно ли записать значение по этому поводу: только настройка и ответ «Включить»
        public static bool MayWrite(string why) { return why == BySetting || why == ByConsent; }

        // Значение настройки «taskbar» по значению в реестре
        public static string Value(bool compact) { return compact ? Compact : Default; }
    }

    // ───────── Перезапуск Проводника ─────────
    // Один на всех: кнопка «Перезапустить Проводник» в core.txt и в меню, трей core.txt, окно «Панель задач пропала»,
    // смена настройки «Панель задач Windows» и «Включить» в вопросе при первом запуске. Сам по себе он не начинается
    // никогда. Завершается только процесс оболочки (хозяин настоящей панели задач, без неё — окна оболочки или рабочего
    // стола), а не все explorer.exe: окна папок в отдельном процессе остаются. Пока core.txt остановил Проводник ради
    // модов Windhawk, не трогаем ничего — он запустит его сам.
    static class RestartRules
    {
        public const int CooldownMs = 60000, ShellWaitMs = 3000, CheckAfterMs = 10000;
        // Ожидание оболочки: смотрим раз в ShellPollMs; пока поднимается новый explorer.exe — до ShellWaitMaxMs.
        // Завершить Проводник не дали — до KillWaitMs смотрим, не выходит ли он всё-таки сам.
        public const int ShellWaitMaxMs = 10000, ShellPollMs = 500, KillWaitMs = 2000;
        // Сколько верить отметке core.txt «Проводник остановлен», считая от времени в ней. Пока жив его помощник — до
        // CoreMaxMs: дольше core.txt его не ждёт (минута на запуск, пять минут на работу, четверть минуты на отмену и две
        // попытки по 10 секунд запустить Проводник). Помощника уже нет — до CoreQuietMs: core.txt либо как раз
        // запускает Проводник, либо не смог и оставил отметку — тогда она больше не держит ни сторожа, ни кнопки.
        public const int CoreMaxMs = 600000, CoreQuietMs = 120000;
        // Отметка есть, а прочесть её не дали или она пуста (core.txt пишет её прямо сейчас) — держит, только пока она
        // записана не дальше CoreBusyMs от «сейчас» (CoreBusy)
        public const int CoreBusyMs = 10000;
        public const string CoreProcess = "Core", Explorer = "explorer";

        // Почему перезапускать нельзя (null — можно). running — перезапуск уже идёт; sinceLast — сколько мс назад начался
        // прошлый (−1 — ещё не было); coreHolds — Проводник остановлен core.txt нарочно (CoreHolds); gone — панели задач
        // Проводника нет уже ShellGoneWatch.MissingMs после конца прошлого перезапуска (ShellGoneWatch.Gone). Минута
        // тишины бережёт живую или только что поднятую оболочку от второго завершения подряд; пропавшую беречь не от
        // чего — тогда перезапуск можно сразу (например, кнопкой в окне «Панель задач пропала» после неудачного).
        public static string Refuse(bool running, long sinceLast, bool coreHolds, bool gone)
        {
            if (running) return "Проводник уже перезапускается";
            if (coreHolds) return "Проводник сейчас остановлен core.txt ради модов Windhawk — core.txt запустит его сам";
            if (!gone && sinceLast >= 0 && sinceLast < CooldownMs) return "Проводник перезапускался меньше минуты назад — попробуйте чуть позже";
            return null;
        }

        // Отметка core.txt «Проводник остановлен» (%LOCALAPPDATA%\dev.txt\core\explorer-stopped, внутри — «<время>
        // core.txt <номер процесса> helper <номер помощника>»). Действует, только пока этот процесс жив и это правда
        // core.txt (Core.exe), и не дольше, чем core.txt сам держит Проводник остановленным (CoreMaxMs, CoreQuietMs;
        // помощник — тоже Core.exe). Иначе отметка старая и не в счёт: core.txt не смог запустить Проводник и оставил
        // её — тогда сторож и кнопки снова работают. Без времени или со временем больше минуты впереди — тоже не в счёт.
        // now — сейчас (местное время, как в отметке); nameOf — имя процесса без .exe по номеру (null — такого нет).
        public static bool CoreHolds(string marker, DateTime now, Func<int, string> nameOf)
        {
            if (string.IsNullOrEmpty(marker) || nameOf == null) return false;
            string[] parts = marker.Trim().Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            DateTime at;
            if (parts.Length == 0 || !DateTime.TryParseExact(parts[0], "s", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out at)) return false;
            double age = (now - at).TotalMilliseconds;
            if (age < -60000 || age > CoreMaxMs) return false;
            if (!IsCore(PidAfter(parts, "core.txt"), nameOf)) return false;
            return age <= CoreQuietMs || IsCore(PidAfter(parts, "helper"), nameOf);
        }

        // Отметку не прочесть (занята) или она пуста: core.txt как раз её пишет — если она свежая: written — когда её
        // записали (время файла), now — сейчас. Старая пустая или надолго занятая отметка (запись прервалась, файл держит
        // кто-то ещё) не держит — иначе, пока жив Core.exe, молчали бы и сторож, и кнопки перезапуска.
        public static bool CoreBusy(DateTime written, DateTime now)
        {
            double age = (now - written).TotalMilliseconds;
            return age >= -CoreBusyMs && age <= CoreBusyMs;
        }

        // Номер процесса после слова label в отметке; 0 — его нет
        static int PidAfter(string[] parts, string label)
        {
            int at = Array.IndexOf(parts, label), pid;
            return at >= 0 && at + 1 < parts.Length && int.TryParse(parts[at + 1], out pid) && pid > 0 ? pid : 0;
        }

        static bool IsCore(int pid, Func<int, string> nameOf)
        {
            if (pid <= 0) return false;
            string name = nameOf(pid);
            return name != null && string.Equals(name, CoreProcess, StringComparison.OrdinalIgnoreCase);
        }

        // Чей процесс завершать: хозяин настоящей панели задач (tray), без неё — окна оболочки (shell, GetShellWindow),
        // без него — рабочего стола (progman). Только explorer.exe и никогда не сам док (self). 0 — завершать некого.
        public static uint Target(uint tray, uint shell, uint progman, uint self, Func<uint, string> nameOf)
        {
            foreach (uint pid in new uint[] { tray, shell, progman })
            {
                if (pid == 0 || pid == self) continue;
                string name = nameOf != null ? nameOf(pid) : null;
                if (name != null && string.Equals(name, Explorer, StringComparison.OrdinalIgnoreCase)) return pid;
            }
            return 0;
        }

        // Что делать: target — кого завершать (Target); anyExplorer — в этом сеансе есть хоть один explorer.exe.
        // «kill» — завершить его и подождать, не поднимет ли Windows оболочку сама; «start» — нет ни оболочки, ни
        // explorer.exe: сразу запустить; «wait» — explorer.exe есть, а окон оболочки нет (он мог ещё запускаться):
        // подождать ShellWaitMs и запустить, только если оболочка так и не появилась.
        public static string Plan(uint target, bool anyExplorer)
        {
            if (target != 0) return "kill";
            return anyExplorer ? "wait" : "start";
        }

        // Что делать, ожидая оболочку спустя elapsedMs: «back» — оболочка вернулась (shellBack: новая панель задач, а при
        // плане «wait» — и окно оболочки), explorer.exe не нужен; «wait» — ждём дальше; «start» — ждать больше нечего.
        // Рано кончает ожидание только вернувшаяся оболочка. Новый explorer.exe без неё (freshExplorer) лишь продлевает
        // ожидание до ShellWaitMaxMs: он может поднимать оболочку, а может оказаться окном папки или упасть — тогда
        // по-прежнему нужен свой explorer.exe. Без нового explorer.exe ждём ShellWaitMs. Так выбрано нарочно: новый
        // explorer.exe, который и за ShellWaitMaxMs не поднял ни панели, ни окна оболочки, считаем неудачным — лучше
        // запустить свой, чем оставить Windows без оболочки. Окно оболочки к этому времени есть — свой не запускается
        // (FinalStart).
        public static string StartAfterWait(bool shellBack, bool freshExplorer, long elapsedMs)
        {
            if (shellBack) return "back";
            if (elapsedMs < ShellWaitMs) return "wait";
            if (freshExplorer && elapsedMs < ShellWaitMaxMs) return "wait";
            return "start";
        }

        // Ожидание целиком: раз в ShellPollMs, пока StartAfterWait не скажет «back» или «start». back, fresh — что сейчас;
        // elapsed — сколько мс прошло с начала; sleep — подождать. Кончается всегда: даже с остановившимися часами — не
        // больше ShellWaitMaxMs / ShellPollMs взглядов.
        public static string WaitShell(Func<bool> back, Func<bool> fresh, Func<long> elapsed, Action<int> sleep)
        {
            string next = StartAfterWait(back(), fresh(), elapsed());
            for (int n = 0; next == "wait" && n < ShellWaitMaxMs / ShellPollMs; n++)
            {
                sleep(ShellPollMs);
                next = StartAfterWait(back(), fresh(), elapsed());
            }
            return next == "wait" ? "start" : next;
        }

        // Завершить Проводник не дали (он запущен от имени администратора, мешает защита) — жив ли он. Смотрим, не открывая
        // процесс: name — имя процесса по номеру из списка процессов Windows (null — его нет), window — окно, по которому
        // его нашли (панель задач, окно оболочки или рабочего стола), ещё существует. Жив — оболочка на месте.
        public static bool StillShell(string name, bool window)
        {
            return window || (name != null && string.Equals(name, Explorer, StringComparison.OrdinalIgnoreCase));
        }

        // После попытки завершить Проводник. killed — Kill прошёл (а не просто процесс открылся: ждать его выхода — уже
        // не в счёт); stillShell — жив ли он (StillShell), sleep — подождать. «killed» — завершён; не дали — смотрим раз
        // в ShellPollMs до KillWaitMs: «alive» — жив, оболочка на месте, второй explorer.exe не нужен; «exited» — вышел
        // сам, ждём оболочку как обычно.
        public static string AfterKill(bool killed, Func<bool> stillShell, Action<int> sleep)
        {
            if (killed) return "killed";
            bool alive = stillShell();
            for (int n = 0; alive && n < KillWaitMs / ShellPollMs; n++)
            {
                sleep(ShellPollMs);
                alive = stillShell();
            }
            return alive ? "alive" : "exited";
        }

        // Ожидание кончилось без оболочки — запускать ли explorer.exe. shellWindow — окно оболочки (GetShellWindow) есть,
        // shellPid — чьё оно; target — кого завершали (0 — никого); coreHolds — core.txt как раз остановил Проводник.
        // «skip» — окно оболочки есть и оно не того, кого завершили: Проводник жив и, может быть, ещё поднимает панель —
        // новый explorer.exe лишь открыл бы окно папки; «core» — не трогаем, core.txt запустит его сам; «start» — запустить.
        public static string FinalStart(bool shellWindow, uint shellPid, uint target, bool coreHolds)
        {
            if (shellWindow && shellPid != target) return "skip";
            if (coreHolds) return "core";
            return "start";
        }
    }

    // Один перезапуск за раз и не чаще раза в CooldownMs на все поводы вместе (кроме пропавшей панели задач: gone,
    // RestartRules.Refuse). Время — миллисекунды снаружи.
    class RestartGate
    {
        bool running, ever;
        long last;
        int started;

        public bool Running { get { return running; } }

        // Сколько перезапусков начато. Перезапуск может начаться и кончиться между двумя взглядами сторожа (план «start»
        // — мгновенный): по этому счётчику сторож узнаёт о нём и тогда (ShellGoneWatch.Step).
        public int Started { get { return started; } }

        // Можно ли начать сейчас (null — можно), ничего не меняя
        public string Check(long now, bool coreHolds, bool gone) { return RestartRules.Refuse(running, ever ? now - last : -1, coreHolds, gone); }

        // Начать, если можно: null — начат (до Done второй не начнётся), иначе — почему нельзя
        public string Begin(long now, bool coreHolds, bool gone)
        {
            string no = Check(now, coreHolds, gone);
            if (no != null) return no;
            running = true; ever = true; last = now; started++;
            return null;
        }

        public void Done() { running = false; }
    }

    // ───────── Сторож панели задач ─────────
    // Панели задач Проводника нет MissingMs подряд — док показывает окно «Панель задач пропала» с кнопкой перезапуска.
    // Сам он Проводник не перезапускает никогда. Окно — один раз на пропажу: снова — когда панель хоть раз вернулась
    // или когда Проводник перезапускали (или его держал core.txt), а панели всё равно нет. Пока Проводник остановлен
    // нарочно (core.txt ради модов или идёт перезапуск самим доком: held), время не считается. О перезапуске сторож
    // узнаёт и по счётчику (restarts — RestartGate.Started): мгновенный перезапуск мог пройти между двумя взглядами.
    class ShellGoneWatch
    {
        public const int MissingMs = 15000;
        long since = -1;
        bool told;
        int seen;

        public bool Missing { get { return since >= 0; } }

        // Панели нет уже MissingMs, и всё это время Проводник никто не перезапускал: пропала по-настоящему — минута
        // тишины между перезапусками тогда не нужна (RestartRules.Refuse)
        public bool Gone(long now) { return since >= 0 && now - since >= MissingMs; }

        // То же со счётчиком перезапусков: начатый после последнего взгляда перезапуск (он мог уже и кончиться, а новый
        // explorer.exe ещё поднимается) — тоже перезапуск, панель не «пропала», и минута тишины снова в силе
        public bool Gone(long now, int restarts) { return restarts == seen && Gone(now); }

        // Раз в секунду, со счётчиком перезапусков: был новый перезапуск — счёт пропажи и окно начинаются заново
        // (окно «Панель задач пропала» снова покажется через MissingMs, если панель так и не вернулась)
        public bool Step(long now, bool present, bool held, int restarts)
        {
            if (restarts != seen) { seen = restarts; since = -1; told = false; }
            return Step(now, present, held);
        }

        // Раз в секунду. present — панель задач Проводника есть. true — показать окно сейчас.
        public bool Step(long now, bool present, bool held)
        {
            if (present || held) { since = -1; told = false; return false; }
            if (since < 0) since = now;
            if (told || now - since < MissingMs) return false;
            told = true;
            return true;
        }
    }

    // ───────── Вопрос про компактную панель ─────────
    // При первом запуске 0.8 док один раз спрашивает, включить ли компактную панель задач Windows 11. Ответ — файл
    // compact-asked.txt рядом с настройками («yes» или «no», время и откуда ответ), не реестр. Ответ — только то, что
    // сделал человек: «Включить» (записывается, только когда компактная панель на самом деле включилась), «Не сейчас»,
    // крестик, Esc, Alt+F4 и любой выбор «Панели задач» на странице дока в core.txt. Окно, закрытое выходом дока
    // (core.txt закрыл или обновляет его, выход из Windows), — не ответ: вопрос будет при следующем запуске.
    // Тех, у кого панель уже компактная (обновились с 0.7.x), не спрашиваем и не спросим: им сразу пишется «yes».
    // Ответ «Вернуть» в 0.7.5 (rework-asked.txt с «restore») — тоже «no»: Legacy.cs переносит его сюда, и компактную
    // панель им док не предложит.
    static class ConsentRules
    {
        public const string Marker = "compact-asked.txt", Yes = "yes", No = "no";
        // Откуда ответ, кроме TaskbarRules.BySetting и ByConsent: панель была компактной ещё до 0.8; ответ из 0.7.5
        public const string Already = "already", Rework = "rework";

        // Спросить ли: настоящий док (live), панель ещё не компактная и ответа нет
        public static bool Ask(bool live, bool compact, bool answered) { return live && !compact && !answered; }

        // Закрыть ли вопрос без вопроса («yes already»): настоящий док, панель уже компактная, ответа ещё нет
        public static bool Settle(bool live, bool compact, bool answered) { return live && compact && !answered; }

        // Записать ли «no», когда окно вопроса закрылось: только если закрыл его человек (byPerson) и не «Включить»
        public static bool RememberNo(bool byPerson, bool yes) { return byPerson && !yes; }

        // Строка для файла; why — откуда ответ (необязательно)
        public static string Line(bool yes, DateTime at) { return Line(yes, at, null); }
        public static string Line(bool yes, DateTime at, string why)
        {
            return (yes ? Yes : No) + " " + at.ToString("s") + (string.IsNullOrEmpty(why) ? "" : " " + why) + "\r\n";
        }

        // Ответ из файла: «yes» — только если так и записано; всё остальное (и пустой файл) — «no»: файл есть — ответили
        public static string Answer(string text)
        {
            string t = (text ?? "").Trim();
            return t.StartsWith(Yes, StringComparison.OrdinalIgnoreCase) ? Yes : No;
        }
    }

    // ───────── Появление от края при автоскрытии ─────────
    // Док выезжает, только если курсор задержался у нижнего края. Задержка, а не «упор»: курсор у края экрана дальше
    // не едет, и Windows сообщает одну и ту же точку — отличить «упёрся» от «просто стоит» можно только сырым вводом
    // мыши, а это ещё один перехватчик. По дороге к прокрутке, к кнопкам внизу окна и обратно курсор проходит край
    // за десятки миллисекунд — 350 мс он там не стоит. А тому, кто хочет док, 350 мс — почти сразу (столько же
    // ждёт подсказка в Windows). Уход — по-прежнему через 0,7 с после того, как курсор ушёл с дока (HideAfterMs).
    // Пока впереди игра или видео на весь экран (blocked), от края не выезжает совсем — даже если курсор стоит там
    // долго (в стратегиях курсор у нижнего края — обычное дело).
    class EdgeReveal
    {
        public const int DwellMs = 350;
        long since = -1;

        // Очередной взгляд на курсор (двадцать раз в секунду). true — пора выезжать.
        public bool Step(long now, bool onEdge, bool blocked)
        {
            if (blocked || !onEdge) { since = -1; return false; }
            if (since < 0) since = now;
            if (now - since < DwellMs) return false;
            since = -1;
            return true;
        }

        public void Reset() { since = -1; }
    }

    // ───────── Сообщения Windows об окнах ─────────
    // Вместо того чтобы раз в секунду перебирать все окна, док слушает Windows (RegisterShellHookWindow): окно создано,
    // закрыто, вышло вперёд, сменило заголовок, просит внимания, переехало на другой монитор. Сообщения приходят пачками
    // (открылась программа — десяток подряд), поэтому они копятся и разбираются разом, когда пачка утихла.
    static class ShellCodes
    {
        public const int Created = 1, Destroyed = 2, Activated = 4, Redraw = 6, Replaced = 13, Replacing = 14, MonitorChanged = 16;
        public const int HighBit = 0x8000, RudeActivated = Activated | HighBit, Flash = Redraw | HighBit;
    }

    // Что накопилось в пачке: перечитать ли окна, обновить ли заголовки, и по порядку — кто попросил внимания
    // (true) и кто вышел вперёд или закрылся (false: просьба снята)
    class ShellSummary
    {
        public bool Windows, Titles;
        public readonly List<KeyValuePair<IntPtr, bool>> Attention = new List<KeyValuePair<IntPtr, bool>>();
        public readonly List<IntPtr> Gone = new List<IntPtr>();
    }

    class ShellBatch
    {
        // Окна появились, закрылись, вышли вперёд — разбираем через 120 мс тишины; сменился только заголовок — не чаще
        // раза в секунду (некоторые программы меняют его постоянно: таймер, проценты загрузки)
        public const int QuickMs = 120, TitleMs = 1000;
        long due = -1;
        ShellSummary now = new ShellSummary();

        public bool Pending { get { return due >= 0; } }
        public long Due { get { return due; } }

        // Пришло сообщение code об окне hwnd. Возвращает, к какому времени разобрать пачку (её срок только приближается:
        // за быстрым сообщением медленное срок не отодвигает); −1 — сообщение доку не нужно.
        public long Add(int code, IntPtr hwnd, long at)
        {
            int wait;
            switch (code)
            {
                case ShellCodes.Created:
                case ShellCodes.Replaced:
                case ShellCodes.Replacing:
                case ShellCodes.MonitorChanged:
                    now.Windows = true; wait = QuickMs; break;
                case ShellCodes.Destroyed:
                    now.Windows = true; now.Gone.Add(hwnd); now.Attention.Add(new KeyValuePair<IntPtr, bool>(hwnd, false)); wait = QuickMs; break;
                case ShellCodes.Activated:
                case ShellCodes.RudeActivated:
                    // Вперёд вышло другое окно: порядок окон сменился (по нему щелчок выбирает «следующее»), просьба окна снята
                    now.Windows = true; now.Attention.Add(new KeyValuePair<IntPtr, bool>(hwnd, false)); wait = QuickMs; break;
                case ShellCodes.Flash:
                    now.Attention.Add(new KeyValuePair<IntPtr, bool>(hwnd, true)); wait = QuickMs; break;
                case ShellCodes.Redraw:
                    now.Titles = true; wait = TitleMs; break;
                default:
                    return -1;
            }
            long d = at + wait;
            if (due < 0 || d < due) due = d;
            return due;
        }

        // Забрать накопленное; пачка начинается заново
        public ShellSummary Take()
        {
            ShellSummary s = now;
            now = new ShellSummary();
            due = -1;
            return s;
        }
    }

    // ───────── Окно просит внимания ─────────
    // Программа мигает своей кнопкой на панели задач (FlashWindowEx) — значок в доке подпрыгивает, как на Mac: три прыжка,
    // потом под ним остаётся оранжевая точка, пока окно не вышло вперёд (или не закрылось). При «Меньше движения»
    // и «Не беспокоить» — без прыжков, сразу точка.
    enum AttentionPhase { None, Bounce, Mark }

    class Attention
    {
        public const int Hops = 1;   // один мягкий прыжок, дальше — точка цветом акцента
        readonly Dictionary<IntPtr, long> asking = new Dictionary<IntPtr, long>();

        // Окно попросило внимания в момент at. true — впервые (значку пора подпрыгнуть). Окно и так впереди — не просит:
        // Windows тоже не мигает кнопкой окна, с которым сейчас работают.
        public bool Flash(IntPtr hwnd, IntPtr foreground, long at)
        {
            if (hwnd == IntPtr.Zero || hwnd == foreground) return false;
            if (asking.ContainsKey(hwnd)) return false;
            asking[hwnd] = at;
            return true;
        }

        // Окно вышло вперёд или закрылось — просьба снята. true — она была.
        public bool Clear(IntPtr hwnd) { return asking.Remove(hwnd); }

        // Окон, которых больше нет, не помним
        public void Keep(Predicate<IntPtr> alive)
        {
            var dead = new List<IntPtr>();
            foreach (IntPtr h in asking.Keys) if (!alive(h)) dead.Add(h);
            foreach (IntPtr h in dead) asking.Remove(h);
        }

        public int Count { get { return asking.Count; } }

        // Когда окно этой программы попросило внимания (самое раннее из её окон); −1 — не просит
        public long Since(DockItem item)
        {
            long first = -1, at;
            if (item == null) return -1;
            foreach (IntPtr h in item.Windows)
                if (asking.TryGetValue(h, out at) && (first < 0 || at < first)) first = at;
            return first;
        }

        // Что видно у значка спустя elapsed мс после просьбы: прыжки, потом отметка. still — без движения
        // («Меньше движения», «Не беспокоить», окна на экране нет): сразу отметка. hopMs — один прыжок.
        public static AttentionPhase Phase(long since, long now, bool still, int hopMs)
        {
            if (since < 0) return AttentionPhase.None;
            if (still) return AttentionPhase.Mark;
            return now - since < (long)Hops * hopMs ? AttentionPhase.Bounce : AttentionPhase.Mark;
        }
    }

    // ───────── Файл на значке программы ─────────
    // Файлы из проводника, брошенные на значок, открываются этой программой: она запускается с их путями (как если бы
    // их бросили на её файл в проводнике). Принимают только значки обычных программ: у приложения из Магазина и у
    // программы, которая запускается через Update.exe (Discord и ему подобные), передать файлы так нельзя.
    static class OpenWith
    {
        public const int MaxArgs = 30000;   // в командную строку Windows влезает 32 767 знаков — с запасом

        public static string Tip(string name) { return "Открыть в «" + name + "»"; }
        public const string Failed = "Не удалось открыть";

        public static bool Accepts(DockItem item, Func<string, bool> fileExists)
        {
            if (item == null || !string.IsNullOrEmpty(item.App) || string.IsNullOrEmpty(item.Path)) return false;
            if (Logic.StartedExe(item.Pin) != null) return false;
            if (!item.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return false;
            return fileExists == null || fileExists(item.Path);
        }

        // Строка параметров: свои параметры ярлыка (если есть), за ними пути — каждый в кавычках. Путь с кавычкой
        // пропускается (в именах файлов Windows кавычек не бывает). Всё, что не влезает в командную строку, отбрасывается.
        // null — передавать нечего.
        public static string Arguments(string own, List<string> paths)
        {
            if (paths == null) return null;
            var sb = new System.Text.StringBuilder();
            if (!string.IsNullOrEmpty(own) && own.Trim().Length > 0) sb.Append(own.Trim());
            int added = 0;
            foreach (string p in paths)
            {
                if (string.IsNullOrEmpty(p) || p.IndexOf('"') >= 0 || p.IndexOf('\0') >= 0) continue;
                string one = "\"" + p + "\"";
                if (sb.Length + 1 + one.Length > MaxArgs) break;
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(one);
                added++;
            }
            return added == 0 ? null : sb.ToString();
        }
    }
}
