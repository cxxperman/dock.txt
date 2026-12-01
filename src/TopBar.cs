// dock.txt. TopBar.cs — верхняя полоса вместо панели задач Windows. По верху главного монитора, высота 32 точки,
// стекло (те же подложки, что у дока, Glass.cs), вид и движение частей панели задач Windows 11. Занимает своё место
// у Windows (AppBar сверху): развёрнутые окна начинаются под ней. С автоскрытием (topBarAutoHide) места не занимает:
// уезжает вверх и возвращается, когда курсор касается верхнего края экрана.
// Слева — кнопка семьи (меню core.txt и плитки питания) и значки программ дока: закреплённые и запущенные, с полоской
// снизу, как у Windows 11 (запущена — серая 6 точек, её окно впереди — цвета акцента 16 точек). Что не помещается до
// острова — за кнопкой «…». Посередине — вырез под остров kapsula.txt: там полосы нет совсем, щелчки проходят к острову.
// Ширину острова kapsula.txt сообщает через хаб (kapsula.island); без неё полоса находит его окно сама.
// Справа — значки трея (TrayHost.cs) со стрелкой «^», сеть, звук и батарея одной кнопкой (быстрые настройки) и часы
// в две строки (календарь). Пока полоса включена, дока внизу нет: значки и окна знает DockWindow, полоса их показывает
// и зовёт его по щелчку (BarClick, BarAct, BarMove…). По умолчанию выключена (настройка topBar).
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
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DevTxt.DockApp
{
    // Строка меню полосы: подпись, что делает (Act), доступна ли; Line — черта, Caption — подпись раздела;
    // Confirm — опасное действие: выполняется со второго нажатия, после первого строка спрашивает Confirm.
    // Glyph — значок плитки (Segoe Fluent Icons) для плиток питания.
    class BarRow
    {
        public string Label, Act, Confirm, Glyph;
        public bool Enabled, Line, Caption, Check;
    }

    // Раздел меню программы, который прислало наше приложение (<app>.menu, hub/PROTOCOL.md):
    // для каких процессов он и его пункты (ключ → menu.run)
    class MenuSection
    {
        public string App, Title;
        public readonly List<string> Processes = new List<string>();
        public readonly List<BarRow> Items = new List<BarRow>();
    }

    // Значок программы на полосе: что о нём знает полоса. Собирает DockWindow из своих значков (BarItems).
    class BarItem
    {
        public DockItem Item;
        public string Key = "", Name = "";
        public bool Pinned, Running, Active, Flashing;
        public int Windows;
        public int Unread;   // непрочитанное из kapsula.unread: 0 — нет, −1 — есть, но сколько — неизвестно (точка)

        public string Sig { get { return Key + ":" + Name + ":" + (Pinned ? "p" : "") + (Running ? "r" : "") + (Active ? "a" : "") + (Flashing ? "f" : "") + Windows + "u" + Unread; } }
    }

    // Что ещё показывает правая часть полосы — из хаба: погода и сегодняшние события kapsula.txt, корзина metla.txt.
    // Собирает DockWindow (BarExtras); музыки здесь нет — её показывает остров.
    class BarExtras
    {
        public WeatherInfo Weather;     // null — kapsula.txt не на связи или погоды нет: кнопки нет
        public CalendarInfo Calendar;   // null — событий не знаем
        public bool Bin;                // кнопка корзины есть — по тому же правилу, что бак в доке (BinRules.Visible)
        public BinInfo BinData;         // что в корзине; null — metla.txt не на связи

        public string Signature
        {
            get
            {
                var sb = new StringBuilder();
                if (Weather != null) sb.Append(Weather.TempText).Append(Weather.Icon).Append(Weather.Text).Append(Weather.City);
                sb.Append('|');
                if (Calendar != null) foreach (CalendarEvent e in Calendar.Events) sb.Append(e.Start).Append(e.End).Append(e.AllDay).Append(e.Title).Append(';');
                sb.Append('|').Append(Bin).Append(BinData == null ? "-" : BinData.Count + ":" + BinData.Bytes);
                return sb.ToString();
            }
        }
    }

    // Что знает меню значка (правый щелчок): окна программы по заголовкам и что с ней можно сделать
    class BarItemInfo
    {
        public string Name = "";
        public bool CanPin, Pinned, Running, Store;
        public readonly List<string> Titles = new List<string>();
        public int Active = -1;   // какое из окон впереди; −1 — ни одно
    }

    // Что показывает правая часть полосы
    class TopBarState
    {
        public bool HasVolume, Muted, NetUp, Wireless;
        public double Volume;
        public BatteryInfo Battery = BatteryInfo.From(0, 255, 255);
        public double Island = TopBarRules.IslandDefault;
        public double IslandCenter;   // сдвиг середины острова от середины полосы, точки WPF (0 — посередине)
        public DateTime Now;

        public string Signature
        {
            get
            {
                return HasVolume + "|" + VolumeMath.Percent(Volume) + Muted + "|" + NetUp + Wireless + "|" + Battery.Signature
                    + "|" + Island.ToString(CultureInfo.InvariantCulture) + ":" + IslandCenter.ToString(CultureInfo.InvariantCulture) + "|" + Now.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);
            }
        }
    }

    // Что показывают быстрые настройки
    class QuickState
    {
        public bool NetUp, Wireless, HasVolume, Muted, Focus, FocusReal;
        public double Volume;
        public BatteryInfo Battery = BatteryInfo.From(0, 255, 255);
    }

    // ───────── Движение Windows 11 ─────────
    // cubic-bezier(x1, y1, x2, y2), как в CSS. WPF такой кривой не знает — считаем её сами: X(t) ищется делением
    // пополам (у этих кривых она монотонна), ответ — Y(t). Fluent (0, 0, 0, 1) — резкий старт и долгое торможение:
    // так Windows 11 двигает всё, что появляется; Exit (1, 0, 1, 1) — разгон для того, что уходит.
    class Bezier : IEasingFunction
    {
        readonly double x1, y1, x2, y2;
        public static readonly Bezier Fluent = new Bezier(0, 0, 0, 1), Exit = new Bezier(1, 0, 1, 1);

        public Bezier(double x1, double y1, double x2, double y2) { this.x1 = x1; this.y1 = y1; this.x2 = x2; this.y2 = y2; }

        static double Curve(double a, double b, double t) { double u = 1 - t; return 3 * u * u * t * a + 3 * u * t * t * b + t * t * t; }

        public double Ease(double x)
        {
            if (double.IsNaN(x) || x <= 0) return 0;
            if (x >= 1) return 1;
            double lo = 0, hi = 1;
            for (int i = 0; i < 48; i++)
            {
                double t = (lo + hi) / 2;
                if (Curve(x1, x2, t) < x) lo = t; else hi = t;
            }
            return Curve(y1, y2, (lo + hi) / 2);
        }
    }

    static class Fluent
    {
        // Наведение и нажатие — 83 мс; полоска под значком и появление значка — 167; меню и панели: движение 250,
        // проявление 167, уход 167; сама полоса выезжает сверху за 333
        public const int HoverMs = Tokens.Motion.PressMs, PillMs = Tokens.Motion.FastMs, MoveMs = Tokens.Motion.BaseMs, FadeMs = Tokens.Motion.FastMs,
            LeaveMs = Tokens.Motion.FastMs, BarMs = Tokens.Motion.SlowMs;
        public const double Rise = 8;   // на сколько точек панель выезжает из-под полосы

        public static TimeSpan Ms(int ms) { return TimeSpan.FromMilliseconds(ms); }

        public static DoubleAnimation To(double to, int ms) { return new DoubleAnimation(to, Ms(ms)) { EasingFunction = Bezier.Fluent }; }

        // ───────── Меню и панели под полосой ─────────
        // Открытие: растёт из кнопки, по которой щёлкнули, от верхнего края (0,96 → 1), выезжает на Rise точек из-под
        // полосы (окно меню начинается у её нижнего края и срезает то, что выше) и проявляется — 250 / 167 мс.
        // Переход на соседнее меню, пока одно открыто (как в строке меню Mac), — без выезда и роста: прежнее исчезает
        // сразу, новое проявляется за 83 мс. Закрытие тише и быстрее открытия: только гаснет за 83 мс, как меню kit.txt.
        public const double Grow = 0.96;
        public const int SwapMs = Tokens.Motion.PressMs, OutMs = Tokens.Motion.PressMs;

        // Поза меню через ms после начала: прозрачность, сдвиг по вертикали и масштаб (без окон — для --selftest и --at)
        public static void Pose(double ms, bool swap, out double opacity, out double dy, out double scale)
        {
            if (double.IsNaN(ms) || ms < 0) ms = 0;
            if (swap) { opacity = Bezier.Fluent.Ease(ms / SwapMs); dy = 0; scale = 1; return; }
            double m = Bezier.Fluent.Ease(ms / MoveMs);
            opacity = Bezier.Fluent.Ease(ms / FadeMs);
            dy = -Rise * (1 - m);
            scale = Grow + (1 - Grow) * m;
        }

        // Откуда растёт меню: середина кнопки (anchor, точки экрана) в долях ширины видимой панели от её левого края
        public static double Origin(double anchor, double boxLeft, double boxWidth)
        {
            if (double.IsNaN(anchor) || double.IsNaN(boxLeft) || !(boxWidth > 0)) return 0.5;
            return Math.Max(0, Math.Min(1, (anchor - boxLeft) / boxWidth));
        }

        // До показа окна: меню ещё прозрачное, чтобы первый кадр не мелькнул целиком на месте
        public static void Prepare(FrameworkElement e)
        {
            e.BeginAnimation(UIElement.OpacityProperty, null);
            e.Opacity = Ui.ReducedMotion ? 1 : 0;
        }

        public static void Enter(FrameworkElement e, double originX, bool swap) { Enter(e, originX, swap, false); }

        // up — меню над «Панелью»: растёт от нижнего края и выезжает вверх из-за неё
        public static void Enter(FrameworkElement e, double originX, bool swap, bool up)
        {
            if (!Ui.Live(e)) { e.BeginAnimation(UIElement.OpacityProperty, null); e.Opacity = 1; e.RenderTransform = null; return; }
            double rise = up ? Rise : -Rise;
            if (swap)
            {
                e.RenderTransform = null;
                e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Ms(SwapMs)) { EasingFunction = Bezier.Fluent });
                return;
            }
            var grow = new ScaleTransform(Grow, Grow);
            var shift = new TranslateTransform(0, rise);
            e.RenderTransformOrigin = new Point(originX, up ? 1 : 0);
            e.RenderTransform = new TransformGroup { Children = { grow, shift } };
            var size = new DoubleAnimation(Grow, 1, Ms(MoveMs)) { EasingFunction = Bezier.Fluent };
            grow.BeginAnimation(ScaleTransform.ScaleXProperty, size);
            grow.BeginAnimation(ScaleTransform.ScaleYProperty, size);
            shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(rise, 0, Ms(MoveMs)) { EasingFunction = Bezier.Fluent });
            e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Ms(FadeMs)) { EasingFunction = Bezier.Fluent });
        }

        // Уход: гаснет от того, что сейчас (меню могли закрыть, не дав ему проявиться), за 83 мс; потом done
        public static void Leave(FrameworkElement e, Action done)
        {
            if (!Ui.Live(e)) { if (done != null) done(); return; }
            var fade = new DoubleAnimation(0, Ms(OutMs));
            if (done != null) fade.Completed += delegate { done(); };
            e.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        // Для снимка (--at N): меню застыло через N мс после начала открытия
        public static void Freeze(FrameworkElement e, double originX, double ms, bool swap) { Freeze(e, originX, ms, swap, false); }

        public static void Freeze(FrameworkElement e, double originX, double ms, bool swap, bool up)
        {
            double o, dy, s;
            Pose(ms, swap, out o, out dy, out s);
            if (up) dy = -dy;
            e.BeginAnimation(UIElement.OpacityProperty, null);
            e.Opacity = o;
            e.RenderTransformOrigin = new Point(originX, up ? 1 : 0);
            e.RenderTransform = new TransformGroup { Children = { new ScaleTransform(s, s), new TranslateTransform(0, dy) } };
        }
    }

    // Цвет акцента Windows для полоски под значком окна впереди. В тёмной теме Windows 11 рисует её «светлым-2»
    // оттенком акцента (AccentPalette, второй цвет), без палитры — сам акцент (DWM AccentColor), без него — #4CC2FF.
    static class BarAccent
    {
        // В светлой теме Windows 11 берёт оттенок темнее — «тёмный-1» (AccentPalette, пятый цвет), без палитры — сам
        // акцент, без него — #005FB8
        public static readonly Color Fallback = Color.FromRgb(0x4C, 0xC2, 0xFF), LightFallback = Color.FromRgb(0x00, 0x5F, 0xB8);
        public static readonly SolidColorBrush Brush = new SolidColorBrush(Fallback);

        // palette — AccentPalette (по 4 байта RGBA на цвет), accent — AccentColor (ABGR)
        public static Color Pick(byte[] palette, object accent) { return Pick(palette, accent, false); }

        public static Color Pick(byte[] palette, object accent, bool light)
        {
            if (light && palette != null && palette.Length >= 20) return Color.FromRgb(palette[16], palette[17], palette[18]);
            if (!light && palette != null && palette.Length >= 8) return Color.FromRgb(palette[4], palette[5], palette[6]);
            if (accent is int)
            {
                uint abgr = unchecked((uint)(int)accent);
                return Color.FromRgb((byte)(abgr & 0xFF), (byte)((abgr >> 8) & 0xFF), (byte)((abgr >> 16) & 0xFF));
            }
            return light ? LightFallback : Fallback;
        }

        // true — цвет сменился
        public static bool Refresh()
        {
            byte[] palette = null;
            object accent = null;
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent")) if (k != null) palette = k.GetValue("AccentPalette") as byte[]; } catch { }
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM")) if (k != null) accent = k.GetValue("AccentColor"); } catch { }
            Color c = Pick(palette, accent, BarTheme.Light);
            if (Brush.Color == c) return false;
            Brush.Color = c;
            return true;
        }

        // Текст на заливке акцентом (включённая плитка быстрых настроек, счётчик на значке)
        public static Brush Text { get { return Ui.Solid(Ui.OnColor(Brush.Color)); } }
    }

    // ───────── Светлая и тёмная полоса ─────────
    // Полоса следует теме панели задач Windows (SystemUsesLightTheme): светлая — как светлая панель задач Windows 11
    // (светлый акрил, почти чёрные значки, подсветка — чёрный 6 %, панели #F3F3F3 с кромкой чёрный 7 %), тёмная — как
    // была. Кисти полосы — свои и живые: при смене темы перекрашиваются на месте. Остров kapsula.txt остаётся чёрным.
    // Меню (PopMenu из kit.txt) и панель окон рисуются общими кистями Ui — пока полоса есть, они в её теме (Attach);
    // на время меню приложений дока они снова тёмные (HoldDark): оно задумано тёмным оверлеем.
    static class BarTheme
    {
        public static bool Light { get; private set; }
        public static event Action Changed;

        public static readonly SolidColorBrush Label, Label2, Label3, Separator, Rim, Menu, Tint, Solid, Footer, Tile, Thumb, Handle;
        static readonly List<KeyValuePair<SolidColorBrush, string>> live = new List<KeyValuePair<SolidColorBrush, string>>();
        static readonly List<WeakReference> hovers = new List<WeakReference>();

        static BarTheme()
        {
            Label = Make("label"); Label2 = Make("label2"); Label3 = Make("label3"); Separator = Make("separator"); Rim = Make("rim");
            Menu = Make("menu"); Tint = Make("tint"); Solid = Make("solid"); Footer = Make("footer"); Tile = Make("tile"); Thumb = Make("thumb"); Handle = Make("handle");
        }

        static SolidColorBrush Make(string role)
        {
            var b = new SolidColorBrush(Of(role, false));
            live.Add(new KeyValuePair<SolidColorBrush, string>(b, role));
            return b;
        }

        // Цвета полосы по теме — без окон, проверяются --selftest
        public static Color Of(string role, bool light)
        {
            switch (role)
            {
                case "label": return light ? Tokens.Light.Label : Tokens.Dark.Label;
                case "label2": return light ? Tokens.Light.Label2 : Tokens.Dark.Label2;
                case "label3": return light ? Tokens.Light.Label3 : Tokens.Dark.Label3;
                case "separator": return light ? Color.FromArgb(0x14, 0, 0, 0) : Tokens.Dark.Separator;
                case "rim": return light ? Color.FromArgb(0x12, 0, 0, 0) : Tokens.GlassDark.RimColors[0];       // кромка панелей: чёрный 7 %
                case "menu": return light ? Color.FromArgb(0xF7, 0xF3, 0xF3, 0xF3) : Tokens.Dark.Menu;            // панели и меню под полосой
                case "tint": return light ? Ui.Alpha(Tokens.Light.Bg, 0.62) : Ui.Alpha(Tokens.Dark.Bg, 0.45);    // полоса над акрилом
                case "solid": return light ? Color.FromRgb(0xEE, 0xEE, 0xEE) : Tokens.Dark.Bg;                    // полоса без прозрачности
                case "hover": return light ? Colors.Black : Colors.White;                                          // подсветка: прозрачность даёт кнопка
                case "pill": return light ? Ui.Alpha(Colors.Black, 0.45) : Ui.Alpha(Colors.White, TopBarRules.PillGrey);
                case "footer": return light ? Ui.Alpha(Colors.Black, 0.03) : Ui.Alpha(Colors.Black, 0.18);
                case "tile": return light ? Ui.Alpha(Colors.White, 0.7) : Ui.Alpha(Colors.White, TopBarRules.HoverAlpha);
                case "thumb": return light ? Colors.White : Color.FromRgb(0x45, 0x45, 0x45);
                case "handle": return light ? Ui.Alpha(Colors.Black, 0.32) : Ui.Alpha(Colors.White, 0.5);      // ручка свёрнутой «Панели»
                case "glass": return light ? Ui.Alpha(Tokens.Light.Bg, 0.2) : Ui.Alpha(Tokens.Dark.Bg, 0.2);       // тонировка акрила подложки
                case "fill": return light ? Ui.Alpha(Colors.Black, 0.05) : Tokens.Dark.Fill;                      // подсветка строк меню и карточек окон
                case "press": return light ? Ui.Alpha(Colors.Black, 0.03) : Tokens.Dark.FillPress;
            }
            return Colors.Transparent;
        }

        public static double Shadow { get { return Light ? 0.2 : 0.4; } }

        // Подложка кнопки под курсором: прозрачность (0 — не видна) ставит кнопка, цвет — тема
        public static SolidColorBrush Hover()
        {
            var b = new SolidColorBrush(Of("hover", Light)) { Opacity = 0 };
            lock (hovers)
            {
                if (hovers.Count > 64) hovers.RemoveAll(delegate(WeakReference w) { return !w.IsAlive; });
                hovers.Add(new WeakReference(b));
            }
            return b;
        }

        // Тема панели задач Windows: true — светлая
        public static bool SystemLight()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k != null ? k.GetValue("SystemUsesLightTheme") : null;
                    return v is int && (int)v == 1;
                }
            }
            catch { return false; }
        }

        // true — тема сменилась: всё перекрашено, акцент взят заново
        public static bool Set(bool light)
        {
            if (light == Light) return false;
            Light = light;
            foreach (var kv in live) kv.Key.Color = Of(kv.Value, light);
            Color h = Of("hover", light);
            lock (hovers)
            {
                hovers.RemoveAll(delegate(WeakReference w) { return !w.IsAlive; });
                foreach (WeakReference w in hovers) { var b = w.Target as SolidColorBrush; if (b != null && !b.IsFrozen) b.Color = h; }
            }
            BarAccent.Refresh();
            SyncGlobal();
            if (Changed != null) Changed();
            return true;
        }

        static bool attached;
        static int dark;

        // Полоса появилась (true) или ушла: общие кисти Ui — в её теме или снова тёмные, как у дока
        public static void Attach(bool on) { attached = on; SyncGlobal(); }

        // Меню приложений дока открыто — общие кисти на это время тёмные
        public static void HoldDark(bool on) { dark = Math.Max(0, dark + (on ? 1 : -1)); SyncGlobal(); }

        static void SyncGlobal()
        {
            bool want = attached && Light && dark == 0;
            if (Ui.Light != want) Ui.ApplyTheme(want);
            // Подсветка строк меню у светлой темы kit.txt — белая (для карточек на сером): на светлой панели её не видно
            Paint(Ui.Fill, Of("fill", want));
            Paint(Ui.Press, Of("press", want));
        }

        static void Paint(Brush b, Color c) { var s = b as SolidColorBrush; if (s != null && !s.IsFrozen && s.Color != c) s.Color = c; }
    }

    // ───────── Правила (без окон и Windows; целиком проверяются --selftest) ─────────
    static class TopBarRules
    {
        public const double HeightDip = 32, IslandDefault = 200, IslandMin = 60, IslandShare = 0.6;
        // Значок программы: картинка 20 точек в ячейке 36×28; полоска снизу толщиной 3 — 6 у запущенной, 16 у окна впереди
        public const double CellW = 36, CellH = 28, IconPx = 20, PillH = 3, PillRun = 6, PillActive = 16, MoreW = 36, PressScale = 0.9;
        public const double HoverAlpha = 0.06, PressAlpha = 0.04, PillGrey = 0.55;
        // «Панель» (развёрнутая, 48 точек): ячейка 44×40, значок 24, кнопки высотой 40, нажатый значок сжимается до 0,88
        public const double PanelCellW = 44, PanelCellH = 40, PanelIconPx = 24, PanelPressScale = 0.88;
        public const int MaxHubItems = 8, MaxLabel = 48, ConfirmSeconds = 4, HideAfterMs = 700, TitleChars = 38;
        public const string IslandTopic = "kapsula.island", MenuRun = "menu.run";
        // Чьи <app>.menu слушает полоса: шаблона «*.menu» у хаба нет, поэтому — все наши приложения по имени
        public static readonly string[] MenuApps = { "core", "kapsula", "aura", "maska", "arkada", "smena", "metla" };
        // Эти виджеты переезжают из дока в полосу: пока она включена, в доке их нет
        public static readonly string[] MovedWidgets = { "widgetClock", "widgetVolume", "widgetBattery" };

        // Значки Windows 11 (Segoe Fluent Icons; на Windows 10 — те же коды в Segoe MDL2 Assets)
        public const string GlyphWifi = "\uE701", GlyphEthernet = "\uE839", GlyphOffline = "\uE774", GlyphBluetooth = "\uE702", GlyphQuiet = "\uE7ED",
            GlyphGear = "\uE713", GlyphChevronUp = "\uE70E", GlyphChevronDown = "\uE70D", GlyphMore = "\uE712", GlyphLock = "\uE72E", GlyphSleep = "\uE708",
            GlyphRestart = "\uE777", GlyphPower = "\uE7E8", GlyphMute = "\uE74F", GlyphBell = "\uEA8F";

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

        // Высота в точках экрана: 32 точки WPF на масштаб, с округлением вверх
        public static int Height(double scale) { return AppBarRules.Height(HeightDip, scale); }

        // Сколько места сверху просить у Windows: с автоскрытием — нисколько (полоса тогда ложится поверх окон)
        public static int Reserve(bool autoHide, int height) { return autoHide ? 0 : Math.Max(0, height); }

        // Автоскрытие: hidden — полоса сейчас спрятана; atEdge — курсор у самого верхнего края; over — над полосой;
        // busy — открыто её меню или панель, несут значок; outsideMs — сколько курсор уже не над ней. Ответ — прятать ли.
        public static bool AutoHide(bool hidden, bool atEdge, bool over, bool busy, long outsideMs)
        {
            if (busy) return false;
            if (hidden) return !atEdge;
            if (over) return false;
            return outsideMs >= HideAfterMs;
        }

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

        // Без kapsula.island полоса находит окно острова сама (IslandProbe): к самому острову — запас по 8 точек с боков
        // («уши», как их добавляет kapsula.txt к ширине, которую шлёт)
        public const double IslandEar = 8;

        // Строка точек окна острова (ARGB): где сам остров — первая и последняя не прозрачная и не чёрная точка
        // (прозрачное поле вокруг острова при снимке окна выходит чёрным). false — острова не видно (или он уже 20 точек).
        public static bool IslandRun(int[] row, out int first, out int last)
        {
            first = last = -1;
            if (row == null) return false;
            for (int i = 0; i < row.Length; i++)
            {
                int c = row[i];
                int a = (c >> 24) & 0xFF, r = (c >> 16) & 0xFF, g = (c >> 8) & 0xFF, b = c & 0xFF;
                if (a == 0 || Math.Max(r, Math.Max(g, b)) <= 8) continue;
                if (first < 0) first = i;
                last = i;
            }
            return first >= 0 && last - first >= 20;
        }

        // Остров от left до right (точки экрана, right — за последней точкой) над полосой bar → ширина выреза с запасом
        // и сдвиг его середины от середины полосы, в точках WPF
        public static void IslandFrom(int left, int right, PxRect bar, double scale, out double width, out double center)
        {
            if (double.IsNaN(scale) || scale <= 0) scale = 1;
            width = Math.Max(0, right - left) / scale + 2 * IslandEar;
            center = ((left + right) / 2.0 - (bar.L + bar.R) / 2.0) / scale;
        }

        // Сколько места у содержимого слева и справа от выреза шириной notch, середина которого сдвинута на center от
        // середины полосы. Стекло этим не режется: оно сплошное во всю ширину, вырез только держит середину пустой для
        // острова. Вырез не уходит за края полосы.
        public static void Panes(double bar, double notch, double center, out double left, out double right)
        {
            if (double.IsNaN(bar) || bar <= 0) { left = right = 0; return; }
            notch = Math.Max(0, Math.Min(bar, notch));
            double half = notch / 2, c = bar / 2 + (double.IsNaN(center) ? 0 : center);
            c = Math.Max(half, Math.Min(bar - half, c));
            left = Math.Max(0, c - half);
            right = Math.Max(0, bar - c - half);
        }

        // Подложка-стекло под полосой от l до r (точки экрана): одна, во всю ширину, вместе с местом за островом. Где за
        // краем нет другого монитора — уходит за край на ear точек, чтобы её скруглённых углов не было видно.
        public static void GlassSpan(int l, int r, bool openLeft, bool openRight, int ear, out int x, out int width)
        {
            x = openLeft ? l - ear : l;
            width = Math.Max(0, (openRight ? r + ear : r) - x);
        }

        // Полоска под значком, как у Windows 11: не запущена — нет; запущена — 6 точек; её окно впереди — 16
        public static double Pill(bool running, bool active) { return !running ? 0 : active ? PillActive : PillRun; }

        // Сколько значков из count влезает в room точек по cell: не все — остальные за кнопкой «…» шириной more
        public static int Split(int count, double room, double cell, double more)
        {
            if (count <= 0) return 0;
            if (double.IsNaN(room) || double.IsPositiveInfinity(room) || count * cell <= room + 0.01) return count;
            return Math.Max(0, Math.Min(count, (int)Math.Floor((room - more + 0.01) / cell)));
        }

        // Часы в две строки, как у Windows 11: «12:40» над «27.11.2026»
        public static string Time(DateTime t) { return t.ToString("H:mm", CultureInfo.InvariantCulture); }
        public static string Date(DateTime t) { return t.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture); }

        // Подпись под часами: «пятница, 27 ноября 2026»
        public static string ClockTip(DateTime t) { return t.ToString("dddd, d MMMM yyyy", new CultureInfo("ru-RU")); }

        // Месяц для календаря: 42 дня (шесть недель с понедельника), первый — понедельник на неделе первого числа
        public static DateTime[] Month(int year, int month)
        {
            var first = new DateTime(year, month, 1);
            int back = ((int)first.DayOfWeek + 6) % 7;   // сколько дней от понедельника
            var days = new DateTime[42];
            for (int i = 0; i < 42; i++) days[i] = first.AddDays(i - back);
            return days;
        }

        public static string NetGlyph(bool up, bool wireless) { return !up ? GlyphOffline : wireless ? GlyphWifi : GlyphEthernet; }

        // Звук: выключен — динамик с крестиком; иначе — по громкости, от «без волн» до трёх волн
        public static string VolumeGlyph(double level, bool muted)
        {
            if (muted) return GlyphMute;
            int p = VolumeMath.Percent(level);
            return p == 0 ? "\uE992" : p < 34 ? "\uE993" : p < 67 ? "\uE994" : "\uE995";
        }

        // Батарея по десяткам процентов (Battery0…Battery10, при зарядке — BatteryCharging)
        public static string BatteryGlyph(int percent, bool charging)
        {
            int n = (int)Math.Round(Math.Max(0, Math.Min(100, percent)) / 10.0, MidpointRounding.AwayFromZero);
            if (charging) return n >= 9 ? "\uE83E" : ((char)(0xE85A + n)).ToString();
            return n >= 10 ? "\uE83F" : ((char)(0xE850 + n)).ToString();
        }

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

        // Раздел для процесса (имя без .exe); null — ничей. Если на процесс претендуют двое — по имени приложения.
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

        // Меню кнопки семьи. core — core.txt откроется (на связи с командой show или установлен), metla — metla.txt
        // на связи и понимает show. Питание — плитками под меню (PowerTiles).
        public static List<BarRow> CoreRows(bool core, bool metla)
        {
            return new List<BarRow>
            {
                Row("Приложения dev.txt…", "apps", core),
                Row("Уборка компьютера…", "metla", metla),
                Line(),
                Row("Параметры Windows", "settings", true),
                Row("Диспетчер задач", "taskmgr", true)
            };
        }

        // Плитки питания внизу меню семьи. Перезагрузка и выключение — со второго нажатия, как в меню приложений дока.
        public static List<BarRow> PowerTiles()
        {
            return new List<BarRow>
            {
                new BarRow { Label = "Блокировка", Act = "session:lock", Enabled = true, Glyph = GlyphLock },
                new BarRow { Label = "Сон", Act = "session:sleep", Enabled = true, Glyph = GlyphSleep },
                new BarRow { Label = "Перезагрузка", Act = "session:restart", Enabled = true, Glyph = GlyphRestart, Confirm = SessionRules.Confirm("restart") },
                new BarRow { Label = "Выключение", Act = "session:shutdown", Enabled = true, Glyph = GlyphPower, Confirm = SessionRules.Confirm("shutdown") }
            };
        }

        // Правый щелчок по значку: сверху — раздел нашего приложения из хаба (<app>.menu, как список переходов Windows),
        // потом окна программы (если их несколько), потом то же, что в меню значка дока: открыть ещё, папка, закрепить,
        // закрыть. «win:N» — вывести вперёд окно N.
        public static List<BarRow> ItemRows(BarItemInfo info, MenuSection section)
        {
            var rows = new List<BarRow>();
            if (section != null && section.Items.Count > 0)
            {
                rows.Add(new BarRow { Caption = true, Label = section.Title });
                rows.AddRange(section.Items);
                rows.Add(Line());
            }
            if (info.Titles.Count > 1)
            {
                rows.Add(new BarRow { Caption = true, Label = "Окна" });
                for (int i = 0; i < info.Titles.Count; i++)
                {
                    string t = Logic.Shorten(info.Titles[i], TitleChars);
                    rows.Add(new BarRow { Label = t.Length > 0 ? t : info.Name, Act = "win:" + i, Enabled = true, Check = i == info.Active });
                }
                rows.Add(Line());
            }
            if (info.CanPin)
            {
                rows.Add(Row(info.Running ? "Новое окно" : "Открыть", "new", true));
                if (!info.Store) rows.Add(Row("Показать в папке", "reveal", true));
            }
            rows.Add(info.Pinned ? Row("Открепить от панели", "unpin", true) : Row("Закрепить на панели", "pin", info.CanPin));
            if (info.Titles.Count == 1) rows.Add(Row("Закрыть окно", "close", true));
            else if (info.Titles.Count > 1) rows.Add(Row("Закрыть все окна", "closeall", true));
            return rows;
        }

        // Размер пикселя значка семьи, в точках WPF: целое число точек экрана, чтобы пиксели были ровными
        public static double Pixel(double scale)
        {
            if (double.IsNaN(scale) || scale <= 0) scale = 1;
            return Math.Max(1, Math.Round(scale * 1.4, MidpointRounding.AwayFromZero)) / scale;
        }

        public static string NetTip(bool up, bool wireless) { return !up ? "Нет подключения к сети" : wireless ? "Wi-Fi: подключено" : "Сеть: подключено"; }

        // ───────── Погода, непрочитанное, события, корзина, файлы над значком ─────────
        public const string GlyphBin = "\uE74D", GlyphWidgets = "\uE753", GlyphCalendar = "\uE787";
        public const int MaxWord = 14, AgendaMax = 4, DragHoverMs = 500, BadgeMs = Tokens.Motion.FastMs;

        // Кнопка погоды есть, только пока kapsula.txt прислала погоду
        public static bool WeatherShown(WeatherInfo w) { return w != null; }

        // «+3°», «−12°», «0°» — как в доке
        public static string WeatherTemp(WeatherInfo w) { return w == null ? "" : w.TempText; }

        // Короткое слово рядом с температурой: «Снег»; длинное — с «…», нет — пусто
        public static string WeatherWord(WeatherInfo w)
        {
            if (w == null || string.IsNullOrEmpty(w.Text)) return "";
            string t = Cut(w.Text, MaxWord);
            return char.ToUpper(t[0], CultureInfo.CurrentCulture) + t.Substring(1);
        }

        // Счётчик на значке, как у Windows 11: до 99 — число, больше — «99+»; −1 — точка без числа (""); нет — null
        public static string BadgeText(int count)
        {
            if (count == -1) return "";
            if (count <= 0) return null;
            return count > 99 ? "99+" : count.ToString(CultureInfo.InvariantCulture);
        }

        // Сколько непрочитанного у программы с таким файлом: то же правило, что у счётчиков дока (UnreadInfo.For)
        public static int Unread(UnreadInfo u, string exe, bool on) { return u == null || !on ? 0 : u.For(exe); }

        // События под календарём: то, что сегодня ещё не кончилось, не больше четырёх
        public static List<CalendarEvent> Agenda(CalendarInfo c, DateTime now)
        {
            var list = new List<CalendarEvent>();
            if (c == null) return list;
            foreach (CalendarEvent e in c.Remaining(now.Hour * 60 + now.Minute)) { if (list.Count == AgendaMax) break; list.Add(e); }
            return list;
        }

        // Время события в списке: «весь день», «14:00–15:30» или «14:00»
        public static string AgendaTime(CalendarEvent e)
        {
            if (e == null) return "";
            if (e.AllDay) return "весь день";
            return e.End.Length > 0 && e.End != e.Start ? e.Start + "–" + e.End : e.Start;
        }

        // Корзина: полная — значок с точкой; подпись — как у бака дока
        public static bool BinFull(BinInfo b) { return b != null && b.Count > 0; }

        // Несут файлы над значком программы и задержались на 500 мс: одно окно — вывести его вперёд (свёрнутое — развернуть),
        // несколько — панель с окнами (задержка над карточкой выводит её окно), не запущена — ничего
        public static string DragAction(bool running, int windows)
        {
            if (!running || windows <= 0) return "none";
            return windows == 1 ? "activate" : "preview";
        }

        // Меню и панели кнопок полосы, между которыми можно перейти наведением, пока одно из них открыто (как в строке
        // меню Mac). Меню значков, корзины и полосы (правый щелчок) так не переключаются.
        static readonly string[] Switchable = { "family", "apps", "tray", "system", "clock", "weather" };

        public static bool HoverSwitch(string open, string over)
        {
            return open != null && over != null && open != over && Array.IndexOf(Switchable, open) >= 0 && Array.IndexOf(Switchable, over) >= 0;
        }

        // Вырез не дёргается от ширины острова, найденной с точностью до точки: меньше полуточки — не движение
        public const double NotchStep = 0.5;
    }

    // Задержка над значком, пока несут файлы: срабатывает один раз, через DragHoverMs после того, как курсор встал на
    // значок; ушёл на другой — отсчёт заново, ушёл с полосы (null) — ничего
    class DragDwell
    {
        string key;
        long at;
        bool done;

        public string Key { get { return key; } }

        public void Move(string k, long now)
        {
            if (k == key) return;
            key = k; at = now; done = false;
        }

        public string Due(long now)
        {
            if (key == null || done || now - at < TopBarRules.DragHoverMs) return null;
            done = true;
            return key;
        }
    }

    // ───────── Пиксельный зверёк core.txt — только на кнопке семьи; системные значки — шрифтом Windows ─────────
    static class BarGlyphs
    {
        static readonly Brush eye = Ui.Solid(Color.FromRgb(0x1A, 0x1A, 0x1E)), brand = Ui.Solid(Tokens.Palette.Brand);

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
            var canvas = new Canvas { Width = width * px, Height = rows.Length * px, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, SnapsToDevicePixels = true };
            foreach (var kv in parts) canvas.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse(kv.Value.ToString()), Fill = kv.Key });
            RenderOptions.SetEdgeMode(canvas, EdgeMode.Aliased);   // пиксели — квадратами, без размытых краёв
            return canvas;
        }

        public static FrameworkElement Core(double px) { return Pixels(TopBarRules.CoreSprite, px, delegate(char c) { return c == 'E' ? eye : brand; }); }

        // Значок шрифтом Segoe Fluent Icons (на Windows 10 — Segoe MDL2 Assets)
        public static TextBlock Icon(string glyph, double size, Brush color)
        {
            return new TextBlock
            {
                Text = glyph, FontFamily = Ui.IconFont, FontSize = size, Foreground = color, VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, IsHitTestVisible = false
            };
        }

        public static TextBlock Text(string text, double size, Brush color)
        {
            var t = new TextBlock { Text = text, FontSize = size, Foreground = color, FontFamily = Ui.TextFont, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            TextOptions.SetTextFormattingMode(t, TextFormattingMode.Ideal);
            return t;
        }

        // Плавно к прозрачности кисти to (подсветка под курсором, нажатие)
        public static void Shade(SolidColorBrush brush, double to, UIElement owner)
        {
            if (brush == null || brush.IsFrozen) return;
            if (!Ui.Live(owner)) { brush.BeginAnimation(Brush.OpacityProperty, null); brush.Opacity = to; return; }
            brush.BeginAnimation(Brush.OpacityProperty, Fluent.To(to, Fluent.HoverMs));
        }
    }

    // ───────── Значок программы на полосе ─────────
    // Ячейка 36×28 со скруглением 4: подсветка под курсором (белый 6 %), нажатие (4 % и значок сжимается до 0,9),
    // оранжевая подложка, пока окно просит внимания, и полоска снизу. Появляется, раздвигая место (167 мс), уходит так же.
    class AppCell
    {
        const int FlashMs = 600, FlashTimes = 4;
        const double FlashLow = 0.16, FlashHigh = 0.42, FlashHold = 0.3;

        public BarItem Item;
        public readonly Border Root;
        readonly Border flash, pill;
        readonly SolidColorBrush back = BarTheme.Hover(), pillBrush = new SolidColorBrush(Colors.Transparent);
        public readonly ScaleTransform Press = new ScaleTransform(1, 1);
        public readonly TranslateTransform Drag = new TranslateTransform();
        public bool Leaving, Hover, Down;
        bool pulsing, set;
        int pulseGen;
        double pillTo = -1;            // куда сейчас едет (или уже доехала) полоска
        Color pillColorTo;

        public AppCell(BarItem item, FrameworkElement face) : this(item, face, TopBarRules.CellW, TopBarRules.CellH, false) { }

        readonly double cw;
        readonly bool roomy;   // ячейка «Панели» (44×40, значок 24): счётчик и полоска — по её размеру

        public AppCell(BarItem item, FrameworkElement face, double cw, double ch, bool roomy)
        {
            this.cw = cw;
            this.roomy = roomy;
            var backBox = new Border { CornerRadius = new CornerRadius(Tokens.Radius.Control), Background = back };
            flash = new Border { CornerRadius = new CornerRadius(Tokens.Radius.Control), Background = Ui.Solid(Tokens.Palette.Orange), Opacity = 0 };
            face.HorizontalAlignment = HorizontalAlignment.Center;
            face.VerticalAlignment = VerticalAlignment.Center;
            face.RenderTransformOrigin = new Point(0.5, 0.5);
            face.RenderTransform = Press;
            face.IsHitTestVisible = false;
            face.Margin = new Thickness(0, 0, 0, 1);
            pill = new Border
            {
                Height = TopBarRules.PillH, Width = 0, CornerRadius = new CornerRadius(TopBarRules.PillH / 2), Background = pillBrush,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, roomy ? 2 : 1), IsHitTestVisible = false
            };
            grid = new Grid { Width = cw, Height = ch, HorizontalAlignment = HorizontalAlignment.Center, Children = { flash, backBox, face, pill } };
            Root = new Border { Width = cw, Height = ch, ClipToBounds = true, Background = Brushes.Transparent, Child = grid, VerticalAlignment = VerticalAlignment.Center, RenderTransform = Drag, Tag = this };
            Set(item, false);
        }

        readonly Grid grid;
        Border badge;
        string badgeText;
        // «Не беспокоить» в core.txt: счётчик появляется без движения (как в доке, FamilyRules.BadgePops)
        public static bool Quiet;

        public double PillWidth { get { return pill.Width; } }
        public Color PillColor { get { return pillBrush.Color; } }
        public bool Pulsing { get { return pulsing; } }
        public string BadgeText { get { return badgeText; } }
        public FrameworkElement Badge { get { return badge; } }

        // Счётчик непрочитанного, как у Windows 11: капсула в правом верхнем углу значка, акцентом, число 9 точек
        // полужирным (99+); сколько — неизвестно — точка. Появляется, вырастая из 0,6 (167 мс, cubic-bezier(0,0,0,1)).
        void SetBadge(int count, bool animate)
        {
            string text = TopBarRules.BadgeText(count);
            if (text == badgeText) return;
            bool fresh = badgeText == null;
            badgeText = text;
            if (text == null)
            {
                // Прочитали — счётчик гаснет за 83 мс, а не пропадает рывком
                Border gone = badge;
                badge = null;
                if (gone == null) return;
                if (!animate || Quiet || !Ui.Live(Root)) { grid.Children.Remove(gone); return; }
                var fade = new DoubleAnimation(0, Fluent.Ms(Fluent.HoverMs));
                fade.Completed += delegate { grid.Children.Remove(gone); };
                gone.BeginAnimation(UIElement.OpacityProperty, fade);
                return;
            }
            if (badge == null)
            {
                badge = new Border
                {
                    Background = BarAccent.Brush, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
                    RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1), SnapsToDevicePixels = true
                };
                grid.Children.Add(badge);
            }
            if (text.Length == 0)
            {
                badge.Child = null; badge.MinWidth = 0; badge.Width = badge.Height = 8; badge.Padding = new Thickness(0);
                badge.CornerRadius = new CornerRadius(4); badge.VerticalAlignment = VerticalAlignment.Bottom; badge.Margin = roomy ? new Thickness(0, 0, 8, 8) : new Thickness(0, 0, 6, 6);
            }
            else
            {
                var t = new TextBlock
                {
                    Text = text, FontSize = 9, FontWeight = FontWeights.SemiBold, FontFamily = Ui.TextFont, Foreground = BarAccent.Text, TextAlignment = TextAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -1, 0, 0)
                };
                TextOptions.SetTextFormattingMode(t, TextFormattingMode.Display);
                t.FontSize = 8;
                // Как у Windows 11 — в правом нижнем углу значка, над отметкой запуска; «99+» выходит вправо за значок, а не закрывает его
                badge.Child = t; badge.Width = double.NaN; badge.MinWidth = 12; badge.Height = 12; badge.Padding = new Thickness(3, 0, 3, 0);
                badge.CornerRadius = new CornerRadius(6); badge.VerticalAlignment = VerticalAlignment.Bottom; badge.Margin = roomy ? new Thickness(0, 0, 4, 7) : new Thickness(0, 0, 1, 5);
            }
            if (!fresh || !animate || Quiet || !Ui.Live(Root)) return;
            var s = (ScaleTransform)badge.RenderTransform;
            var grow = new DoubleAnimation(0.6, 1, Fluent.Ms(TopBarRules.BadgeMs)) { EasingFunction = Bezier.Fluent };
            s.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            s.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
            badge.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Fluent.Ms(TopBarRules.BadgeMs)) { EasingFunction = Bezier.Fluent });
        }

        // Тема или акцент сменились: полоска и счётчик — в новых цветах
        public void Retheme()
        {
            if (Item != null) Set(Item, false);
            var t = badge != null ? badge.Child as TextBlock : null;
            if (t != null) t.Foreground = BarAccent.Text;
        }

        // То же место, а программа могла измениться: впереди ли её окно, просит ли внимания
        public void Set(BarItem item, bool animate)
        {
            Item = item;
            SetBadge(item.Unread, animate && set);
            double w = TopBarRules.Pill(item.Running, item.Active);
            Color c = item.Active ? BarAccent.Brush.Color : BarTheme.Of("pill", BarTheme.Light);
            if (animate && set && Ui.Live(Root))
            {
                // Движение — только когда сменилась цель: иначе каждое обновление списка (счётчик, заголовок окна)
                // начинало бы его заново и полоска доезжала бы дольше положенного
                if (Math.Abs(pillTo - w) > 0.01) pill.BeginAnimation(FrameworkElement.WidthProperty, Fluent.To(w, Fluent.PillMs));
                if (pillColorTo != c) pillBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(c, Fluent.Ms(Fluent.PillMs)) { EasingFunction = Bezier.Fluent });
            }
            else
            {
                pill.BeginAnimation(FrameworkElement.WidthProperty, null);
                pill.Width = w;
                pillBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
                pillBrush.Color = c;
            }
            pillTo = w; pillColorTo = c;
            set = true;
            Pulse(item.Flashing, animate);
            object tip = item.Running ? null : item.Name;   // у запущенной вместо подписи — панель с её окнами
            if (!Equals(Root.ToolTip, tip)) Root.ToolTip = tip;
        }

        // Окно просит внимания: подложка мягко пульсирует оранжевым (четыре раза), потом остаётся подсвеченной.
        // Окно вывели вперёд — гаснет.
        void Pulse(bool on, bool animate)
        {
            if (on == pulsing) return;
            pulsing = on;
            int gen = ++pulseGen;   // ответы прошлых вспышек, если окно успело попросить внимания ещё раз, не в счёт
            bool live = animate && Ui.Live(Root);
            if (!on)
            {
                if (live) flash.BeginAnimation(UIElement.OpacityProperty, Fluent.To(0, Fluent.PillMs));
                else { flash.BeginAnimation(UIElement.OpacityProperty, null); flash.Opacity = 0; }
                return;
            }
            if (!live) { flash.BeginAnimation(UIElement.OpacityProperty, null); flash.Opacity = FlashHold; return; }
            // От того, что сейчас (ноль или остаток прошлой подсветки), — мягко к нижней точке, а не скачком
            var lead = Fluent.To(FlashLow, Fluent.PillMs);
            lead.Completed += delegate
            {
                if (gen != pulseGen || !pulsing) return;
                var a = new DoubleAnimation(FlashLow, FlashHigh, Fluent.Ms(FlashMs)) { AutoReverse = true, RepeatBehavior = new RepeatBehavior(FlashTimes), EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                a.Completed += delegate { if (gen == pulseGen && pulsing) flash.BeginAnimation(UIElement.OpacityProperty, Fluent.To(FlashHold, Fluent.PillMs)); };
                flash.BeginAnimation(UIElement.OpacityProperty, a);
            };
            flash.BeginAnimation(UIElement.OpacityProperty, lead);
        }

        public void Accent() { if (Item != null && Item.Active) { pillBrush.BeginAnimation(SolidColorBrush.ColorProperty, null); pillBrush.Color = BarAccent.Brush.Color; pillColorTo = pillBrush.Color; } }

        public void Shade() { BarGlyphs.Shade(back, Down ? TopBarRules.PressAlpha : Hover ? TopBarRules.HoverAlpha : 0, Root); }

        public void Squeeze(bool on)
        {
            double to = on ? (roomy ? TopBarRules.PanelPressScale : TopBarRules.PressScale) : 1;
            if (!Ui.Live(Root))
            {
                Press.BeginAnimation(ScaleTransform.ScaleXProperty, null); Press.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                Press.ScaleX = Press.ScaleY = to;
                return;
            }
            // Вниз — быстро (83 мс), обратно — мягче (167): отпущенный значок не «щёлкает» назад
            int ms = on ? Fluent.HoverMs : Fluent.PillMs;
            Press.BeginAnimation(ScaleTransform.ScaleXProperty, Fluent.To(to, ms));
            Press.BeginAnimation(ScaleTransform.ScaleYProperty, Fluent.To(to, ms));
        }

        // Появление: место раздвигается от нуля, значок проявляется (167 мс). fromZero — новый; иначе — вернулся, не успев уйти.
        public void Appear(bool animate, bool fromZero)
        {
            if (!animate)
            {
                Root.BeginAnimation(FrameworkElement.WidthProperty, null); Root.Width = cw;
                Root.BeginAnimation(UIElement.OpacityProperty, null); Root.Opacity = 1;
                return;
            }
            if (fromZero) { Root.Width = 0; Root.Opacity = 0; }
            Root.BeginAnimation(FrameworkElement.WidthProperty, Fluent.To(cw, Fluent.PillMs));
            Root.BeginAnimation(UIElement.OpacityProperty, Fluent.To(1, Fluent.PillMs));
        }

        // Уход: гаснет (83 мс) и сжимает своё место (167), потом done. Место сжимается с тем же мягким торможением, что и
        // раздвигается: с разгоном (Bezier.Exit) соседи сначала стояли, а потом рывком перескакивали на 36 точек.
        public void Vanish(Action done)
        {
            var w = Fluent.To(0, Fluent.PillMs);
            w.Completed += delegate { if (done != null) done(); };
            Root.BeginAnimation(UIElement.OpacityProperty, Fluent.To(0, Fluent.HoverMs));
            Root.BeginAnimation(FrameworkElement.WidthProperty, w);
        }
    }

    // ───────── Вид полосы (без окна: его же рисует снимок) ─────────
    // Одна сплошная полоса стекла во всю ширину — и за островом тоже: остров kapsula.txt лежит поверх неё своим окном и
    // выдвигается из неё вниз. Вырез — только пустое место в середине содержимого: значки слева и трей с часами справа
    // под остров не заходят, щелчки там полоса не берёт (их получает остров). Вырез меняет ширину и место плавно
    // (250 мс); вся полоса выезжает сверху (Slide двигает содержимое окна).
    partial class TopBarView
    {
        public const double ClockPx = 12;
        static Brush solidFill { get { return BarTheme.Solid; } }
        static Brush glassFill { get { return BarTheme.Tint; } }

        // Разметка по целым точкам экрана: без неё значок 20 точек в ячейке 28 вставал на полточки (3,5) и при масштабе
        // 125 % — на дробные точки, и картинки программ были размытыми
        public readonly Grid Root = new Grid { Height = TopBarRules.HeightDip, SnapsToDevicePixels = true, UseLayoutRounding = true, VerticalAlignment = VerticalAlignment.Top };
        public readonly TranslateTransform Slide = new TranslateTransform();
        readonly Border fill, left, right;   // fill — стекло во всю ширину; left и right — содержимое по бокам от выреза
        public readonly Border Family, AppsMore, TrayMore, Sys, Clock, Weather, Bin;
        readonly StackPanel rrow;
        readonly Border weatherIcon, binDot;
        readonly TextBlock weatherTemp, weatherWord;
        string extrasSig, weatherKind;
        public BarExtras Extras = new BarExtras();
        readonly StackPanel appsRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        readonly StackPanel trayRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock timeText, dateText, netGlyph, volGlyph, batGlyph;
        readonly Func<BarItem, double, FrameworkElement> face;
        readonly Dictionary<string, AppCell> cells = new Dictionary<string, AppCell>();
        List<BarItem> items = new List<BarItem>();
        public readonly List<BarItem> Hidden = new List<BarItem>();   // не поместились до острова: за кнопкой «…»
        int fit = -1;
        bool pending;
        string sig, traySig, appsSig;
        Border open;   // кнопка, чья панель или меню сейчас открыты
        readonly Dictionary<string, Border> trayButtons = new Dictionary<string, Border>();
        public readonly List<TrayIcon> Overflow = new List<TrayIcon>();   // значки трея за стрелкой «^»

        // Вырез: ширина и сдвиг середины — сейчас (в движении), откуда и куда
        double notchNow = TopBarRules.IslandDefault, centerNow, notchFrom, centerFrom, notchTo = TopBarRules.IslandDefault, centerTo;
        readonly Stopwatch tween = new Stopwatch();
        bool tweening;

        // Перетаскивание закреплённых значков
        AppCell armed, dragged;
        double armX;
        int dragFrom, dragTo;
        List<AppCell> dragRow = new List<AppCell>();

        public Action<string, Border> Pressed;   // family, apps, tray, system, clock; bar — правый щелчок по пустому месту
        public Action<string, Border> Hovered;   // курсор пришёл на кнопку, пока открыто меню другой кнопки
        public Action<BarItem, bool> AppClick;   // значок, средняя кнопка ли
        public Action<BarItem, Border> AppMenu, AppEnter;
        public Action<BarItem> AppLeave;
        public Action<BarItem, int> AppMoved;    // закреплённый значок перенесли на место N среди закреплённых
        public Action<bool> DragChanged;
        public Action<int> Wheel;
        public Action Middle;
        public Action<TrayIcon, MouseButtonKind, bool, bool> TrayMouse;   // значок, кнопка, отпустили ли, двойной ли
        public Action<TrayIcon> TrayEnter;

        // «Панель» (PanelMode): то же содержимое, другая разметка — значки программ с кнопкой семьи посередине, как у
        // панели задач Windows 11, погода слева, корзина, трей, сеть и звук, часы справа; высота 48, ячейки 44×40.
        // Подложку и ручку рисует PanelFrame: панель разворачивается из тонкой полосы.
        public readonly bool PanelMode;
        readonly double cellW = TopBarRules.CellW, cellH = TopBarRules.CellH, iconPx = TopBarRules.IconPx;
        readonly StackPanel crow;   // середина «Панели»

        public TopBarView(double px, Func<BarItem, double, FrameworkElement> face) : this(px, face, false) { }

        public TopBarView(double px, Func<BarItem, double, FrameworkElement> face, bool panel)
        {
            this.face = face;
            PanelMode = panel;
            if (panel)
            {
                cellW = TopBarRules.PanelCellW; cellH = TopBarRules.PanelCellH; iconPx = TopBarRules.PanelIconPx;
                Root.Height = PanelRules.ExpandedDip;
                Root.VerticalAlignment = VerticalAlignment.Bottom;
            }
            Root.RenderTransform = Slide;
            TextOptions.SetTextFormattingMode(Root, TextFormattingMode.Ideal);

            var lrow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
            rrow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 4, 0) };
            crow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            // Стекло щелчков не берёт: в вырезе полосе ловить нечего, по бокам их ловят left и right
            fill = new Border { BorderBrush = BarTheme.Separator, BorderThickness = new Thickness(0, 0, 0, 1), IsHitTestVisible = false };
            if (panel) fill.Visibility = Visibility.Collapsed;
            left = Pane(lrow);
            left.HorizontalAlignment = HorizontalAlignment.Left;
            right = Pane(rrow);
            right.HorizontalAlignment = HorizontalAlignment.Right;
            Root.Children.Add(fill);
            if (panel)
            {
                // Середина — поверх боков: значки в центре экрана, как у Windows 11
                var center = new Border { Background = Brushes.Transparent, Child = crow, HorizontalAlignment = HorizontalAlignment.Center };
                Root.Children.Add(center);
                center.MouseUp += delegate(object s, MouseButtonEventArgs e)
                {
                    if (e.Handled || e.ChangedButton != MouseButton.Right) return;
                    e.Handled = true;
                    if (Pressed != null) Pressed("bar", null);
                };
            }
            Root.Children.Add(left);
            Root.Children.Add(right);

            Family = Button("family", BarGlyphs.Core(px));
            Family.Width = cellW;
            Family.Padding = new Thickness(0);
            Family.ToolTip = "core.txt и питание";
            AppsMore = Button("apps", BarGlyphs.Icon(TopBarRules.GlyphMore, 14, BarTheme.Label));
            AppsMore.Width = panel ? cellW : TopBarRules.MoreW;
            AppsMore.Padding = new Thickness(0);
            AppsMore.ToolTip = "Остальные программы";
            AppsMore.Visibility = Visibility.Collapsed;
            StackPanel apps = panel ? crow : lrow;
            apps.Children.Add(Family);
            apps.Children.Add(appsRow);
            apps.Children.Add(AppsMore);

            TrayMore = Button("tray", BarGlyphs.Icon(TopBarRules.GlyphChevronUp, 12, BarTheme.Label));
            TrayMore.Padding = new Thickness(8, 0, 8, 0);
            TrayMore.ToolTip = "Показать скрытые значки";
            TrayMore.Visibility = Visibility.Collapsed;
            netGlyph = SystemIcon();
            volGlyph = SystemIcon();
            batGlyph = SystemIcon();
            Sys = Button("system", new StackPanel { Orientation = Orientation.Horizontal, Children = { netGlyph, volGlyph, batGlyph } });
            Sys.Padding = new Thickness(6, 0, 6, 0);
            timeText = ClockLine();
            dateText = ClockLine();
            Clock = Button("clock", new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { timeText, dateText } });

            // Корзина metla.txt: значок корзины Windows, полная — с точкой в углу
            binDot = new Border { Width = 5, Height = 5, CornerRadius = new CornerRadius(2.5), Background = BarTheme.Label, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, -1, 0), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            Bin = Button("bin", new Grid { VerticalAlignment = VerticalAlignment.Center, Children = { BarGlyphs.Icon(TopBarRules.GlyphBin, 16, BarTheme.Label), binDot } });
            Bin.Padding = new Thickness(8, 0, 8, 0);
            Bin.Visibility = Visibility.Collapsed;
            Bin.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; if (Pressed != null) Pressed("binmenu", Bin); };

            // Погода, как кнопка погоды на панели задач Windows 11: значок, температура и, если хватает места, слово
            weatherIcon = new Border { Width = 18, Height = 18, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            weatherTemp = BarGlyphs.Text("", 12, BarTheme.Label);
            weatherTemp.FontWeight = FontWeights.SemiBold;
            weatherWord = BarGlyphs.Text("", 12, BarTheme.Label2);
            weatherWord.Margin = new Thickness(6, 0, 0, 0);
            Weather = Button("weather", new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { weatherIcon, weatherTemp, weatherWord } });
            Weather.Padding = new Thickness(8, 0, 10, 0);
            Weather.Visibility = Visibility.Collapsed;

            rrow.Children.Add(Bin);
            // В «Панели» погода — слева, как кнопка виджетов у панели задач Windows 11
            if (panel) lrow.Children.Add(Weather); else rrow.Children.Add(Weather);
            rrow.Children.Add(TrayMore);
            rrow.Children.Add(trayRow);
            rrow.Children.Add(Sys);
            rrow.Children.Add(Clock);
            Sys.MouseWheel += delegate(object s, MouseWheelEventArgs e) { e.Handled = true; if (Wheel != null) Wheel(e.Delta); };
            MouseButtonEventHandler empty = delegate(object s, MouseButtonEventArgs e)
            {
                if (e.Handled || e.ChangedButton != MouseButton.Right) return;
                e.Handled = true;
                if (Pressed != null) Pressed("bar", null);
            };
            left.MouseUp += empty;
            right.MouseUp += empty;
            // Файлы из проводника над значками программ (как у панели задач Windows)
            Root.AllowDrop = true;
            Root.DragEnter += delegate(object s, DragEventArgs e) { FilesOver(e); };
            Root.DragOver += delegate(object s, DragEventArgs e) { FilesOver(e); };
            Root.DragLeave += delegate(object s, DragEventArgs e)
            {
                e.Handled = true;
                // Переход с одного значка на другой — тоже «ушёл»: значок снимается, только если следом не пришло DragOver
                int was = dragTicks;
                Root.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { if (dragTicks == was) SetFileOver(null); }));
            };
            Root.Drop += delegate(object s, DragEventArgs e) { FilesDropped(e); };
            SetGlass(false);
        }

        // ───────── Погода и корзина ─────────
        // Пришло новое от kapsula.txt и metla.txt — кнопки появляются, уходят и меняют подписи
        public void SetExtras(BarExtras x)
        {
            Extras = x ?? new BarExtras();
            string s = Extras.Signature;
            if (s == extrasSig) return;
            extrasSig = s;
            WeatherInfo w = Extras.Weather;
            Weather.Visibility = TopBarRules.WeatherShown(w) ? Visibility.Visible : Visibility.Collapsed;
            if (w != null)
            {
                if (weatherKind != w.Icon) { weatherKind = w.Icon; weatherIcon.Child = Glyphs.Weather(w.Icon, 18); }
                weatherTemp.Text = TopBarRules.WeatherTemp(w);
                weatherWord.Text = TopBarRules.WeatherWord(w);
                Weather.ToolTip = w.Tip;
            }
            Bin.Visibility = Extras.Bin ? Visibility.Visible : Visibility.Collapsed;
            binDot.Visibility = TopBarRules.BinFull(Extras.BinData) ? Visibility.Visible : Visibility.Collapsed;
            Bin.ToolTip = BinRules.Tip(Extras.BinData);
            FitWeather();
        }

        public string WeatherText { get { return weatherTemp.Text + (WeatherWordShown ? " " + weatherWord.Text : ""); } }
        public bool WeatherWordShown { get { return weatherWord.Visibility == Visibility.Visible && weatherWord.Text.Length > 0; } }
        public bool BinFullShown { get { return binDot.Visibility == Visibility.Visible; } }

        // Слово рядом с температурой — только если правой части хватает места; иначе одна температура
        void FitWeather()
        {
            if (Weather.Visibility != Visibility.Visible) return;
            weatherWord.Visibility = weatherWord.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            double rw = right.Width;
            if (double.IsNaN(rw) || rw <= 0 || weatherWord.Visibility != Visibility.Visible) return;
            rrow.Measure(new Size(double.PositiveInfinity, TopBarRules.HeightDip));
            if (rrow.DesiredSize.Width > rw - 8) weatherWord.Visibility = Visibility.Collapsed;
        }

        // ───────── Файлы над значками ─────────
        // Несут файлы — значок под курсором подсвечен, как под мышью; задержка над ним (DragHover) выводит окно программы,
        // брошенные на значок (Dropped) — открываются ею. Курсор «Копировать» — только если программа их примет.
        public Action<BarItem> DragHover;          // над этим значком (null — ни над одним)
        public Func<BarItem, bool> DropAccepts;
        public Action<BarItem, string[]> Dropped;
        AppCell fileOver;
        int dragTicks;

        public string FileOverKey { get { return fileOver != null && fileOver.Item != null ? fileOver.Item.Key : null; } }

        AppCell CellAt(DragEventArgs e)
        {
            foreach (UIElement u in appsRow.Children)
            {
                var b = u as Border;
                var c = b != null ? b.Tag as AppCell : null;
                if (c == null || c.Leaving || !b.IsVisible) continue;
                Point p = e.GetPosition(b);
                if (p.X >= 0 && p.X < b.ActualWidth && p.Y >= -2 && p.Y <= b.ActualHeight + 2) return c;
            }
            return null;
        }

        void FilesOver(DragEventArgs e)
        {
            e.Handled = true;
            dragTicks++;
            bool files = e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop);
            AppCell c = files ? CellAt(e) : null;
            SetFileOver(c);
            e.Effects = c != null && DropAccepts != null && DropAccepts(c.Item) ? DragDropEffects.Copy : DragDropEffects.None;
        }

        void SetFileOver(AppCell c)
        {
            if (c == fileOver) return;
            AppCell was = fileOver;
            fileOver = c;
            if (was != null) { was.Hover = was.Root.IsMouseOver; was.Shade(); }
            if (c != null) { c.Hover = true; c.Shade(); }
            if (DragHover != null) DragHover(c != null ? c.Item : null);
        }

        void FilesDropped(DragEventArgs e)
        {
            e.Handled = true;
            dragTicks++;
            AppCell c = e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop) ? CellAt(e) : null;
            SetFileOver(null);
            bool take = c != null && DropAccepts != null && DropAccepts(c.Item);
            e.Effects = take ? DragDropEffects.Copy : DragDropEffects.None;   // файлы остаются на месте
            if (take && Dropped != null) Dropped(c.Item, e.Data.GetData(DataFormats.FileDrop) as string[]);
        }

        static Border Pane(UIElement row)
        {
            return new Border { ClipToBounds = true, Background = Brushes.Transparent, Child = row };
        }

        static TextBlock SystemIcon()
        {
            TextBlock t = BarGlyphs.Icon("", 16, BarTheme.Label);
            t.Margin = new Thickness(3, 0, 3, 0);
            return t;
        }

        static TextBlock ClockLine()
        {
            TextBlock t = BarGlyphs.Text("", ClockPx, BarTheme.Label);
            t.TextAlignment = TextAlignment.Right;
            t.HorizontalAlignment = HorizontalAlignment.Right;
            t.LineHeight = 13.5;
            t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            return t;
        }

        // Кнопка полосы: подсветка под курсором (белый 6 %) проявляется и гаснет за 83 мс, нажатие — 4 %
        public static Border Hoverable(UIElement child)
        {
            return new Border
            {
                Height = TopBarRules.CellH, Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(1, 0, 1, 0), CornerRadius = new CornerRadius(Tokens.Radius.Control),
                Background = BarTheme.Hover(), Child = child, VerticalAlignment = VerticalAlignment.Center
            };
        }

        public static void Glow(Border b, double level) { BarGlyphs.Shade(b.Background as SolidColorBrush, level, b); }
        public static void Glow(Border b, bool on) { Glow(b, on ? TopBarRules.HoverAlpha : 0); }

        Border Button(string what, UIElement child)
        {
            Border b = Hoverable(child);
            b.Height = cellH;
            b.MouseEnter += delegate
            {
                Glow(b, true);
                if (open != null && open != b && Hovered != null) Hovered(what, b);   // открыто соседнее меню — переход наведением
            };
            b.MouseLeave += delegate { if (open != b) Glow(b, false); };
            b.MouseDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ChangedButton == MouseButton.Left) { e.Handled = true; Glow(b, TopBarRules.PressAlpha); }
                else if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; if (what == "system" && Middle != null) Middle(); }
            };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                Glow(b, b.IsMouseOver || open == b);
                if (Pressed != null) Pressed(what, b);
            };
            return b;
        }

        static MouseButtonKind? Kind(MouseButton m)
        {
            if (m == MouseButton.Left) return MouseButtonKind.Left;
            if (m == MouseButton.Right) return MouseButtonKind.Right;
            if (m == MouseButton.Middle) return MouseButtonKind.Middle;
            return null;
        }

        // Значок трея (и в полосе, и в панели за «^»): нажатия и отпускания уходят программе как есть
        public static Border TrayButton(Func<Action<TrayIcon, MouseButtonKind, bool, bool>> mouse, Func<Action<TrayIcon>> enter)
        {
            var img = new Image { Width = 16, Height = 16, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            Border b = Hoverable(img);
            b.Padding = new Thickness(6, 0, 6, 0);
            bool dbl = false;
            b.MouseEnter += delegate
            {
                Glow(b, true);
                Action<TrayIcon> a = enter();
                var i = b.Tag as TrayIcon;
                if (a != null && i != null) a(i);
            };
            b.MouseLeave += delegate { Glow(b, false); };
            b.MouseDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                MouseButtonKind? k = Kind(e.ChangedButton);
                var i = b.Tag as TrayIcon;
                Action<TrayIcon, MouseButtonKind, bool, bool> a = mouse();
                if (k == null || i == null || a == null) return;
                dbl = k == MouseButtonKind.Left && e.ClickCount >= 2;
                a(i, k.Value, false, dbl);
            };
            b.MouseUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                MouseButtonKind? k = Kind(e.ChangedButton);
                var i = b.Tag as TrayIcon;
                Action<TrayIcon, MouseButtonKind, bool, bool> a = mouse();
                if (k == null || i == null || a == null) return;
                a(i, k.Value, true, k == MouseButtonKind.Left && dbl);
                if (k == MouseButtonKind.Left) dbl = false;
            };
            return b;
        }

        public static void Show(Border b, TrayIcon icon)
        {
            b.Tag = icon;
            var img = b.Child as Image;
            if (img != null && img.Source != icon.Image) img.Source = icon.Image;
            object tip = string.IsNullOrEmpty(icon.Tip) ? null : icon.Tip;
            if (!Equals(b.ToolTip, tip)) b.ToolTip = tip;
        }

        // Значки трея: первые inline — в полосе, остальные — за стрелкой «^». Кнопки переиспользуются по ключу значка.
        public void SetTray(List<TrayIcon> icons, int inline)
        {
            var sb = new StringBuilder();
            foreach (TrayIcon i in icons) sb.Append(i.Key).Append('#').Append(i.Stamp).Append('|');
            sb.Append(inline);
            string s = sb.ToString();
            if (s == traySig) return;
            traySig = s;
            var keep = new HashSet<string>();
            trayRow.Children.Clear();
            Overflow.Clear();
            for (int n = 0; n < icons.Count; n++)
            {
                TrayIcon i = icons[n];
                if (n >= inline) { Overflow.Add(i); continue; }
                Border b;
                if (!trayButtons.TryGetValue(i.Key, out b))
                {
                    b = TrayButton(delegate { return TrayMouse; }, delegate { return TrayEnter; });
                    b.Height = cellH;
                    trayButtons[i.Key] = b;
                }
                Show(b, i);
                trayRow.Children.Add(b);
                keep.Add(i.Key);
            }
            foreach (string k in new List<string>(trayButtons.Keys)) if (!keep.Contains(k)) trayButtons.Remove(k);
            TrayMore.Visibility = Overflow.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            FitWeather();
        }

        public Dictionary<string, Border> TrayButtons { get { return trayButtons; } }

        // ───────── Значки программ ─────────
        // Список от дока: те же значки, что были бы в доке, в том же порядке. Меняется только то, что изменилось:
        // новый значок раздвигает место и проявляется, ушедший гаснет, остальные лишь меняют полоску и подложку.
        public void SetApps(List<BarItem> list, bool animate)
        {
            items = list ?? new List<BarItem>();
            var sb = new StringBuilder();
            foreach (BarItem it in items) sb.Append(it.Sig).Append('|');
            string s = sb.ToString();
            if (s == appsSig)
            {
                // Те же значки — только свежие окна программ (по ним щелчок и меню)
                for (int i = 0; i < items.Count; i++)
                {
                    AppCell c;
                    if (cells.TryGetValue(items[i].Key, out c) && !c.Leaving) c.Item = items[i];
                }
                for (int i = 0; i < Hidden.Count; i++)
                {
                    BarItem now = items.Find(delegate(BarItem x) { return x.Key == Hidden[i].Key; });
                    if (now != null) Hidden[i] = now;
                }
                return;
            }
            appsSig = s;
            Arrange(animate);
        }

        public int Inline { get { return fit; } }
        public int Count { get { return items.Count; } }

        double AppsRoom()
        {
            if (PanelMode)
            {
                // Значки посередине: по бокам — столько, сколько нужно более широкой из боковых частей, и запас
                double w = !double.IsNaN(Root.Width) ? Root.Width : Root.ActualWidth;
                if (!(w > 0)) return double.PositiveInfinity;
                left.Measure(new Size(double.PositiveInfinity, cellH)); right.Measure(new Size(double.PositiveInfinity, cellH));
                double side = Math.Max(left.DesiredSize.Width, right.DesiredSize.Width);
                return w - 2 * side - 2 * cellW - 24;   // кнопка семьи, «…» и запас
            }
            double lw = left.Width;
            if (double.IsNaN(lw) || lw <= 0) return double.PositiveInfinity;
            return lw - 4 - (TopBarRules.CellW + 2) - 12;   // поле слева, кнопка семьи и запас до выреза
        }

        void Arrange(bool animate)
        {
            if (dragged != null)
            {
                // Значок в руке: порядок не трогаем, пока его не отпустят — меняются только полоски
                pending = true;
                foreach (BarItem it in items) { AppCell c; if (cells.TryGetValue(it.Key, out c) && !c.Leaving) c.Set(it, animate); }
                return;
            }
            pending = false;
            fit = TopBarRules.Split(items.Count, AppsRoom(), cellW, PanelMode ? cellW : TopBarRules.MoreW);
            Hidden.Clear();
            var want = new List<AppCell>();
            var fresh = new List<AppCell>();
            var inRow = new HashSet<string>();
            var all = new HashSet<string>();
            for (int i = 0; i < items.Count; i++)
            {
                BarItem it = items[i];
                all.Add(it.Key);
                if (i >= fit) { Hidden.Add(it); continue; }
                AppCell c;
                if (cells.TryGetValue(it.Key, out c))
                {
                    if (c.Leaving) { c.Leaving = false; c.Appear(animate, false); }
                    c.Set(it, animate);
                }
                else
                {
                    c = MakeCell(it, true);
                    cells[it.Key] = c;
                    fresh.Add(c);
                }
                want.Add(c);
                inRow.Add(it.Key);
            }
            foreach (string k in new List<string>(cells.Keys))
            {
                if (inRow.Contains(k)) continue;
                AppCell c = cells[k];
                if (c.Leaving) continue;
                // Программу закрыли — значок уходит плавно; ушёл за «…» — сразу
                if (animate && !all.Contains(k) && appsRow.Children.Contains(c.Root))
                {
                    c.Leaving = true;
                    string key = k;
                    AppCell cell = c;
                    c.Vanish(delegate
                    {
                        if (!cell.Leaving) return;
                        appsRow.Children.Remove(cell.Root);
                        AppCell now;
                        if (cells.TryGetValue(key, out now) && now == cell) cells.Remove(key);
                    });
                }
                else { appsRow.Children.Remove(c.Root); cells.Remove(k); }
            }
            Reorder(want);
            foreach (AppCell c in fresh) c.Appear(animate, true);
            AppsMore.Visibility = Hidden.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // Порядок в ряду — как у дока; уходящие остаются там, где были, пока гаснут
        void Reorder(List<AppCell> want)
        {
            var now = new List<UIElement>();
            foreach (UIElement e in appsRow.Children) now.Add(e);
            var next = new List<UIElement>();
            foreach (AppCell c in want) next.Add(c.Root);
            for (int i = 0; i < now.Count; i++)
            {
                var b = now[i] as Border;
                var c = b != null ? b.Tag as AppCell : null;
                if (c != null && c.Leaving && !next.Contains(now[i])) next.Insert(Math.Min(i, next.Count), now[i]);
            }
            bool same = now.Count == next.Count;
            for (int i = 0; same && i < now.Count; i++) if (now[i] != next[i]) same = false;
            if (same) return;
            appsRow.Children.Clear();
            foreach (UIElement e in next) appsRow.Children.Add(e);
        }

        static bool Inside(FrameworkElement e, MouseEventArgs a)
        {
            Point p = a.GetPosition(e);
            return p.X >= 0 && p.Y >= 0 && p.X <= e.ActualWidth && p.Y <= e.ActualHeight;
        }

        // inBar — в полосе (можно перетаскивать и смотреть окна); иначе — в панели за «…»
        AppCell MakeCell(BarItem it, bool inBar)
        {
            FrameworkElement f = face != null ? face(it, iconPx) : new Border { Width = iconPx, Height = iconPx };
            var c = new AppCell(it, f, cellW, cellH, PanelMode);
            c.Root.MouseEnter += delegate
            {
                c.Hover = true; c.Shade();
                if (inBar && dragged == null && AppEnter != null) AppEnter(c.Item, c.Root);
            };
            c.Root.MouseLeave += delegate
            {
                c.Hover = false; c.Shade();
                if (inBar && AppLeave != null) AppLeave(c.Item);
            };
            c.Root.MouseDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (dragged != null) { EndDrag(false); return; }   // другая кнопка, пока значок в руке, — отмена
                if (e.ChangedButton != MouseButton.Left) return;
                c.Down = true; c.Shade(); c.Squeeze(true);
                if (inBar) { armed = c; armX = e.GetPosition(Root).X; c.Root.CaptureMouse(); }
            };
            c.Root.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!inBar || armed != c) return;
                if (e.LeftButton != MouseButtonState.Pressed) { armed = null; return; }
                double x = e.GetPosition(Root).X;
                if (dragged == null && c.Item.Pinned && !c.Leaving && Math.Abs(x - armX) > Logic.DragSlop) BeginDrag(c);
                if (dragged == c) DragTo(x);
            };
            c.Root.MouseUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (e.ChangedButton == MouseButton.Right) { if (dragged == null && AppMenu != null) AppMenu(c.Item, c.Root); return; }
                if (e.ChangedButton == MouseButton.Middle) { if (Inside(c.Root, e) && AppClick != null) AppClick(c.Item, true); return; }
                if (e.ChangedButton != MouseButton.Left) return;
                bool was = dragged == c;
                armed = null;
                if (was) EndDrag(true);
                if (c.Root.IsMouseCaptured) c.Root.ReleaseMouseCapture();
                bool inside = Inside(c.Root, e);
                c.Down = false; c.Squeeze(false); c.Hover = inside; c.Shade();
                if (!was && inside && !c.Leaving && AppClick != null) AppClick(c.Item, false);
            };
            c.Root.LostMouseCapture += delegate
            {
                if (dragged == c) EndDrag(false);
                if (armed == c) armed = null;
                if (c.Down) { c.Down = false; c.Squeeze(false); c.Shade(); }
            };
            if (!inBar) c.Root.Margin = new Thickness(0, 2, 0, 2);
            return c;
        }

        // Значки за «…» — для их панели (те же ячейки, только без перетаскивания)
        public FrameworkElement OverflowPanel(List<BarItem> list)
        {
            var wrap = new WrapPanel { MaxWidth = 6 * cellW + 1, Margin = new Thickness(4) };
            foreach (BarItem it in list) wrap.Children.Add(MakeCell(it, false).Root);
            return wrap;
        }

        public Border CellOf(string key)
        {
            AppCell c;
            return key != null && cells.TryGetValue(key, out c) && !c.Leaving && appsRow.Children.Contains(c.Root) ? c.Root : null;
        }

        public AppCell Cell(string key) { AppCell c; return key != null && cells.TryGetValue(key, out c) ? c : null; }

        // Для снимка: курсор будто бы над значком n
        public void HoverCell(int n)
        {
            if (n < 0 || n >= appsRow.Children.Count) return;
            var c = ((Border)appsRow.Children[n]).Tag as AppCell;
            if (c != null) { c.Hover = true; c.Shade(); }
        }

        public void Accent() { foreach (AppCell c in cells.Values) c.Retheme(); }

        public bool Dragging { get { return dragged != null; } }

        // Нажали на закреплённый значок и повели дальше шести точек — он идёт за курсором вдоль ряда закреплённых,
        // соседи расступаются (167 мс). Отпустили — новый порядок уходит доку; другая кнопка или потеря мыши — отмена.
        void BeginDrag(AppCell c)
        {
            dragRow = new List<AppCell>();
            foreach (UIElement e in appsRow.Children)
            {
                var b = e as Border;
                var x = b != null ? b.Tag as AppCell : null;
                if (x != null && !x.Leaving && x.Item.Pinned) dragRow.Add(x);
            }
            dragFrom = dragRow.IndexOf(c);
            if (dragFrom < 0) return;
            dragged = c;
            dragTo = dragFrom;
            Panel.SetZIndex(c.Root, 5);
            c.Down = false; c.Squeeze(false); c.Shade();
            if (DragChanged != null) DragChanged(true);
        }

        void DragTo(double x)
        {
            double cw = cellW;
            double dx = Math.Max(-dragFrom * cw, Math.Min((dragRow.Count - 1 - dragFrom) * cw, x - armX));
            dragged.Drag.BeginAnimation(TranslateTransform.XProperty, null);
            dragged.Drag.X = dx;
            int to = Math.Max(0, Math.Min(dragRow.Count - 1, dragFrom + (int)Math.Round(dx / cw)));
            if (to == dragTo) return;
            dragTo = to;
            for (int i = 0; i < dragRow.Count; i++)
            {
                if (i == dragFrom) continue;
                double target = i > dragFrom && i <= to ? -cw : i < dragFrom && i >= to ? cw : 0;
                AppCell o = dragRow[i];
                if (Ui.Live(o.Root)) o.Drag.BeginAnimation(TranslateTransform.XProperty, Fluent.To(target, Fluent.PillMs));
                else { o.Drag.BeginAnimation(TranslateTransform.XProperty, null); o.Drag.X = target; }
            }
        }

        void EndDrag(bool commit)
        {
            AppCell c = dragged;
            if (c == null) return;
            dragged = null;
            int from = dragFrom, to = dragTo;
            foreach (AppCell x in dragRow) { x.Drag.BeginAnimation(TranslateTransform.XProperty, null); x.Drag.X = 0; }
            dragRow = new List<AppCell>();
            Panel.SetZIndex(c.Root, 0);
            if (DragChanged != null) DragChanged(false);
            if (commit && to != from && AppMoved != null) AppMoved(c.Item, to);
            Arrange(false);   // порядок — тот, что у дока теперь (или прежний, если он не сменился)
        }

        // Меню или панель кнопки открыты — она подсвечена, пока их не закроют
        public void Opened(Border b) { Closed(); open = b; if (b != null) Glow(b, true); }
        public void Closed()
        {
            Border was = open;
            open = null;
            if (was != null && !was.IsMouseOver) Glow(was, false);
        }

        // Стекло под полосой есть — фон полупрозрачный; нет (Windows 10, «Эффекты прозрачности» выключены, снимок) — сплошной
        public void SetGlass(bool on)
        {
            fill.Background = on ? glassFill : solidFill;
        }

        public double NotchWidth { get { return notchNow; } }
        public double NotchCenter { get { return centerNow; } }

        // Для проверок: ширина стекла и место содержимого слева и справа от выреза (точки WPF)
        public double FillWidth { get { return fill.ActualWidth; } }
        public double LeftWidth { get { return left.Width; } }
        public double RightWidth { get { return right.Width; } }

        // Вырез на полосе: от from до to (точки WPF от её левого края). Там полоса щелчков не берёт.
        public void Zone(out double from, out double to)
        {
            double w = !double.IsNaN(Root.Width) ? Root.Width : Root.ActualWidth;
            double lw, rw;
            TopBarRules.Panes(w, notchNow, centerNow, out lw, out rw);
            from = lw; to = Math.Max(lw, w - rw);
        }

        // Куда встать вырезу. animate — плавно (250 мс), иначе сразу.
        public void SetNotch(double width, double center, bool animate)
        {
            if (double.IsNaN(center)) center = 0;
            if (Math.Abs(width - notchTo) < TopBarRules.NotchStep && Math.Abs(center - centerTo) < TopBarRules.NotchStep) { if (!tweening) Layout(); return; }
            notchTo = width; centerTo = center;
            if (!animate || !Ui.Live(Root))
            {
                StopTween();
                notchNow = width; centerNow = center;
                Layout();
                return;
            }
            notchFrom = notchNow; centerFrom = centerNow;
            tween.Restart();
            if (!tweening) { tweening = true; CompositionTarget.Rendering += Step; }
        }

        void StopTween()
        {
            if (!tweening) return;
            tweening = false;
            CompositionTarget.Rendering -= Step;
        }

        void Step(object s, EventArgs e)
        {
            double t = Math.Min(1, tween.ElapsedMilliseconds / (double)Fluent.MoveMs);
            double k = Bezier.Fluent.Ease(t);
            notchNow = notchFrom + (notchTo - notchFrom) * k;
            centerNow = centerFrom + (centerTo - centerFrom) * k;
            Layout();
            if (t >= 1) StopTween();
        }

        // Место содержимого по обе стороны выреза; места слева стало больше или меньше — значки делятся заново
        public void Layout()
        {
            double w = !double.IsNaN(Root.Width) ? Root.Width : Root.ActualWidth;
            if (PanelMode)
            {
                // Выреза нет: бока — по содержимому, значки делятся заново, если места посередине стало другим
                if (w > 0 && dragged == null && (pending || TopBarRules.Split(items.Count, AppsRoom(), cellW, cellW) != fit)) Arrange(false);
                return;
            }
            double lw, rw;
            TopBarRules.Panes(w, notchNow, centerNow, out lw, out rw);
            if (w <= 0) return;
            if (Math.Abs(left.Width - lw) > 0.01 || double.IsNaN(left.Width)) left.Width = lw;
            if (Math.Abs(right.Width - rw) > 0.01 || double.IsNaN(right.Width)) { right.Width = rw; FitWeather(); }
            if (dragged == null && (pending || TopBarRules.Split(items.Count, AppsRoom(), TopBarRules.CellW, TopBarRules.MoreW) != fit)) Arrange(false);
        }

        public void Stop() { StopTween(); }

        // Правая часть: меняется только то, что изменилось
        public void Apply(TopBarState s)
        {
            string now = s.Signature;
            if (now == sig) return;
            bool first = sig == null;
            sig = now;
            timeText.Text = TopBarRules.Time(s.Now);
            dateText.Text = TopBarRules.Date(s.Now);
            Clock.ToolTip = TopBarRules.ClockTip(s.Now);
            netGlyph.Text = TopBarRules.NetGlyph(s.NetUp, s.Wireless);
            netGlyph.Foreground = s.NetUp ? BarTheme.Label : BarTheme.Label3;
            volGlyph.Visibility = s.HasVolume ? Visibility.Visible : Visibility.Collapsed;
            volGlyph.Text = TopBarRules.VolumeGlyph(s.Volume, s.Muted);
            bool has = s.Battery != null && s.Battery.Has;
            batGlyph.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            if (has) batGlyph.Text = TopBarRules.BatteryGlyph(s.Battery.Percent, s.Battery.Charging);
            var tip = new List<string> { TopBarRules.NetTip(s.NetUp, s.Wireless) };
            if (s.HasVolume) tip.Add(VolumeMath.Tip(s.Volume, s.Muted));
            if (has) tip.Add(s.Battery.Tip);
            Sys.ToolTip = string.Join("\n", tip.ToArray());
            double w = !double.IsNaN(Root.Width) ? Root.Width : Root.ActualWidth;
            if (PanelMode) Layout(); else SetNotch(TopBarRules.Notch(s.Island, w), s.IslandCenter, !first);
            FitWeather();
        }

        // ───────── Снимок (--shot файл.png --topbar [--hover N] [--open family|menu|quick|calendar|preview|apps|tray]) ─────────
        // Только выдуманные данные: окна, хаб и Windows не трогаются. Под полосой — то, что открыто.
        static readonly string[] DemoNames = { "Проводник", "Браузер", "Discord", "Steam", "Музыка", "Заметки", "Калькулятор", "Фотографии" };
        // Остальные выдуманные программы (за «…»): из того же выдуманного списка, что меню приложений, у каждой своя буква
        static readonly string[] DemoMore = { "Telegram", "Spotify", "Figma", "Notion", "Blender", "Paint", "OBS Studio", "Терминал", "Почта", "Погода", "Карты", "Камера", "Часы", "Ножницы" };

        static FrameworkElement DemoFace(BarItem it, double px)
        {
            return Glyphs.LetterTile(it.Name, px, DemoLook.Tint(it.Name));   // тот же цвет, что в доке и в меню приложений
        }

        static List<BarItem> Demo(int extra)
        {
            var list = new List<BarItem>();
            for (int i = 0; i < DemoNames.Length + extra; i++)
            {
                int more = i - DemoNames.Length;
                string name = i < DemoNames.Length ? DemoNames[i] : more < DemoMore.Length ? DemoMore[more] : "Программа " + (more + 1);
                var d = new DockItem { Key = "demo-" + i, Name = name, Path = @"C:\demo\" + name + ".exe", Pinned = i < 6 };
                bool running = i == 0 || i == 1 || i == 2 || i == 4 || i >= 6;
                if (running) d.Windows.Add(new IntPtr(i + 1));
                if (i == 1) { d.Windows.Add(new IntPtr(51)); d.Windows.Add(new IntPtr(52)); }
                list.Add(new BarItem { Item = d, Key = d.Key, Name = name, Pinned = d.Pinned, Running = running, Active = i == 1, Flashing = i == 2, Windows = d.Windows.Count, Unread = i == 2 ? 3 : i == 3 ? 128 : 0 });
            }
            return list;
        }

        static ImageSource Bitmap(FrameworkElement e, double size)
        {
            var host = new Grid { Width = size, Height = size, Children = { e } };
            host.Measure(new Size(size, size));
            host.Arrange(new Rect(0, 0, size, size));
            host.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)(size * 2), (int)(size * 2), 192, 192, PixelFormats.Pbgra32);
            bmp.Render(host);
            bmp.Freeze();
            return bmp;
        }

        static List<TrayIcon> DemoTray()
        {
            string[] tips = { "Telegram", "Steam", "OneDrive", "Защитник Windows", "Discord" };
            var list = new List<TrayIcon>();
            for (int i = 0; i < tips.Length; i++)
                list.Add(new TrayIcon { Hwnd = 0x100 + i, Id = 1, Tip = tips[i], Image = Bitmap(Glyphs.LetterTile(tips[i], 16, i * 3), 16), Order = i });
            return list;
        }

        // Остров kapsula.txt в снимке — будто его окно над полосой. В покое — чёрный блок высотой с полосу (ширина выреза
        // без «ушей»), нижние углы скруглены; раскрытый — 360 × 120, выдвинут из полосы вниз, где его бока встречают низ
        // полосы — вогнутые «уши» по 8 точек.
        public const double ShotIslandOpenW = 360, ShotIslandOpenH = 120, ShotIslandCorner = 10, ShotIslandOpenCorner = 16;

        static FrameworkElement ShotIsland(double barW, double notch, double center, bool open)
        {
            double h = TopBarRules.HeightDip, e = TopBarRules.IslandEar, cx = barW / 2 + center;
            if (!open)
            {
                return new Border
                {
                    Width = Math.Max(0, notch - 2 * e), Height = h, CornerRadius = new CornerRadius(0, 0, ShotIslandCorner, ShotIslandCorner), Background = Brushes.Black,
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(cx - Math.Max(0, notch - 2 * e) / 2, 0, 0, 0)
                };
            }
            double l = cx - ShotIslandOpenW / 2, r = cx + ShotIslandOpenW / 2, b = ShotIslandOpenH, rb = ShotIslandOpenCorner;
            var f = new PathFigure { StartPoint = new Point(l, 0), IsClosed = true };
            f.Segments.Add(new LineSegment(new Point(r, 0), false));
            f.Segments.Add(new LineSegment(new Point(r, b - rb), false));   // без ушей: прямые бока выходят из полосы
            f.Segments.Add(new ArcSegment(new Point(r - rb, b), new Size(rb, rb), 0, false, SweepDirection.Clockwise, false));
            f.Segments.Add(new LineSegment(new Point(l + rb, b), false));
            f.Segments.Add(new ArcSegment(new Point(l, b - rb), new Size(rb, rb), 0, false, SweepDirection.Clockwise, false));
            var g = new PathGeometry();
            g.Figures.Add(f);
            g.Freeze();
            return new System.Windows.Shapes.Path { Data = g, Fill = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        }

        // Выдуманные погода, события и корзина для снимка
        public static BarExtras DemoExtras()
        {
            return new BarExtras
            {
                Weather = WeatherInfo.From(HubLink.Msg("temp", -3.4, "text", "небольшой снег", "icon", "snow", "city", "Москва")),
                Calendar = CalendarInfo.From(HubLink.Msg("events", new object[]
                {
                    HubLink.Msg("title", "День рождения Ани", "start", "00:00", "end", "23:59", "allDay", true),
                    HubLink.Msg("title", "Созвон с командой", "start", "13:00", "end", "13:30"),
                    HubLink.Msg("title", "Ревью дизайна верхней полосы", "start", "15:00", "end", "16:00"),
                    HubLink.Msg("title", "Тренировка", "start", "18:30", "end", "18:30"),
                    HubLink.Msg("title", "Кино", "start", "21:00", "end", "23:00")
                })),
                Bin = true, BinData = BinInfo.From(HubLink.Msg("count", 12, "bytes", 1395864371L))
            };
        }

        public static void Shot(string file, string over, string what, string islandMode) { Shot(file, over, what, islandMode, false); }

        public static void Shot(string file, string over, string what, string islandMode, bool light) { Shot(file, over, what, islandMode, light, null, false); }

        // light — светлая тема (ключ --light); at — меню или панель застыли через столько мс после начала открытия
        // (ключ --at N, кадр движения), swap — открытие переходом с соседнего меню (ключ --swap)
        public static void Shot(string file, string over, string what, string islandMode, bool light, string at, bool swap)
        {
            bool islandOpen = islandMode == "open";
            const double w = 1440, scale = 2;
            BarTheme.Set(light);
            BarTheme.Attach(true);   // меню и панели снимка — в теме полосы
            BarAccent.Brush.Color = light ? BarAccent.LightFallback : BarAccent.Fallback;
            var view = new TopBarView(TopBarRules.Pixel(scale), DemoFace);
            view.Root.Width = w;
            BarExtras extras = DemoExtras();
            view.SetExtras(extras);
            var state = new TopBarState
            {
                HasVolume = true, Volume = 0.4, NetUp = true, Wireless = true, Battery = BatteryInfo.From(0, 0, 82),
                Island = TopBarRules.Island(HubLink.Msg("width", 220, "expanded", false), TopBarRules.IslandDefault), Now = new DateTime(2026, 11, 27, 12, 40, 0)
            };
            view.Apply(state);
            List<BarItem> demo = Demo(what == "apps" ? 14 : 0);
            view.SetApps(demo, false);
            view.SetTray(DemoTray(), 3);
            var root = new Grid { Width = w, Height = TopBarRules.HeightDip, ClipToBounds = true };
            // Будто обои, сплошная полоса и над ней остров kapsula.txt в вырезе
            var wall = light ? new LinearGradientBrush(Ui.Alpha(Tokens.Palette.Blue, 0.28), Ui.Alpha(Tokens.Palette.Pink, 0.22), 20)
                : new LinearGradientBrush(Ui.Alpha(Tokens.Palette.Blue, 0.55), Ui.Alpha(Tokens.Palette.Purple, 0.55), 20);
            root.Background = new SolidColorBrush(light ? Tokens.Light.Surface : Tokens.Dark.Surface);
            root.Children.Add(new Border { Background = wall });
            root.Children.Add(view.Root);
            System.Windows.Documents.TextElement.SetFontFamily(root, Ui.TextFont);
            root.Measure(new Size(w, TopBarRules.HeightDip));
            root.Arrange(new Rect(0, 0, w, TopBarRules.HeightDip));
            root.UpdateLayout();
            view.Layout();
            root.UpdateLayout();
            // Вырез — остров и запас по бокам; остров — над полосой, как его окно
            root.Children.Add(ShotIsland(w, view.NotchWidth, view.NotchCenter, islandOpen));
            int hover;
            if (over != null && int.TryParse(over, out hover)) view.HoverCell(hover);

            FrameworkElement box = null;     // что лежит под полосой
            Border anchor = null;
            bool alignRight = false, menuBox = false;
            double extraH = 0;
            if (what == "family")
            {
                var menu = new PopMenu();
                TopBarMenus.Family(menu, TopBarRules.CoreRows(true, true), null, null);
                box = Take(menu); anchor = view.Family; menuBox = true;
            }
            else if (what == "menu")
            {
                BarItem browser = demo[1];
                var info = new BarItemInfo { Name = browser.Name, CanPin = true, Pinned = true, Running = true, Active = 0 };
                info.Titles.Add("dev.txt — приложения для Windows");
                info.Titles.Add("Почта — входящие");
                info.Titles.Add("Как устроена панель задач Windows 11 и почему её хочется заменить");
                MenuSection section = TopBarRules.Section(HubLink.Msg("processes", new object[] { "Browser" }, "items", new object[]
                {
                    HubLink.Msg("key", "dark", "label", "Тёмные страницы", "check", true), HubLink.Msg("key", "-"), HubLink.Msg("key", "off", "label", "Выключить расширение", "danger", true)
                }), "aura");
                var menu = new PopMenu();
                TopBarMenus.Fill(menu, TopBarRules.ItemRows(info, section), false, browser.Name, null);
                box = Take(menu); anchor = view.CellOf(browser.Key); menuBox = true;
            }
            else if (what == "quick")
            {
                var q = new QuickView(new QuickState { NetUp = true, Wireless = true, HasVolume = true, Volume = 0.4, Battery = state.Battery, Focus = true, FocusReal = true });
                box = BarFlyout.Box(q.Root); anchor = view.Sys; alignRight = true;
            }
            else if (what == "calendar")
            {
                var c = new CalendarView(state.Now, extras.Calendar);
                box = BarFlyout.Box(c.Root); anchor = view.Clock; alignRight = true;
            }
            else if (what == "weather")
            {
                var v = new WeatherView(extras.Weather);
                box = BarFlyout.Box(v.Root); anchor = view.Weather;
            }
            else if (what == "bin")
            {
                var menu = new PopMenu();
                foreach (BinRow r in BinRules.Menu(extras.BinData, true))
                {
                    if (r.Line) { menu.Line(); continue; }
                    menu.Item(r.Label, false, r.Act != null && r.Enabled ? new Action(delegate { }) : null);
                }
                box = Take(menu); anchor = view.Bin; menuBox = true;
            }
            else if (what == "apps")
            {
                box = BarFlyout.Box(view.OverflowPanel(view.Hidden)); anchor = view.AppsMore;
            }
            else if (what == "tray")
            {
                var wrap = new WrapPanel { MaxWidth = 6 * 28 };
                foreach (TrayIcon i in view.Overflow)
                {
                    Border b = TrayButton(delegate { return null; }, delegate { return null; });
                    b.Width = b.Height = 28; b.Margin = new Thickness(0); b.Padding = new Thickness(0);
                    Show(b, i);
                    wrap.Children.Add(b);
                }
                box = BarFlyout.Box(new Border { Padding = new Thickness(4), Child = wrap }); anchor = view.TrayMore; alignRight = true;
            }
            else if (what == "preview")
            {
                BarItem browser = demo[1];
                string[] titles = { "dev.txt — приложения для Windows", "Почта — входящие", "Как устроена панель задач Windows 11 и почему её хочется заменить" };
                double[] aspects = { 1.6, 1.33, 1.78 };
                var cards = new List<PreviewCard>();
                for (int i = 0; i < titles.Length; i++) cards.Add(new PreviewCard { Hwnd = new IntPtr(60 + i), Title = titles[i], Aspect = aspects[i], Minimized = i == 2 });
                FrameworkElement panes = new PreviewView(cards, delegate(double px) { return DemoFace(browser, px); }, true, Tokens.Radius.Block).Root;
                panes.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Direction = 270, Opacity = 0.4, Color = Colors.Black };
                box = panes; anchor = view.CellOf(browser.Key);
                view.HoverCell(1);
            }
            if (box != null && anchor != null)
            {
                box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Point pos = anchor.TranslatePoint(new Point(0, 0), root);
                double bw = box.DesiredSize.Width, bh = box.DesiredSize.Height;
                // Поле под тень у меню и панелей (Margin) здесь заменяется местом в снимке: видимый край — у кнопки, под полосой
                Thickness m = box.Margin;
                double visW = bw - m.Left - m.Right, visH = bh - m.Top - m.Bottom;
                double x = what == "preview" ? pos.X + anchor.ActualWidth / 2 - bw / 2 : alignRight ? pos.X + anchor.ActualWidth - visW : pos.X;
                x = Math.Max(4, Math.Min(w - visW - 4, x));
                double y = what == "preview" ? PreviewWindow.Gap : BarFlyout.Gap;   // от низа полосы
                box.HorizontalAlignment = HorizontalAlignment.Left;
                box.VerticalAlignment = VerticalAlignment.Top;
                box.Margin = new Thickness(x, y, 0, 0);
                if (menuBox || what != "preview") view.Opened(anchor);
                extraH = y + visH + 12;
                double ms;
                if (at != null && double.TryParse(at, NumberStyles.Float, CultureInfo.InvariantCulture, out ms))
                {
                    double origin = Fluent.Origin(pos.X + anchor.ActualWidth / 2, x, visW);
                    if (what == "preview")
                    {
                        // Панель окон — обычное окно: оно само съезжает на 8 точек и проявляется, не растёт
                        double o, dy, s;
                        Fluent.Pose(ms, swap, out o, out dy, out s);
                        box.Opacity = o;
                        box.RenderTransform = new TranslateTransform(0, dy);
                    }
                    else Fluent.Freeze(box, origin, ms, swap);
                }
                // Окно меню начинается у нижнего края полосы: то, что при выезде выше него, срезается, как на экране
                var under = new Grid { Margin = new Thickness(0, TopBarRules.HeightDip, 0, 0), ClipToBounds = true, Children = { box } };
                root.Children.Add(under);
            }
            if (islandOpen) extraH = Math.Max(extraH, ShotIslandOpenH + 12 - TopBarRules.HeightDip);
            double h = TopBarRules.HeightDip + Math.Max(0, extraH);
            root.Height = h;
            Program.Save(root, w, h, scale, file);
        }

        // Содержимое PopMenu — в снимок (окно не показывается); поле под тень остаётся у него как Margin
        static FrameworkElement Take(PopMenu menu) { return Take(menu, false); }

        static FrameworkElement Take(PopMenu menu, bool up)
        {
            TopBarMenus.Theme(menu, up);
            var box = (FrameworkElement)menu.Content;
            menu.Content = null;
            return box;
        }

        // ───────── Снимок «Панели» (--shot файл.png --panel [--expanded] [--open quick|weather|calendar|bin|preview|menu|tray]
        // [--light] [--at N]) ─────────
        // Свёрнутая — полоса с ручкой; --expanded — развёрнутая; --open — развёрнута и над ней открыто меню или панель.
        // --at N: без --open — кадр разворачивания через N мс; с --open — открытое застыло через N мс после начала.
        public static void PanelShot(string file, bool expanded, string what, bool light, string at)
        {
            const double w = 1440, scale = 2, ph = PanelRules.ExpandedDip;
            BarTheme.Set(light);
            BarTheme.Attach(true);
            BarAccent.Brush.Color = light ? BarAccent.LightFallback : BarAccent.Fallback;
            var view = new TopBarView(TopBarRules.Pixel(scale), DemoFace, true);
            view.Root.Width = w;
            BarExtras extras = DemoExtras();
            view.SetExtras(extras);
            var state = new TopBarState { HasVolume = true, Volume = 0.4, NetUp = true, Wireless = true, Battery = BatteryInfo.From(0, 0, 82), Now = new DateTime(2026, 11, 27, 12, 40, 0) };
            view.Apply(state);
            List<BarItem> demo = Demo(0);
            view.SetApps(demo, false);
            view.SetTray(DemoTray(), 3);
            var frame = new PanelFrame(view);
            double ms = 0;
            bool timed = at != null && double.TryParse(at, NumberStyles.Float, CultureInfo.InvariantCulture, out ms);
            if (!timed) ms = 0;
            double p = expanded || what != null ? 1 : 0;
            if (timed && what == null) p = Bezier.Fluent.Ease(Math.Min(1, Math.Max(0, ms) / PanelRules.ExpandMs));
            frame.Pose(p);

            FrameworkElement box = null;
            Border anchor = null;
            bool alignRight = false;
            if (what == "quick")
            {
                var q = new QuickView(new QuickState { NetUp = true, Wireless = true, HasVolume = true, Volume = 0.4, Battery = state.Battery, Focus = true, FocusReal = true });
                box = BarFlyout.Box(q.Root, true); anchor = view.Sys; alignRight = true;
            }
            else if (what == "calendar") { box = BarFlyout.Box(new CalendarView(state.Now, extras.Calendar).Root, true); anchor = view.Clock; alignRight = true; }
            else if (what == "weather") { box = BarFlyout.Box(new WeatherView(extras.Weather).Root, true); anchor = view.Weather; }
            else if (what == "bin")
            {
                var menu = new PopMenu();
                foreach (BinRow r in BinRules.Menu(extras.BinData, true))
                {
                    if (r.Line) { menu.Line(); continue; }
                    menu.Item(r.Label, false, r.Act != null && r.Enabled ? new Action(delegate { }) : null);
                }
                box = Take(menu, true); anchor = view.Bin; alignRight = true;
            }
            else if (what == "menu")
            {
                BarItem browser = demo[1];
                var info = new BarItemInfo { Name = browser.Name, CanPin = true, Pinned = true, Running = true, Active = 0 };
                info.Titles.Add("dev.txt — приложения для Windows");
                info.Titles.Add("Почта — входящие");
                info.Titles.Add("Как устроена панель задач Windows 11 и почему её хочется заменить");
                var menu = new PopMenu();
                TopBarMenus.Fill(menu, TopBarRules.ItemRows(info, null), false, browser.Name, null);
                box = Take(menu, true); anchor = view.CellOf(browser.Key);
            }
            else if (what == "tray")
            {
                var wrap = new WrapPanel { MaxWidth = 6 * 28 };
                foreach (TrayIcon i in view.Overflow)
                {
                    Border b = TrayButton(delegate { return null; }, delegate { return null; });
                    b.Width = b.Height = 28; b.Margin = new Thickness(0); b.Padding = new Thickness(0);
                    Show(b, i);
                    wrap.Children.Add(b);
                }
                box = BarFlyout.Box(new Border { Padding = new Thickness(4), Child = wrap }, true); anchor = view.TrayMore; alignRight = true;
            }
            else if (what == "preview")
            {
                BarItem browser = demo[1];
                string[] titles = { "dev.txt — приложения для Windows", "Почта — входящие", "Как устроена панель задач Windows 11 и почему её хочется заменить" };
                double[] aspects = { 1.6, 1.33, 1.78 };
                var cards = new List<PreviewCard>();
                for (int i = 0; i < titles.Length; i++) cards.Add(new PreviewCard { Hwnd = new IntPtr(60 + i), Title = titles[i], Aspect = aspects[i], Minimized = i == 2 });
                FrameworkElement panes = new PreviewView(cards, delegate(double px) { return DemoFace(browser, px); }, true, Tokens.Radius.Block).Root;
                panes.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Direction = 270, Opacity = 0.4, Color = Colors.Black };
                box = panes; anchor = view.CellOf(browser.Key);
            }

            // Поле под тень у меню и панелей (Margin) здесь заменяется местом в снимке: видимый край — у кнопки, над панелью
            double above = 0, visW = 0, visH = 0, gap = what == "preview" ? PreviewWindow.Gap : BarFlyout.Gap;
            if (box != null)
            {
                box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Thickness bm = box.Margin;
                visW = box.DesiredSize.Width - bm.Left - bm.Right; visH = box.DesiredSize.Height - bm.Top - bm.Bottom;
                above = visH + gap + 12;
            }
            else above = 40;   // немного обоев над панелью: видно, что она лежит у края экрана
            double h = ph + above;
            var root = new Grid { Width = w, Height = h, ClipToBounds = true };
            var wall = light ? new LinearGradientBrush(Ui.Alpha(Tokens.Palette.Blue, 0.28), Ui.Alpha(Tokens.Palette.Pink, 0.22), 20)
                : new LinearGradientBrush(Ui.Alpha(Tokens.Palette.Blue, 0.55), Ui.Alpha(Tokens.Palette.Purple, 0.55), 20);
            root.Background = new SolidColorBrush(light ? Tokens.Light.Surface : Tokens.Dark.Surface);
            root.Children.Add(new Border { Background = wall });
            frame.Root.VerticalAlignment = VerticalAlignment.Bottom;
            frame.Root.Width = w;
            root.Children.Add(frame.Root);
            System.Windows.Documents.TextElement.SetFontFamily(root, Ui.TextFont);
            root.Measure(new Size(w, h));
            root.Arrange(new Rect(0, 0, w, h));
            root.UpdateLayout();
            view.Layout();
            root.UpdateLayout();
            if (box != null && anchor != null)
            {
                if (what == "preview") view.HoverCell(1); else view.Opened(anchor);
                Point pos = anchor.TranslatePoint(new Point(0, 0), root);
                double x = what == "preview" ? pos.X + anchor.ActualWidth / 2 - visW / 2 : alignRight ? pos.X + anchor.ActualWidth - visW : pos.X;
                x = Math.Max(4, Math.Min(w - visW - 4, x));
                box.HorizontalAlignment = HorizontalAlignment.Left;
                box.VerticalAlignment = VerticalAlignment.Top;
                box.Margin = new Thickness(x, h - ph - gap - visH, 0, 0);
                if (timed)
                {
                    double origin = Fluent.Origin(pos.X + anchor.ActualWidth / 2, x, visW);
                    if (what == "preview")
                    {
                        double o, dy, s;
                        Fluent.Pose(ms, false, out o, out dy, out s);
                        box.Opacity = o;
                        box.RenderTransform = new TranslateTransform(0, -dy);
                    }
                    else Fluent.Freeze(box, origin, ms, false, true);
                }
                // Окно меню кончается у верха панели: то, что при выезде ниже него, срезается, как на экране
                var over = new Grid { Margin = new Thickness(0, 0, 0, ph), ClipToBounds = true, Children = { box } };
                root.Children.Add(over);
            }
            Program.Save(root, w, h, scale, file);
        }
    }

    // ───────── «Панель»: подложка, содержимое и ручка ─────────
    // Подложка растёт от свёрнутой полосы (24) до развёрнутой (48), содержимое въезжает вместе с её верхом и
    // проявляется, ручка гаснет (PanelRules.Pose). Одно и то же для окна (TopBarWindow) и для снимка.
    class PanelFrame
    {
        public readonly Grid Root = new Grid { SnapsToDevicePixels = true, ClipToBounds = true, Height = PanelRules.ExpandedDip };
        public readonly Border Surface, Handle;
        public readonly TopBarView View;
        public double Now { get; private set; }

        public PanelFrame(TopBarView view)
        {
            View = view;
            Surface = new Border
            {
                VerticalAlignment = VerticalAlignment.Bottom, Height = PanelRules.CollapsedDip, Background = BarTheme.Solid,
                // Черта сверху — поверх сплошного фона: полупрозрачная кромка самой подложки пропускала бы окна под панелью
                Child = new Border { BorderBrush = BarTheme.Separator, BorderThickness = new Thickness(0, 1, 0, 0) }
            };
            Handle = new Border
            {
                Width = PanelRules.HandleW, Height = PanelRules.HandleH, CornerRadius = new CornerRadius(PanelRules.HandleH / 2), Background = BarTheme.Handle,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, (PanelRules.CollapsedDip - PanelRules.HandleH) / 2), IsHitTestVisible = false
            };
            Root.Children.Add(Surface);
            Root.Children.Add(view.Root);
            Root.Children.Add(Handle);
            Pose(0);
        }

        // p — развёрнутость: 0 — свёрнута, 1 — развёрнута. Щелчки содержимое берёт, только когда развернулось наполовину.
        public void Pose(double p)
        {
            double surface, lift, content, handle;
            PanelRules.Pose(p, out surface, out lift, out content, out handle);
            Now = Math.Max(0, Math.Min(1, double.IsNaN(p) ? 0 : p));
            Surface.Height = surface;
            View.Slide.Y = lift;
            View.Root.Opacity = content;
            Handle.Opacity = handle;
            Handle.Visibility = handle <= 0.001 ? Visibility.Hidden : Visibility.Visible;
            bool hits = Now > 0.5;
            if (View.Root.IsHitTestVisible != hits) View.Root.IsHitTestVisible = hits;
        }
    }

    // ───────── Меню полосы — общее PopMenu из kit.txt (уже как контекстное меню Windows 11) ─────────
    static class TopBarMenus
    {
        public const double Shadow = 18;   // поле под тень вокруг PopMenu (как в Ui.cs)
        static readonly Brush armedText = Ui.Solid(Tokens.Palette.Brand);

        // Строки — в меню. run — что сделать по пункту (null — снимок: пункты ничего не делают).
        // core — шапка с зверьком core.txt; header — подпись сверху (название программы).
        public static void Fill(PopMenu menu, List<BarRow> rows, bool core, string header, Action<string> run)
        {
            if (core) menu.Brand(TopBarRules.CoreSprite, "core");
            else if (!string.IsNullOrEmpty(header)) menu.Header(Ui.T(header, Tokens.Size.Body, BarTheme.Label2, FontWeights.SemiBold));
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

        // Меню кнопки семьи: пункты core.txt, под чертой — четыре плитки питания
        public static void Family(PopMenu menu, List<BarRow> rows, Action<string> run, Action close)
        {
            Fill(menu, rows, true, null, run);
            menu.Line();
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(-6, 0, -6, 0) };
            foreach (BarRow t in TopBarRules.PowerTiles()) row.Children.Add(Tile(t, run, close));
            menu.Header(row);
        }

        // Плитка питания: значок и подпись под ним; подсветка — как у строк меню. Опасная (Confirm) — со второго нажатия:
        // первое меняет подпись на «Точно?», через несколько секунд она возвращается сама.
        static Border Tile(BarRow r, Action<string> run, Action close)
        {
            var icon = BarGlyphs.Icon(r.Glyph ?? "", 16, BarTheme.Label);
            icon.Margin = new Thickness(0, 0, 0, 6);
            var label = BarGlyphs.Text(r.Label, 12, BarTheme.Label2);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            var back = BarTheme.Hover();
            var b = new Border
            {
                Width = 78, Height = 60, Margin = new Thickness(1, 0, 1, 0), CornerRadius = new CornerRadius(Tokens.Radius.Control), Background = back,
                Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { icon, label } }, ToolTip = r.Confirm ?? r.Label
            };
            bool armed = false;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(TopBarRules.ConfirmSeconds) };
            Action disarm = delegate { timer.Stop(); armed = false; label.Text = r.Label; label.Foreground = BarTheme.Label2; };
            timer.Tick += delegate { disarm(); };
            b.MouseEnter += delegate { BarGlyphs.Shade(back, TopBarRules.HoverAlpha, b); };
            b.MouseLeave += delegate { BarGlyphs.Shade(back, 0, b); };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; BarGlyphs.Shade(back, TopBarRules.PressAlpha, b); };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                BarGlyphs.Shade(back, TopBarRules.HoverAlpha, b);
                if (r.Confirm != null && !armed) { armed = true; label.Text = "Точно?"; label.Foreground = armedText; timer.Stop(); timer.Start(); return; }
                disarm();
                if (close != null) close();
                if (run != null) run(r.Act);
            };
            return b;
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

        // Меню под полосой: левый край (alignRight — правый) — по x, верх — на 4 точки ниже полосы; выезжает из-под
        // неё на 8 точек и проявляется (всё в точках WPF экрана)
        // Фон меню kit.txt всегда тёмный: у полосы — её фон (светлый в светлой теме) и тень мягче. Строки и подсветка
        // рисуются общими кистями Ui — пока полоса есть, они уже в её теме (BarTheme.Attach).
        public static void Theme(PopMenu menu) { Theme(menu, false); }

        // up — меню над «Панелью»: зазор снизу, поле под тень сверху
        public static void Theme(PopMenu menu, bool up)
        {
            var box = menu.Content as Border;
            if (box == null) return;
            box.Background = BarTheme.Menu;
            box.Margin = up ? BarFlyout.RoomUp : BarFlyout.Room;   // сверху — только зазор: окно меню начинается у низа полосы и не заходит на неё
            var fx = box.Effect as System.Windows.Media.Effects.DropShadowEffect;
            if (fx != null && !fx.IsFrozen) fx.Opacity = BarTheme.Shadow;
        }

        // anchor — середина кнопки (точки WPF экрана): оттуда меню растёт; swap — переход с соседнего меню
        public static void ShowBelow(PopMenu menu, double x, bool alignRight, double top, double anchor, bool swap)
        {
            Theme(menu);
            var box = (FrameworkElement)menu.Content;
            box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = box.DesiredSize.Width;
            double left = alignRight ? x - w + Shadow : x - Shadow;
            double screen = SystemParameters.PrimaryScreenWidth;
            menu.Left = Math.Max(-Shadow + 4, Math.Min(screen + Shadow - 4 - w, left));
            menu.Top = top;
            Fluent.Prepare(box);
            menu.Show();
            Fluent.Enter(box, Fluent.Origin(anchor, menu.Left + Shadow, w - 2 * Shadow), swap);
            menu.Activate();
        }

        // Над «Панелью»: bottom — её верх; меню растёт от нижнего края и выезжает вверх
        public static void ShowAbove(PopMenu menu, double x, bool alignRight, double bottom, double anchor, bool swap)
        {
            Theme(menu, true);
            var box = (FrameworkElement)menu.Content;
            box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = box.DesiredSize.Width, h = box.DesiredSize.Height;
            double left = alignRight ? x - w + Shadow : x - Shadow;
            double screen = SystemParameters.PrimaryScreenWidth;
            menu.Left = Math.Max(-Shadow + 4, Math.Min(screen + Shadow - 4 - w, left));
            menu.Top = bottom - h;
            Fluent.Prepare(box);
            menu.Show();
            Fluent.Enter(box, Fluent.Origin(anchor, menu.Left + Shadow, w - 2 * Shadow), swap, true);
            menu.Activate();
        }
    }

    // ───────── Панель под полосой: быстрые настройки, календарь, значки за «…» и «^» ─────────
    // Как всплывающие панели Windows 11: тёмная, углы 8, кромка, тень; выезжает из-под полосы на 8 точек и проявляется,
    // уходит так же. Закрывается щелчком мимо и Esc.
    class BarFlyout : Window
    {
        public const double Shadow = 18;
        readonly Border box;
        bool closing;

        public BarFlyout(FrameworkElement content) : this(content, false) { }

        readonly bool up;   // над «Панелью»: поле под тень сверху и с боков, зазор снизу; выезжает вверх

        public BarFlyout(FrameworkElement content, bool up)
        {
            this.up = up;
            Title = "dock.txt";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            FontFamily = Ui.TextFont;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            box = Box(content, up);
            Content = box;
            Deactivated += delegate { Shut(); };
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) Shut(); };
            Closing += delegate { closing = true; };
        }

        // Рамка панели — и для окна, и для снимка
        // Зазор между полосой и панелью. Поле под тень — с боков и снизу; сверху его нет: окно панели начинается у низа
        // полосы, не перекрывает её нижние точки (щелчок и наведение по кнопкам доходят до полосы), а выезд из-под неё
        // срезается краем окна.
        public const double Gap = 4;
        public static readonly Thickness Room = new Thickness(Shadow, Gap, Shadow, Shadow), RoomUp = new Thickness(Shadow, Shadow, Shadow, Gap);

        public static Border Box(FrameworkElement content) { return Box(content, false); }

        public static Border Box(FrameworkElement content, bool up)
        {
            return new Border
            {
                Margin = up ? RoomUp : Room, CornerRadius = new CornerRadius(Tokens.Radius.Block), Background = BarTheme.Menu,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = Shadow, ShadowDepth = 4, Direction = 270, Opacity = BarTheme.Shadow, Color = Colors.Black },
                Child = new Border { CornerRadius = new CornerRadius(Tokens.Radius.Block), Background = Brushes.Transparent, BorderBrush = BarTheme.Rim, BorderThickness = new Thickness(1), Child = content }
            };
        }

        public FrameworkElement Frame { get { return box; } }

        // x — левый край (alignRight — правый) видимой панели, top — низ полосы, anchor — середина кнопки (оттуда панель
        // растёт); в точках WPF экрана. swap — переход с соседнего меню.
        public void OpenBelow(double x, bool alignRight, double top, double anchor, bool swap)
        {
            box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = box.DesiredSize.Width;
            double left = alignRight ? x - w + Shadow : x - Shadow;
            double screen = SystemParameters.PrimaryScreenWidth;
            Left = Math.Max(-Shadow + 4, Math.Min(screen + Shadow - 4 - w, left));
            Top = top;
            Fluent.Prepare(box);
            Show();
            Fluent.Enter(box, Fluent.Origin(anchor, Left + Shadow, w - 2 * Shadow), swap);
            Activate();
        }

        // Над «Панелью»: bottom — верх панели (точки WPF экрана), нижний край окна панели — у него
        public void OpenAbove(double x, bool alignRight, double bottom, double anchor, bool swap)
        {
            box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = box.DesiredSize.Width, h = box.DesiredSize.Height;
            double left = alignRight ? x - w + Shadow : x - Shadow;
            double screen = SystemParameters.PrimaryScreenWidth;
            Left = Math.Max(-Shadow + 4, Math.Min(screen + Shadow - 4 - w, left));
            Top = bottom - h;
            Fluent.Prepare(box);
            Show();
            Fluent.Enter(box, Fluent.Origin(anchor, Left + Shadow, w - 2 * Shadow), swap, true);
            Activate();
        }

        public void Shut()
        {
            if (closing) return;
            closing = true;
            Fluent.Leave(box, delegate { try { Close(); } catch { } });
        }
    }

    // Значки трея, которым не хватило места: за стрелкой «^»
    class TrayOverflow : BarFlyout
    {
        const double PerRow = 6;
        readonly WrapPanel panel;
        public Action<TrayIcon, MouseButtonKind, bool, bool> Mouse;
        public Action<TrayIcon> Enter;

        public TrayOverflow() : this(false) { }

        public TrayOverflow(bool up) : this(new WrapPanel { MaxWidth = PerRow * 28 }, up) { }

        TrayOverflow(WrapPanel panel, bool up) : base(new Border { Padding = new Thickness(4), Child = panel }, up) { this.panel = panel; Title = "dock.txt — значки"; }

        public void Fill(List<TrayIcon> icons)
        {
            panel.Children.Clear();
            foreach (TrayIcon i in icons)
            {
                Border b = TopBarView.TrayButton(delegate { return Mouse; }, delegate { return Enter; });
                b.Height = 28;
                b.Width = 28;
                b.Margin = new Thickness(0);
                b.Padding = new Thickness(0);
                TopBarView.Show(b, i);
                panel.Children.Add(b);
            }
            if (icons.Count == 0) Shut();
        }
    }

    // ───────── Быстрые настройки ─────────
    // Как у Windows 11: три плитки (Wi-Fi, Bluetooth, «Не беспокоить»), громкость с кнопкой «без звука», внизу — заряд
    // батареи (если она есть) и шестерёнка «Параметры». Плитки, которые нельзя переключить самим, открывают нужную
    // страницу «Параметров»; «Не беспокоить» переключается по-настоящему, когда на связи core.txt (общий для семьи).
    class QuickView
    {
        public const double W = 360;
        public readonly FrameworkElement Root;
        public Action<string> Act;        // wifi, bluetooth, focus, mute, settings, battery
        public Action<double> Volume;     // ползунок двигают — новая громкость (0…1)
        readonly VolumeSlider slider;
        readonly TextBlock percent, speaker;
        readonly Border focusTile;
        readonly TextBlock focusIcon;
        bool muted, focusOn;

        public QuickView(QuickState s)
        {
            var main = new StackPanel { Margin = new Thickness(16, 16, 16, 12) };
            var tiles = new UniformGrid { Columns = 3 };
            tiles.Children.Add(Tile(TopBarRules.GlyphWifi, s.NetUp && s.Wireless ? "Wi-Fi" : s.NetUp ? "Сеть" : "Нет сети", s.NetUp && s.Wireless, "Открыть параметры Wi-Fi", "wifi"));
            tiles.Children.Add(Tile(TopBarRules.GlyphBluetooth, "Bluetooth", false, "Открыть параметры Bluetooth", "bluetooth"));
            FrameworkElement focus = Tile(TopBarRules.GlyphQuiet, "Не беспокоить", s.Focus, s.FocusReal ? "Не беспокоить — для всех приложений dev.txt" : "Открыть параметры уведомлений", "focus");
            focusTile = (Border)((StackPanel)focus).Children[0];
            focusIcon = (TextBlock)focusTile.Child;
            focusOn = s.Focus;
            tiles.Children.Add(focus);
            main.Children.Add(tiles);

            var sound = new Grid { Margin = new Thickness(0, 22, 0, 0) };
            sound.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            sound.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sound.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            speaker = BarGlyphs.Icon(TopBarRules.VolumeGlyph(s.Volume, s.Muted), 16, BarTheme.Label);
            Border mute = TopBarView.Hoverable(speaker);
            mute.Width = 32; mute.Height = 32; mute.Padding = new Thickness(0); mute.Margin = new Thickness(0);
            mute.ToolTip = "Выключить или включить звук";
            Press(mute, "mute");
            slider = new VolumeSlider(s.Volume);
            slider.Changed = delegate(double v) { ShowPercent(v, false); if (Volume != null) Volume(v); };
            Grid.SetColumn(slider.Root, 1);
            percent = BarGlyphs.Text("", 12, BarTheme.Label2);
            percent.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(percent, 2);
            sound.Children.Add(mute);
            sound.Children.Add(slider.Root);
            sound.Children.Add(percent);
            if (!s.HasVolume) { sound.IsEnabled = false; sound.Opacity = 0.5; }
            main.Children.Add(sound);
            muted = s.Muted;
            ShowPercent(s.Volume, s.Muted);

            var foot = new DockPanel { LastChildFill = false, Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            if (s.Battery != null && s.Battery.Has)
            {
                var bat = new StackPanel { Orientation = Orientation.Horizontal, Children = { BarGlyphs.Icon(TopBarRules.BatteryGlyph(s.Battery.Percent, s.Battery.Charging), 16, BarTheme.Label), BarGlyphs.Text(s.Battery.Percent + " %", 12, BarTheme.Label) } };
                ((FrameworkElement)bat.Children[1]).Margin = new Thickness(8, 0, 0, 1);
                Border b = TopBarView.Hoverable(bat);
                b.ToolTip = s.Battery.Tip;
                Press(b, "battery");
                DockPanel.SetDock(b, System.Windows.Controls.Dock.Left);
                foot.Children.Add(b);
            }
            Border gear = TopBarView.Hoverable(BarGlyphs.Icon(TopBarRules.GlyphGear, 16, BarTheme.Label));
            gear.Width = 36; gear.Padding = new Thickness(0);
            gear.ToolTip = "Параметры";
            Press(gear, "settings");
            DockPanel.SetDock(gear, System.Windows.Controls.Dock.Right);
            foot.Children.Add(gear);
            var footer = new Border
            {
                Height = 48, CornerRadius = new CornerRadius(0, 0, Tokens.Radius.Block, Tokens.Radius.Block), Background = BarTheme.Footer,
                BorderBrush = BarTheme.Separator, BorderThickness = new Thickness(0, 1, 0, 0), Child = foot
            };
            Root = new StackPanel { Width = W, Children = { main, footer } };
        }

        void Press(Border b, string what)
        {
            b.MouseEnter += delegate { TopBarView.Glow(b, true); };
            b.MouseLeave += delegate { TopBarView.Glow(b, false); };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; TopBarView.Glow(b, TopBarRules.PressAlpha); };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; TopBarView.Glow(b, b.IsMouseOver); if (Act != null) Act(what); };
        }

        // Плитка: кнопка 48 точек со значком (включена — залита акцентом) и подпись под ней
        FrameworkElement Tile(string glyph, string label, bool on, string tip, string what)
        {
            var icon = BarGlyphs.Icon(glyph, 16, on ? BarAccent.Text : BarTheme.Label);
            var face = new Border
            {
                Height = 48, Margin = new Thickness(5, 0, 5, 0), CornerRadius = new CornerRadius(Tokens.Radius.Control),
                Background = on ? (Brush)BarAccent.Brush : BarTheme.Tile, BorderBrush = BarTheme.Rim, BorderThickness = new Thickness(on ? 0 : 1), Child = icon, ToolTip = tip
            };
            // Подсветка и нажатие — за те же 83 мс, что у всех кнопок полосы, а не скачком
            face.MouseEnter += delegate { Dim(face, 0.88); };
            face.MouseLeave += delegate { Dim(face, 1); };
            face.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Dim(face, 0.76); };
            face.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Dim(face, face.IsMouseOver ? 0.88 : 1); if (Act != null) Act(what); };
            var text = BarGlyphs.Text(label, 12, BarTheme.Label);
            text.HorizontalAlignment = HorizontalAlignment.Center;
            text.Margin = new Thickness(0, 6, 0, 0);
            return new StackPanel { Children = { face, text } };
        }

        static void Dim(UIElement e, double to)
        {
            if (!Ui.Live(e)) { e.BeginAnimation(UIElement.OpacityProperty, null); e.Opacity = to; return; }
            e.BeginAnimation(UIElement.OpacityProperty, Fluent.To(to, Fluent.HoverMs));
        }

        // «Не беспокоить» переключили (по слову core.txt) — плитка меняет вид
        public void SetFocus(bool on)
        {
            if (on == focusOn) return;
            focusOn = on;
            focusTile.Background = on ? (Brush)BarAccent.Brush : BarTheme.Tile;
            focusTile.BorderThickness = new Thickness(on ? 0 : 1);
            focusIcon.Foreground = on ? BarAccent.Text : BarTheme.Label;
        }

        // Громкость сменилась снаружи (колесо, клавиши) — ползунок встаёт туда же, если его сейчас не держат
        public void SetVolume(double level, bool mute)
        {
            muted = mute;
            if (!slider.Held) slider.Value = level;
            ShowPercent(slider.Held ? slider.Value : level, mute);
        }

        void ShowPercent(double level, bool mute)
        {
            percent.Text = VolumeMath.Percent(level).ToString(CultureInfo.InvariantCulture);
            speaker.Text = TopBarRules.VolumeGlyph(level, mute || muted && level <= 0);
        }
    }

    // Ползунок громкости, как в быстрых настройках Windows 11: дорожка 4, заливка акцентом, бегунок — диск с точкой.
    // Громкость меняется сразу, пока его ведут; колесо — по 2 %.
    class VolumeSlider
    {
        const double Knob = 20;
        public readonly Grid Root;
        readonly Border fill, knob;
        readonly TranslateTransform knobX = new TranslateTransform();
        double value;
        public Action<double> Changed;
        public bool Held { get { return Root.IsMouseCaptured; } }

        public VolumeSlider(double v)
        {
            fill = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = BarAccent.Brush, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Knob / 2, 0, 0, 0) };
            var track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = BarTheme.Label3, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Knob / 2, 0, Knob / 2, 0) };
            var dot = new Ellipse { Width = 12, Height = 12, Fill = BarAccent.Brush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            knob = new Border
            {
                Width = Knob, Height = Knob, CornerRadius = new CornerRadius(Knob / 2), Background = BarTheme.Thumb, BorderBrush = BarTheme.Rim, BorderThickness = new Thickness(1), Child = dot,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, RenderTransform = knobX
            };
            knob.MouseEnter += delegate { dot.Width = dot.Height = 14; };
            knob.MouseLeave += delegate { dot.Width = dot.Height = 12; };
            Root = new Grid { Height = 32, Background = Brushes.Transparent, Cursor = Cursors.Hand, Children = { track, fill, knob }, Margin = new Thickness(4, 0, 4, 0) };
            Root.SizeChanged += delegate { Value = value; };
            Root.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Root.CaptureMouse(); Move(e.GetPosition(Root).X); };
            Root.MouseMove += delegate(object s, MouseEventArgs e) { if (Root.IsMouseCaptured) Move(e.GetPosition(Root).X); };
            Root.MouseLeftButtonUp += delegate { if (Root.IsMouseCaptured) Root.ReleaseMouseCapture(); };
            Root.MouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                e.Handled = true;
                double to = Math.Round((value + (e.Delta > 0 ? 0.02 : -0.02)) * 50) / 50;
                Set(to);
            };
            Value = v;
        }

        double Span { get { double w = Root.ActualWidth > 0 ? Root.ActualWidth : 240; return Math.Max(1, w - Knob); } }

        void Move(double x) { Set(Math.Round(Math.Max(0, Math.Min(1, (x - Knob / 2) / Span)) * 100) / 100); }

        void Set(double v)
        {
            double was = value;
            Value = v;
            if (value != was && Changed != null) Changed(value);
        }

        public double Value
        {
            get { return value; }
            set
            {
                this.value = Math.Max(0, Math.Min(1, double.IsNaN(value) ? 0 : value));
                double x = this.value * Span;
                knobX.X = x;
                fill.Width = x;
            }
        }
    }

    // ───────── Погода под кнопкой погоды ─────────
    // То, что прислала kapsula.txt (kapsula.weather: temp, text, icon, city): крупно значок и температура, под ними —
    // состояние и город. Ощущаемой температуры, ветра и прогноза по часам Kapsula не присылает — их здесь и нет.
    // Внизу — «Виджеты Windows» (Win+W): то же, что делал щелчок по виджету погоды в доке.
    class WeatherView
    {
        public const double W = 296;
        public readonly FrameworkElement Root;
        public Action Widgets;

        public WeatherView(WeatherInfo w)
        {
            var city = BarGlyphs.Text(w.City.Length > 0 ? w.City : "Погода", 12, BarTheme.Label2);
            city.FontWeight = FontWeights.SemiBold;
            city.Margin = new Thickness(16, 14, 16, 6);
            FrameworkElement icon = Glyphs.Weather(w.Icon, 44);
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.Margin = new Thickness(0, 0, 14, 0);
            var temp = BarGlyphs.Text(w.TempText, 40, BarTheme.Label);
            temp.FontFamily = Ui.DisplayFont;
            temp.FontWeight = FontWeights.SemiBold;
            temp.LineHeight = 44;
            temp.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            string text = w.Text.Length > 0 ? char.ToUpper(w.Text[0], CultureInfo.CurrentCulture) + w.Text.Substring(1) : "";
            var word = BarGlyphs.Text(text, 14, BarTheme.Label);
            word.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            var now = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16, 0, 16, 16), Children = { icon, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { temp, word } } } };

            var link = new StackPanel { Orientation = Orientation.Horizontal, Children = { BarGlyphs.Icon(TopBarRules.GlyphWidgets, 14, BarTheme.Label), BarGlyphs.Text("Виджеты Windows", 12, BarTheme.Label) } };
            ((FrameworkElement)link.Children[1]).Margin = new Thickness(8, 0, 0, 1);
            Border open = TopBarView.Hoverable(link);
            open.ToolTip = "Погода и новости — виджеты Windows (Win+W)";
            open.MouseEnter += delegate { TopBarView.Glow(open, true); };
            open.MouseLeave += delegate { TopBarView.Glow(open, false); };
            open.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; TopBarView.Glow(open, TopBarRules.PressAlpha); };
            open.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; TopBarView.Glow(open, open.IsMouseOver); if (Widgets != null) Widgets(); };
            var footer = new Border
            {
                Height = 44, CornerRadius = new CornerRadius(0, 0, Tokens.Radius.Block, Tokens.Radius.Block), Background = BarTheme.Footer,
                BorderBrush = BarTheme.Separator, BorderThickness = new Thickness(0, 1, 0, 0), Child = new DockPanel { LastChildFill = false, Margin = new Thickness(8, 0, 8, 0), Children = { open } }
            };
            Root = new StackPanel { Width = W, Children = { city, now, footer } };
        }
    }

    // ───────── Календарь под часами ─────────
    // Как у Windows 11: сегодняшняя дата, месяц со стрелками, неделя с понедельника, сегодня — кружок цвета акцента.
    // Снизу — «Уведомления»: центр уведомлений Windows (Win+N).
    class CalendarView
    {
        const double Day = 40;
        public readonly FrameworkElement Root;
        public Action Notifications;
        readonly DateTime today;
        DateTime month;
        readonly TextBlock title;
        readonly UniformGrid days = new UniformGrid { Columns = 7, Rows = 6 };
        static readonly CultureInfo ru = new CultureInfo("ru-RU");
        readonly List<CalendarEvent> agenda;
        public int AgendaCount { get { return agenda.Count; } }

        public CalendarView(DateTime now) : this(now, null) { }

        // cal — сегодняшние события из kapsula.calendar: ближайшие (до четырёх) — списком под месяцем, у сегодняшнего
        // числа — точка. Другие дни Kapsula не присылает, поэтому точки бывают только у сегодня.
        public CalendarView(DateTime now, CalendarInfo cal)
        {
            agenda = TopBarRules.Agenda(cal, now);
            today = now.Date;
            month = new DateTime(today.Year, today.Month, 1);
            var head = BarGlyphs.Text(Cap(today.ToString("dddd, d MMMM", ru)), 14, BarTheme.Label);
            head.FontWeight = FontWeights.SemiBold;
            head.Margin = new Thickness(16, 14, 16, 10);
            title = BarGlyphs.Text("", 14, BarTheme.Label);
            title.FontWeight = FontWeights.SemiBold;
            var bar = new DockPanel { Margin = new Thickness(12, 0, 8, 4), LastChildFill = true };
            Border next = Arrow(TopBarRules.GlyphChevronDown, 1), prev = Arrow(TopBarRules.GlyphChevronUp, -1);
            DockPanel.SetDock(next, System.Windows.Controls.Dock.Right);
            DockPanel.SetDock(prev, System.Windows.Controls.Dock.Right);
            bar.Children.Add(next);
            bar.Children.Add(prev);
            title.Margin = new Thickness(4, 0, 0, 0);
            bar.Children.Add(title);
            var week = new UniformGrid { Columns = 7, Margin = new Thickness(12, 0, 12, 0) };
            foreach (string d in new[] { "Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс" })
            {
                var t = BarGlyphs.Text(d, 12, BarTheme.Label2);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                t.Height = 28;
                t.Padding = new Thickness(0, 6, 0, 0);
                week.Children.Add(t);
            }
            days.Margin = new Thickness(12, 0, 12, 8);
            days.Width = 7 * Day;
            var bell = new StackPanel { Orientation = Orientation.Horizontal, Children = { BarGlyphs.Icon(TopBarRules.GlyphBell, 14, BarTheme.Label), BarGlyphs.Text("Уведомления", 12, BarTheme.Label) } };
            ((FrameworkElement)bell.Children[1]).Margin = new Thickness(8, 0, 0, 1);
            Border notes = TopBarView.Hoverable(bell);
            notes.ToolTip = "Центр уведомлений Windows";
            notes.MouseEnter += delegate { TopBarView.Glow(notes, true); };
            notes.MouseLeave += delegate { TopBarView.Glow(notes, false); };
            notes.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; if (Notifications != null) Notifications(); };
            var footer = new Border
            {
                Height = 44, CornerRadius = new CornerRadius(0, 0, Tokens.Radius.Block, Tokens.Radius.Block), Background = BarTheme.Footer,
                BorderBrush = BarTheme.Separator, BorderThickness = new Thickness(0, 1, 0, 0), Child = new DockPanel { LastChildFill = false, Margin = new Thickness(8, 0, 8, 0), Children = { notes } }
            };
            var stack = new StackPanel { Width = 7 * Day + 24, Children = { head, new Border { Height = 1, Background = BarTheme.Separator }, new Border { Height = 8 }, bar, week, days } };
            if (agenda.Count > 0) stack.Children.Add(Agenda());
            stack.Children.Add(footer);
            Root = stack;
            Fill();
        }

        // Ближайшие события: полоска акцента, время и название — как список событий под календарём Windows 11
        FrameworkElement Agenda()
        {
            var list = new StackPanel { Margin = new Thickness(12, 0, 12, 10) };
            var cap = BarGlyphs.Text("Сегодня", 12, BarTheme.Label2);
            cap.FontWeight = FontWeights.SemiBold;
            cap.Margin = new Thickness(4, 10, 0, 6);
            list.Children.Add(cap);
            foreach (CalendarEvent e in agenda)
            {
                var mark = new Border { Width = 3, CornerRadius = new CornerRadius(1.5), Background = BarAccent.Brush, Margin = new Thickness(0, 2, 10, 2) };
                var when = BarGlyphs.Text(TopBarRules.AgendaTime(e), 12, BarTheme.Label2);
                var what = BarGlyphs.Text(e.Title.Length > 0 ? e.Title : "Без названия", 12, BarTheme.Label);
                what.FontWeight = FontWeights.SemiBold;
                var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { what, when } };
                var row = new DockPanel { LastChildFill = true };
                DockPanel.SetDock(mark, System.Windows.Controls.Dock.Left);
                row.Children.Add(mark);
                row.Children.Add(lines);
                // Только сведения: команды «открыть календарь» у kapsula.txt нет (и у виджета дока её не было)
                var b = new Border { MinHeight = 40, Padding = new Thickness(6, 4, 8, 4), Margin = new Thickness(0, 0, 0, 2), Child = row };
                b.ToolTip = TopBarRules.AgendaTime(e) + "  " + e.Title;
                list.Children.Add(b);
            }
            return new StackPanel { Children = { new Border { Height = 1, Background = BarTheme.Separator }, list } };
        }

        static string Cap(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0], ru) + s.Substring(1); }

        Border Arrow(string glyph, int step)
        {
            Border b = TopBarView.Hoverable(BarGlyphs.Icon(glyph, 12, BarTheme.Label));
            b.Width = 32; b.Padding = new Thickness(0);
            b.ToolTip = step > 0 ? "Следующий месяц" : "Предыдущий месяц";
            b.MouseEnter += delegate { TopBarView.Glow(b, true); };
            b.MouseLeave += delegate { TopBarView.Glow(b, false); };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; month = month.AddMonths(step); Fill(); };
            return b;
        }

        void Fill()
        {
            title.Text = Cap(ru.DateTimeFormat.MonthNames[month.Month - 1]) + " " + month.Year;
            days.Children.Clear();
            foreach (DateTime d in TopBarRules.Month(month.Year, month.Month))
            {
                bool now = d == today, inMonth = d.Month == month.Month;
                var num = BarGlyphs.Text(d.Day.ToString(CultureInfo.InvariantCulture), 12, now ? BarAccent.Text : inMonth ? BarTheme.Label : BarTheme.Label3);
                num.HorizontalAlignment = HorizontalAlignment.Center;
                var cell = new Grid { Width = Day, Height = Day };
                if (now) cell.Children.Add(new Ellipse { Width = 32, Height = 32, Fill = BarAccent.Brush });
                cell.Children.Add(num);
                // Сегодня есть события — точка под числом
                if (now && agenda.Count > 0)
                    cell.Children.Add(new Ellipse { Width = 4, Height = 4, Fill = BarAccent.Text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 6), IsHitTestVisible = false });
                days.Children.Add(cell);
            }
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
        // height 0 — места не занимать (автоскрытие): занятое отдаётся.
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

    // Чьё окно: своё (меню, панели дока) окном впереди не считается
    static class BarWin
    {
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        public static readonly uint Self = (uint)Process.GetCurrentProcess().Id;

        public static uint Pid(IntPtr hwnd) { uint pid = 0; try { GetWindowThreadProcessId(hwnd, out pid); } catch { } return pid; }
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

    // ───────── Где остров kapsula.txt, если она сама не сказала ─────────
    // Видимое окно процесса Kapsula у верхнего края главного монитора. Окно острова прозрачное и больше самого острова,
    // поэтому оно снимается (PrintWindow, без участия kapsula.txt) и в его строке точек у верха ищется сам остров
    // (TopBarRules.IslandRun). Не вышло — берётся окно целиком.
    static class IslandProbe
    {
        delegate bool EnumProc(IntPtr hwnd, IntPtr data);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFOHEADER { public int Size, Width, Height; public short Planes, BitCount; public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant; }
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr data);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);

        const string Name = "Kapsula";
        static uint pid;
        static DateTime lookedUp = DateTime.MinValue;

        static uint Pid()
        {
            if (pid != 0 && (DateTime.UtcNow - lookedUp).TotalSeconds < 10) return pid;
            lookedUp = DateTime.UtcNow;
            pid = 0;
            try
            {
                Process[] all = Process.GetProcessesByName(Name);
                foreach (Process p in all) { if (pid == 0) pid = (uint)p.Id; p.Dispose(); }
            }
            catch { }
            return pid;
        }

        // Остров на экране: левый и правый край (точки экрана). false — kapsula.txt не запущена или окна у верха нет.
        public static bool Find(PxRect monitor, out int left, out int right)
        {
            left = right = 0;
            uint want = Pid();
            if (want == 0) return false;
            IntPtr best = IntPtr.Zero;
            RECT bestR = new RECT();
            try
            {
                EnumWindows(delegate(IntPtr h, IntPtr d)
                {
                    uint p;
                    GetWindowThreadProcessId(h, out p);
                    if (p != want || !IsWindowVisible(h)) return true;
                    RECT r;
                    if (!GetWindowRect(h, out r)) return true;
                    int w = r.R - r.L;
                    // У верхнего края главного монитора, не во весь экран и не крошка
                    if (r.T > monitor.T + 2 || r.B < monitor.T + 10 || w < 40 || w >= monitor.Width || r.L < monitor.L - 2 || r.R > monitor.R + 2) return true;
                    if (best == IntPtr.Zero || w > bestR.R - bestR.L) { best = h; bestR = r; }
                    return true;
                }, IntPtr.Zero);
            }
            catch { return false; }
            if (best == IntPtr.Zero) { pid = 0; return false; }
            left = bestR.L; right = bestR.R;
            int[] row = Row(best, bestR.R - bestR.L, monitor.T - bestR.T + 3);
            int first, last;
            if (TopBarRules.IslandRun(row, out first, out last)) { left = bestR.L + first; right = bestR.L + last + 1; }
            return true;
        }

        // Строка точек окна (ARGB) на высоте y от его верха. null — снять не вышло.
        static int[] Row(IntPtr hwnd, int width, int y)
        {
            if (width <= 0 || width > 8192 || y < 0 || y > 200) return null;
            int height = y + 1;
            var bi = new BITMAPINFOHEADER { Size = Marshal.SizeOf(typeof(BITMAPINFOHEADER)), Width = width, Height = -height, Planes = 1, BitCount = 32 };
            IntPtr dc = CreateCompatibleDC(IntPtr.Zero), bits, bmp = IntPtr.Zero, old = IntPtr.Zero;
            if (dc == IntPtr.Zero) return null;
            try
            {
                bmp = CreateDIBSection(dc, ref bi, 0, out bits, IntPtr.Zero, 0);
                if (bmp == IntPtr.Zero || bits == IntPtr.Zero) return null;
                old = SelectObject(dc, bmp);
                if (!PrintWindow(hwnd, dc, 2)) return null;   // PW_RENDERFULLCONTENT: снимок от Windows, программа не рисует заново
                var row = new int[width];
                Marshal.Copy(new IntPtr(bits.ToInt64() + (long)y * width * 4), row, 0, width);
                return row;
            }
            catch { return null; }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(dc, old);
                if (bmp != IntPtr.Zero) DeleteObject(bmp);
                DeleteDC(dc);
            }
        }
    }

    // ───────── Окно полосы ─────────
    // Создаёт и закрывает его DockWindow (SyncTopBar), только у настоящего дока. Не берёт фокус и не видно в Alt+Tab.
    // Появляется, выезжая сверху (333 мс), уходит обратно вверх (167 мс) — при включении и выключении, в игре и после неё,
    // при автоскрытии. Стекло (одна подложка во всю ширину) едет вместе с ней в тех же кадрах.
    class TopBarWindow : Window
    {
        const int WM_SETTINGCHANGE = 0x1A, WM_DISPLAYCHANGE = 0x7E, WM_DPICHANGED = 0x2E0, WM_WINDOWPOSCHANGED = 0x47, WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3, WM_NCHITTEST = 0x84, HTTRANSPARENT = -1,
            WM_DWMCOLORIZATIONCOLORCHANGED = 0x320;
        const int ABN_POSCHANGED = 1, ABN_FULLSCREENAPP = 2;
        const int GlassEar = 12;   // на сколько точек стекло уходит за край экрана: его скруглённые углы там не видны

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint flags);

        readonly DockWindow dock;
        readonly Store store;
        readonly DockHub hub;
        readonly TopBarView view;
        readonly TopBarState state = new TopBarState();
        GlassBackdrop glass;
        bool glassOn, away, closed, netUp, wireless, rendered, hidden, focus;
        bool openAbove, openLeft, openRight;   // за краем полосы нет другого монитора — стекло можно увести туда
        IntPtr me;
        PxRect band;
        double scale = 1;
        Dictionary<string, MenuSection> menus = new Dictionary<string, MenuSection>();
        readonly Action trayChanged;
        DateTime probedAt = DateTime.MinValue;
        readonly Stopwatch clock = Stopwatch.StartNew();
        long followUntil, lastOver;
        bool following;
        int slideGen;
        List<BarItem> apps = new List<BarItem>();

        // Открытое меню или панель (одно за раз) и чья это кнопка
        Window popup;
        Border popupFor;
        string popupKind, pressing;   // чьё меню открыто (family, system, app…) и какое сейчас открывается
        QuickView quick;
        readonly List<Window> fading = new List<Window>();   // закрытые, но ещё гаснущие меню и панели

        // Окна программы под её значком
        PreviewWindow preview;
        string previewFor, hoverKey;
        readonly DispatcherTimer previewOpen = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(PreviewRules.OpenMs) };
        readonly DispatcherTimer previewShut = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(PreviewRules.CloseMs) };
        // Автоскрытие: двадцать раз в секунду — где курсор
        readonly DispatcherTimer edge = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };

        // «Панель» (вид «panel»): то же окно внизу экрана, свёрнутая полоса с ручкой разворачивается под курсором
        // (PanelRules, PanelFrame). Стекла нет — сплошной фон, как у острова kapsula.txt.
        readonly bool panel;
        readonly PanelFrame frame;
        readonly PanelMotion motion = new PanelMotion(0);
        bool expanded, animating, dragIn;
        int dragGen;

        public bool PanelMode { get { return panel; } }

        public TopBarWindow(DockWindow dock, Store store, DockHub hub)
        {
            this.dock = dock;
            this.store = store;
            this.hub = hub;
            panel = store.View == "panel";
            Title = panel ? "dock.txt — панель" : "dock.txt — верхняя полоса";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;   // стекло под полосой — отдельное окно-подложка (Glass.cs), сквозь фон полосы его видно
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            FontFamily = Ui.TextFont;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            scale = Win.SystemScale();
            // Тема панели задач Windows: полоса, её меню и панели — светлые или тёмные (BarTheme); пока полосы нет — как у дока
            BarTheme.Set(BarTheme.SystemLight());
            BarTheme.Attach(true);
            BarAccent.Refresh();
            view = new TopBarView(TopBarRules.Pixel(scale), delegate(BarItem it, double px) { return dock.BarFace(it.Item, px); }, panel);
            if (panel)
            {
                frame = new PanelFrame(view);
                Content = frame.Root;
                // Свёрнутую полосу можно развернуть и щелчком по ней; над ней несут файлы — разворачивается
                frame.Surface.MouseLeftButtonUp += delegate { if (!expanded) SetExpanded(true); };
                frame.Root.AllowDrop = true;
                // Значки сами отвечают на файлы (и помечают событие обработанным) — панель слушает и обработанные
                DragEventHandler came = delegate { dragGen++; if (!dragIn) { dragIn = true; SetExpanded(true); } };
                DragEventHandler gone = delegate
                {
                    int was = dragGen;
                    Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { if (dragGen == was) { dragIn = false; lastOver = clock.ElapsedMilliseconds; } }));
                };
                frame.Root.AddHandler(UIElement.DragEnterEvent, came, true);
                frame.Root.AddHandler(UIElement.DragOverEvent, came, true);
                frame.Root.AddHandler(UIElement.DragLeaveEvent, gone, true);
                frame.Root.AddHandler(UIElement.DropEvent, gone, true);
            }
            else
            {
                view.Slide.Y = -Hidden;   // за верхним краем: появится, выехав (ContentRendered)
                Content = view.Root;
            }
            view.Pressed = Pressed;
            view.Hovered = Hovered;
            view.AppClick = AppClick;
            view.AppMenu = AppMenu;
            view.AppEnter = AppEnter;
            view.AppLeave = AppLeave;
            view.AppMoved = delegate(BarItem it, int to) { dock.BarMove(it.Item, to); };
            view.DragChanged = delegate(bool on) { if (on) ClosePreview(true); };
            view.Wheel = delegate(int d) { dock.BarWheel(d); };
            view.Middle = delegate { dock.BarMute(); };
            view.TrayMouse = TrayMouse;
            view.TrayEnter = TrayEnter;
            view.DragHover = FileHover;
            view.DropAccepts = delegate(BarItem it) { return it != null && dock.BarDropAccepts(it.Item); };
            view.Dropped = delegate(BarItem it, string[] files) { if (it != null) dock.BarDrop(it.Item, files); };
            dwellTimer.Tick += delegate { DwellTick(); };
            previewOpen.Tick += delegate { previewOpen.Stop(); PreviewDue(); };
            previewShut.Tick += delegate { previewShut.Stop(); PreviewGone(); };
            edge.Tick += delegate { EdgeTick(); };
            BarNet.Read(out netUp, out wireless);
            System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += NetChanged;
            System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += NetAvailable;
            trayChanged = delegate { try { Dispatcher.BeginInvoke(new Action(RefreshTray)); } catch { } };
            TrayHost.Changed = trayChanged;

            SourceInitialized += delegate
            {
                me = new WindowInteropHelper(this).Handle;
                Win.MakeBar(me);
                if (GlassBackdrop.Supported && !panel)
                {
                    try
                    {
                        // Одна подложка во всю ширину, без скруглений: полоса — сплошная, остров выдвигается из неё
                        glass = new GlassBackdrop(false, IntPtr.Zero);
                        glass.CloseAsked = delegate { if (!closed) dock.Quit(); };
                        new WindowInteropHelper(this).Owner = glass.Handle;   // полоса всегда над подложкой
                    }
                    catch { DropGlass(); }
                }
                HwndSource.FromHwnd(me).AddHook(Hook);
                Place();
                ApplyGlass();
                RefreshTray();
                SyncAutoHide();
            };
            ContentRendered += delegate
            {
                if (rendered) return;
                rendered = true;
                lastOver = clock.ElapsedMilliseconds;
                if (panel) return;   // «Панель» появляется свёрнутой, сразу на месте
                if (!away && !closed && !hidden) Slide(true, null);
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

        static double Hidden { get { return TopBarRules.HeightDip + 2; } }

        bool letGo;

        // Док выключает полосу (animated — уезжает вверх) или уходит сам (сразу)
        internal void Dismiss(bool animated)
        {
            letGo = true;
            ClosePopup();
            ClosePreview(true);
            if (animated && !panel && !closed && IsVisible && Ui.Live(view.Root)) Slide(false, delegate { try { Close(); } catch { } });
            else Close();
        }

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
            // Сменили тему («ImmersiveColorSet»), прозрачность или акцент: тема полосы читается заново при любой смене
            // настроек — само чтение дешёвое, а перекраска бывает, только если тема и правда другая
            else if (msg == WM_SETTINGCHANGE || msg == WM_DWMCOLORIZATIONCOLORCHANGED) Dispatcher.BeginInvoke(new Action(ThemeCheck));
            else if (msg == WM_DPICHANGED || msg == WM_DISPLAYCHANGE) { TopAppBar.Dirty(); Dispatcher.BeginInvoke(new Action(Place)); }
            else if (msg == WM_WINDOWPOSCHANGED) TopAppBar.Moved();
            else if (msg == WM_MOUSEACTIVATE) { handled = true; return new IntPtr(MA_NOACTIVATE); }
            else if (msg == WM_NCHITTEST)
            {
                // В вырезе — остров kapsula.txt (его окно и так над полосой): полоса там щелчков не берёт
                long lp = l.ToInt64();
                int hx = (short)(lp & 0xFFFF), hy = (short)((lp >> 16) & 0xFFFF);
                // Над свёрнутой «Панелью» пусто — щелчки там уходят окнам под ней
                if (panel ? PanelRules.PassThrough((hy - band.T) / scale, frame.Now) : InNotch(hx, hy)) { handled = true; return new IntPtr(HTTRANSPARENT); }
            }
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

        static bool Monitor(int x, int y)
        {
            try { return MonitorFromPoint(new POINT { X = x, Y = y }, 0) != IntPtr.Zero; } catch { return true; }   // MONITOR_DEFAULTTONULL
        }

        // Занять место сверху у Windows (с автоскрытием — отдать) и встать туда
        void Place()
        {
            if (closed || me == IntPtr.Zero) return;
            PxRect mon;
            if (!Win.PrimaryMonitor(out mon)) return;
            scale = Scale;
            if (panel)
            {
                // Внизу главного монитора, высотой с развёрнутую панель. Места у Windows своим AppBar не просим: рабочую
                // область держит DockWindow (WorkArea, ReservePx) — ровно свёрнутая высота, вместе с местом Проводника не больше
                TopAppBar.Remove();
                band = new PxRect(mon.L, mon.B - PanelRules.Height(PanelRules.ExpandedDip, scale), mon.R, mon.B);
                Left = band.L / scale; Top = band.T / scale;
                Width = band.Width / scale; Height = band.Height / scale;
                view.Root.Width = Width;
                frame.Root.Width = Width;
                view.Layout();
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(PublishRects));
                return;
            }
            int h = TopBarRules.Height(scale);
            TopAppBar.Sync(me, store.Dir, mon, TopBarRules.Reserve(store.TopBarAutoHide, h));
            band = TopAppBar.Registered ? TopAppBar.Band : TopBarRules.Propose(mon, h);
            Left = band.L / scale; Top = band.T / scale;
            Width = band.Width / scale; Height = band.Height / scale;
            view.Root.Width = Width;
            openAbove = !Monitor(band.L + 1, band.T - 1) && !Monitor(band.R - 2, band.T - 1) && !Monitor((band.L + band.R) / 2, band.T - 1);
            openLeft = !Monitor(band.L - 1, band.T + 1);
            openRight = !Monitor(band.R, band.T + 1);
            view.SetNotch(TopBarRules.Notch(state.Island, Width), state.IslandCenter, false);
            view.Layout();
            SyncGlass();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(PublishRects));
        }

        // Настройки поменялись: автоскрытие — место у Windows отдаётся или занимается снова
        internal void ApplySettings()
        {
            if (closed) return;
            Place();
            SyncAutoHide();
        }

        // ───────── Выезд ─────────
        // show — сверху на место (333 мс, мягкое торможение), иначе — вверх за край (167 мс, с разгоном). done — по приезде.
        void Slide(bool show, Action done)
        {
            int gen = ++slideGen;
            double to = show ? 0 : -Hidden;
            if (!Ui.Live(view.Root))
            {
                view.Slide.BeginAnimation(TranslateTransform.YProperty, null);
                view.Slide.Y = to;
                SyncGlass();
                if (show) PublishRects();
                if (done != null) done();
                return;
            }
            int ms = show ? Fluent.BarMs : Fluent.LeaveMs;
            var a = new DoubleAnimation(to, Fluent.Ms(ms)) { EasingFunction = show ? Bezier.Fluent : Bezier.Exit };
            a.Completed += delegate
            {
                if (gen != slideGen) return;   // за это время поехали в другую сторону
                SyncGlass();
                if (show) PublishRects();
                if (done != null) done();
            };
            view.Slide.BeginAnimation(TranslateTransform.YProperty, a);
            Follow(ms);
        }

        // Стекло следует за полосой каждый кадр, пока она едет
        void Follow(int ms)
        {
            followUntil = clock.ElapsedMilliseconds + ms + 60;
            if (following) return;
            following = true;
            CompositionTarget.Rendering += FollowFrame;
        }

        void FollowFrame(object s, EventArgs e)
        {
            SyncGlass();
            if (clock.ElapsedMilliseconds < followUntil && !closed) return;
            following = false;
            CompositionTarget.Rendering -= FollowFrame;
        }

        // ───────── Автоскрытие ─────────
        // Сколько точек внизу «Панель» держит у Windows (свёрнутая высота); у верхней полосы — нисколько
        internal int ReservePx { get { return panel ? PanelRules.Reserve(PanelRules.Height(PanelRules.CollapsedDip, scale)) : 0; } }

        // ───────── «Панель»: развернуть и свернуть ─────────
        // Двадцать раз в секунду — где курсор (EdgeTick → PanelTick); движение — каждый кадр, пока идёт
        void PanelTick()
        {
            if (away || !rendered || band.Width <= 0) return;
            POINT c;
            if (!GetCursorPos(out c)) return;
            bool inX = c.X >= band.L && c.X < band.R;
            int strip = PanelRules.Height(PanelRules.CollapsedDip, scale);
            bool atStrip = inX && c.Y >= band.B - strip && c.Y <= band.B + 1;
            bool over = inX && c.Y >= band.T - 2 && c.Y <= band.B + 1;
            long now = clock.ElapsedMilliseconds;
            bool busy = Busy || PreviewShown || fading.Count > 0;
            if ((expanded && over) || busy || dragIn) lastOver = now;
            bool want = PanelRules.Expanded(expanded, atStrip, over, busy, dragIn, now - lastOver);
            if (want != expanded) SetExpanded(want);
        }

        void SetExpanded(bool on)
        {
            if (closed || !panel || expanded == on) return;
            expanded = on;
            lastOver = clock.ElapsedMilliseconds;
            if (!on) { ClosePreview(true); ClosePopup(true); }
            long now = clock.ElapsedMilliseconds;
            bool live = Ui.Live(frame.Root) && !away;
            motion.Go(on ? 1 : 0, now, !live ? 0 : on ? PanelRules.ExpandMs : PanelRules.CollapseMs);
            PanelFrameNow();
            if (motion.Running(now) && !animating) { animating = true; CompositionTarget.Rendering += PanelFrameTick; }
        }

        void PanelFrameTick(object s, EventArgs e)
        {
            PanelFrameNow();
            if (!motion.Running(clock.ElapsedMilliseconds) || closed) { animating = false; CompositionTarget.Rendering -= PanelFrameTick; }
        }

        void PanelFrameNow()
        {
            frame.Pose(motion.Value(clock.ElapsedMilliseconds));
            if (frame.Now >= 1) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(PublishRects));
        }

        void SyncAutoHide()
        {
            if (closed) return;
            if (panel) { lastOver = clock.ElapsedMilliseconds; if (!edge.IsEnabled) edge.Start(); return; }
            if (store.TopBarAutoHide) { lastOver = clock.ElapsedMilliseconds; if (!edge.IsEnabled) edge.Start(); }
            else { edge.Stop(); SetHidden(false); }
        }

        bool Busy { get { return popup != null || view.Dragging || (preview != null && preview.Shown && preview.Hot); } }

        void EdgeTick()
        {
            if (panel) { if (!closed) PanelTick(); return; }
            if (closed || away || !rendered || band.Width <= 0) return;
            POINT c;
            if (!GetCursorPos(out c)) return;
            bool inX = c.X >= band.L && c.X < band.R;
            bool atEdge = inX && c.Y <= band.T + 1 && c.Y >= band.T - 1;
            bool over = inX && c.Y >= band.T - 1 && c.Y < band.B + 2;
            long now = clock.ElapsedMilliseconds;
            bool busy = Busy;
            if (over || busy) lastOver = now;
            bool hide = TopBarRules.AutoHide(hidden, atEdge, over, busy, now - lastOver);
            if (hide == hidden) return;
            if (!hide) lastOver = now;
            SetHidden(hide);
        }

        void SetHidden(bool hide)
        {
            if (hidden == hide) return;
            hidden = hide;
            if (hide) { ClosePreview(true); ClosePopup(); }
            if (!away && rendered) Slide(!hide, null);
        }

        // ───────── Стекло ─────────
        void DropGlass()
        {
            if (glass != null) { glass.Dispose(); glass = null; }
        }

        void ApplyGlass()
        {
            if (closed) return;
            glassOn = glass != null && GlassBackdrop.TransparencyOn();
            if (glass != null) { try { glass.Tint(BarTheme.Of("glass", BarTheme.Light)); } catch { } }   // светлый акрил у светлой полосы
            view.SetGlass(glassOn);
            SyncGlass();
        }

        // Тема панели задач Windows сменилась — полоса перекрашивается на месте; открытые меню и панели закрываются
        // (они собраны в прежних цветах). Акцент мог смениться вместе с ней.
        void ThemeCheck()
        {
            if (closed) return;
            bool changed = BarTheme.Set(BarTheme.SystemLight());
            if (changed) { ClosePopup(true); ClosePreview(true); }
            ApplyGlass();
            if (BarAccent.Refresh() || changed) view.Accent();
        }

        // ───────── Файлы над значками ─────────
        // Несут файлы из проводника и задержались над значком на 500 мс — как у Windows: одно окно выходит вперёд
        // (свёрнутое — разворачивается), у нескольких открывается панель с окнами (задержка над карточкой выводит её окно).
        readonly DragDwell dwell = new DragDwell();
        readonly DispatcherTimer dwellTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };

        void FileHover(BarItem item)
        {
            if (closed) return;
            dwell.Move(item != null ? item.Key : null, clock.ElapsedMilliseconds);
            if (item != null) { if (!dwellTimer.IsEnabled) dwellTimer.Start(); return; }
            dwellTimer.Stop();
            if (PreviewShown) { previewShut.Stop(); previewShut.Start(); }   // файлы унесли с полосы: панель гаснет, если курсор не над ней
        }

        void DwellTick()
        {
            string key = dwell.Due(clock.ElapsedMilliseconds);
            if (key == null) { if (dwell.Key == null) dwellTimer.Stop(); return; }
            dwellTimer.Stop();
            BarItem it = AppOf(key);
            if (it == null || it.Item == null || closed) return;
            string act = TopBarRules.DragAction(it.Running, it.Item.Windows.Count);
            if (act == "activate") { ClosePreview(true); try { Win.Activate(it.Item.Windows[0]); } catch { } }
            else if (act == "preview") { ClosePopup(); OpenPreview(it); }
        }

        // Одна подложка во всю ширину полосы — и за островом: он лежит поверх своим окном. Где сейчас полоса (выезд) —
        // берётся из того же значения, что двигает её саму в этом кадре.
        void SyncGlass()
        {
            if (glass == null) return;
            if (!glassOn || closed || !IsVisible || band.Width <= 0) { glass.Hide(); return; }
            int top = band.T + (int)Math.Round(view.Slide.Y * scale), bottom = top + band.Height;
            if (bottom <= band.T + 1) { glass.Hide(); return; }
            int gTop = openAbove ? top - GlassEar : Math.Max(top, band.T);
            int gx, gw;
            TopBarRules.GlassSpan(band.L, band.R, openLeft, openRight, GlassEar, out gx, out gw);
            glass.Place(gx, gTop, gw, bottom - gTop);
        }

        // Вырез под остров в точках экрана (по горизонтали): щелчки там полоса пропускает острову
        bool InNotch(int x, int y)
        {
            if (band.Width <= 0 || y < band.T || y >= band.B) return false;
            double from, to;
            view.Zone(out from, out to);
            return x >= band.L + from * scale && x < band.L + to * scale;
        }

        // ───────── Трей ─────────
        void RefreshTray()
        {
            if (closed) return;
            List<TrayIcon> vis = TrayRules.Visible(TrayHost.Snapshot());
            view.SetTray(vis, TrayRules.Inline(vis.Count, TrayRules.MaxInline));
            var tray = popup as TrayOverflow;
            if (tray != null) tray.Fill(view.Overflow);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(PublishRects));
        }

        PxRect ScreenRect(FrameworkElement e)
        {
            Point p = e.PointToScreen(new Point(0, 0));
            int x = (int)Math.Round(p.X), y = (int)Math.Round(p.Y);
            return new PxRect(x, y, x + (int)Math.Round(e.ActualWidth * scale), y + (int)Math.Round(e.ActualHeight * scale));
        }

        // Где значки на экране — для Shell_NotifyIconGetRect. Значки за «^» — у стрелки.
        void PublishRects()
        {
            if (closed || !IsVisible || !TrayHost.Running) return;
            try
            {
                var d = new Dictionary<string, PxRect>();
                foreach (var kv in view.TrayButtons) if (kv.Value.IsVisible) d[kv.Key] = ScreenRect(kv.Value);
                PxRect fallback = view.TrayMore.IsVisible ? ScreenRect(view.TrayMore) : view.Sys.IsVisible ? ScreenRect(view.Sys) : new PxRect();
                TrayHost.SetRects(d, fallback);
            }
            catch { }
        }

        void TrayMouse(TrayIcon icon, MouseButtonKind button, bool up, bool dbl)
        {
            POINT p;
            GetCursorPos(out p);
            TrayHost.Click(icon, button, up, dbl, p.X, p.Y);
        }

        void TrayEnter(TrayIcon icon)
        {
            POINT p;
            GetCursorPos(out p);
            TrayHost.Hover(icon, p.X, p.Y);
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

        // Док присылает раз в секунду и когда что-то изменилось: звук, батарея, остров, разделы меню из хаба,
        // «Не беспокоить». island — ширина острова из kapsula.island (вместе с её запасом по бокам); NaN — kapsula.txt
        // не сообщала, тогда полоса раз в секунду находит окно острова сама (IslandProbe) и добавляет запас.
        internal void Feed(bool hasVolume, double level, bool muted, BatteryInfo battery, double island, Dictionary<string, MenuSection> sections, bool quiet)
        {
            if (closed) return;
            state.HasVolume = hasVolume; state.Volume = level; state.Muted = muted;
            state.Battery = battery ?? BatteryInfo.From(0, 255, 255);
            if (!double.IsNaN(island)) { state.Island = island + 2 * TopBarRules.IslandEar; state.IslandCenter = 0; }   // kapsula.island в полосе — видимая ширина без ушей; запас по 8 точек с боков добавляет полоса, как и IslandFrom
            else if (!panel) Probe();   // у «Панели» выреза под остров нет
            menus = sections ?? new Dictionary<string, MenuSection>();
            focus = quiet;
            AppCell.Quiet = quiet;
            if (quick != null) { quick.SetVolume(level, muted); quick.SetFocus(quiet); }
            Render();
        }

        // Значки программ от дока
        internal void SetApps(List<BarItem> list)
        {
            if (closed) return;
            apps = list ?? new List<BarItem>();
            view.SetApps(apps, rendered && Ui.Live(view.Root));
            SyncPreview();
        }

        void Probe()
        {
            if ((DateTime.UtcNow - probedAt).TotalMilliseconds < 900) return;
            probedAt = DateTime.UtcNow;
            PxRect mon;
            int l, r;
            if (Win.PrimaryMonitor(out mon) && IslandProbe.Find(mon, out l, out r))
            {
                double w, c;
                TopBarRules.IslandFrom(l, r, band.Width > 0 ? band : mon, scale, out w, out c);
                state.Island = w; state.IslandCenter = c;
            }
            else { state.Island = TopBarRules.IslandDefault; state.IslandCenter = 0; }
        }

        void Render()
        {
            state.NetUp = netUp; state.Wireless = wireless;
            state.Now = DateTime.Now;
            view.Apply(state);
        }

        BarItem AppOf(string key) { return key == null ? null : apps.Find(delegate(BarItem i) { return i.Key == key; }); }

        // ───────── Значки программ: щелчок, меню, окна под значком ─────────
        // Щелчок — как в доке: не запущена — запустить; впереди чужое окно — вывести своё; своё впереди — свернуть.
        // У программы несколько окон — сначала панель с ними (как у Windows 11), щелчок по уже открытой — следующее окно.
        void AppClick(BarItem item, bool middle)
        {
            if (closed || item == null || item.Item == null) return;
            ClosePopup();
            if (middle) { ClosePreview(true); dock.BarAct(item.Item, "new"); return; }
            if (item.Item.Windows.Count > 1 && !(PreviewShown && previewFor == item.Key))
            {
                previewOpen.Stop();
                OpenPreview(item);
                return;
            }
            ClosePreview(true);
            dock.BarClick(item.Item);
        }

        void AppMenu(BarItem item, Border cell)
        {
            if (closed || item == null || item.Item == null) return;
            ClosePreview(true);
            Point at = cell.PointToScreen(new Point(0, 0));
            List<BarRow> rows = TopBarRules.ItemRows(dock.BarInfo(item.Item), TopBarRules.For(menus.Values, dock.BarProcess(item.Item)));
            var menu = new PopMenu();
            DockItem d = item.Item;
            TopBarMenus.Fill(menu, rows, false, item.Name, delegate(string act) { RunItem(d, act); });
            pressing = "app";
            ShowMenu(menu, cell, at.X / scale, false);
        }

        void RunItem(DockItem item, string act)
        {
            try
            {
                string app, key;
                if (TopBarRules.HubAct(act, out app, out key)) { hub.Send(app, TopBarRules.MenuRun, HubLink.Msg("key", key)); return; }
                dock.BarAct(item, act);
            }
            catch { }   // программа не ответила или не дала себя тронуть — как у панели задач, ничего не происходит
        }

        bool PreviewShown { get { return preview != null && preview.Shown; } }

        void AppEnter(BarItem item, Border cell)
        {
            hoverKey = item.Key;
            previewShut.Stop();
            bool can = item.Running && popup == null && !view.Dragging && !hidden;
            if (PreviewShown)
            {
                if (previewFor == item.Key) return;
                if (can) { OpenPreview(item); return; }   // панель уже открыта — у соседнего значка она появляется без ожидания
                previewShut.Start();
                return;
            }
            previewOpen.Stop();
            if (can) previewOpen.Start();
        }

        void AppLeave(BarItem item)
        {
            if (hoverKey == item.Key) hoverKey = null;
            previewOpen.Stop();
            if (PreviewShown) { previewShut.Stop(); previewShut.Start(); }   // курсор мог уйти на саму панель: даём ему дойти
        }

        void PreviewDue()
        {
            BarItem it = AppOf(hoverKey);
            if (closed || it == null || !it.Running || popup != null || view.Dragging) return;
            OpenPreview(it);
        }

        void PreviewGone()
        {
            if (!PreviewShown) return;
            if (preview.Hot || (hoverKey != null && hoverKey == previewFor)) return;
            ClosePreview(false);
        }

        // Панель с окнами — под значком: выезжает вниз на 8 точек и проявляется
        void OpenPreview(BarItem item)
        {
            Border cell = view.CellOf(item.Key);
            if (cell == null || !cell.IsVisible) return;
            List<PreviewCard> cards = dock.BarCards(item.Item);
            if (cards.Count == 0) return;
            if (preview == null)
            {
                preview = new PreviewWindow();
                preview.Enter = delegate { previewShut.Stop(); };
                preview.Leave = delegate { previewShut.Stop(); previewShut.Start(); };
                preview.Pick = delegate(IntPtr h) { ClosePreview(false); try { Win.Activate(h); } catch { } };
                preview.Shut = delegate(IntPtr h) { try { Win.Close(h); } catch { } dock.BarRefreshSoon(); };
            }
            previewFor = item.Key;
            Point at = cell.PointToScreen(new Point(0, 0));
            double cx = at.X / scale + cell.ActualWidth / 2;
            DockItem d = item.Item;
            Rect work = SystemParameters.WorkArea;
            // Над «Панелью» — над значком, как у панели задач Windows 11
            if (panel) { preview.ShowFor(cards, delegate(double px) { return dock.BarFace(d, px); }, cx, band.T / scale - PreviewWindow.Gap, new Rect(band.L / scale, Math.Min(work.Top, band.T / scale - 200), band.Width / scale, band.T / scale - Math.Min(work.Top, band.T / scale - 200))); return; }
            preview.ShowBelow(cards, delegate(double px) { return dock.BarFace(d, px); }, cx, band.B / scale + PreviewWindow.Gap, new Rect(band.L / scale, band.T / scale, band.Width / scale, Math.Max(work.Bottom, band.B / scale + 200) - band.T / scale));
        }

        void ClosePreview(bool now)
        {
            previewOpen.Stop(); previewShut.Stop();
            if (PreviewShown) preview.HideIt(now);
            previewFor = null;
        }

        // Окна программ изменились — открытая панель тоже
        void SyncPreview()
        {
            if (!PreviewShown) return;
            BarItem it = AppOf(previewFor);
            if (it == null || !it.Running || view.CellOf(it.Key) == null) { ClosePreview(true); return; }
            preview.Update(dock.BarCards(it.Item));
        }

        // ───────── Меню и панели ─────────
        void Pressed(string what, Border button)
        {
            if (closed) return;
            ClosePreview(true);
            if (button != null && popup != null && popupFor == button) { ClosePopup(); return; }   // второй щелчок по той же кнопке — закрыть
            pressing = what;
            if (what == "family") FamilyMenu(button);
            else if (what == "apps") AppsOverflow(button);
            else if (what == "tray") TrayPanel(button);
            else if (what == "system") Quick(button);
            else if (what == "clock") Calendar(button);
            else if (what == "weather") WeatherPanel(button);
            else if (what == "bin") { try { dock.BarBin("open"); } catch { } }
            else if (what == "binmenu") BinMenu(button);
            else if (what == "bar") SettingsMenu();
        }

        // Курсор пришёл на другую кнопку, пока открыто меню: в строке меню Mac так переходят с меню на меню, не щёлкая
        void Hovered(string what, Border button)
        {
            if (closed || popup == null || popupFor == null || popupFor == button || button == null) return;
            if (!TopBarRules.HoverSwitch(popupKind, what)) return;
            Pressed(what, button);
        }

        // Закрыть открытое меню или панель: гаснет за 83 мс (Fluent.Leave, как меню kit.txt по Esc); now — сразу
        // (переход на соседнее меню, полный экран, смена темы). Раньше меню значка по щелчку пропадало рывком,
        // а панель по Esc уезжала вверх — одно и то же закрытие выглядело по-разному.
        void ClosePopup() { ClosePopup(false); }

        void ClosePopup(bool now)
        {
            Window w = popup;
            popup = null;
            popupFor = null;
            popupKind = null;
            quick = null;
            view.Closed();
            if (w == null) return;
            if (now) { try { w.Close(); } catch { } return; }
            fading.Add(w);
            w.Closed += delegate { fading.Remove(w); };
            try
            {
                var f = w as BarFlyout;
                var box = w.Content as FrameworkElement;
                if (f != null) f.Shut();
                else if (w is PopMenu && box != null) Fluent.Leave(box, delegate { try { w.Close(); } catch { } });
                else w.Close();
            }
            catch { }
        }

        // Новое меню вместо прежнего. true — прежнее было открыто: это переход, новое появляется без выезда.
        // Ещё гаснущие (их только что закрыли) убираются сразу: два меню разом на экране не бывают.
        bool Opened(Window w, Border b)
        {
            bool swap = popup != null && popup.IsVisible;
            ClosePopup(true);
            foreach (Window x in fading.ToArray()) { try { x.Close(); } catch { } }
            fading.Clear();
            popup = w;
            popupFor = b;
            popupKind = pressing;
            pressing = null;
            view.Opened(b);
            w.Closed += delegate
            {
                if (popup != w) return;
                popup = null; popupFor = null; popupKind = null; quick = null;
                view.Closed();
                lastOver = clock.ElapsedMilliseconds;
            };
            return swap;
        }

        // Середина кнопки на экране, точки WPF; без кнопки (меню по правому щелчку) — курсор
        double Anchor(Border b)
        {
            if (b != null && b.IsVisible) return b.PointToScreen(new Point(b.ActualWidth / 2, 0)).X / scale;
            POINT p;
            return GetCursorPos(out p) ? p.X / scale : 0;
        }

        void ShowMenu(PopMenu menu, Border b, double x, bool right)
        {
            double anchor = Anchor(b);
            bool swap = Opened(menu, b);
            if (panel) TopBarMenus.ShowAbove(menu, x, right, band.T / scale, anchor, swap);
            else TopBarMenus.ShowBelow(menu, x, right, BarBottom, anchor, swap);
        }

        // Панель кнопки: под верхней полосой или над «Панелью»
        BarFlyout Flyout(FrameworkElement content) { return new BarFlyout(content, panel); }

        void ShowFlyout(BarFlyout f, Border b, bool right)
        {
            Point at = b.PointToScreen(new Point(0, 0));
            double x = at.X / scale + (right ? b.ActualWidth : 0);
            double anchor = Anchor(b);
            bool swap = Opened(f, b);
            if (panel) f.OpenAbove(x, right, band.T / scale, anchor, swap);
            else f.OpenBelow(x, right, BarBottom, anchor, swap);
        }

        double BarBottom { get { return (band.B + view.Slide.Y * scale) / scale; } }

        void FamilyMenu(Border b)
        {
            var menu = new PopMenu();
            bool core = hub != null && (hub.Has("core", "show") || CoreApp.Installed), metla = hub != null && hub.Has("metla", "show");
            if (hub == null) core = CoreApp.Installed;
            TopBarMenus.Family(menu, TopBarRules.CoreRows(core, metla), Run, delegate { try { menu.Close(); } catch { } });
            Point at = b.PointToScreen(new Point(0, 0));
            ShowMenu(menu, b, at.X / scale, false);
        }

        // Правый щелчок по пустому месту полосы — меню дока (настройки, «Верхняя полоса», выход)
        void SettingsMenu()
        {
            PopMenu menu = dock.BarSettings();
            POINT p;
            GetCursorPos(out p);
            ShowMenu(menu, null, p.X / scale, false);
        }

        void AppsOverflow(Border b)
        {
            if (view.Hidden.Count == 0) return;
            FrameworkElement more = view.OverflowPanel(view.Hidden);
            ShowFlyout(Flyout(more), b, false);
        }

        void TrayPanel(Border b)
        {
            if (view.Overflow.Count == 0) return;
            var w = new TrayOverflow(panel) { Mouse = TrayMouse, Enter = TrayEnter };
            w.Fill(view.Overflow);
            ShowFlyout(w, b, true);
        }

        void Quick(Border b)
        {
            var s = new QuickState
            {
                NetUp = netUp, Wireless = wireless, HasVolume = state.HasVolume, Volume = state.Volume, Muted = state.Muted, Battery = state.Battery,
                Focus = focus, FocusReal = dock.BarFocusReal
            };
            var q = new QuickView(s);
            q.Act = QuickAct;
            q.Volume = delegate(double v) { dock.BarVolume(v); };
            var f = Flyout(q.Root);
            ShowFlyout(f, b, true);
            quick = q;
        }

        // Плитки быстрых настроек. Wi-Fi и Bluetooth сами не переключаем (это делают только системные службы с правами):
        // открываем их страницы в «Параметрах». «Не беспокоить» — общее для семьи через core.txt; без него — страница уведомлений.
        void QuickAct(string what)
        {
            switch (what)
            {
                case "mute": dock.BarMute(); return;
                case "focus":
                    if (dock.BarFocusToggle()) return;
                    ClosePopup(); Open("ms-settings:notifications"); return;
                case "wifi": ClosePopup(); Open("ms-settings:network-wifi"); return;
                case "bluetooth": ClosePopup(); Open("ms-settings:bluetooth"); return;
                case "battery": ClosePopup(); Open("ms-settings:batterysaver"); return;
                case "settings": ClosePopup(); Open("ms-settings:"); return;
            }
        }

        // Погода, события и корзина из хаба — от дока, когда что-то из них изменилось
        internal void SetExtras(BarExtras x)
        {
            if (closed) return;
            view.SetExtras(x);
            if (popupFor == view.Weather && view.Weather.Visibility != Visibility.Visible) ClosePopup();   // погоды больше нет
            if (popupFor == view.Bin && view.Bin.Visibility != Visibility.Visible) ClosePopup();
        }

        // Щелчок по погоде — панель с ней; ссылка внизу — виджеты Windows (Win+W), как у виджета погоды в доке
        void WeatherPanel(Border b)
        {
            WeatherInfo w = view.Extras.Weather;
            if (w == null) return;
            var v = new WeatherView(w);
            v.Widgets = delegate { ClosePopup(); WinKey.Chord('W'); };
            ShowFlyout(Flyout(v.Root), b, false);
        }

        // Правый щелчок по корзине — то же меню, что у бака дока (сведение, открыть, очистить через metla.txt…)
        void BinMenu(Border b)
        {
            if (b == null) return;
            if (popup != null && popupFor == b) { ClosePopup(); return; }
            PopMenu menu = dock.BarBinMenu();
            Point at = b.PointToScreen(new Point(0, 0));
            ShowMenu(menu, b, at.X / scale, false);
        }

        void Calendar(Border b)
        {
            var c = new CalendarView(DateTime.Now, view.Extras.Calendar);
            c.Notifications = delegate { ClosePopup(); WinKey.Chord('N'); };   // центр уведомлений Windows
            ShowFlyout(Flyout(c.Root), b, true);
        }

        static void Open(string uri)
        {
            try { using (Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })) { } } catch { }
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
            switch (act)
            {
                case "apps":
                    if (hub != null && hub.Has("core", "show")) hub.Send("core", "show", HubLink.Msg("page", "apps"));
                    else if (CoreApp.Installed) using (Process.Start(CoreApp.Path, "--page apps")) { }
                    return;
                case "metla": if (hub != null) hub.Send("metla", "show", null); return;
                case "settings": Open("ms-settings:"); return;
                case "taskmgr": using (Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true })) { } return;
            }
        }

        // ───────── Видна ли ─────────
        // Игра или видео на весь экран — полосы нет (место у Windows остаётся: развёрнутые окна не прыгают)
        internal void SetAway(bool on)
        {
            if (closed || away == on) return;
            away = on;
            if (panel)
            {
                // «Панели» в игре нет совсем, и полосы с ручкой тоже; вернулась — свёрнутой
                if (on) { ClosePopup(true); ClosePreview(true); expanded = false; motion.Set(0); frame.Pose(0); Hide(); }
                else { Show(); if (me != IntPtr.Zero) Win.ShowQuiet(me); }
                return;
            }
            // Уезжает вверх и только потом прячется; возвращается, выезжая сверху
            if (on)
            {
                ClosePopup(true);
                ClosePreview(true);
                Slide(false, delegate { if (away && !closed) Hide(); });
            }
            else
            {
                Show();
                if (me != IntPtr.Zero) Win.ShowQuiet(me);
                if (rendered && !hidden) Slide(true, null);
            }
            SyncGlass();
        }

        internal Dictionary<string, object> TestState()
        {
            return HubLink.Msg("on", true, "view", panel ? "panel" : "topbar", "expanded", expanded, "pose", panel ? frame.Now : 1, "reservePx", ReservePx, "registered", TopAppBar.Registered, "away", away, "glass", glassOn, "rect", new object[] { band.L, band.T, band.R, band.B },
                "notch", view.NotchWidth, "notchCenter", view.NotchCenter, "island", state.Island, "apps", view.Count, "appsInline", view.Inline, "appsMore", view.Hidden.Count,
                "autoHide", store.TopBarAutoHide, "hidden", hidden, "popup", popup != null, "preview", PreviewShown,
                "tray", TrayHost.Running, "trayIcons", TrayHost.Snapshot().Count, "trayShown", view.TrayButtons.Count, "trayMore", view.Overflow.Count, "slide", view.Slide.Y,
                "light", BarTheme.Light, "weather", view.Weather.IsVisible ? view.WeatherText : null, "bin", view.Bin.Visibility == Visibility.Visible ? (view.BinFullShown ? "full" : "empty") : null, "fileOver", view.FileOverKey);
        }

        void Cleanup()
        {
            if (closed) return;
            closed = true;
            if (TrayHost.Changed == trayChanged) TrayHost.Changed = null;
            dwellTimer.Stop();
            BarTheme.Attach(false);   // полосы нет — общие кисти снова тёмные, как у дока
            if (following) { following = false; CompositionTarget.Rendering -= FollowFrame; }
            if (animating) { animating = false; CompositionTarget.Rendering -= PanelFrameTick; }
            edge.Stop(); previewOpen.Stop(); previewShut.Stop();
            view.Stop();
            Window w = popup;
            popup = null;
            if (w != null) { try { w.Close(); } catch { } }
            foreach (Window x in fading.ToArray()) { try { x.Close(); } catch { } }
            fading.Clear();
            if (preview != null) { try { preview.Close(); } catch { } preview = null; }
            System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged -= NetChanged;
            System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged -= NetAvailable;
            TopAppBar.Remove();   // место сверху отдаётся сразу: развёрнутые окна снова до верха
            if (glass != null) glass.Hide();
            DropGlass();
        }
    }
}
