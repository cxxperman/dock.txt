// dock.txt. DockHub.cs — связь с core.txt, лаунчером dev.txt. Он держит на этом компьютере хаб (127.0.0.1:42080).
// Док отдаёт туда свои настройки (они появляются на общей странице в core.txt), список приложений и виджетов,
// принимает оттуда изменения настроек, кнопку «Перезапустить Проводник» (settings.run) и общий вид: «Меньше движения» для всех приложений разом.
// От kapsula.txt через хаб приходят музыка, погода, календарь и счётчики непрочитанного; ей же уходят кнопки музыки.
// От metla.txt — что лежит в корзине (metla.bin); ей — пункты меню бака (bin.open, show с page bin, scan, startup).
// Верхней полосе (TopBar.cs): от kapsula.txt — где остров (kapsula.island).
// Семья (Family.cs): от core.txt — core.family («Не беспокоить», игра на весь экран), ему — пункты дока для общего
// трея (dock.tray, команда tray.run) и его горячая клавиша (dock.keys): Ctrl+Alt+F2 — верхняя полоса с клавиатуры.
// Кнопка Windows и Alt+Tab остаются у Windows и модов Windhawk (core.txt).
// core.txt может быть не запущен — это нормально: док работает сам по себе, а HubLink тихо пробует снова.
// Протокол описан в kit.txt (hub/PROTOCOL.md); HubLink.cs и Family.cs скопированы оттуда как есть.
using System;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace DevTxt.DockApp
{
    class DockHub
    {
        // Ключ --testhook: док принимает ещё четыре команды — test.act (нажать кнопку виджета или пункт меню корзины),
        // test.state (что док решил про игру и «Не беспокоить», что с баком, своё место у Windows, кто просит внимания),
        // test.shell (будто Windows прислала сообщение об окне) и test.quit (выйти). Только для проверок.
        public static bool TestHook = false;

        readonly DockWindow window;
        readonly Store store;
        readonly HubLink link;
        readonly Family family;
        string lastSettings = "", lastApps = "", lastWidgets = "";

        // Для проверок: хаб на другом порту, рядом с настоящим core.txt (как KAPSULA_HUB_PORT у Kapsula)
        static int TestPort
        {
            get { int p; return int.TryParse(Environment.GetEnvironmentVariable("DOCK_HUB_PORT"), out p) && p > 0 ? p : 0; }
        }

        public DockHub(DockWindow window, Store store)
        {
            this.window = window;
            this.store = store;
            link = new HubLink("dock", "Dock", Program.VersionText, TestPort > 0 ? TestPort : HubLink.DefaultPort);
            link.Topics = Topics();
            link.Commands = TestHook ? new string[] { "settings.set", "settings.run", "test.act", "test.state", "test.shell", "test.quit" } : new string[] { "settings.set", "settings.run" };
            link.OnCommand = Command;
            link.OnState = delegate(string topic, object data, string from)
            {
                if (topic == "hub.theme")
                {
                    var theme = data as Dictionary<string, object>;
                    object reduced = null;
                    bool on = theme != null && theme.TryGetValue("reducedMotion", out reduced) && reduced is bool && (bool)reduced;
                    window.Dispatcher.BeginInvoke(new Action(delegate { Ui.ForceReducedMotion = on; }));
                }
                // Разделы приложений для меню программы на полосе (<app>.menu) — раньше общих тем kapsula.*: kapsula.menu тоже раздел
                else if (topic != null && topic.EndsWith(".menu"))
                    window.Dispatcher.BeginInvoke(new Action(delegate { window.HubMenu(topic, data); }));
                else if (topic != null && (topic.StartsWith("kapsula.") || topic == "metla.bin"))
                    window.Dispatcher.BeginInvoke(new Action(delegate { window.HubState(topic, data); }));
            };
            // Хаб пропал — он уже не скажет, что состояний Kapsula больше нет
            link.OnStatus = delegate(bool on) { if (!on) window.Dispatcher.BeginInvoke(new Action(delegate { window.HubGone(); })); };
            // Семья — после своих обработчиков и до link.Start(): она добавляет к ним core.family, hub.apps и tray.run.
            // Changed приходит в потоке хаба, а решает окно — в своём.
            family = new Family(link, "dock", delegate { window.Dispatcher.BeginInvoke(new Action(delegate { window.Quit(); })); });   // «Закрыть» в трее core.txt
            family.Changed = delegate { window.Dispatcher.BeginInvoke(new Action(delegate { window.FamilyChanged(); })); };
        }

        // Темы дока и, для верхней полосы, её темы по §11 (TopBarRules.Topics: остров, погода, календарь, корзина, семья,
        // программы, разделы <app>.menu); общие с доком не повторяются — хаб получает каждую тему один раз
        internal static string[] Topics()
        {
            var topics = new List<string> { "hub.theme", "kapsula.media", "kapsula.weather", "kapsula.calendar", "kapsula.unread", "metla.bin" };
            foreach (string t in TopBarRules.Topics()) if (!topics.Contains(t)) topics.Add(t);
            return topics.ToArray();
        }

        public bool Online { get { return link.Online; } }

        // core.txt на связи и сказал, что сейчас у всех (core.family)
        public bool CoreOnline { get { return family.CoreOnline; } }
        // Впереди игра или видео на весь экран — по слову core.txt
        public bool Game { get { return family.Game; } }
        // «Не беспокоить», включённое в core.txt
        public bool Focus { get { return family.Focus; } }

        public void Start()
        {
            PublishFamily();
            link.Start();
            PublishSettings(true);
        }

        public void Stop() { link.Stop(); }

        // Просим core.txt показать окно — сразу на странице дока: настройки дока живут там
        public void ShowCore() { link.Command("core", "show", HubLink.Msg("page", FamilyRules.CorePage)); }

        // Пункты дока в общем трее core.txt. Зовётся из потока окна при каждой смене настроек и когда полоса взяла или
        // отдала свою горячую клавишу; одно и то же второй раз в хаб не уходит (это проверяет Family). Горячая клавиша у
        // дока одна — Ctrl+Alt+F2 верхней полосы (RegisterHotKey, не хук): включена, пока полоса на экране и сочетание
        // правда за ней (его могла занять другая программа).
        // «Перезапустить Проводник» не начался — core.txt получает причину, как и от кнопки на странице дока (settings.run).
        public void PublishFamily()
        {
            family.SetTray(FamilyRules.Tray(ShowCore, delegate
            {
                OnWindow(delegate { string no = window.RestartExplorer("из трея core.txt"); if (no != null) throw new Exception(no); });
            }));
            family.SetKeys(new List<KeyInfo>
            {
                new KeyInfo(TopBarRules.HotKeyId, TopBarRules.HotKeyLabel, KeyNames.Text(TopBarRules.HotKeyMods, TopBarRules.HotKeyVk), window.BarKeyOn)
            });
        }

        // Пункт трея приходит в потоке хаба: выполняем его в потоке окна и отвечаем core.txt, когда всё уже сделано
        void OnWindow(Action action)
        {
            Exception failed = null;
            window.Dispatcher.Invoke(new Action(delegate { try { action(); } catch (Exception e) { failed = e; } }));
            if (failed != null) throw failed;
        }

        // Кнопки музыки: prev, toggle, next → команды media.prev, media.toggle, media.next для kapsula.txt
        public void Media(string action) { link.Command("kapsula", "media." + action, null); }

        // Приложение other на связи и понимает команду command (по hub.apps)
        public bool Has(string other, string command) { return family.Has(other, command); }

        // Корзина: bin.open — открыть её в проводнике; show с page — страница metla.txt (bin, scan, startup)
        public void Metla(string command, Dictionary<string, object> args) { link.Command("metla", command, args); }

        // Верхняя полоса: просьба приложению to (menu.run с key, show у core.txt и metla.txt, переключатель smena.txt)
        public void Send(string to, string command, Dictionary<string, object> args) { link.Command(to, command, args); }

        // «Не беспокоить» для всей семьи (плитка быстрых настроек полосы). false — core.txt этого не умеет или его нет.
        public bool SetFocus(bool on) { return family.SetFocus(on, 0); }

        // Состояние уходит целиком и только когда изменилось (или если просили обязательно)
        public void PublishSettings(bool always)
        {
            var now = store.Describe();
            string text = new JavaScriptSerializer().Serialize(now);
            if (!always && text == lastSettings) return;
            lastSettings = text;
            link.State("dock.settings", now);
        }

        public static object[] Apps(List<DockItem> items)
        {
            var list = new List<object>();
            foreach (var i in items) list.Add(HubLink.Msg("name", i.Name, "path", i.Path, "running", i.Running));
            return list.ToArray();
        }

        public void PublishApps(List<DockItem> items)
        {
            object[] now = Apps(items);
            string text = new JavaScriptSerializer().Serialize(now);
            if (text == lastApps) return;
            lastApps = text;
            link.State("dock.apps", now);
        }

        // dock.widgets: какие виджеты сейчас в доке и на каких значках счётчики
        public static Dictionary<string, object> Widgets(List<string> shown, List<KeyValuePair<string, int>> badges)
        {
            var list = new List<object>();
            foreach (var b in badges) list.Add(HubLink.Msg("name", b.Key, "count", b.Value, "text", UnreadInfo.Text(b.Value)));
            return HubLink.Msg("shown", shown.ToArray(), "badges", list.ToArray());
        }

        public void PublishWidgets(List<string> shown, List<KeyValuePair<string, int>> badges)
        {
            var now = Widgets(shown, badges);
            string text = new JavaScriptSerializer().Serialize(now);
            if (text == lastWidgets) return;
            lastWidgets = text;
            link.State("dock.widgets", now);
        }

        // Приходит в фоновом потоке; настройку меняем в потоке окна
        object Command(string name, Dictionary<string, object> args, string from)
        {
            if (name == "test.quit")
            {
                window.Dispatcher.BeginInvoke(new Action(delegate { window.Quit(); }));
                return null;
            }
            Exception failed = null;
            object answer = null;
            window.Dispatcher.Invoke(new Action(delegate
            {
                try
                {
                    if (name == "test.state") { answer = window.TestState(); return; }
                    if (name == "test.shell")
                    {
                        // Будто Windows прислала сообщение об окне: { "event": "flash" | "activated" | "destroyed" | "created", "app"?: название }
                        object ev, app;
                        args.TryGetValue("event", out ev);
                        args.TryGetValue("app", out app);
                        answer = window.TestShell(ev as string, app as string);
                        return;
                    }
                    if (name == "test.act")
                    {
                        object widget, action;
                        args.TryGetValue("widget", out widget);
                        args.TryGetValue("action", out action);
                        // Корзина: action — open, clean, scan или startup; в ответе — что док отправил
                        if (widget as string == "bin")
                        {
                            string sent = window.BinAction(action as string);
                            if (sent == null) throw new Exception("такого пункта в меню корзины сейчас нет или он неактивен");
                            answer = HubLink.Msg("sent", sent);
                            return;
                        }
                        if (!window.WidgetAction(widget as string, action as string)) throw new Exception("такого виджета или действия сейчас нет");
                        return;
                    }
                    if (name == "settings.run")
                    {
                        // Кнопка «Перезапустить Проводник» на странице дока в core.txt — тот же перезапуск, что везде
                        // (ShellRestart): не начался — ответ, почему (уже идёт, был меньше минуты назад, Проводник
                        // остановлен core.txt)
                        object run;
                        args.TryGetValue("key", out run);
                        if (run as string != Store.RestartKey) throw new Exception("такой кнопки нет");
                        string no = window.RestartExplorer("кнопкой в core.txt");
                        if (no != null) throw new Exception(no);
                        return;
                    }
                    try
                    {
                        object key, value;
                        args.TryGetValue("key", out key);
                        args.TryGetValue("value", out value);
                        store.Apply(key as string, value);
                    }
                    finally { window.SettingsChanged(); }   // core.txt ждёт полную картину, даже если ничего не изменилось
                }
                catch (Exception e) { failed = e; }
            }));
            if (failed != null) throw failed;
            return answer;
        }
    }
}
