// dock.txt. TopBar.cs — верхняя полоса 0.8: строка во всю ширину главного монитора над окнами, рядом с родной
// компактной панелью задач Windows внизу (её полоса не прячет и не заменяет). Высота 32 точки, стекло, вид и движение
// Windows 11 (Fluent, токены kit.txt). Значков программ и трея на полосе нет.
// Слева — core.txt (меню семьи и питание), программа впереди (значок и имя — меню программы с разделом нашего
// приложения из хаба) и «Окно» (свернуть, развернуть, прикрепить). Посередине — вырез под остров kapsula.txt: только
// пока kapsula.txt на связи и прислала kapsula.island; ширина выреза идёт за островом пружиной. Справа налево — часы
// в одну строку (календарь), сеть, звук и батарея одной пилюлей (быстрые настройки), погода kapsula.txt и корзина
// metla.txt. Места мало — ужимается по очереди: слово погоды, имя программы (до 80), дата у часов, корзина.
// Включается видом «Верхняя полоса» (настройка view). В снимках, --demo, --record и --headless окна полосы нет вовсе:
// вид рисуют TopBarView.Shot и TopBarView.Record (ключи --topbar и --scene topbar). Правила — TopBarRules, их
// проверяет --selftest.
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
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DevTxt.DockApp
{
    // Строка меню полосы: подпись, что делает (Act), доступна ли; Line — черта, Caption — подпись раздела, Check —
    // галочка; Confirm — опасное действие: выполняется со второго нажатия, после первого строка спрашивает Confirm.
    // Glyph — значок плитки (Segoe Fluent Icons) для плиток питания.
    class BarRow
    {
        public string Label, Act, Confirm, Glyph;
        public bool Enabled, Line, Caption, Check;
    }

    // Раздел нашего приложения в меню программы (<app>.menu): чьи процессы и какие пункты
    class MenuSection
    {
        public string App, Title;
        public readonly List<string> Processes = new List<string>();
        public readonly List<BarRow> Items = new List<BarRow>();
    }

    // Что знает меню программы впереди. Explorer — это Проводник (explorer.exe): его не завершают, а «Закрыть все
    // окна» закрывает только окна папок.
    class BarApp
    {
        public string Name = "", Exe = "";
        public bool CanNew, CanReveal, HasWindows, CanKill;
        public bool Explorer { get { return string.Equals(Exe, "explorer", StringComparison.OrdinalIgnoreCase) || string.Equals(Exe, "explorer.exe", StringComparison.OrdinalIgnoreCase); } }
    }

    // Что осталось на полосе после ужатия (TopBarRules.Fit): слово погоды, дата у часов, корзина; ширина подписи имени
    // программы; Steps — сколько шагов ужатия понадобилось (0 — всё поместилось). Over — не поместилось и после всех
    // шагов: имя ужато меньше 80 (до нуля), а что не влезло и так, срезает край стороны.
    class BarFit
    {
        public bool Word, Date, Bin, Over;
        public double Name;
        public int Steps;

        public bool Same(BarFit o)
        {
            return o != null && Word == o.Word && Date == o.Date && Bin == o.Bin && Over == o.Over && Steps == o.Steps && Math.Abs(Name - o.Name) < 0.01;
        }

        public override string ToString()
        {
            return "steps " + Steps + (Word ? " word" : "") + (Date ? " date" : "") + (Bin ? " bin" : "") + (Over ? " over" : "") + " name " + Name.ToString("0.#", CultureInfo.InvariantCulture);
        }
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

    // Что показывает правая часть полосы
    class TopBarState
    {
        public bool HasVolume, Muted, NetUp, Wireless;
        public double Volume;
        public BatteryInfo Battery = BatteryInfo.From(0, 255, 255);
        public double Island = double.NaN;   // ширина острова kapsula.txt в полосе, точки WPF; NaN — острова нет: нет и выреза
        public DateTime Now;

        public string Signature
        {
            get
            {
                return HasVolume + "|" + VolumeMath.Percent(Volume) + Muted + "|" + NetUp + Wireless + "|" + Battery.Signature
                    + "|" + Island.ToString(CultureInfo.InvariantCulture) + "|" + Now.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);
            }
        }
    }

    // Что показывают быстрые настройки
    class QuickState
    {
        public string NetName;   // имя сети Wi-Fi; null — неизвестно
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
        // Переход на соседнее меню, пока одно открыто (как в строке меню Win32), — без выезда и роста: прежнее исчезает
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

        public static void Enter(FrameworkElement e, double originX, bool swap)
        {
            if (!Ui.Live(e)) { e.BeginAnimation(UIElement.OpacityProperty, null); e.Opacity = 1; e.RenderTransform = null; return; }
            double rise = -Rise;
            if (swap)
            {
                e.RenderTransform = null;
                e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Ms(SwapMs)) { EasingFunction = Bezier.Fluent });
                return;
            }
            var grow = new ScaleTransform(Grow, Grow);
            var shift = new TranslateTransform(0, rise);
            e.RenderTransformOrigin = new Point(originX, 0);
            e.RenderTransform = new TransformGroup { Children = { grow, shift } };
            var size = new DoubleAnimation(Grow, 1, Ms(MoveMs)) { EasingFunction = Bezier.Fluent };
            grow.BeginAnimation(ScaleTransform.ScaleXProperty, size);
            grow.BeginAnimation(ScaleTransform.ScaleYProperty, size);
            shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(rise, 0, Ms(MoveMs)) { EasingFunction = Bezier.Fluent });
            e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Ms(FadeMs)) { EasingFunction = Bezier.Fluent });
        }

        // Переход на соседнее меню: прежнее гаснет за те же 83 мс и по той же кривой, за которые проявляется новое
        // (новое — поверх). Так ни в одном кадре под полосой не пусто, а уже через кадр видно в основном новое.
        public static void SwapOut(FrameworkElement e, Action done)
        {
            if (!Ui.Live(e)) { if (done != null) done(); return; }
            var fade = new DoubleAnimation(0, Ms(SwapMs)) { EasingFunction = Bezier.Fluent };
            if (done != null) fade.Completed += delegate { done(); };
            e.BeginAnimation(UIElement.OpacityProperty, fade);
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
        public static void Freeze(FrameworkElement e, double originX, double ms, bool swap)
        {
            double o, dy, s;
            Pose(ms, swap, out o, out dy, out s);
            e.BeginAnimation(UIElement.OpacityProperty, null);
            e.Opacity = o;
            e.RenderTransformOrigin = new Point(originX, 0);
            e.RenderTransform = new TransformGroup { Children = { new ScaleTransform(s, s), new TranslateTransform(0, dy) } };
        }
    }

    // Цвет акцента Windows для включённых плиток быстрых настроек. В тёмной теме Windows 11 рисует его «светлым-2»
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

        // Текст на заливке акцентом (включённая плитка быстрых настроек)
        public static Brush Text { get { return Ui.Solid(Ui.OnColor(Brush.Color)); } }
    }

    // ───────── Светлая и тёмная полоса ─────────
    // Полоса следует теме панели задач Windows (SystemUsesLightTheme): светлая — как светлая панель задач Windows 11
    // (светлый акрил, почти чёрные значки, подсветка — чёрный 6 %, панели #F3F3F3 с кромкой чёрный 7 %), тёмная — как
    // была. Кисти полосы — свои и живые: при смене темы перекрашиваются на месте. Остров kapsula.txt остаётся чёрным.
    // Меню (PopMenu из kit.txt) и панели рисуются общими кистями Ui — пока полоса есть, они в её теме (Attach);
    // на время меню приложений дока они снова тёмные (HoldDark): оно задумано тёмным оверлеем.
    static class BarTheme
    {
        public static bool Light { get; private set; }

        public static readonly SolidColorBrush Label, Label2, Label3, Separator, Rim, Menu, Tint, Solid, Footer, Tile, Thumb;
        static readonly List<KeyValuePair<SolidColorBrush, string>> live = new List<KeyValuePair<SolidColorBrush, string>>();
        static readonly List<WeakReference> hovers = new List<WeakReference>();

        static BarTheme()
        {
            Label = Make("label"); Label2 = Make("label2"); Label3 = Make("label3"); Separator = Make("separator"); Rim = Make("rim");
            Menu = Make("menu"); Tint = Make("tint"); Solid = Make("solid"); Footer = Make("footer"); Tile = Make("tile"); Thumb = Make("thumb");
        }

        static SolidColorBrush Make(string role)
        {
            var b = new SolidColorBrush(Of(role, false));
            live.Add(new KeyValuePair<SolidColorBrush, string>(b, role));
            return b;
        }

        // Цвета полосы по теме — без окон, проверяются --selftest. В высокой контрастности — системные цвета (Contrast).
        public static Color Of(string role, bool light)
        {
            if (contrast) return SystemOf(role);
            switch (role)
            {
                case "label": return light ? Tokens.Light.Label : Tokens.Dark.Label;
                case "label2": return light ? Tokens.Light.Label2 : Tokens.Dark.Label2;
                case "label3": return light ? Tokens.Light.Label3 : Tokens.Dark.Label3;
                case "separator": return light ? Color.FromArgb(0x14, 0, 0, 0) : Tokens.Dark.Separator;          // линия под полосой: чёрный 8 % / белый 8,4 %
                case "rim": return light ? Color.FromArgb(0x12, 0, 0, 0) : Tokens.GlassDark.RimColors[0];       // кромка панелей: чёрный 7 %
                case "menu": return light ? Color.FromArgb(0xF7, 0xF3, 0xF3, 0xF3) : Tokens.Dark.Menu;            // панели и меню под полосой
                case "tint": return light ? Ui.Alpha(Tokens.Light.Bg, 0.7) : Ui.Alpha(Tokens.Dark.Bg, 0.5);      // полоса над акрилом: #F3F3F3 0,7 / #202020 0,5
                case "solid": return light ? Tokens.Light.Bg : Tokens.Dark.Bg;                                    // без прозрачности: #F3F3F3 / #202020
                case "hover": return light ? Colors.Black : Colors.White;                                          // подсветка: прозрачность даёт кнопка
                case "footer": return light ? Ui.Alpha(Colors.Black, 0.03) : Ui.Alpha(Colors.Black, 0.18);
                case "tile": return light ? Ui.Alpha(Colors.White, 0.7) : Ui.Alpha(Colors.White, TopBarRules.HoverAlpha);
                case "thumb": return light ? Colors.White : Color.FromRgb(0x45, 0x45, 0x45);
                case "glass": return light ? Ui.Alpha(Tokens.Light.Bg, 0.2) : Ui.Alpha(Tokens.Dark.Bg, 0.2);       // тонировка акрила подложки
                case "fill": return light ? Ui.Alpha(Colors.Black, 0.05) : Tokens.Dark.Fill;                      // подсветка строк меню и карточек окон
                case "press": return light ? Ui.Alpha(Colors.Black, 0.03) : Tokens.Dark.FillPress;
            }
            return Colors.Transparent;
        }

        // Заливка пилюли полосы (прозрачность цвета hover): под курсором, при нажатии на открытое и «меню открыто» —
        // тёмная: белый 6,05 / 3,26 / 8,37 %, светлая: чёрный 6 / 4 / 9 % (как кнопки панели задач Windows 11; «открыто»
        // в светлой — плотнее наведения, иначе открытое меню не отличить от пункта под курсором)
        public static double Alpha(string state, bool light)
        {
            switch (state)
            {
                case "hover": return light ? 0.06 : 0.0605;
                case "press": return light ? 0.04 : 0.0326;
                case "open": return light ? 0.09 : 0.0837;
            }
            return 0;
        }

        public static double Alpha(string state) { return Alpha(state, Light); }

        // ───────── Высокая контрастность ─────────
        // Цвета — системные (SystemColors), полоса сплошная, подсветка пилюли — рамкой цвета выделения, без движения
        static bool contrast;
        public static bool Contrast { get { return contrast; } }

        static Color SystemOf(string role)
        {
            switch (role)
            {
                case "label": case "label2": return SystemColors.WindowTextColor;
                case "label3": return SystemColors.GrayTextColor;
                case "separator": case "rim": return SystemColors.WindowTextColor;
                case "menu": case "tint": case "solid": case "thumb": return SystemColors.WindowColor;
                case "hover": return SystemColors.HighlightColor;
                case "footer": case "tile": case "glass": case "fill": case "press": return SystemColors.WindowColor;
            }
            return Colors.Transparent;
        }

        // true — что-то сменилось: всё перекрашено
        public static bool SetContrast(bool on)
        {
            if (on == contrast) return false;
            contrast = on;
            Repaint();
            return true;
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
            Repaint();
            return true;
        }

        static void Repaint()
        {
            bool light = Light;
            foreach (var kv in live) kv.Key.Color = Of(kv.Value, light);
            Color h = Of("hover", light);
            lock (hovers)
            {
                hovers.RemoveAll(delegate(WeakReference w) { return !w.IsAlive; });
                foreach (WeakReference w in hovers) { var b = w.Target as SolidColorBrush; if (b != null && !b.IsFrozen) b.Color = h; }
            }
            BarAccent.Refresh();
            SyncGlobal();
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
        public const double HeightDip = 32, IslandMin = 60, IslandShare = 0.6;
        // Пилюля пункта: высота 24 (по 4 сверху и снизу), поля 8, между пилюлями 2, от края экрана 6. Зона щелчка — вся
        // высота полосы и до края экрана. Значки 16, текст 12; имя программы не шире 200, ужатое — до 80.
        public const double PillH = 24, PillPad = 8, PillGap = 2, EdgePad = 6, IconPx = 16, TextPx = 12, IconGap = 6, AppMax = 200, AppMin = 80;
        // Кнопки на панелях под полосой (быстрые настройки, «Виджеты Windows») — высотой 28
        public const double CellH = 28;
        public const double HoverAlpha = 0.06, PressAlpha = 0.04;
        public const int ConfirmSeconds = 4, HideAfterMs = 700, RevealMs = 350, CutoutDelayMs = 100;
        public const string IslandTopic = "kapsula.island";

        // Значки Windows 11 (Segoe Fluent Icons; на Windows 10 — те же коды в Segoe MDL2 Assets)
        public const string GlyphWifi = "\uE701", GlyphEthernet = "\uE839", GlyphOffline = "\uE774", GlyphQuiet = "\uE7ED",
            GlyphGear = "\uE713", GlyphLock = "\uE72E", GlyphSleep = "\uE708",
            GlyphRestart = "\uE777", GlyphPower = "\uE7E8", GlyphMute = "\uE74F", GlyphBell = "\uEA8F", GlyphLeft = "\uE76B", GlyphRight = "\uE76C";

        // Пиксельный значок core.txt — из kit.txt, icons/sprites.json («core»): «#» оранжевый, «E» глаз
        public static readonly string[] CoreSprite =
        {
            ".....#....", "....##....", ".########.", "##########", ".########.", "..######..",
            "...##E#...", "...##E#...", "..######..", ".########.", "##########", ".########."
        };

        // Что полоса слушает в хабе (§11): остров, погоду и события kapsula.txt, корзину metla.txt, семью и список
        // приложений core.txt и разделы меню программы от наших приложений (<app>.menu). Разделы приходят уже сейчас,
        // а в меню их ставит окно полосы (второй кусок); док сам их не разбирает.
        public static readonly string[] MenuApps = { "core", "kapsula", "aura", "maska", "arkada", "smena", "metla" };

        public static string[] Topics()
        {
            var list = new List<string> { IslandTopic, "kapsula.weather", "kapsula.calendar", "metla.bin", "core.family", "hub.apps" };
            foreach (string app in MenuApps) list.Add(app + ".menu");
            return list.ToArray();
        }

        // Полоса на экране: настоящий док (не снимок, не --demo, не --headless) и она включена в настройках
        public static bool Wanted(bool live, bool setting) { return live && setting; }

        // Высота в точках экрана: 32 точки WPF на масштаб, с округлением вверх
        public static int Height(double scale) { return AppBarRules.Height(HeightDip, scale); }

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

        // kapsula.island: { width, expanded, inBar?, hwnd? }. Ширина острова в точках WPF. null — kapsula.txt ушла (хаб так
        // передаёт её bye): острова нет, NaN — вырез закрывается сразу; inBar: false — остров не в полосе (отцеплен,
        // спрятан, на другом мониторе) — тоже сразу NaN. Без поля inBar вырез есть, пока kapsula.txt на связи.
        // Состояние не того вида — prev. Раскрытый остров (expanded) временно шире и выступает вниз — вырез под него не
        // меняется, остаётся прежний.
        public static double Island(object data, double prev)
        {
            if (data == null) return double.NaN;
            var d = J.Dict(data);
            object inBar;
            if (d != null && d.TryGetValue("inBar", out inBar) && inBar is bool && !(bool)inBar) return double.NaN;
            double w;
            if (d == null || !J.Num(d, "width", out w) || w < 1) return prev;
            object e;
            if (d.TryGetValue("expanded", out e) && e is bool && (bool)e) return prev;
            return w;
        }

        // Ширина острова на полосе шириной bar: не уже 60 и не шире 60 % полосы. Острова нет (NaN, 0) — 0: нет и выреза,
        // середина полосы сплошная (никакой ширины «по умолчанию»).
        public static double Notch(double island, double bar)
        {
            if (double.IsNaN(island) || island <= 0) return 0;
            double max = Math.Max(IslandMin, bar * IslandShare);
            return Math.Max(IslandMin, Math.Min(max, island));
        }

        // ───────── Вырез под остров ─────────
        // Вырез — прямоугольник высотой с полосу, уже острова на CutR = 8 с каждой стороны (радиус капсулы в полосе
        // 8·32/34 ≈ 7,5, у старого острова — ухо 8): так он всегда целиком под островом, обои в нём не видны ни в одном
        // кадре, а в нижних скруглениях острова видна полоса. В точках экрана, края — внутрь (левый вверх, правый вниз).
        public const double CutR = 8;

        public static PxRect Cutout(double island, double bar, double scale) { return Cutout(island, bar, scale, CutR, double.NaN); }

        public static PxRect Cutout(double island, double bar, double scale, double r) { return Cutout(island, bar, scale, r, double.NaN); }

        // center — где середина острова от левого края полосы (точки WPF): остров kapsula.txt стоит по середине монитора, а
        // Windows могла сузить полосу у боковой полосы (Settle) — тогда середина монитора не середина полосы. NaN — середина полосы.
        public static PxRect Cutout(double island, double bar, double scale, double r, double center)
        {
            if (double.IsNaN(scale) || scale <= 0) scale = 1;
            int b = Height(scale);
            if (double.IsNaN(island) || double.IsNaN(bar) || bar <= 0 || island <= 2 * r) return new PxRect(0, 0, 0, 0);
            double c = Middle(bar, center);
            double l = c - island / 2 + r, rr = c + island / 2 - r;
            int pl = (int)Math.Ceiling(l * scale - 1e-6), pr = (int)Math.Floor(rr * scale + 1e-6);
            if (pr < pl) pr = pl;
            return new PxRect(pl, 0, pr, b);
        }

        // Вырез есть, только пока kapsula.txt на связи и в этом сеансе уже прислала kapsula.island, и не раньше чем через
        // 100 мс после первого состояния (остров к этому времени уже нарисован). bye, уход хаба или null — сразу нет.
        public static bool CutoutOn(bool online, bool hasState, long sinceFirstMs)
        {
            return online && hasState && sinceFirstMs >= CutoutDelayMs;
        }

        // Остров сменил ширину: kapsula.txt начинает свою пружину раньше, чем до полосы доходит kapsula.island (хаб,
        // очередь окна) — вырез всегда опаздывает. Пока остров растёт, опоздание не страшно: вырез уже острова. Когда
        // остров сужается, опоздавший вырез оказался бы шире острова и в нём мелькнули бы обои — поэтому сужение
        // выреза сразу: полоса под ещё широким островом закрыта его окном. true — вырез встаёт в to сразу, false — идёт
        // пружиной. now — ширина выреза сейчас (0 — его нет: появляется сразу), to — куда.
        public static bool NotchJump(double now, double to)
        {
            if (double.IsNaN(now) || double.IsNaN(to) || now <= 0 || to <= 0) return true;
            return to < now;
        }

        // Ширина одной стороны полосы для содержимого: (полоса − остров) / 2 − 8 — содержимое не ближе 8 к краю острова;
        // острова нет — половина полосы без 8
        public const double IslandGap = 8;

        public static double Side(double bar, double island) { return Side(bar, island, double.NaN); }

        // Остров не посередине полосы (center, как у Cutout): обе стороны — по меньшей из двух, содержимое не заходит под
        // остров ни с одной стороны
        public static double Side(double bar, double island, double center)
        {
            if (double.IsNaN(bar) || bar <= 0) return 0;
            if (double.IsNaN(island) || island <= 0) island = 0;
            double c = Middle(bar, center);
            return Math.Max(0, Math.Min(c, bar - c) - island / 2 - IslandGap);
        }

        // Середина острова на полосе шириной bar: center в пределах полосы; NaN — середина полосы
        static double Middle(double bar, double center)
        {
            return double.IsNaN(center) || double.IsInfinity(center) ? bar / 2 : Math.Max(0, Math.Min(bar, center));
        }

        // Середина главного монитора от левого края полосы band (точки экрана → точки WPF при масштабе scale): Windows
        // могла сузить полосу у боковой полосы, а остров kapsula.txt стоит по середине монитора
        public static double IslandCenter(PxRect monitor, PxRect band, double scale)
        {
            if (double.IsNaN(scale) || scale <= 0) scale = 1;
            if (band.Width <= 0 || monitor.Width <= 0) return double.NaN;
            return ((monitor.L + monitor.R) / 2.0 - band.L) / scale;
        }

        // ───────── Ужатие ─────────
        // Не помещается — ужимается по очереди: 1) слово погоды, 2) имя программы (до 80), 3) дата у часов, 4) корзина.
        // Не прячутся никогда: core, значок программы, «Окно», значок и температура погоды, состояние, время.
        // side — ширина стороны; left — левая сторона без подписи имени; name — подпись имени как есть (без отступа 6);
        // right — правая сторона без слова погоды, даты и корзины; word, date, bin — сколько они добавляют (0 — их нет).
        public static BarFit Fit(double side, double left, double name, double right, double word, double date, double bin)
        {
            var f = new BarFit { Word = word > 0, Date = date > 0, Bin = bin > 0, Name = Math.Max(0, Math.Min(AppMax, name)) };
            Func<double> R = delegate { return right + (f.Word ? word : 0) + (f.Date ? date : 0) + (f.Bin ? bin : 0); };
            Func<double> L = delegate { return left + (f.Name > 0 ? IconGap + f.Name : 0); };
            const double eps = 0.01;
            if (R() > side + eps && f.Word) { f.Word = false; f.Steps = 1; }
            if (L() > side + eps && f.Name > AppMin) { f.Name = Math.Max(AppMin, f.Name - (L() - side)); f.Steps = 2; }
            if (R() > side + eps && f.Date) { f.Date = false; f.Steps = 3; }
            if (R() > side + eps && f.Bin) { f.Bin = false; f.Steps = 4; }
            // И после всех шагов не влезло: имя уже 80 — ужимается дальше, вплоть до одного значка (core, значок и
            // «Окно» не прячутся никогда); справа ужимать больше нечего — край стороны срежет лишнее
            if (L() > side + eps && f.Name > 0)
            {
                double room = side - left - IconGap;
                f.Name = room >= 1 ? Math.Min(f.Name, room) : 0;
            }
            f.Over = L() > side + eps || R() > side + eps;
            return f;
        }

        // ───────── Пружина ─────────
        // spring.shape из токенов (жёсткость 250, затухание 23, масса 1) — та же, что у ширины острова kapsula.txt.
        // Без колебаний не обходится, но перелёт мал (≈ 4 %). x0, v0 — где и с какой скоростью (точек в секунду) сейчас,
        // to — куда; sec — сколько прошло. Решение в замкнутом виде: кадры не накапливают ошибку.
        public static void Spring(double x0, double v0, double to, double sec, out double x, out double v)
        {
            double k = Tokens.Motion.SpringShapeStiffness, c = Tokens.Motion.SpringShapeDamping;
            double w0 = Math.Sqrt(k), z = c / (2 * w0);
            if (double.IsNaN(sec) || sec <= 0) { x = x0; v = v0; return; }
            double a = x0 - to;
            if (z < 1)
            {
                double wd = w0 * Math.Sqrt(1 - z * z), b = (v0 + z * w0 * a) / wd, e = Math.Exp(-z * w0 * sec), cs = Math.Cos(wd * sec), sn = Math.Sin(wd * sec);
                x = to + e * (a * cs + b * sn);
                v = e * ((-z * w0 * a + wd * b) * cs + (-z * w0 * b - wd * a) * sn);
            }
            else
            {
                double b = v0 + w0 * a, e = Math.Exp(-w0 * sec);
                x = to + e * (a + b * sec);
                v = e * (b - w0 * (a + b * sec));
            }
        }

        // Пружина пришла: ближе 0,05 точки и почти без скорости
        public static bool Settled(double x, double v, double to) { return Math.Abs(x - to) < 0.05 && Math.Abs(v) < 1; }

        // ───────── Автоскрытие 0.8 ─────────
        // Выезд: курсор держится у самого верхнего края (y ≤ верх монитора + 1, в ширине полосы) 350 мс подряд, кнопки
        // мыши отпущены, полного экрана нет; ушёл раньше — выезда нет (так не мешает заголовкам и крестикам развёрнутых
        // окон). Уход: курсор 700 мс не над полосой и не открыто ни одно её меню.
        public static bool Reveal(long edgeMs, bool buttons, bool fullscreen) { return !fullscreen && !buttons && edgeMs >= RevealMs; }

        public static bool Conceal(bool over, bool busy, long outsideMs) { return !over && !busy && outsideMs >= HideAfterMs; }

        // ───────── Часы ─────────
        // Одна строка по языку Windows (CurrentCulture): день недели, число с месяцем и короткое время — «Ср 25 нояб. 14:05»,
        // «Wed Nov 25 2:05 PM». Число с месяцем — по MonthDayPattern языка, месяц сокращённо. date == false — только время
        // (ужатие, шаг 3). У русского .NET Framework даёт «ноя» — берём сокращения Windows 11 (CLDR): «нояб.», «сент.».
        static readonly string[] RuMonths = { "янв.", "февр.", "мар.", "апр.", "мая", "июн.", "июл.", "авг.", "сент.", "окт.", "нояб.", "дек.", "" };

        public static string Clock(DateTime t, CultureInfo culture, bool date)
        {
            CultureInfo c = Culture(culture);
            string time = t.ToString(c.DateTimeFormat.ShortTimePattern, c);
            if (!date) return time;
            string md = c.DateTimeFormat.MonthDayPattern.Replace("MMMM", "MMM");
            return t.ToString("ddd", c) + " " + t.ToString(md, c) + " " + time;
        }

        // Сокращённый месяц пишется так же, как полный в этом языке: у украинского .NET даёт «Лис» при «листопада» (для
        // «MMM» .NET Framework берёт обычные сокращения, родительные — только для «MMMM») — если полные названия со
        // строчной, сокращения тоже со строчной («25 лис»)
        static CultureInfo Culture(CultureInfo culture)
        {
            CultureInfo c = culture ?? CultureInfo.CurrentCulture;
            if (c.TwoLetterISOLanguageName == "ru")
            {
                var ru = (CultureInfo)c.Clone();
                ru.DateTimeFormat.AbbreviatedMonthGenitiveNames = RuMonths;
                ru.DateTimeFormat.AbbreviatedMonthNames = RuMonths;
                return ru;
            }
            DateTimeFormatInfo f = c.DateTimeFormat;
            string full = f.MonthGenitiveNames.Length > 0 ? f.MonthGenitiveNames[0] : "";
            if (full.Length == 0 || !char.IsLower(full[0])) return c;
            bool upper = false;
            foreach (string m in f.AbbreviatedMonthGenitiveNames) if (m.Length > 0 && char.IsUpper(m[0])) upper = true;
            foreach (string m in f.AbbreviatedMonthNames) if (m.Length > 0 && char.IsUpper(m[0])) upper = true;
            if (!upper) return c;
            // В строке часов месяц всегда рядом с числом: и родительные, и обычные сокращения — со строчной (какие из
            // них возьмёт .NET, зависит от его правил для «d MMM»)
            var copy = (CultureInfo)c.Clone();
            string[] abbr = (string[])copy.DateTimeFormat.AbbreviatedMonthGenitiveNames.Clone(), plain = (string[])copy.DateTimeFormat.AbbreviatedMonthNames.Clone();
            for (int i = 0; i < abbr.Length; i++) abbr[i] = abbr[i].ToLower(c);
            for (int i = 0; i < plain.Length; i++) plain[i] = plain[i].ToLower(c);
            copy.DateTimeFormat.AbbreviatedMonthGenitiveNames = abbr;
            copy.DateTimeFormat.AbbreviatedMonthNames = plain;
            return copy;
        }

        // Подсказка и имя для экранного диктора — полная дата со временем: «Среда, 25 ноября 2026, 14:05». Если в
        // длинной дате языка нет дня недели (английский британский: «25 November 2026»), он ставится впереди.
        public static string ClockTip(DateTime t, CultureInfo culture)
        {
            CultureInfo c = culture ?? CultureInfo.CurrentCulture;
            string pattern = c.DateTimeFormat.LongDatePattern.Replace(" г.", "");
            if (c.TwoLetterISOLanguageName == "ru") pattern = "dddd, d MMMM yyyy";
            else if (pattern.IndexOf("dddd", StringComparison.Ordinal) < 0) pattern = "dddd, " + pattern;
            string s = t.ToString(pattern, c);
            if (s.Length > 0) s = char.ToUpper(s[0], c) + s.Substring(1);
            return s + ", " + t.ToString(c.DateTimeFormat.ShortTimePattern, c);
        }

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

        static BarRow Row(string label, string act, bool enabled) { return new BarRow { Label = label, Act = act, Enabled = enabled }; }
        static BarRow Line() { return new BarRow { Line = true }; }

        // Меню core.txt. core — core.txt откроется (на связи с командой show или установлен), metla — metla.txt на связи
        // и понимает show (без неё «Уборка» серая), kapsula — kapsula.txt на связи: только тогда есть «Программы…»
        // (её библиотека, library.toggle). Питание — плитками под меню (PowerTiles).
        public static List<BarRow> CoreRows(bool core, bool metla) { return CoreRows(core, metla, false); }

        public static List<BarRow> CoreRows(bool core, bool metla, bool kapsula)
        {
            var rows = new List<BarRow>();
            if (kapsula) rows.Add(Row("Программы…", "library", true));
            rows.Add(Row("Приложения dev.txt…", "apps", core));
            rows.Add(Row("Уборка компьютера…", "metla", metla));
            rows.Add(Line());
            rows.Add(Row("Параметры Windows", "settings", true));
            rows.Add(Row("Диспетчер задач", "taskmgr", true));
            return rows;
        }

        // ───────── Меню программы впереди ─────────
        // Общие пункты, между ними — раздел нашего приложения из хаба (<app>.menu), если он есть. Пунктов «Закрепить в
        // доке» в 0.8 нет. У Проводника нет «Завершить задачу», а «Закрыть все окна» закрывает только окна папок.
        public static List<BarRow> AppRows(BarApp app, MenuSection section)
        {
            if (app == null) app = new BarApp();
            var rows = new List<BarRow> { Row("Новое окно", "new", app.CanNew), Row("Показать в папке", "reveal", app.CanReveal) };
            if (section != null && section.Items.Count > 0)
            {
                rows.Add(Line());
                rows.Add(new BarRow { Caption = true, Label = section.Title });
                rows.AddRange(section.Items);
            }
            rows.Add(Line());
            rows.Add(Row("Свернуть все окна", "minall", app.HasWindows));
            rows.Add(Row("Закрыть все окна", app.Explorer ? "closefolders" : "close", app.HasWindows));
            if (!app.Explorer) rows.Add(new BarRow { Label = "Завершить задачу", Act = "kill", Enabled = app.CanKill, Confirm = "Точно завершить?" });
            return rows;
        }

        // ───────── Меню «Окно» ─────────
        // Для окна впереди (оно запоминается, когда меню открывают). Прикрепление — сочетаниями Windows (Win+←, Win+→,
        // Win+Z), «На другой монитор» — только если их больше одного (Win+Shift+→), «Все окна» есть всегда.
        public static List<BarRow> WindowRows(bool window, bool maximized, bool topmost, int monitors)
        {
            var rows = new List<BarRow>
            {
                Row("Свернуть", "min", window),
                maximized ? Row("Восстановить", "restore", window) : Row("Развернуть", "max", window),
                Line(),
                Row("Прикрепить слева", "snapleft", window),
                Row("Прикрепить справа", "snapright", window),
                Row("Макеты прикрепления…", "layouts", window),
                Line(),
                new BarRow { Label = "Поверх всех окон", Act = "topmost", Enabled = window, Check = window && topmost }
            };
            if (monitors > 1) rows.Add(Row("На другой монитор", "monitor", window));
            rows.Add(Line());
            rows.Add(Row("Все окна", "all", true));
            return rows;
        }

        // ───────── Разделы приложений из хаба ─────────
        public const int MaxHubItems = 8, MaxLabel = 48;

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
                    string key = J.Str(i, "key") ?? "", label = J.Str(i, "label") ?? "";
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

        // Раздел для процесса впереди (имя без .exe); null — ничей. Если на процесс претендуют двое — по имени приложения.
        public static MenuSection For(IEnumerable<MenuSection> sections, string process)
        {
            if (sections == null || string.IsNullOrEmpty(process)) return null;
            if (process.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) process = process.Substring(0, process.Length - 4);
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

        // Имя программы на полосе: рабочий стол (окна нет или это сам Проводник без окна) — «Проводник»
        public static string AppName(string name, bool desktop)
        {
            if (desktop || string.IsNullOrEmpty(name) || name.Trim().Length == 0) return "Проводник";
            return name.Trim();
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

        // Клавиша у плиток питания (меню core.txt). key — имя клавиши WPF (Key.ToString), at — подсвеченная плитка (−1 — ни
        // одна), count — сколько плиток, lastRow — подсвечена последняя строка меню. enter — с последней строки ↓ на первую
        // плитку; left, right — соседняя плитка; up — обратно на последнюю строку; press — нажать плитку; rows — к строкам
        // (дальше решает PopMenu: ↓ и Home — первая, End — последняя); null — клавиша не плиток (с крайней плитки ←/→ —
        // меню соседнего пункта полосы, Esc — закрыть).
        public static string TileKey(string key, int at, int count, bool lastRow)
        {
            if (count <= 0 || at >= count) return null;
            if (at < 0) return (key == "Down" || key == "Tab") && lastRow ? "enter" : null;
            switch (key)
            {
                case "Left": return at > 0 ? "left" : null;
                case "Right": return at < count - 1 ? "right" : null;
                case "Up": return "up";
                case "Enter": case "Return": case "Space": return "press";
                case "Down": case "Tab": case "Home": case "End": return "rows";
            }
            return null;
        }

        // Размер пикселя значка семьи, в точках WPF: целое число точек экрана (пиксели ровные), и весь зверёк (12 строк)
        // помещается в ячейку значка 16 × 16 при любом масштабе
        public static double Pixel(double scale)
        {
            if (double.IsNaN(scale) || scale <= 0) scale = 1;
            int rows = Math.Max(CoreSprite.Length, CoreSprite[0].Length);
            return Math.Max(1, Math.Floor(IconPx * scale / rows + 1e-9)) / scale;
        }

        public static string NetTip(bool up, bool wireless) { return !up ? "Нет подключения к сети" : wireless ? "Wi-Fi: подключено" : "Сеть: подключено"; }

        // ───────── Погода, события, корзина ─────────
        public const string GlyphBin = "\uE74D", GlyphWidgets = "\uE753";
        public const int MaxWord = 14, AgendaMax = 4;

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

        // Меню и панели пунктов полосы, между которыми переходят наведением, пока одно из них открыто (как в строке меню
        // Win32): все пункты полосы (PillOrder). Меню полосы по правому щелчку — нет.
        public static bool HoverSwitch(string open, string over)
        {
            return open != null && over != null && open != over && IsPill(open) && IsPill(over);
        }

        // Пункт полосы (family, app, window, bin, weather, system, clock), а не меню полосы по правому щелчку
        public static bool IsPill(string what) { return what != null && Array.IndexOf(PillOrder, what) >= 0; }

        // Меню выравнивается по левому краю своего пункта, панель (погода, быстрые настройки, календарь) — по правому (§5).
        // Одно правило для окна полосы и для снимков.
        public static bool RightAligned(string what) { return what == "weather" || what == "system" || what == "clock"; }

        // Вырез не дёргается от ширины острова, найденной с точностью до точки: меньше полуточки — не движение
        public const double NotchStep = 0.5;

        // ───────── Окно полосы (второй кусок) ─────────
        // Окно острова из kapsula.island (hwnd; 0 — неизвестно) и раскрыт ли он. Острова нет в полосе (null, inBar: false) —
        // ни окна, ни раскрытия.
        public static long IslandHwnd(object data)
        {
            var d = J.Dict(data);
            double v;
            if (d == null || OutOfBar(d) || !J.Num(d, "hwnd", out v) || v < 1 || v > 9e15 || v != Math.Floor(v)) return 0;
            return (long)v;
        }

        public static bool IslandExpanded(object data)
        {
            var d = J.Dict(data);
            object e;
            return d != null && !OutOfBar(d) && d.TryGetValue("expanded", out e) && e is bool && (bool)e;
        }

        static bool OutOfBar(Dictionary<string, object> d)
        {
            object inBar;
            return d.TryGetValue("inBar", out inBar) && inBar is bool && !(bool)inBar;
        }

        // Полоса встаёт прямо под окно острова (SetWindowPos после него): окно острова известно, а остров раскрылся или
        // полоса только что показалась (её показ поднял бы её над островом)
        public static bool UnderIsland(bool expanded, bool justShown, long hwnd) { return hwnd != 0 && (expanded || justShown); }

        // Полоса на месте: нет полного экрана или игры (away) и автоскрытие её не спрятало
        public static bool Shown(bool away, bool autoHide, bool hidden) { return !away && !(autoHide && hidden); }

        // ABN_FULLSCREENAPP(TRUE) принимается, только если окно впереди целиком закрывает монитор полосы и это не рабочий
        // стол и не панель задач (о них Windows тоже так сообщает). FALSE (notified == false) — полного экрана нет.
        static readonly string[] NotFullscreen = { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd" };

        public static bool Covers(PxRect window, PxRect monitor)
        {
            return monitor.Width > 0 && monitor.Height > 0 && window.L <= monitor.L && window.T <= monitor.T && window.R >= monitor.R && window.B >= monitor.B;
        }

        public static bool FullscreenAccept(bool notified, PxRect window, PxRect monitor, string cls)
        {
            return notified && Covers(window, monitor) && Array.IndexOf(NotFullscreen, cls ?? "") < 0;
        }

        // Полный экран держится, пока окно, по которому его приняли, живо, не свёрнуто и по-прежнему закрывает монитор
        // полосы. Иначе полоса возвращается сама, не дожидаясь ABN_FULLSCREENAPP(FALSE): его может и не быть (Проводник
        // перезапустили, пока впереди был полный экран, — новый о нём не знает).
        public static bool FullscreenHolds(bool alive, bool minimized, PxRect window, PxRect monitor)
        {
            return alive && !minimized && Covers(window, monitor);
        }

        // После TaskbarCreated (loose) полный экран держится, только пока его окно ещё и впереди (ahead). TaskbarCreated
        // бывает ложным — тогда Проводник о полном экране помнит и ABN_FULLSCREENAPP(TRUE) снова не пришлёт, сбросить
        // нельзя; а после настоящего перезапуска новый Проводник о нём может не знать и FALSE не прислать — держать, когда
        // впереди уже другое окно, тоже нельзя.
        public static bool FullscreenKept(bool alive, bool minimized, PxRect window, PxRect monitor, bool loose, bool ahead)
        {
            return FullscreenHolds(alive, minimized, window, monitor) && (!loose || ahead);
        }

        // Впереди окно полного экрана или его диалог (тот же корневой владелец); впереди никого (идёт переключение) — не
        // знаем, считаем, что да
        public static bool FullscreenAhead(long fg, long fgRoot, long fs, long fsRoot)
        {
            return fg == 0 || fg == fs || (fgRoot != 0 && fgRoot == fsRoot);
        }

        // Окно впереди → что полоса покажет «программой впереди»: skip — оставить прежнюю (окна и меню самого дока, остров
        // kapsula.txt, панель задач, «Пуск», переключатель окон, системные меню), desktop — рабочий стол («Проводник»),
        // app — программа этого окна. none — окна нет.
        static readonly string[] NotFront =
        {
            "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland", "XamlExplorerHostIslandWindow",
            "Windows.UI.Core.CoreWindow", "MultitaskingViewFrame", "ForegroundStaging", "TaskListThumbnailWnd", "#32768"
        };

        public static string FrontKind(bool none, bool own, bool island, string cls)
        {
            if (none || own || island) return "skip";
            if (cls == "Progman" || cls == "WorkerW") return "desktop";
            if (Array.IndexOf(NotFront, cls ?? "") >= 0) return "skip";
            return "app";
        }

        // Имя программы впереди: описание из файла (FileDescription), без него — имя файла без .exe; у приложений из
        // Магазина (общая рамка ApplicationFrameHost) и у процесса, чей файл не узнать, — заголовок окна; ничего — пусто
        public static string FrontName(string description, string exe, string title)
        {
            string e = (exe ?? "").Trim(), t = (title ?? "").Trim();
            if (e.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) e = e.Substring(0, e.Length - 4);
            if (string.Equals(e, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase) && t.Length > 0) return t;
            if (description != null && description.Trim().Length > 0) return description.Trim();
            return e.Length > 0 ? e : t;
        }

        // Впереди та же программа, что уже на полосе (подпись и значок не меняются). Файл известен — по файлу и приложению
        // из Магазина (AUMID); у рамки ApplicationFrameHost без приложения внутри (host) — ещё и по заголовку. Файл не
        // узнать (защищённый процесс, чужой пользователь) — по процессу и заголовку: иначе две такие программы подряд
        // считались бы одной, и на полосе оставалось бы имя первой.
        public static bool SameFront(string path, string app, string title, uint pid, bool host, string wasPath, string wasApp, string wasTitle, uint wasPid)
        {
            if (path == null || wasPath == null) return path == null && wasPath == null && pid == wasPid && title == wasTitle;
            return string.Equals(path, wasPath, StringComparison.OrdinalIgnoreCase) && string.Equals(app ?? "", wasApp ?? "", StringComparison.OrdinalIgnoreCase) && (!host || title == wasTitle);
        }

        // Рамка приложений из Магазина (общий процесс ApplicationFrameHost.exe): её не завершают и по её файлу окна не ищут
        public const string FrameHost = "ApplicationFrameHost";

        public static bool IsFrameHost(string exe)
        {
            string e = (exe ?? "").Trim();
            if (e.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) e = e.Substring(0, e.Length - 4);
            return string.Equals(e, FrameHost, StringComparison.OrdinalIgnoreCase);
        }

        // Что можно в меню программы впереди. exe — имя файла процесса программы (у приложения из Магазина — процесса
        // внутри рамки; рамка без приложения внутри — «ApplicationFrameHost»: тогда ни завершить, ни новое окно, ни папка —
        // иначе «Завершить задачу» закрыла бы все окна Магазина разом). app — AUMID упакованного приложения: новое окно —
        // через shell:AppsFolder, а не файлом (его папка WindowsApps закрыта — и «Показать в папке» нет). file — файл
        // программы есть на диске. Проводник не завершают.
        public static BarApp AppCaps(string name, string exe, bool desktop, string app, bool file, uint pid, uint self, bool hasWindows)
        {
            bool explorer = desktop || string.Equals(exe, "explorer", StringComparison.OrdinalIgnoreCase);
            bool host = IsFrameHost(exe), packaged = !string.IsNullOrEmpty(app);
            return new BarApp
            {
                Name = name ?? "", Exe = explorer ? "explorer" : exe ?? "", HasWindows = hasWindows,
                CanNew = packaged || (file && !host),
                CanReveal = file && !desktop && !packaged && !host,
                CanKill = !explorer && !host && pid != 0 && pid != self
            };
        }

        // «Завершить задачу»: номер процесса всё ещё у той же программы, что была впереди при открытии меню (Windows отдаёт
        // номера ушедших процессов заново — убили бы чужую программу). want — её файл тогда, now — файл процесса с этим
        // номером сейчас. Файл не узнать — не завершаем (такой процесс доку всё равно не завершить). Сам док и Проводник —
        // никогда.
        public static bool KillSame(string want, string now, uint pid, uint self)
        {
            if (pid == 0 || pid == self || string.IsNullOrEmpty(want) || string.IsNullOrEmpty(now)) return false;
            if (now.EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase)) return false;
            return string.Equals(want, now, StringComparison.OrdinalIgnoreCase);
        }

        // Программы впереди больше нет: её окно закрыли, а Windows не сказала, что впереди другое (впереди панель задач
        // или никого — такие окна полоса пропускает). desktop — на полосе уже «Проводник».
        public static bool FrontGone(bool desktop, long hwnd, bool alive) { return !desktop && hwnd != 0 && !alive; }

        // Программа на полосе устарела? null — нет; desktop — окна больше нет: «Проводник» (или то, что впереди сейчас);
        // again — это рамка Магазина без приложения внутри (host): спросить рамку ещё раз — приложение могло войти в неё
        // позже, чем Windows сказала, что рамка впереди (тогда видны его процесс, файл и «Завершить задачу»)
        public static string FrontRecheck(bool desktop, bool host, bool alive)
        {
            if (desktop) return null;
            if (!alive) return "desktop";
            return host ? "again" : null;
        }

        // Сочетание меню «Окно» уходит, только если окно-цель правда вышло вперёд (впереди оно или окно, которым оно
        // владеет, — его диалог): иначе Win+← прикрепил бы чужое окно. target 0 — «Все окна» (Win+Tab): цели нет.
        public static bool ChordTarget(long target, long foreground, long foregroundRoot)
        {
            if (target == 0) return true;
            return foreground != 0 && (foreground == target || foregroundRoot == target);
        }

        // Пункты меню «Окно» сочетаниями Windows (SendInput окну-цели): ← и → — прикрепить, Z — макеты, Shift+→ — на
        // другой монитор; «Все окна» без smena.txt — Win+Tab. false — пункт не сочетание (min, max, restore, topmost).
        public const int VkTab = 0x09, VkLeft = 0x25, VkRight = 0x27;

        public static bool WindowChord(string act, out int vk, out bool shift)
        {
            shift = act == "monitor";
            switch (act)
            {
                case "snapleft": vk = VkLeft; return true;
                case "snapright": case "monitor": vk = VkRight; return true;
                case "layouts": vk = 'Z'; return true;
                case "all": vk = VkTab; return true;
            }
            vk = 0;
            return false;
        }

        // ───────── Клавиатура (§10) ─────────
        // Ctrl+Alt+F2 (RegisterHotKey, не хук): mods как у RegisterHotKey — 1 Alt, 2 Ctrl; F2 — 0x71
        public const int HotKeyMods = 3, HotKeyVk = 0x71;
        public const string HotKeyId = "topbar.keyboard", HotKeyLabel = "Верхняя полоса с клавиатуры";

        // Пункты полосы слева направо, которые видны: по ним ходят ←/→ (по кругу, как строка меню Win32)
        public static readonly string[] PillOrder = { "family", "app", "window", "bin", "weather", "system", "clock" };

        public static string Step(IList<string> order, string current, int dir)
        {
            if (order == null || order.Count == 0) return null;
            int i = current == null ? -1 : order.IndexOf(current);
            if (i < 0) return dir < 0 ? order[order.Count - 1] : order[0];
            int n = order.Count;
            return order[((i + (dir < 0 ? -1 : 1)) % n + n) % n];
        }

        // Клавиша → что сделать: prev, next — соседний пункт (в меню — его меню вместо этого); open — открыть меню пункта;
        // leave — закрыть и вернуть фокус окну, где он был; null — не наша (стрелки ↑↓, Home, End, Enter в меню — у PopMenu)
        public static string KeyAct(string key, bool inMenu)
        {
            switch (key)
            {
                case "Left": return "prev";
                case "Right": return "next";
                case "Escape": return "leave";
                case "Enter": case "Space": case "Down": return inMenu ? null : "open";
            }
            return null;
        }

        // Пункт сам уводит фокус (запускает программу, сворачивает окно, передаёт его Windows или нашему приложению):
        // по закрытии меню, выбранного с клавиатуры, фокус прежнему окну не возвращается — иначе через 83 мс оно встало бы
        // впереди только что открытой программы
        static readonly string[] HandOff = { "new", "reveal", "minall", "min", "kill", "all", "snapleft", "snapright", "layouts", "monitor", "settings", "taskmgr", "apps", "metla", "library", "docksettings" };

        public static bool HandsOff(string act)
        {
            string to, key;
            return act != null && (act.StartsWith("session:") || Array.IndexOf(HandOff, act) >= 0 || HubAct(act, out to, out key));
        }

        // Фокус возвращается окну, где он был до Ctrl+Alt+F2 (restore), только если оно живо, не свёрнуто
        // (SetForegroundWindow не разворачивает: ввод ушёл бы в невидимое окно) и впереди всё ещё окно самого дока —
        // фокус никто другой не взял
        public static bool GiveBack(bool restore, bool alive, bool minimized, bool ownInFront) { return restore && alive && !minimized && ownInFront; }

        // Вернуть фокус некуда (окно закрыли, свернули или его не было), а он всё ещё у дока: отдать верхнему окну (Win.NextApp),
        // как сделала бы сама Windows, — полоса не держит фокус вне режима клавиатуры. Пункт сам увёл фокус (restore = false) —
        // не трогать: запущенная программа выходит вперёд сама.
        public static bool PassFocus(bool restore, bool gaveBack, bool ownInFront) { return restore && !gaveBack && ownInFront; }

        // Имя корзины для экранного диктора: «Корзина: 12 объектов, 1,3 ГБ», «Корзина: пусто»; без metla.txt — «Корзина»
        public static string BinName(BinInfo info)
        {
            if (info == null) return "Корзина";
            if (info.Count <= 0) return "Корзина: пусто";
            return "Корзина: " + BinRules.Objects(info.Count) + ", " + BinRules.Size(info.Bytes);
        }

        // Правый щелчок по пустому месту полосы (§5). Подпись автоскрытия — та же, что у настройки на странице дока в core.txt.
        public const string AutoHideLabel = "Скрывать полосу автоматически";

        public static List<BarRow> BarRows(bool autoHide)
        {
            return new List<BarRow>
            {
                new BarRow { Label = AutoHideLabel, Act = "autohide", Enabled = true, Check = autoHide },
                Row("Параметры dock.txt…", "docksettings", true),
                Row("Выключить верхнюю полосу", "off", true)
            };
        }

        // Часы перерисовываются ровно на смене минуты: сколько ждать до следующей (мс), с запасом 50 мс
        public static int ToNextMinute(DateTime now) { return 60000 - (now.Second * 1000 + now.Millisecond) + 50; }

        // Место у Windows не дали (ABM_NEW ответила «нет»): ещё раз через столько мс, пока полоса на экране, и по TaskbarCreated
        public const int RetryMs = 3000;

        // Окно полосы уходит насовсем (letGo) или уже закрыто: сообщения Windows ему больше ни к чему — TaskbarCreated,
        // ABN_POSCHANGED и смена мониторов теперь дело нового окна (место у Windows могло уже перейти к нему). Кроме
        // одного: щелчок по уезжающей полосе тоже не забирает фокус (WM_MOUSEACTIVATE).
        public static bool HookSkips(bool gone, bool mouseActivate) { return gone && !mouseActivate; }

        // Масштаб главного монитора (now, DPI) не тот, с которым док запущен (system): строка для журнала; тот же или не
        // узнать — null. Док понимает только масштаб при запуске (WPF без PerMonitorV2), новый — после перезапуска.
        public static string ScaleNote(uint now, uint system)
        {
            if (now == 0 || system == 0 || now == system) return null;
            return "масштаб главного монитора теперь " + (int)Math.Round(now * 100 / 96.0) + " %, а док запущен при " + (int)Math.Round(system * 100 / 96.0)
                + " % — полосу растягивает Windows (размыто, место у Windows может не совпасть с ней), пока док не перезапустят";
        }
    }

    // ───────── Чьё место сверху у Windows ─────────
    // Без Windows: её подставляет TopAppBar, проверки — выдуманную (send: ABM_NEW или ABM_REMOVE окну; ответ Windows).
    // Maybe — ABM_NEW ушёл, а ABM_REMOVE ещё нет: Windows может держать место за окном, даже если ответила «нет» (так она
    // отвечает и окну, которое у неё уже есть) или если Проводник перезапустили. Поэтому ABM_REMOVE уходит всегда, пока
    // Maybe. Registered — Windows ответила «да» в нынешнем Проводнике; Placed — место поставлено (ABM_SETPOS).
    // Owner — жетон окна-владельца: закрывающееся окно отдаёт только своё, место нового окна оно не тронет.
    class BarClaim
    {
        public const uint New = 0, Remove = 1;
        readonly Func<uint, IntPtr, bool> send;
        public long Owner;
        public IntPtr Hwnd;
        public bool Maybe, Registered, Placed;

        public BarClaim(Func<uint, IntPtr, bool> send) { this.send = send; }

        // Окно token (hwnd) хочет место. true — Windows его приняла. Прежнее окно, если оно ещё держит место, сначала
        // отдаёт его; своё «может быть, есть» (ложный TaskbarCreated, прошлый отказ) — тоже, чтобы начать начисто.
        public bool Claim(long token, IntPtr hwnd)
        {
            if (token == 0 || hwnd == IntPtr.Zero) return false;
            if (Maybe && (Owner != token || Hwnd != hwnd)) Drop();
            if (Registered) return true;
            if (Maybe) send(Remove, hwnd);
            Owner = token;
            Hwnd = hwnd;
            Maybe = true;
            Placed = false;
            Registered = send(New, hwnd);
            return Registered;
        }

        // Проводник перезапущен (TaskbarCreated): «да» прежнего Проводника больше не считается, Maybe остаётся
        public void Lost() { Registered = false; Placed = false; }

        // Окно token отдаёт место — только своё. true — ABM_REMOVE ушёл.
        public bool Release(long token)
        {
            if (token == 0 || token != Owner) return false;
            return Drop();
        }

        // Отдать что есть, чьё бы ни было (выход дока, ошибка, конец сеанса)
        public bool Drop()
        {
            bool had = Maybe;
            if (had) send(Remove, Hwnd);
            Maybe = Registered = Placed = false;
            Owner = 0;
            Hwnd = IntPtr.Zero;
            return had;
        }
    }

    // ───────── Выезды окна полосы по очереди ─────────
    // Новое движение отменяет «потом» прежнего (номер). Уход при выключении (Leave) — последний: после него движения не
    // начинаются (автоскрытие, полный экран, остров их больше не просят), и окно закрывается по его концу, что бы ни
    // случилось между. Без окон — для --selftest.
    class BarMoves
    {
        int gen;
        bool leaving;

        public bool Leaving { get { return leaving; } }

        // Номер нового движения; 0 — нельзя: полоса уже уходит насовсем
        public int Start() { return leaving ? 0 : ++gen; }

        public int Leave() { leaving = true; return ++gen; }

        // Движение id доехало: выполнять ли его «потом» (только у последнего начатого)
        public bool Done(int id) { return id != 0 && id == gen; }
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

    // ───────── Пилюля для экранного диктора ─────────
    // Пункт полосы — кнопка (роль Button, вызов — Invoke) со своим именем (AutomationProperties.Name): «Меню core.txt»,
    // «Меню программы Браузер», «Окно», «Корзина: 12 объектов, 1,3 ГБ», «Погода: −3°, небольшой снег», «Сеть, звук,
    // батарея 82 %», «Среда, 25 ноября 2026, 14:05». Act — то же, что нажатие мышью.
    class PillFace : Border
    {
        public Action Act;

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this); }

        class Peer : FrameworkElementAutomationPeer, IInvokeProvider
        {
            public Peer(PillFace owner) : base(owner) { }

            protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.Button; }
            protected override string GetClassNameCore() { return "Button"; }
            protected override bool IsControlElementCore() { return true; }
            protected override bool IsContentElementCore() { return true; }

            public override object GetPattern(PatternInterface pattern) { return pattern == PatternInterface.Invoke ? this : base.GetPattern(pattern); }

            void IInvokeProvider.Invoke()
            {
                var face = (PillFace)Owner;
                if (face.Act != null) face.Dispatcher.BeginInvoke(face.Act);
            }
        }
    }

    // ───────── Вид полосы (без окна: его же рисуют снимок и запись) ─────────
    // Фон — стекло во всю ширину с волосяной линией снизу; вырез под остров — дыра в нём (Clip, в окне — регион), ширина
    // выреза идёт за островом пружиной. Пункты — «пилюли» высотой 24 на ячейках во всю высоту полосы (щелчок ловится от
    // верха до низа и до края экрана): наведение проявляет заливку за 83 мс, нажатие сразу даёт «открыто» и открывает
    // меню, «открыто» держится, пока меню на экране. Содержимое по бокам выреза ужимается по TopBarRules.Fit. Вся полоса
    // выезжает сверху (Slide двигает содержимое окна).
    partial class TopBarView
    {
        public const double ClockPx = 12;
        // Точка полной корзины: 6 точек в правом верхнем углу значка; вокруг неё значок вырезан кольцом 1,5 — точка не
        // сливается с крышкой (так Windows 11 ставит метки на значки)
        public const double BinDot = 6, BinDotY = -1, BinDotRight = 2, BinRing = 1.5;

        // Пункт полосы: ячейка во всю высоту (ловит курсор), на ней пилюля Face с заливкой Back; Ring — рамка цвета
        // выделения, только в высокой контрастности
        class Pill
        {
            public string What;
            public Border Cell, Face;
            public SolidColorBrush Back, Ring;
            public bool Hot, Down;
        }

        // Разметка по целым точкам экрана: без неё значки вставали на полточки и при масштабе 125 % были размытыми
        public readonly Grid Root = new Grid { Height = TopBarRules.HeightDip, SnapsToDevicePixels = true, UseLayoutRounding = true, VerticalAlignment = VerticalAlignment.Top, Background = Brushes.Transparent };
        public readonly TranslateTransform Slide = new TranslateTransform();
        readonly Grid fill;                    // фон: подложка (в снимке — будто акрил), подкраска и линия снизу; вырез — дыра в нём
        readonly Border backdrop, tint, line;  // подкраска — на всю высоту 32, волосяная линия — поверх её нижней точки
        readonly Border leftPane, rightPane;   // стороны: не шире TopBarRules.Side
        readonly StackPanel lrow, rrow;
        // Пилюли пунктов: по ним меню и панели встают под пунктом
        public readonly Border Family, App, Window, Bin, Weather, Sys, Clock;
        readonly List<Pill> pills = new List<Pill>();
        readonly Border appIcon, weatherIcon, binDot;
        readonly Grid binGlyph;                // значок корзины; у полной — вырезан кружком вокруг точки (как метки Windows 11)
        readonly TextBlock appName, weatherTemp, weatherWord, clockText, netGlyph, volGlyph, batGlyph;
        string extrasSig, weatherKind, sig, clockFull = "", clockShort = "";
        bool binFull, glass;
        public BarExtras Extras = new BarExtras();
        public BarFit LastFit = new BarFit();
        Pill open, pointed;                    // пункт, чьё меню открыто; пункт под выдуманным курсором (запись)
        public CultureInfo Culture = CultureInfo.CurrentCulture;   // язык часов; в снимках и записи — русский
        public double Scale = 1;               // масштаб экрана: вырез — по целым точкам экрана
        public double Center = double.NaN;     // середина острова от левого края полосы (точки WPF); NaN — середина полосы

        // Остров и вырез. islandRaw — ширина острова из kapsula.island (NaN — острова нет); вырез считается из неё и
        // ширины полосы (TopBarRules.Notch) заново при каждой смене ширины. islandNow — ширина выреза сейчас (пружиной),
        // islandV — её скорость, islandTo — куда; откуда и с какой скоростью пошла пружина. waiting — остров только что
        // появился, вырез откроется через 100 мс (TopBarRules.CutoutOn).
        double islandRaw = double.NaN, islandNow, islandV, islandTo, springX0, springV0, laidW = double.NaN;
        readonly Stopwatch spring = new Stopwatch(), waited = new Stopwatch();
        bool springing, waiting;
        DispatcherTimer opening;
        PxRect cut;

        public Action<string, Border> Pressed;   // family, app, window, bin, weather, system, clock; bar — правый щелчок по пустому месту
        public Action<string, Border> Hovered;   // курсор пришёл на пункт, пока открыто меню другого
        public Action<int> Wheel;
        public Action Middle;
        public Action Empty;   // левый щелчок по пустому месту полосы (не по пункту)

        public TopBarView(double px)
        {
            Root.RenderTransform = Slide;
            TextOptions.SetTextFormattingMode(Root, TextFormattingMode.Ideal);
            AutomationProperties.SetName(Root, "Верхняя полоса dock.txt");
            backdrop = new Border { Background = Brushes.Transparent };
            // Рамка Border красит фон только внутри себя: с линией-рамкой нижняя точка осталась бы без подкраски (и без
            // «Эффектов прозрачности» — дырой). Поэтому подкраска — на всю высоту, а линия — отдельно поверх неё.
            tint = new Border();
            line = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Bottom, Background = BarTheme.Separator };
            fill = new Grid { IsHitTestVisible = false, Children = { backdrop, tint, line } };
            lrow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
            rrow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            leftPane = new Border { ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left, Child = lrow };
            rightPane = new Border { ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Right, Child = rrow };
            Root.Children.Add(fill);
            Root.Children.Add(leftPane);
            Root.Children.Add(rightPane);

            // Слева: core.txt (зверёк по целым точкам экрана), программа впереди, «Окно»
            // Зверёк — по целым точкам экрана (TopBarRules.Pixel) и всегда внутри своей ячейки 16 × 16
            FrameworkElement core = BarGlyphs.Core(px);
            Family = Add(lrow, "family", new Grid { Width = TopBarRules.IconPx, Height = TopBarRules.IconPx, ClipToBounds = true, Children = { core } }, "Меню core.txt");
            Family.ToolTip = "core.txt и питание";
            appIcon = new Border { Width = TopBarRules.IconPx, Height = TopBarRules.IconPx, VerticalAlignment = VerticalAlignment.Center };
            appName = BarGlyphs.Text("", TopBarRules.TextPx, BarTheme.Label);
            appName.FontWeight = FontWeights.SemiBold;
            appName.MaxWidth = TopBarRules.AppMax;
            appName.Margin = new Thickness(TopBarRules.IconGap, 0, 0, 0);
            App = Add(lrow, "app", new StackPanel { Orientation = Orientation.Horizontal, Children = { appIcon, appName } }, "Меню программы");
            Window = Add(lrow, "window", BarGlyphs.Text("Окно", TopBarRules.TextPx, BarTheme.Label), "Окно");

            // Справа налево: часы, состояние, погода, корзина
            binDot = new Border
            {
                Width = BinDot, Height = BinDot, CornerRadius = new CornerRadius(BinDot / 2), Background = BarTheme.Label, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, BinDotY, -BinDotRight, 0), Visibility = Visibility.Collapsed, IsHitTestVisible = false
            };
            binGlyph = new Grid { Width = TopBarRules.IconPx, Height = TopBarRules.IconPx, Children = { BarGlyphs.Icon(TopBarRules.GlyphBin, TopBarRules.IconPx, BarTheme.Label) } };
            Bin = Add(rrow, "bin", new Grid { Width = TopBarRules.IconPx, Height = TopBarRules.IconPx, Children = { binGlyph, binDot } }, "Корзина");
            weatherIcon = new Border { Width = TopBarRules.IconPx, Height = TopBarRules.IconPx, VerticalAlignment = VerticalAlignment.Center };
            weatherTemp = BarGlyphs.Text("", TopBarRules.TextPx, BarTheme.Label);
            weatherTemp.FontWeight = FontWeights.SemiBold;
            weatherTemp.Margin = new Thickness(TopBarRules.IconGap, 0, 0, 0);
            weatherWord = BarGlyphs.Text("", TopBarRules.TextPx, BarTheme.Label2);
            weatherWord.Margin = new Thickness(TopBarRules.IconGap, 0, 0, 0);
            Weather = Add(rrow, "weather", new StackPanel { Orientation = Orientation.Horizontal, Children = { weatherIcon, weatherTemp, weatherWord } }, "Погода");
            netGlyph = BarGlyphs.Icon("", TopBarRules.IconPx, BarTheme.Label);
            volGlyph = BarGlyphs.Icon("", TopBarRules.IconPx, BarTheme.Label);
            volGlyph.Margin = new Thickness(TopBarRules.IconGap, 0, 0, 0);
            batGlyph = BarGlyphs.Icon("", TopBarRules.IconPx, BarTheme.Label);
            batGlyph.Margin = new Thickness(TopBarRules.IconGap, 0, 0, 0);
            netGlyph.Width = volGlyph.Width = batGlyph.Width = TopBarRules.IconPx;   // ячейка 16, как у значков панели задач: ужатие считает её числом
            Sys = Add(rrow, "system", new StackPanel { Orientation = Orientation.Horizontal, Children = { netGlyph, volGlyph, batGlyph } }, "Сеть, звук и батарея");
            clockText = BarGlyphs.Text("", ClockPx, BarTheme.Label);
            clockText.TextTrimming = TextTrimming.None;
            Clock = Add(rrow, "clock", clockText, "Часы");

            // От края экрана — 6: зона щелчка доходит до края, так что угол (0, 0) открывает меню core.txt, правый — календарь
            double half = TopBarRules.PillGap / 2;
            pills[0].Cell.Padding = new Thickness(TopBarRules.EdgePad, 0, half, 0);
            pills[pills.Count - 1].Cell.Padding = new Thickness(half, 0, TopBarRules.EdgePad, 0);
            Show(Bin, false);
            Show(Weather, false);

            Border sys = Find(Sys).Cell;
            sys.MouseWheel += delegate(object s, MouseWheelEventArgs e) { e.Handled = true; if (Wheel != null) Wheel(e.Delta); };
            sys.MouseDown += delegate(object s, MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; if (Middle != null) Middle(); } };
            Root.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { if (e.Handled) return; e.Handled = true; if (Pressed != null) Pressed("bar", null); };
            // Щелчок по пункту сюда не доходит: ячейка пункта отмечает его обработанным
            Root.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { if (e.Handled) return; if (Empty != null) Empty(); };
            Restyle();
        }

        Border Add(StackPanel row, string what, UIElement content, string name)
        {
            var p = new Pill { What = what, Back = BarTheme.Hover(), Ring = new SolidColorBrush(SystemColors.HighlightColor) { Opacity = 0 } };
            var face = new PillFace
            {
                Height = TopBarRules.PillH, CornerRadius = new CornerRadius(Tokens.Radius.Control), Padding = new Thickness(TopBarRules.PillPad, 0, TopBarRules.PillPad, 0),
                Background = p.Back, BorderBrush = p.Ring, VerticalAlignment = VerticalAlignment.Center, Child = content
            };
            face.Act = delegate { if (Pressed != null) Pressed(p.What, p.Face); };   // «нажать» экранным диктором — как нажатие мышью
            p.Face = face;
            double half = TopBarRules.PillGap / 2;
            p.Cell = new Border { Height = TopBarRules.HeightDip, Background = Brushes.Transparent, Padding = new Thickness(half, 0, half, 0), Child = p.Face };
            AutomationProperties.SetName(p.Face, name);
            p.Cell.MouseEnter += delegate { Enter(p); };
            p.Cell.MouseLeave += delegate { Leave(p); };
            p.Cell.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Down(p); };
            p.Cell.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Up(p); };
            // Правый щелчок по пункту — его же меню, как левый (меню полосы — только у пустого места, §5)
            p.Cell.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; if (Pressed != null) Pressed(p.What, p.Face); };
            row.Children.Add(p.Cell);
            pills.Add(p);
            return p.Face;
        }

        Pill Find(Border b)
        {
            if (b == null) return null;
            foreach (Pill p in pills) if (p.Face == b || p.Cell == b) return p;
            return null;
        }

        static void Show(Pill p, bool on)
        {
            Visibility v = on ? Visibility.Visible : Visibility.Collapsed;
            p.Cell.Visibility = v;
            p.Face.Visibility = v;
        }

        void Show(Border face, bool on) { Pill p = Find(face); if (p != null) Show(p, on); }

        // ───────── Наведение, нажатие, «открыто» ─────────
        void Enter(Pill p)
        {
            p.Hot = true;
            Paint(p, true);
            if (open != null && open != p && Hovered != null) Hovered(p.What, p.Face);   // открыто меню соседа — переход наведением
        }

        void Leave(Pill p)
        {
            p.Hot = false;
            p.Down = false;
            Paint(p, true);
        }

        // Меню открывается по нажатию, как строка меню Win32: заливка сразу «открыто»; по уже открытому — «нажато»
        void Down(Pill p)
        {
            p.Down = true;
            Fill(p, open == p ? BarTheme.Alpha("press") : BarTheme.Alpha("open"));
            if (Pressed != null) Pressed(p.What, p.Face);
        }

        void Up(Pill p)
        {
            if (!p.Down) return;
            p.Down = false;
            Paint(p, true);
        }

        // Заливка по состоянию: «открыто» — сразу; наведение и уход — за 83 мс (easeOut)
        void Paint(Pill p, bool animate)
        {
            double a = open == p ? BarTheme.Alpha("open") : p.Hot ? BarTheme.Alpha("hover") : 0;
            if (animate && open != p && !BarTheme.Contrast) BarGlyphs.Shade(p.Back, a, p.Face);
            else Fill(p, a);
        }

        static void Fill(Pill p, double a)
        {
            p.Back.BeginAnimation(Brush.OpacityProperty, null);
            if (BarTheme.Contrast) { p.Back.Opacity = 0; p.Ring.Opacity = a > 0 ? 1 : 0; return; }
            p.Ring.Opacity = 0;
            p.Back.Opacity = a;
        }

        // Высокая контрастность: рамка вместо заливки (поля на точку уже — пилюля того же размера), фон сплошной
        public void Restyle()
        {
            bool hc = BarTheme.Contrast;
            foreach (Pill p in pills)
            {
                p.Ring.Color = SystemColors.HighlightColor;
                p.Face.BorderThickness = new Thickness(hc ? 1 : 0);
                p.Face.Padding = new Thickness(TopBarRules.PillPad - (hc ? 1 : 0), 0, TopBarRules.PillPad - (hc ? 1 : 0), 0);
                Paint(p, false);
            }
            SetGlass(glass);
        }

        // Меню или панель пункта открыты — его пилюля «открыта», пока их не закроют. Переход на соседнее меню: у
        // прежней пилюли «открыто» снимается в том же кадре (как в строке меню Win32) — двух «открытых» не бывает.
        public void Opened(Border b)
        {
            Pill was = open, p = Find(b);
            open = p;
            if (was != null && was != p) Paint(was, false);
            if (p != null) Paint(p, false);
        }

        public void Closed()
        {
            Pill was = open;
            open = null;
            if (was != null && !was.Down) Paint(was, true);
        }

        public string OpenWhat { get { return open != null ? open.What : null; } }

        // Для снимка: пункт под курсором (подсветка сразу, без движения)
        public void Hover(Border face, bool on)
        {
            Pill p = Find(face);
            if (p == null) return;
            p.Hot = on;
            Paint(p, false);
        }

        // Прозрачность заливки пилюли сейчас — для записи и проверок
        public double FillOf(Border face) { Pill p = Find(face); return p != null ? p.Back.Opacity : 0; }

        // ───────── Выдуманный курсор (запись): те же наведение и нажатие, что у мыши ─────────
        // p — в точках WPF от левого верхнего угла полосы
        public void PointerAt(Point p)
        {
            Pill now = PillAt(p);
            if (now == pointed) return;
            if (pointed != null) Leave(pointed);
            pointed = now;
            if (now != null) Enter(now);
        }

        public bool PointerDown(Point p) { Pill now = PillAt(p); if (now == null) return false; Down(now); return true; }

        public void PointerUp(Point p) { Pill now = PillAt(p); if (now != null) Up(now); }

        Pill PillAt(Point p)
        {
            if (p.Y < 0 || p.Y >= TopBarRules.HeightDip) return null;
            foreach (Pill x in pills)
            {
                if (x.Cell.Visibility != Visibility.Visible || x.Cell.ActualWidth <= 0) continue;
                if (Bounds(x.Cell).Contains(p)) return x;
            }
            return null;
        }

        // Где элемент полосы, в точках WPF от её левого верхнего угла
        public Rect Bounds(FrameworkElement e) { return new Rect(e.TranslatePoint(new Point(0, 0), Root), new Size(e.ActualWidth, e.ActualHeight)); }

        // ───────── Программа впереди ─────────
        // Сменилась: подпись — Motion.Swap (поднимается на 5 и проявляется за 167 мс), значок — сразу, ширина пилюли — без
        // анимации. Рабочий стол — «Проводник» (TopBarRules.AppName).
        public void SetApp(string name, FrameworkElement icon)
        {
            string n = name ?? "";
            appIcon.Child = icon;
            if (appName.Text == n) return;
            Motion.Swap(appName, n);
            appName.ToolTip = n;
            AutomationProperties.SetName(App, "Меню программы " + n);
            Layout();
        }

        public string AppText { get { return appName.Text; } }
        public double AppNameWidth { get { return appName.ActualWidth; } }

        // ───────── Погода и корзина ─────────
        // Пришло новое от kapsula.txt и metla.txt — пункты появляются, уходят и меняют подписи; корзина стала полной —
        // точка выскакивает (Motion.Pop, 333 мс)
        public void SetExtras(BarExtras x)
        {
            Extras = x ?? new BarExtras();
            string s = Extras.Signature;
            if (s == extrasSig) return;
            extrasSig = s;
            WeatherInfo w = Extras.Weather;
            Show(Weather, TopBarRules.WeatherShown(w));
            if (w != null)
            {
                if (weatherKind != w.Icon) { weatherKind = w.Icon; weatherIcon.Child = Glyphs.Weather(w.Icon, TopBarRules.IconPx); }
                weatherTemp.Text = TopBarRules.WeatherTemp(w);
                weatherWord.Text = TopBarRules.WeatherWord(w);
                Weather.ToolTip = w.Tip;
                AutomationProperties.SetName(Weather, "Погода: " + weatherTemp.Text + (w.Text.Length > 0 ? ", " + w.Text : ""));
            }
            bool full = TopBarRules.BinFull(Extras.BinData), wasShown = Bin.Visibility == Visibility.Visible;
            Show(Bin, Extras.Bin);
            binDot.Visibility = full ? Visibility.Visible : Visibility.Collapsed;
            binGlyph.Clip = full ? BinKnockout() : null;
            if (full && !binFull && wasShown && Ui.Live(binDot))
            {
                // Точка выскакивает (0,8 → 1 за 333 мс) и проявляется за 167 мс — не возникает сразу во весь цвет
                // Анимация WPF начинается со следующего такта: до него держится исходное значение — пусть это будет 0, а
                // не 1 (иначе в первом кадре точка мелькает целиком и потом проявляется заново)
                Motion.Pop(binDot);
                binDot.Opacity = 0;
                binDot.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Fluent.Ms(Tokens.Motion.FastMs)) { EasingFunction = Bezier.Fluent });
            }
            else if (!full) { binDot.BeginAnimation(UIElement.OpacityProperty, null); binDot.Opacity = 1; }
            binFull = full;
            Bin.ToolTip = BinRules.Tip(Extras.BinData);
            AutomationProperties.SetName(Bin, TopBarRules.BinName(Extras.BinData));
            Layout();
        }

        // Значок корзины без кружка вокруг точки — в точках ячейки 16 × 16
        static Geometry BinKnockout()
        {
            double r = BinDot / 2, cx = TopBarRules.IconPx + BinDotRight - r, cy = BinDotY + r;
            var all = new RectangleGeometry(new Rect(-8, -8, TopBarRules.IconPx + 16, TopBarRules.IconPx + 16));
            var g = new CombinedGeometry(GeometryCombineMode.Exclude, all, new EllipseGeometry(new Point(cx, cy), r + BinRing, r + BinRing));
            g.Freeze();
            return g;
        }

        public bool BinKnockedOut { get { return binGlyph.Clip != null; } }

        public string WeatherText { get { return weatherTemp.Text + (WeatherWordShown ? " " + weatherWord.Text : ""); } }
        public bool WeatherWordShown { get { return weatherWord.Visibility == Visibility.Visible && weatherWord.Text.Length > 0; } }
        public bool BinFullShown { get { return binDot.Visibility == Visibility.Visible; } }
        public string ClockText { get { return clockText.Text; } }

        // ───────── Фон ─────────
        // Стекло под полосой есть — подкраска полупрозрачная; нет (Windows 10, «Эффекты прозрачности» выключены,
        // высокая контрастность) — сплошная
        public void SetGlass(bool on)
        {
            glass = on;
            tint.Background = on && !BarTheme.Contrast ? BarTheme.Tint : BarTheme.Solid;
        }

        // Для снимка и записи: что под подкраской — будто акрил (его тонировка поверх обоев)
        public void Backdrop(Brush b) { backdrop.Background = b ?? Brushes.Transparent; }

        // ───────── Остров и вырез ─────────
        // Остров kapsula.txt: ширина в полосе (точки WPF) из kapsula.island; NaN, 0 — острова нет: нет и выреза, середина
        // сплошная. Вырез считается из ширины острова и ширины полосы (TopBarRules.Notch) — заново при каждой её смене,
        // так что состояние, пришедшее раньше ширины, не застревает. Ушёл — вырез сразу (регион не растворяется).
        // Появился — вырез открывается через 100 мс (TopBarRules.CutoutOn): остров к этому времени уже нарисован.
        // Растёт — вырез идёт за ним пружиной spring.shape; сужается — встаёт сразу (TopBarRules.NotchJump: вырез всегда
        // опаздывает за островом, и опоздавший был бы шире него). «Меньше движения» — сразу в конец.
        public void SetIsland(double width, bool animate)
        {
            islandRaw = double.IsNaN(width) || width <= 0 ? double.NaN : width;
            double w = BarWidth;
            if (double.IsNaN(w) || w <= 0) return;   // ширины ещё нет: вырез посчитает Layout, когда она появится
            laidW = w;
            Retarget(Target(w), animate);
        }

        double Target(double w) { return double.IsNaN(w) || w <= 0 ? 0 : TopBarRules.Notch(islandRaw, w); }

        void Retarget(double to, bool animate)
        {
            if (to <= 0)
            {
                Unwait();
                StopSpring();
                islandNow = islandTo = islandV = 0;
                Layout();
                return;
            }
            if (waiting) { islandTo = to; return; }   // вырез ещё не открылся: откроется сразу в последней ширине
            if (islandNow > 0 && Math.Abs(to - islandTo) < TopBarRules.NotchStep) { if (!springing) Layout(); return; }
            // Ожидание 100 мс — не движение: оно и при «Меньше движения» (остров должен успеть нарисоваться, иначе в
            // дыре мелькнут обои). От «Меньше движения» зависит только пружина.
            bool hosted = animate && PresentationSource.FromVisual(Root) != null;
            bool live = hosted && !Ui.ReducedMotion;
            islandTo = to;
            if (islandNow <= 0 && hosted)
            {
                waiting = true;
                waited.Restart();
                if (opening == null)
                {
                    opening = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(TopBarRules.CutoutDelayMs) };
                    opening.Tick += delegate { Open(); };
                }
                opening.Stop();
                opening.Start();
                return;
            }
            if (!live || TopBarRules.NotchJump(islandNow, to))
            {
                StopSpring();
                islandNow = to;
                islandV = 0;
                Layout();
                return;
            }
            Tick();
            springX0 = islandNow;
            springV0 = islandV;
            spring.Restart();
            if (!springing) { springing = true; CompositionTarget.Rendering += OnFrame; }
        }

        // Прошло 100 мс с первого состояния острова — вырез открывается сразу во всю ширину
        void Open()
        {
            if (!waiting) { if (opening != null) opening.Stop(); return; }
            if (!TopBarRules.CutoutOn(true, !double.IsNaN(islandRaw), waited.ElapsedMilliseconds)) return;
            Unwait();
            islandNow = islandTo;
            islandV = 0;
            Layout();
        }

        void Unwait()
        {
            waiting = false;
            waited.Reset();
            if (opening != null) opening.Stop();
        }

        void OnFrame(object s, EventArgs e) { Tick(); }

        // Шаг пружины к этому мгновению (кадр окна или записи)
        public void Tick()
        {
            if (!springing) return;
            double x, v;
            TopBarRules.Spring(springX0, springV0, islandTo, spring.Elapsed.TotalSeconds, out x, out v);
            if (TopBarRules.Settled(x, v, islandTo) || Ui.ReducedMotion) { x = islandTo; v = 0; StopSpring(); }
            islandNow = x;
            islandV = v;
            Layout();
        }

        void StopSpring()
        {
            if (!springing) return;
            springing = false;
            spring.Stop();
            CompositionTarget.Rendering -= OnFrame;
        }

        public double NotchWidth { get { return islandNow; } }
        public PxRect CutoutPx { get { return cut; } }
        public bool HasCutout { get { return cut.Width > 0; } }

        // Для проверок (после раскладки): сумма ширин видимых ячеек слева или справа и то, что каждая видимая пилюля —
        // ровно содержимое плюс поля (ничего не срезано и не посчитано дважды)
        public double CellsWidth(bool left)
        {
            double sum = 0;
            foreach (UIElement e in (left ? lrow : rrow).Children)
            {
                var c = e as FrameworkElement;
                if (c != null && c.Visibility == Visibility.Visible) sum += c.ActualWidth;
            }
            return sum;
        }

        public bool FacesFit()
        {
            foreach (Pill p in pills)
            {
                if (p.Cell.Visibility != Visibility.Visible) continue;
                var c = p.Face.Child as FrameworkElement;
                if (c == null) continue;
                double want = c.ActualWidth + c.Margin.Left + c.Margin.Right + p.Face.Padding.Left + p.Face.Padding.Right + p.Face.BorderThickness.Left + p.Face.BorderThickness.Right;
                if (Math.Abs(p.Face.ActualWidth - want) > 0.6) return false;
            }
            return true;
        }

        // Для проверок: ширина фона и место содержимого слева и справа (точки WPF)
        public double FillWidth { get { return fill.ActualWidth; } }
        public double LeftWidth { get { return leftPane.Width; } }
        public double RightWidth { get { return rightPane.Width; } }

        double BarWidth { get { return !double.IsNaN(Root.Width) ? Root.Width : Root.ActualWidth; } }

        // Вырез на полосе: от from до to (точки WPF от её левого края); выреза нет — пусто посередине
        public void Zone(out double from, out double to)
        {
            double w = BarWidth;
            if (cut.Width <= 0) { from = to = w / 2; return; }
            from = cut.L / Scale;
            to = cut.R / Scale;
        }

        // Место содержимого по обе стороны острова, ужатие и вырез. Сменилась ширина полосы — вырез считается заново
        // (без пружины: это не остров двигается, а сменился монитор или масштаб).
        public void Layout()
        {
            double w = BarWidth;
            if (double.IsNaN(w) || w <= 0) return;
            if (double.IsNaN(laidW) || Math.Abs(w - laidW) > 0.01)
            {
                laidW = w;
                double to = Target(w);
                if (waiting && to > 0) islandTo = to;
                else
                {
                    Unwait();
                    StopSpring();
                    islandNow = islandTo = to;
                    islandV = 0;
                }
            }
            double side = TopBarRules.Side(w, islandNow, Center);
            if (double.IsNaN(leftPane.Width) || Math.Abs(leftPane.Width - side) > 0.01) { leftPane.Width = side; rightPane.Width = side; }
            Fit(side);
            Cut(w);
        }

        // ───────── Ужатие ─────────
        // Ширины считаются числами — из подписей (FormattedText тем же шрифтом, по целым точкам экрана вверх) и
        // постоянных пилюли (поля 8, значки 16, промежуток 6, края 6 и 2 между пилюлями), — а не замером живого дерева
        // вне прохода раскладки: тот давал устаревшие размеры, и ответ зависел от порядка вызовов. Поэтому два вызова
        // подряд дают одно и то же, и пружина выреза ничего не мигает.
        readonly Dictionary<string, double> widths = new Dictionary<string, double>();

        double TextW(string text, double size, FontWeight weight)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            double px = Scale > 0 && !double.IsNaN(Scale) ? Scale : 1;
            string key = size.ToString(CultureInfo.InvariantCulture) + (weight == FontWeights.Normal ? "n" : "b") + px.ToString(CultureInfo.InvariantCulture) + "|" + text;
            double w;
            if (widths.TryGetValue(key, out w)) return w;
            var ft = new FormattedText(text, Culture ?? CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Ui.TextFont, FontStyles.Normal, weight, FontStretches.Normal), size, Brushes.Black, px);
            w = Math.Ceiling(ft.WidthIncludingTrailingWhitespace * px - 1e-6) / px;
            if (widths.Count > 256) widths.Clear();
            widths[key] = w;
            return w;
        }

        // Ширина ячейки пункта с содержимым content: поля пилюли 8 + 8 и поля ячейки (между пилюлями по 1, у края экрана 6)
        static double CellW(double content, bool edgeLeft, bool edgeRight)
        {
            double half = TopBarRules.PillGap / 2;
            return (edgeLeft ? TopBarRules.EdgePad : half) + (edgeRight ? TopBarRules.EdgePad : half) + 2 * TopBarRules.PillPad + content;
        }

        void Fit(double side)
        {
            double g = TopBarRules.IconGap, icon = TopBarRules.IconPx;
            double name = TextW(appName.Text, TopBarRules.TextPx, FontWeights.SemiBold);
            double left = CellW(icon, true, false) + CellW(icon, false, false) + CellW(TextW("Окно", TopBarRules.TextPx, FontWeights.Normal), false, false);
            bool weather = Extras.Weather != null && weatherTemp.Text.Length > 0;
            double word = weather && weatherWord.Text.Length > 0 ? g + TextW(weatherWord.Text, TopBarRules.TextPx, FontWeights.Normal) : 0;
            double shortW = TextW(clockShort, ClockPx, FontWeights.Normal), date = Math.Max(0, TextW(clockFull, ClockPx, FontWeights.Normal) - shortW);
            double sys = icon + (volGlyph.Visibility == Visibility.Visible ? g + icon : 0) + (batGlyph.Visibility == Visibility.Visible ? g + icon : 0);
            double right = (weather ? CellW(icon + g + TextW(weatherTemp.Text, TopBarRules.TextPx, FontWeights.SemiBold), false, false) : 0) + CellW(sys, false, false) + CellW(shortW, false, true);
            double bin = Extras.Bin ? CellW(icon, false, false) : 0;
            BarFit f = TopBarRules.Fit(side, left, name, right, word, date, bin);
            weatherWord.Visibility = f.Word && weatherWord.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            clockText.Text = f.Date ? clockFull : clockShort;
            Show(Find(Bin), f.Bin && Extras.Bin);
            double px = Scale > 0 && !double.IsNaN(Scale) ? Scale : 1;
            if (name <= 0 || f.Name <= 0) appName.Visibility = Visibility.Collapsed;   // без имени — без отступа 6 перед ним
            else
            {
                appName.Visibility = Visibility.Visible;
                appName.MaxWidth = f.Name < name - 0.01 || name > TopBarRules.AppMax ? Math.Max(1, Math.Floor(f.Name * px + 1e-6) / px) : TopBarRules.AppMax;
            }
            LastFit = f;
        }

        // Вырез — дыра в фоне полосы по целым точкам экрана (TopBarRules.Cutout)
        void Cut(double w)
        {
            PxRect now = TopBarRules.Cutout(islandNow, w, Scale, TopBarRules.CutR, Center);
            if (now.Same(cut) && (fill.Clip != null) == (now.Width > 0)) return;
            cut = now;
            if (cut.Width <= 0) fill.Clip = null;
            else
            {
                var all = new RectangleGeometry(new Rect(-2, -2, w + 4, TopBarRules.HeightDip + 4));
                var hole = new RectangleGeometry(new Rect(cut.L / Scale, -2, cut.Width / Scale, TopBarRules.HeightDip + 4));
                var g = new CombinedGeometry(GeometryCombineMode.Exclude, all, hole);
                g.Freeze();
                fill.Clip = g;
            }
            if (CutChanged != null) CutChanged();   // окно полосы режет вырез регионом: и рисование, и стекло, и щелчки
        }

        // Вырез сменился (окно полосы ставит регион)
        public Action CutChanged;

        // ───────── Клавиатура и подсказки (окно полосы) ─────────
        // Рамка фокуса Windows 11 вокруг пункта: снаружи 2 точки цвета текста, внутри 1 — цвета фона, радиус 6.
        // null — рамки нет. Рамка лежит поверх полосы и не меняет раскладку.
        Border ring;

        public void FocusRing(Border face)
        {
            if (face == null || face.Visibility != Visibility.Visible || face.ActualWidth <= 0)
            {
                if (ring != null) ring.Visibility = Visibility.Collapsed;
                return;
            }
            if (ring == null)
            {
                ring = new Border
                {
                    BorderBrush = BarTheme.Label, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(6), HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
                    Child = new Border { BorderBrush = BarTheme.Solid, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4) }
                };
                Root.Children.Add(ring);
            }
            Rect b = Bounds(face);
            ring.Margin = new Thickness(b.Left - 3, b.Top - 3, 0, 0);
            ring.Width = b.Width + 6;
            ring.Height = b.Height + 6;
            ring.Visibility = Visibility.Visible;
        }

        // Подсказки пунктов: появляются через время наведения Windows (MouseHoverTime) и только пока меню закрыты
        public void Tips(bool on, int delay)
        {
            foreach (Pill p in pills)
            {
                ToolTipService.SetIsEnabled(p.Face, on);
                ToolTipService.SetInitialShowDelay(p.Face, Math.Max(0, delay));
            }
        }

        // Пилюля по имени пункта (family, app, window, bin, weather, system, clock)
        public Border FaceOf(string what)
        {
            foreach (Pill p in pills) if (p.What == what) return p.Face;
            return null;
        }

        // Видимые пункты слева направо — для ←/→
        public List<string> Order
        {
            get
            {
                var list = new List<string>();
                foreach (string w in TopBarRules.PillOrder)
                {
                    Border f = FaceOf(w);
                    if (f != null && f.Visibility == Visibility.Visible) list.Add(w);
                }
                return list;
            }
        }

        public void Stop() { StopSpring(); Unwait(); }

        // Часы, сеть, звук, батарея и остров: меняется только то, что изменилось. Часы — без движения.
        public void Apply(TopBarState s)
        {
            string now = s.Signature;
            if (now == sig) return;
            bool first = sig == null;
            sig = now;
            clockFull = TopBarRules.Clock(s.Now, Culture, true);
            clockShort = TopBarRules.Clock(s.Now, Culture, false);
            string tip = TopBarRules.ClockTip(s.Now, Culture);
            Clock.ToolTip = tip;
            AutomationProperties.SetName(Clock, tip);
            netGlyph.Text = TopBarRules.NetGlyph(s.NetUp, s.Wireless);
            netGlyph.Foreground = s.NetUp ? BarTheme.Label : BarTheme.Label3;
            volGlyph.Visibility = s.HasVolume ? Visibility.Visible : Visibility.Collapsed;
            volGlyph.Text = TopBarRules.VolumeGlyph(s.Volume, s.Muted);
            bool has = s.Battery != null && s.Battery.Has;
            batGlyph.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            if (has) batGlyph.Text = TopBarRules.BatteryGlyph(s.Battery.Percent, s.Battery.Charging);
            var tips = new List<string> { TopBarRules.NetTip(s.NetUp, s.Wireless) };
            if (s.HasVolume) tips.Add(VolumeMath.Tip(s.Volume, s.Muted));
            if (has) tips.Add(s.Battery.Tip);
            Sys.ToolTip = string.Join("\n", tips.ToArray());
            AutomationProperties.SetName(Sys, "Сеть, звук" + (has ? ", батарея " + s.Battery.Percent + " %" : ""));
            SetIsland(s.Island, !first);
            Layout();
        }

        // Язык Windows сменили (WM_SETTINGCHANGE «intl»): часы и подсказка — в новом виде сразу, без перезапуска
        public void SetCulture(CultureInfo c)
        {
            Culture = c ?? CultureInfo.CurrentCulture;
            widths.Clear();
            sig = null;
        }

        // Пункты по порядку слева направо — для --hover N в снимке
        public List<Border> Buttons
        {
            get
            {
                var list = new List<Border> { Family, App, Window };
                foreach (Border b in new Border[] { Bin, Weather, Sys, Clock }) if (b.Visibility == Visibility.Visible) list.Add(b);
                return list;
            }
        }

        // ───────── Кнопки панелей под полосой (быстрые настройки, «Виджеты Windows», стрелки календаря) ─────────
        // Подсветка под курсором проявляется и гаснет за 83 мс, нажатие — слабее
        public static Border Hoverable(UIElement child)
        {
            return new Border
            {
                Height = TopBarRules.CellH, Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(1, 0, 1, 0), CornerRadius = new CornerRadius(Tokens.Radius.Control),
                Background = BarTheme.Hover(), Child = child, VerticalAlignment = VerticalAlignment.Center
            };
        }

        public static void Glow(Border b, double level) { BarGlyphs.Shade(b.Background as SolidColorBrush, level, b); }
        public static void Glow(Border b, bool on) { Glow(b, on ? BarTheme.Alpha("hover") : 0); }

        // ───────── Выдуманное для снимков и записи ─────────
        // Погода, события и корзина
        public static BarExtras DemoExtras()
        {
            return new BarExtras
            {
                Weather = WeatherInfo.From(HubLink.Msg("temp", -3.4, "text", "небольшой снег", "icon", "snow", "city", "Москва")),
                Calendar = CalendarInfo.From(HubLink.Msg("events", new object[]
                {
                    HubLink.Msg("title", "День рождения Ани", "start", "00:00", "end", "23:59", "allDay", true),
                    HubLink.Msg("title", "Созвон с командой", "start", "15:00", "end", "15:30"),
                    HubLink.Msg("title", "Ревью дизайна верхней полосы", "start", "16:00", "end", "17:00"),
                    HubLink.Msg("title", "Тренировка", "start", "18:30", "end", "18:30"),
                    HubLink.Msg("title", "Кино", "start", "21:00", "end", "23:00")
                })),
                Bin = true, BinData = BinInfo.From(HubLink.Msg("count", 12, "bytes", 1395864371L))
            };
        }

        // Среда, 25 ноября 2026, 14:05; Wi-Fi, звук 40 %, батарея 82 % заряжается; остров 212
        public static TopBarState DemoState()
        {
            return new TopBarState
            {
                HasVolume = true, Volume = 0.4, NetUp = true, Wireless = true, Battery = BatteryInfo.From(1, 8, 82),
                Island = 212, Now = new DateTime(2026, 11, 25, 14, 5, 0)
            };
        }

        // Программа впереди — Браузер, его раздел — от aura.txt
        public const string DemoAppName = "Браузер";

        public static BarApp DemoApp() { return new BarApp { Name = DemoAppName, Exe = "browser", CanNew = true, CanReveal = true, HasWindows = true, CanKill = true }; }

        public static MenuSection DemoSection()
        {
            return TopBarRules.Section(HubLink.Msg("processes", new object[] { "browser.exe" }, "items", new object[]
            {
                HubLink.Msg("key", "dark", "label", "Тёмные страницы", "check", true), HubLink.Msg("key", "-"), HubLink.Msg("key", "off", "label", "Выключить расширение", "danger", true)
            }), "aura");
        }

        // Значок программы в снимках и записи — настоящий значок Windows из файла программы (для «Браузера» — первый
        // найденный браузер: Edge, Chrome, Firefox, Brave; для «Проводника» — Проводник), ровно 16 точек; нет файла —
        // плитка с буквой, как у выдуманных в доке
        public const string DemoDesktop = "Проводник";
        static readonly string[] Browsers =
        {
            @"%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe", @"%ProgramFiles%\Microsoft\Edge\Application\msedge.exe",
            @"%ProgramFiles%\Google\Chrome\Application\chrome.exe", @"%ProgramFiles(x86)%\Google\Chrome\Application\chrome.exe",
            @"%ProgramFiles%\Mozilla Firefox\firefox.exe", @"%ProgramFiles%\BraveSoftware\Brave-Browser\Application\brave.exe"
        };

        public static string DemoExe(string name)
        {
            if (name == DemoDesktop) return Environment.ExpandEnvironmentVariables(@"%WINDIR%\explorer.exe");
            foreach (string b in Browsers)
            {
                string p = Environment.ExpandEnvironmentVariables(b);
                if (File.Exists(p)) return p;
            }
            return null;
        }

        public static FrameworkElement DemoIcon(string name, double scale)
        {
            if (double.IsNaN(scale) || scale <= 0) scale = 1;
            int px = (int)Math.Round(TopBarRules.IconPx * scale);
            ImageSource img = null;
            try { img = Shell.Extract(DemoExe(name), px); } catch { }
            if (img == null) return Glyphs.LetterTile(name, TopBarRules.IconPx / 0.92, DemoLook.Tint(name));
            var i = new Image { Source = img, Width = TopBarRules.IconPx, Height = TopBarRules.IconPx, Stretch = Stretch.Uniform, SnapsToDevicePixels = true };
            RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            return i;
        }

        // ───────── Снимок (--shot файл.png --topbar [--theme dark|light] [--scale 1|2] [--no-island] [--open что] [--hover N] [--at мс [--swap]]) ─────────
        // what: core (family), app, window, bin, weather, quick (system), calendar (clock). at — меню застыло через столько
        // мс после начала открытия (кадр движения), swap — открытие переходом с соседнего меню.
        public static void Shot(string file, bool light, double scale, bool island, string what, string over, string at, bool swap)
        {
            if (double.IsNaN(scale) || scale <= 0) scale = 2;
            var st = new BarStage(light, scale, island);
            double h = TopBarRules.HeightDip + 24;
            st.Lay(h);
            int hover;
            List<Border> buttons = st.View.Buttons;
            if (over != null && int.TryParse(over, out hover) && hover >= 0 && hover < buttons.Count) st.View.Hover(buttons[hover], true);
            string kind = BarStage.Kind(what);
            if (kind != null)
            {
                double visH = st.Open(kind, swap);
                double ms;
                if (at != null && double.TryParse(at, NumberStyles.Float, CultureInfo.InvariantCulture, out ms)) st.Freeze(ms, swap);
                h = Math.Ceiling(TopBarRules.HeightDip + BarFlyout.Gap + visH + 28);
            }
            st.Lay(h);
            Program.Save(st.Root, BarStage.W, h, scale, file);
        }

        // Содержимое PopMenu — в снимок (окно не показывается); поле под тень остаётся у него как Margin
        public static FrameworkElement Take(PopMenu menu)
        {
            TopBarMenus.Theme(menu);
            var box = (FrameworkElement)menu.Content;
            menu.Content = null;
            return box;
        }
    }

    // ───────── Сцена полосы для снимков и записи ─────────
    // Только выдуманное: обои, полоса (будто на акриле), остров-заглушка над ней и меню под ней — те же, что открывает
    // окно полосы, тем же движением (Fluent). Пункты нажимаются теми же Pressed и Hovered, что у окна. Окна, хаб,
    // Проводник и Windows не трогаются.
    class BarStage
    {
        public const double W = 1440;
        public readonly Grid Root;
        public readonly TopBarView View;
        public readonly IslandStub Island;        // null — kapsula.txt «нет» (--no-island): середина сплошная
        public readonly bool Light;
        public readonly BarExtras Extras = TopBarView.DemoExtras();
        public readonly TopBarState State = TopBarView.DemoState();
        readonly Canvas under;                    // место под полосой: окно меню начинается у её низа и срезает выезд; Canvas не
                                                  // ужимает меню у края экрана (поле под тень уходит за край, как у окна)
        FrameworkElement box, leaving;            // открытое меню или панель (рамка с тенью) и то, что ещё гаснет
        string boxWhat;
        double boxOrigin;
        Rect boxRect = Rect.Empty;                // видимая часть открытого меню, точки WPF сцены
        readonly double scale;
        // Запись: меню — готовой картинкой (те же точки, та же тень), движение — то же. Программная тень меню в каждом
        // кадре стоила около 30 мс, и запись теряла кадры, пока меню на экране.
        public bool Cached;
        readonly Dictionary<string, KeyValuePair<BitmapSource, Size>> rasters = new Dictionary<string, KeyValuePair<BitmapSource, Size>>();

        public BarStage(bool light, double scale, bool island)
        {
            Light = light;
            this.scale = scale;
            BarTheme.Set(light);
            BarTheme.Attach(true);   // меню и панели — в теме полосы
            BarAccent.Brush.Color = light ? BarAccent.LightFallback : BarAccent.Fallback;
            View = new TopBarView(TopBarRules.Pixel(scale)) { Culture = new CultureInfo("ru-RU", false), Scale = scale };
            View.Root.Width = W;
            View.Root.HorizontalAlignment = HorizontalAlignment.Left;
            View.Backdrop(new SolidColorBrush(BarTheme.Of("glass", light)));
            View.SetGlass(true);
            View.SetApp(TopBarView.DemoAppName, TopBarView.DemoIcon(TopBarView.DemoAppName, scale));
            View.SetExtras(Extras);
            if (!island) State.Island = double.NaN;
            View.Apply(State);
            Root = new Grid { Width = W, ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            Root.Children.Add(Wall(light));
            Root.Children.Add(View.Root);
            under = new Canvas { Margin = new Thickness(0, TopBarRules.HeightDip, 0, 0), ClipToBounds = true };
            Root.Children.Add(under);
            if (island)
            {
                Island = new IslandStub(W, State.Island);
                Root.Children.Add(Island.Root);
            }
            System.Windows.Documents.TextElement.SetFontFamily(Root, Ui.TextFont);
            TextOptions.SetTextFormattingMode(Root, TextFormattingMode.Ideal);
            View.Pressed = delegate(string what, Border face)
            {
                if (what == "bar" || face == null) return;
                if (boxWhat == what) { Close(); return; }
                Open(what, box != null);
            };
            View.Hovered = delegate(string what, Border face) { if (TopBarRules.HoverSwitch(boxWhat, what)) Open(what, true); };
        }

        // Выдуманные обои: тёмные — как у записи дока (DemoLook), светлые — светлая основа с голубым и розовым
        static FrameworkElement Wall(bool light)
        {
            if (!light) return DemoLook.Wallpaper();
            var g = new Grid { Background = new SolidColorBrush(Tokens.Light.Surface), IsHitTestVisible = false };
            g.Children.Add(new Border { Background = new LinearGradientBrush(Ui.Alpha(Tokens.Palette.Blue, 0.30), Ui.Alpha(Tokens.Palette.Pink, 0.24), 20) });
            return g;
        }

        // Ключ --open → пункт: core и family — core.txt, quick и system — состояние, calendar и clock — часы
        public static string Kind(string what)
        {
            switch (what)
            {
                case "core": case "family": return "family";
                case "app": return "app";
                case "window": return "window";
                case "bin": return "bin";
                case "weather": return "weather";
                case "quick": case "system": return "system";
                case "calendar": case "clock": return "clock";
            }
            return null;
        }

        public Border FaceOf(string what) { return View.FaceOf(what); }

        // Разложить сцену высотой h: полоса считает стороны и ужатие по своей ширине
        public void Lay(double h)
        {
            Root.Height = h;
            Root.Measure(new Size(W, h));
            Root.Arrange(new Rect(0, 0, W, h));
            Root.UpdateLayout();
            View.Layout();
            Root.UpdateLayout();
        }

        // Меню (выравнивается по левому краю пункта) или панель (по правому краю). flyout — панель.
        public FrameworkElement Build(string what, out bool flyout)
        {
            flyout = false;
            if (what == "family")
            {
                var menu = new PopMenu();
                TopBarMenus.Family(menu, TopBarRules.CoreRows(true, true, true), null, null);
                return TopBarView.Take(menu);
            }
            if (what == "app")
            {
                var menu = new PopMenu();
                TopBarMenus.Fill(menu, TopBarRules.AppRows(TopBarView.DemoApp(), TopBarView.DemoSection()), false, TopBarView.DemoAppName, null);
                return TopBarView.Take(menu);
            }
            if (what == "window")
            {
                var menu = new PopMenu();
                TopBarMenus.Fill(menu, TopBarRules.WindowRows(true, false, false, 2), false, null, null);
                return TopBarView.Take(menu);
            }
            if (what == "bin")
            {
                var menu = new PopMenu();
                TopBarMenus.Bin(menu, BinRules.Menu(Extras.BinData, true), null);
                return TopBarView.Take(menu);
            }
            flyout = true;
            if (what == "weather") return BarFlyout.Box(new WeatherView(Extras.Weather).Root);
            if (what == "system")
            {
                var q = new QuickView(new QuickState { NetName = "Дом", NetUp = true, Wireless = true, HasVolume = true, Volume = State.Volume, Battery = State.Battery, Focus = false, FocusReal = true });
                return BarFlyout.Box(q.Root);
            }
            if (what == "clock") return BarFlyout.Box(new CalendarView(State.Now, Extras.Calendar).Root);
            flyout = false;
            return null;
        }

        // Видимая высота меню или панели (без поля под тень)
        public double Measure(string what)
        {
            bool flyout;
            FrameworkElement b = Build(what, out flyout);
            if (b == null) return 0;
            b.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return b.DesiredSize.Height - b.Margin.Top - b.Margin.Bottom;
        }

        // Открыть меню пункта под ним: как ShowMenu / ShowFlyout окна — Fluent.Enter; swap — переход с соседнего меню:
        // новое проявляется без выезда поверх прежнего, прежнее гаснет за те же 83 мс (Fluent.SwapOut) — пустого кадра
        // под полосой нет. Ответ — видимая высота.
        public double Open(string what, bool swap)
        {
            bool flyout;
            FrameworkElement b = Build(what, out flyout);
            Border face = FaceOf(what);
            if (b == null || face == null) return 0;
            FrameworkElement old = swap ? box : null;
            UIElement oldHolder = old != null ? old.Parent as UIElement : null;
            // То, что ещё гасло после прошлого закрытия, — сразу; прежнее меню при переходе — гаснет вместе с проявлением
            for (int i = under.Children.Count - 1; i >= 0; i--) if (under.Children[i] != oldHolder) under.Children.RemoveAt(i);
            leaving = null;
            if (old != null)
            {
                leaving = old;
                Fluent.SwapOut(old, delegate { if (oldHolder != null) under.Children.Remove(oldHolder); if (leaving == old) leaving = null; });
            }
            b.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double sh = BarFlyout.Shadow, visW = b.DesiredSize.Width - 2 * sh, visH = b.DesiredSize.Height - b.Margin.Top - b.Margin.Bottom;
            Rect at = View.Bounds(face);
            double x = TopBarRules.RightAligned(what) ? at.Right - visW : at.Left;
            x = Math.Max(4, Math.Min(W - visW - 4, x));
            boxRect = new Rect(x, TopBarRules.HeightDip + b.Margin.Top, visW, visH);
            boxOrigin = Fluent.Origin(at.Left + at.Width / 2, x, visW);
            if (Cached)
            {
                // Картинка меню вместе с полем под тень; растёт оттуда же — середина пункта в долях её ширины
                KeyValuePair<BitmapSource, Size> pic = Raster(what, b);
                b = new Image { Source = pic.Key, Width = pic.Value.Width, Height = pic.Value.Height, Stretch = Stretch.Fill };
                boxOrigin = Fluent.Origin(at.Left + at.Width / 2, x - sh, pic.Value.Width);
            }
            var holder = new Grid { Children = { b } };
            Canvas.SetLeft(holder, x - sh);
            under.Children.Add(holder);
            Fluent.Prepare(b);
            Fluent.Enter(b, boxOrigin, swap);
            box = b;
            boxWhat = what;
            View.Opened(face);
            return visH;
        }

        // Меню пункта картинкой (для записи): рисуется один раз, в теме и масштабе сцены
        public void Warm(string what) { bool flyout; FrameworkElement b = Build(what, out flyout); if (b != null) Raster(what, b); }

        KeyValuePair<BitmapSource, Size> Raster(string what, FrameworkElement b)
        {
            KeyValuePair<BitmapSource, Size> pic;
            if (rasters.TryGetValue(what, out pic)) return pic;
            var wrap = new Grid { Children = { b } };
            System.Windows.Documents.TextElement.SetFontFamily(wrap, Ui.TextFont);
            TextOptions.SetTextFormattingMode(wrap, TextFormattingMode.Ideal);
            wrap.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            wrap.Arrange(new Rect(wrap.DesiredSize));
            wrap.UpdateLayout();
            int pw = (int)Math.Ceiling(wrap.DesiredSize.Width * scale), ph = (int)Math.Ceiling(wrap.DesiredSize.Height * scale);
            var rtb = new RenderTargetBitmap(pw, ph, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            rtb.Render(wrap);
            rtb.Freeze();
            wrap.Children.Clear();
            pic = new KeyValuePair<BitmapSource, Size>(rtb, new Size(pw / scale, ph / scale));
            rasters[what] = pic;
            return pic;
        }

        // Для снимка --at: меню застыло через ms после начала открытия
        public void Freeze(double ms, bool swap) { if (box != null) Fluent.Freeze(box, boxOrigin, ms, swap); }

        // Закрыть: гаснет за 83 мс (Fluent.Leave, как PopMenu.Shut)
        public void Close()
        {
            FrameworkElement b = box;
            box = null;
            boxWhat = null;
            boxRect = Rect.Empty;
            View.Closed();
            if (b == null) return;
            leaving = b;
            var holder = b.Parent as UIElement;
            Fluent.Leave(b, delegate { if (holder != null) under.Children.Remove(holder); if (leaving == b) leaving = null; });
        }

        public FrameworkElement Box { get { return box; } }
        public FrameworkElement Leaving { get { return leaving; } }
        public string BoxWhat { get { return boxWhat; } }

        // Где открытое меню (видимая часть), точки WPF сцены; нет — пусто
        public Rect BoxBounds { get { return box != null ? boxRect : Rect.Empty; } }

        // Остров и вырез — к этому мгновению (кадр записи)
        public void Tick()
        {
            View.Tick();
            if (Island != null) Island.Tick();
        }

        // Полоса появляется, как окно полосы при включении (TopBarWindow.Slide): сверху на место за 333 мс (easeOut)
        public const double HiddenY = TopBarRules.HeightDip + 2;

        public void SlideIn()
        {
            View.Slide.BeginAnimation(TranslateTransform.YProperty, null);
            if (!Ui.Live(View.Root)) { View.Slide.Y = 0; return; }
            View.Slide.Y = -HiddenY;
            View.Slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-HiddenY, 0, Fluent.Ms(Fluent.BarMs)) { EasingFunction = Bezier.Fluent });
        }
    }

    // Остров kapsula.txt в снимке и записи — заглушка: чёрный блок над серединой полосы. В покое — высотой с полосу,
    // снизу скруглён на 8; раскрытый — до 360 × 120, скругление растёт до 16. Ширина и высота идут той же пружиной
    // spring.shape, что и вырез (высота — не меньше полосы: остров не уходит выше её низа); «меньше движения» — сразу.
    // Чтобы чёрное не читалось как сбой рисования, внутри — то же, что обычно показывает остров с музыкой: в покое
    // обложка 16 и название, раскрытый — обложка 56, название, подпись «Остров kapsula.txt» и полоска хода. Настоящий
    // остров рисует сама kapsula.txt.
    class IslandStub
    {
        public const double OpenW = 360, OpenH = 120, Corner = 8, OpenCorner = 16;
        public const string Track = "Ночной эфир", Note = "Остров kapsula.txt";
        public readonly Border Root = new Border { Background = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
        readonly FrameworkElement rest, full;
        readonly double bar;
        double w, h, wv, hv, w0, h0, wv0, hv0, wTo, hTo;
        readonly Stopwatch clock = new Stopwatch();
        bool moving;

        public IslandStub(double barWidth, double width)
        {
            bar = barWidth;
            w = wTo = width;
            h = hTo = TopBarRules.HeightDip;
            Brush white = Brushes.White, dim = Ui.Solid(Ui.Alpha(Colors.White, 0.6));

            // В покое: обложка 16 и название в одну строку, по высоте полосы
            var title = BarGlyphs.Text(Track, 12, white);
            title.Margin = new Thickness(8, 0, 0, 1);
            var wave = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            foreach (double bh in new[] { 6.0, 10, 7 }) wave.Children.Add(new Border { Width = 2, Height = bh, CornerRadius = new CornerRadius(1), Background = dim, Margin = new Thickness(1, 0, 1, 0), VerticalAlignment = VerticalAlignment.Center });
            var line = new DockPanel { LastChildFill = true, Height = TopBarRules.HeightDip, Margin = new Thickness(14, 0, 14, 0), VerticalAlignment = VerticalAlignment.Top };
            DockPanel.SetDock(wave, System.Windows.Controls.Dock.Right);
            line.Children.Add(wave);
            var small = Cover(16, 4);
            DockPanel.SetDock(small, System.Windows.Controls.Dock.Left);
            line.Children.Add(small);
            line.Children.Add(title);
            rest = line;

            // Раскрытый: обложка 56, название, подпись, полоска хода
            var big = BarGlyphs.Text(Track, 14, white);
            big.FontWeight = FontWeights.SemiBold;
            var note = BarGlyphs.Text(Note, 12, dim);
            note.Margin = new Thickness(0, 2, 0, 0);
            var track = new Grid { Height = 3, Margin = new Thickness(0, 12, 0, 0) };
            track.Children.Add(new Border { CornerRadius = new CornerRadius(1.5), Background = Ui.Solid(Ui.Alpha(Colors.White, 0.22)) });
            track.Children.Add(new Border { CornerRadius = new CornerRadius(1.5), Background = white, HorizontalAlignment = HorizontalAlignment.Left, Width = 92 });
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0), Children = { big, note, track } };
            var open = new DockPanel { LastChildFill = true, Height = 56, Margin = new Thickness(18, 46, 18, 0), VerticalAlignment = VerticalAlignment.Top };
            var cover = Cover(56, 10);
            DockPanel.SetDock(cover, System.Windows.Controls.Dock.Left);
            open.Children.Add(cover);
            open.Children.Add(words);
            full = open;

            var inside = new Grid { ClipToBounds = true, Children = { rest, full } };
            System.Windows.Documents.TextElement.SetFontFamily(inside, Ui.TextFont);
            Root.Child = inside;
            Place();
        }

        static Border Cover(double size, double radius)
        {
            return new Border
            {
                Width = size, Height = size, CornerRadius = new CornerRadius(radius), VerticalAlignment = VerticalAlignment.Center,
                Background = new LinearGradientBrush(Tokens.Palette.Purple, Tokens.Palette.Pink, 45)
            };
        }

        public void To(double width, double height, bool animate)
        {
            Tick();
            wTo = width;
            hTo = height;
            if (!animate || !Ui.Live(Root))
            {
                Stop();
                w = width; h = height; wv = hv = 0;
                Place();
                return;
            }
            w0 = w; h0 = h; wv0 = wv; hv0 = hv;
            clock.Restart();
            if (!moving) { moving = true; CompositionTarget.Rendering += OnFrame; }
        }

        void OnFrame(object s, EventArgs e) { Tick(); }

        public void Tick()
        {
            if (!moving) return;
            double sec = clock.Elapsed.TotalSeconds;
            TopBarRules.Spring(w0, wv0, wTo, sec, out w, out wv);
            TopBarRules.Spring(h0, hv0, hTo, sec, out h, out hv);
            if ((TopBarRules.Settled(w, wv, wTo) && TopBarRules.Settled(h, hv, hTo)) || Ui.ReducedMotion) { w = wTo; h = hTo; wv = hv = 0; Stop(); }
            Place();
        }

        void Stop()
        {
            if (!moving) return;
            moving = false;
            clock.Stop();
            CompositionTarget.Rendering -= OnFrame;
        }

        // Раскрытие k (0 — в покое, 1 — раскрыт): строка покоя гаснет в первой трети, раскрытое проявляется с четверти до
        // трёх четвертей — пустого чёрного кадра посередине почти нет
        void Place()
        {
            double k = Math.Max(0, Math.Min(1, (h - TopBarRules.HeightDip) / (OpenH - TopBarRules.HeightDip)));
            double r = Corner + (OpenCorner - Corner) * k;
            Root.Width = Math.Max(0, w);
            Root.Height = Math.Max(TopBarRules.HeightDip, h);
            Root.CornerRadius = new CornerRadius(0, 0, r, r);
            Root.Margin = new Thickness((bar - w) / 2, 0, 0, 0);
            rest.Opacity = Math.Max(0, Math.Min(1, 1 - k * 3));
            full.Opacity = Math.Max(0, Math.Min(1, (k - 0.25) * 2));
        }

        public double Width { get { return w; } }
        public Rect Bounds { get { return new Rect((bar - w) / 2, 0, w, Math.Max(TopBarRules.HeightDip, h)); } }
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
                if (r.Caption) { Caption(menu, r.Label); continue; }
                string act = r.Act;
                if (!r.Enabled) { menu.Item(r.Label, r.Check, null); continue; }
                if (r.Confirm != null) { Danger(menu, r, run); continue; }
                menu.Item(r.Label, r.Check, delegate { if (run != null) run(act); });
            }
        }

        // Подпись раздела. Раздел приложения семьи («aura.txt») — знаком семьи, как Ui.Brand: имя, приглушённое «.txt»
        // и «™», только размером и цветом подписи (caption, Label2) — так же, как шапка «core.txt™» и строка «Мелодия:
        // aura.txt™» в меню трея. Прочие подписи — как есть (PopMenu.Caption).
        public static void Caption(PopMenu menu, string text)
        {
            TextBlock brand = BrandCaption(text);
            if (brand == null) { menu.Caption(text); return; }
            // Отступы PopMenu.Header (10, 5, 10, 6) приводятся к отступам PopMenu.Caption (10, 6, 10, 4)
            brand.Margin = new Thickness(0, 1, 0, -2);
            menu.Header(brand);
        }

        public static TextBlock BrandCaption(string text)
        {
            if (string.IsNullOrEmpty(text) || !text.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) || text.Length <= 4 || text.IndexOf(' ') >= 0) return null;
            string name = text.Substring(0, text.Length - 4);
            var t = Ui.T("", Tokens.Size.Caption, BarTheme.Label2, FontWeights.SemiBold);
            t.Inlines.Add(new System.Windows.Documents.Run(name.ToLowerInvariant()));
            t.Inlines.Add(new System.Windows.Documents.Run(".txt") { Foreground = BarTheme.Label3 });
            t.Inlines.Add(new System.Windows.Documents.Run("™") { Foreground = BarTheme.Label3, FontSize = Math.Max(8, Tokens.Size.Caption * 0.5), FontWeight = FontWeights.Normal, BaselineAlignment = BaselineAlignment.TextTop });
            AutomationProperties.SetName(t, text);
            return t;
        }

        // Меню корзины: подпись «В корзине 12 объектов, 1,3 ГБ» (серая), «Открыть корзину», «Очистить корзину…»,
        // черта, «Найти, что занимает место…», «Автозапуск Windows…» (BinRules.Menu)
        public static void Bin(PopMenu menu, List<BinRow> rows, Action<string> run)
        {
            foreach (BinRow r in rows)
            {
                if (r.Line) { menu.Line(); continue; }
                string act = r.Act;
                menu.Item(r.Label, false, act != null && r.Enabled ? new Action(delegate { if (run != null) run(act); }) : null);
            }
        }

        // Плитки питания: все одной ширины — по самой длинной подписи (с подписью «Точно?») плюс поля 8 + 8, но не уже
        // 64; между плитками 4 (между подписями так выходит не меньше 16); ряд — по середине меню, поля слева и справа
        // равны полям строк меню.
        public const double TilePad = 8, TileMin = 64, TileGap = 4, TileH = 60;

        public static double TileWidth(IEnumerable<string> labels, Func<string, double> measure)
        {
            double w = 0;
            foreach (string l in labels) w = Math.Max(w, measure(l));
            return Math.Max(TileMin, Math.Ceiling(w + 2 * TilePad));
        }

        static double Measure(string text)
        {
            var ft = new FormattedText(text ?? "", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Ui.TextFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 12, Brushes.Black, 1);
            return ft.WidthIncludingTrailingWhitespace;
        }

        // Меню кнопки семьи: пункты core.txt, под чертой — четыре плитки питания. С клавиатуры: ↓ с последней строки —
        // на первую плитку, ←/→ — между плитками (с крайней — меню соседнего пункта полосы, как в строке), Enter и
        // пробел — нажать (перезагрузка и выключение — со второго раза), ↑ — обратно на последнюю строку, ↓, Home и
        // End — на строки. Для экранного диктора плитки — кнопки с именем и Invoke (PillFace).
        public static void Family(PopMenu menu, List<BarRow> rows, Action<string> run, Action close)
        {
            Fill(menu, rows, true, null, run);
            menu.Line();
            List<BarRow> tiles = TopBarRules.PowerTiles();
            var labels = new List<string> { "Точно?" };
            foreach (BarRow t in tiles) labels.Add(t.Label);
            double w = TileWidth(labels, Measure);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(-6, 0, -6, -2) };
            var faces = new List<PillFace>();
            var backs = new List<SolidColorBrush>();
            for (int i = 0; i < tiles.Count; i++)
            {
                SolidColorBrush back;
                PillFace b = Tile(tiles[i], w, run, close, out back);
                b.Margin = new Thickness(i == 0 ? 0 : TileGap / 2, 0, i == tiles.Count - 1 ? 0 : TileGap / 2, 0);
                row.Children.Add(b);
                faces.Add(b);
                backs.Add(back);
            }
            menu.Header(row);
            TileKeys(menu, rows, faces, backs);
        }

        // Клавиатура у плиток. Подсветку строк держит PopMenu (kit.txt, руками не правится): какая строка подсвечена,
        // видно по её фону (Ui.Fill — так же находит свою строку опасный пункт). Пока подсвечена плитка, строка
        // гаснет, а PopMenu думает, что подсвечена последняя: ↓ от неё ведёт на первую строку, что и нужно.
        static void TileKeys(PopMenu menu, List<BarRow> rows, List<PillFace> faces, List<SolidColorBrush> backs)
        {
            string last = null;
            foreach (BarRow r in rows) if (!r.Line && !r.Caption && r.Enabled) last = r.Label;
            Border lastRow;
            TextBlock lastText;
            if (last == null || faces.Count == 0 || !DangerRow(menu, last, out lastRow, out lastText)) return;
            int at = -1;
            Action<int> mark = delegate(int i)
            {
                if (at >= 0 && at < faces.Count) BarGlyphs.Shade(backs[at], 0, faces[at]);
                at = i;
                if (at >= 0 && at < faces.Count) BarGlyphs.Shade(backs[at], TopBarRules.HoverAlpha, faces[at]);
            };
            menu.PreviewMouseMove += delegate { if (at >= 0) mark(-1); };   // мышь ведёт сама
            menu.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                string act = TopBarRules.TileKey(e.Key == Key.System ? e.SystemKey.ToString() : e.Key.ToString(), at, faces.Count, lastRow.Background == Ui.Fill);
                switch (act)
                {
                    case "enter": e.Handled = true; lastRow.Background = Brushes.Transparent; mark(0); return;
                    case "left": e.Handled = true; mark(at - 1); return;
                    case "right": e.Handled = true; mark(at + 1); return;
                    case "up": e.Handled = true; mark(-1); lastRow.Background = Ui.Fill; return;
                    case "press": e.Handled = true; if (faces[at].Act != null) faces[at].Act(); return;
                    case "rows": mark(-1); return;   // дальше — PopMenu: ↓ и Home — первая строка, End — последняя
                }
            };
        }

        // Плитка питания: значок и подпись под ним; подсветка — как у строк меню. Опасная (Confirm) — со второго нажатия:
        // первое меняет подпись на «Точно?», через несколько секунд она возвращается сама. Меню закрыли — часы
        // останавливаются (плитка не меняет подпись в закрытом меню). Нажатие мышью, Enter и Invoke экранного диктора — одно.
        static PillFace Tile(BarRow r, double width, Action<string> run, Action close, out SolidColorBrush back)
        {
            var icon = BarGlyphs.Icon(r.Glyph ?? "", 16, BarTheme.Label);
            icon.Margin = new Thickness(0, 0, 0, 6);
            var label = BarGlyphs.Text(r.Label, 12, BarTheme.Label2);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.TextAlignment = TextAlignment.Center;
            var fill = BarTheme.Hover();
            back = fill;
            var b = new PillFace
            {
                Width = width, Height = TileH, CornerRadius = new CornerRadius(Tokens.Radius.Control), Background = fill,
                Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { icon, label } }, ToolTip = r.Confirm ?? r.Label
            };
            AutomationProperties.SetName(b, r.Label);
            bool armed = false;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(TopBarRules.ConfirmSeconds) };
            Action disarm = delegate { timer.Stop(); if (!armed) return; armed = false; label.Foreground = BarTheme.Label2; Motion.Swap(label, r.Label); };
            timer.Tick += delegate { disarm(); };
            b.Unloaded += delegate { timer.Stop(); armed = false; label.Foreground = BarTheme.Label2; label.Text = r.Label; };
            b.Act = delegate
            {
                if (r.Confirm != null && !armed) { armed = true; label.Foreground = armedText; Motion.Swap(label, "Точно?"); timer.Stop(); timer.Start(); return; }
                disarm();
                if (close != null) close();
                if (run != null) run(r.Act);
            };
            b.MouseEnter += delegate { BarGlyphs.Shade(fill, TopBarRules.HoverAlpha, b); };
            b.MouseLeave += delegate { BarGlyphs.Shade(fill, 0, b); };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; BarGlyphs.Shade(fill, TopBarRules.PressAlpha, b); };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                BarGlyphs.Shade(fill, TopBarRules.HoverAlpha, b);
                b.Act();
            };
            return b;
        }

        // Строки PopMenu — в его StackPanel (Ui.cs: рамка → рамка → прокрутка → список). Не нашлось — null.
        // У PopMenu kit.txt нет ни способа получить строку, ни пункта «со второго нажатия»; пока их нет, опасный пункт
        // находит свою строку так. Строение меню проверяет --selftest (TopBarMenus.DangerRow): поменяется Ui.cs —
        // проверка упадёт, а пункт останется безопасным (так и не выполнится).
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

        // Строка опасного пункта и её подпись (для проверок и Danger)
        public static bool DangerRow(PopMenu menu, string label, out Border row, out TextBlock text)
        {
            row = null;
            text = null;
            Panel list = ListOf(menu);
            if (list == null) return false;
            for (int i = list.Children.Count - 1; i >= 0 && text == null; i--)
            {
                var b = list.Children[i] as Border;
                var dock = b != null ? b.Child as DockPanel : null;
                if (dock == null) continue;
                foreach (UIElement e in dock.Children) { var t = e as TextBlock; if (t != null && t.Text == label) { text = t; row = b; } }
            }
            return row != null && text != null;
        }

        // Опасный пункт: первое нажатие (щелчок или Enter) не выполняет его, а спрашивает «Точно…?», меню остаётся
        // открытым; второе — выполняет. Через несколько секунд вопрос сам возвращается к прежней подписи. Подпись
        // занимает место под более длинный из двух текстов — меню не меняет ширину, когда она сменяется.
        static void Danger(PopMenu menu, BarRow r, Action<string> run)
        {
            bool armed = false;
            string act = r.Act;
            menu.Item(r.Label, false, delegate { if (armed && run != null) run(act); });
            Border row;
            TextBlock text;
            if (!DangerRow(menu, r.Label, out row, out text)) return;   // строение меню другое: пункт так и не выполнится (безопасно)
            text.MinWidth = Math.Ceiling(Math.Max(Width(text, r.Label), Width(text, r.Confirm)));
            Brush rest = text.Foreground;
            var back = new DispatcherTimer { Interval = TimeSpan.FromSeconds(TopBarRules.ConfirmSeconds) };
            // Вопрос и возврат — сменой подписи (Motion.Swap: поднимается на 5 и проявляется за 167 мс), вопрос — цветом brand
            Action disarm = delegate { back.Stop(); armed = false; text.Foreground = rest; Motion.Swap(text, r.Label); };
            Action arm = delegate { armed = true; text.Foreground = armedText; Motion.Swap(text, r.Confirm); back.Stop(); back.Start(); };
            back.Tick += delegate { disarm(); };
            row.PreviewMouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { if (!armed) { e.Handled = true; arm(); } };
            menu.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if ((e.Key == Key.Enter || e.Key == Key.Space) && !armed && row.Background == Ui.Fill) { e.Handled = true; arm(); }
            };
            menu.Closed += delegate { back.Stop(); };
        }

        // Ширина текста тем же шрифтом, что у подписи строки
        public static double Width(TextBlock like, string text)
        {
            var ft = new FormattedText(text ?? "", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(like.FontFamily, like.FontStyle, like.FontWeight, like.FontStretch), like.FontSize, Brushes.Black, 1);
            return ft.WidthIncludingTrailingWhitespace;
        }

        // Меню под полосой: левый край (alignRight — правый) — по x, верх — на 4 точки ниже полосы; выезжает из-под
        // неё на 8 точек и проявляется (всё в точках WPF экрана)
        // Фон меню kit.txt всегда тёмный: у полосы — её фон (светлый в светлой теме) и тень мягче. Строки и подсветка
        // рисуются общими кистями Ui — пока полоса есть, они уже в её теме (BarTheme.Attach).
        public static void Theme(PopMenu menu)
        {
            var box = menu.Content as Border;
            if (box == null) return;
            box.Background = BarTheme.Menu;
            box.Margin = BarFlyout.Room;   // сверху — только зазор: окно меню начинается у низа полосы и не заходит на неё
            var fx = box.Effect as System.Windows.Media.Effects.DropShadowEffect;
            if (fx != null && !fx.IsFrozen) fx.Opacity = BarTheme.Shadow;
        }

        // Левый край окна меню (с полем под тень) так, чтобы видимая часть ширины w уместилась на мониторе полосы
        // (spanL…spanR, точки WPF экрана) с отступом 4. Монитор полосы — не обязательно главный и не обязательно с 0.
        public static double Clamp(double left, double w, double spanL, double spanR)
        {
            double lo = spanL - Shadow + 4, hi = spanR + Shadow - 4 - w;
            return hi < lo ? lo : Math.Max(lo, Math.Min(hi, left));
        }

        // anchor — середина кнопки (точки WPF экрана): оттуда меню растёт; swap — переход с соседнего меню; spanL, spanR —
        // края монитора полосы
        public static void ShowBelow(PopMenu menu, double x, bool alignRight, double top, double anchor, bool swap, double spanL, double spanR)
        {
            Theme(menu);
            var box = (FrameworkElement)menu.Content;
            box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = box.DesiredSize.Width;
            double left = alignRight ? x - w + Shadow : x - Shadow;
            menu.Left = Clamp(left, w, spanL, spanR);
            menu.Top = top;
            Fluent.Prepare(box);
            menu.Show();
            Fluent.Enter(box, Fluent.Origin(anchor, menu.Left + Shadow, w - 2 * Shadow), swap);
            menu.Activate();
        }
    }

    // ───────── Панель под полосой: быстрые настройки, календарь, погода ─────────
    // Как всплывающие панели Windows 11: тёмная, углы 8, кромка, тень; выезжает из-под полосы на 8 точек и проявляется,
    // уходит так же. Закрывается щелчком мимо и Esc.
    class BarFlyout : Window
    {
        public const double Shadow = 18;
        readonly Border box;
        bool closing;

        public BarFlyout(FrameworkElement content)
        {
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
            box = Box(content);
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
        public static readonly Thickness Room = new Thickness(Shadow, Gap, Shadow, Shadow);

        public static Border Box(FrameworkElement content)
        {
            return new Border
            {
                Margin = Room, CornerRadius = new CornerRadius(Tokens.Radius.Block), Background = BarTheme.Menu,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = Shadow, ShadowDepth = 4, Direction = 270, Opacity = BarTheme.Shadow, Color = Colors.Black },
                Child = new Border { CornerRadius = new CornerRadius(Tokens.Radius.Block), Background = Brushes.Transparent, BorderBrush = BarTheme.Rim, BorderThickness = new Thickness(1), Child = content }
            };
        }

        public FrameworkElement Frame { get { return box; } }

        // x — левый край (alignRight — правый) видимой панели, top — низ полосы, anchor — середина кнопки (оттуда панель
        // растёт); в точках WPF экрана. swap — переход с соседнего меню. spanL, spanR — края монитора полосы.
        public void OpenBelow(double x, bool alignRight, double top, double anchor, bool swap, double spanL, double spanR)
        {
            box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = box.DesiredSize.Width;
            double left = alignRight ? x - w + Shadow : x - Shadow;
            Left = TopBarMenus.Clamp(left, w, spanL, spanR);
            Top = top;
            Fluent.Prepare(box);
            Show();
            Fluent.Enter(box, Fluent.Origin(anchor, Left + Shadow, w - 2 * Shadow), swap);
            Activate();
        }

        public void Shut()
        {
            if (closing) return;
            closing = true;
            Fluent.Leave(box, delegate { try { Close(); } catch { } });
        }
    }

    // ───────── Быстрые настройки ─────────
    // Как у Windows 11, только то, что полоса делает сама, строками одного вида: «Не беспокоить» семьи (core.txt,
    // focus.set) — с переключателем справа (включено — залит акцентом; без core.txt — ссылка на страницу уведомлений, ›);
    // «Wi-Fi: имя сети ›» (страница сети в «Параметрах», это не переключатель); громкость с кнопкой «без звука» и
    // процентом справа; «Быстрые настройки Windows ›» (Win+A). Внизу — заряд («82 % · заряжается», если батарея есть)
    // слева и шестерёнка «Параметры» справа. Всё выровнено по одним краям: значки и подписи начинаются в 16 от левого
    // края панели, шевроны, переключатель, процент и шестерёнка кончаются в 16 от правого.
    class QuickView
    {
        public const double W = 360, Edge = 8, RowH = 40;   // поле панели 8 + поле строки 8 = 16
        public readonly FrameworkElement Root;
        public Action<string> Act;        // focus, network, mute, settings, battery, quick
        public Action<double> Volume;     // ползунок двигают — новая громкость (0…1)
        readonly VolumeSlider slider;
        readonly TextBlock percent, speaker;
        readonly Toggle focusSwitch;
        bool muted, focusOn;

        public QuickView(QuickState s)
        {
            var main = new StackPanel { Margin = new Thickness(Edge, Edge, Edge, Edge) };

            // «Не беспокоить»
            focusOn = s.Focus;
            FrameworkElement focusRight;
            if (s.FocusReal) { focusSwitch = new Toggle(s.Focus); focusRight = focusSwitch.Root; }
            else focusRight = Chevron();
            Border focus = Row(TopBarRules.GlyphQuiet, "Не беспокоить", focusRight, s.FocusReal ? "Не беспокоить — для всех приложений dev.txt" : "Открыть параметры уведомлений", "focus");
            main.Children.Add(focus);

            // Сеть — строкой-ссылкой: «Wi-Fi: Дом ›»
            string net = !s.NetUp ? "Нет подключения к сети" : s.Wireless ? "Wi-Fi: " + (string.IsNullOrEmpty(s.NetName) ? "подключено" : s.NetName) : "Сеть: подключено";
            main.Children.Add(Row(TopBarRules.NetGlyph(s.NetUp, s.Wireless), net, Chevron(), "Сеть и Интернет — «Параметры Windows»", "network"));

            // Громкость: кнопка 32 (значок — на той же линии 16, что у строк), ползунок, процент у правого края
            var sound = new Grid { Height = RowH, Margin = new Thickness(0, 2, 0, 2) };
            sound.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            sound.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sound.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            speaker = BarGlyphs.Icon(TopBarRules.VolumeGlyph(s.Volume, s.Muted), 16, BarTheme.Label);
            Border mute = TopBarView.Hoverable(speaker);
            mute.Width = 32; mute.Height = 32; mute.Padding = new Thickness(0); mute.Margin = new Thickness(0);
            mute.ToolTip = "Выключить или включить звук";
            AutomationProperties.SetName(mute, "Без звука");
            Press(mute, "mute");
            slider = new VolumeSlider(s.Volume);
            slider.Changed = delegate(double v) { ShowPercent(v, false); if (Volume != null) Volume(v); };
            Grid.SetColumn(slider.Root, 1);
            percent = BarGlyphs.Text("", 12, BarTheme.Label2);
            percent.HorizontalAlignment = HorizontalAlignment.Right;
            percent.TextAlignment = TextAlignment.Right;
            percent.MinWidth = 24;
            percent.Margin = new Thickness(4, 0, Edge, 1);
            Grid.SetColumn(percent, 2);
            sound.Children.Add(mute);
            sound.Children.Add(slider.Root);
            sound.Children.Add(percent);
            if (!s.HasVolume) { sound.IsEnabled = false; sound.Opacity = 0.5; }
            main.Children.Add(sound);
            muted = s.Muted;
            ShowPercent(s.Volume, s.Muted);

            // Полная панель Windows — отдельной строкой-ссылкой
            main.Children.Add(Row(null, "Быстрые настройки Windows", Chevron(), "Быстрые настройки Windows (Win+A)", "quick"));

            // Подвал: заряд слева, шестерёнка справа
            var foot = new DockPanel { LastChildFill = false, Margin = new Thickness(Edge, 0, Edge, 0), VerticalAlignment = VerticalAlignment.Center };
            Border gear = TopBarView.Hoverable(BarGlyphs.Icon(TopBarRules.GlyphGear, 16, BarTheme.Label));
            gear.Width = 32; gear.Height = 32; gear.Padding = new Thickness(0); gear.Margin = new Thickness(0);
            gear.ToolTip = "Параметры Windows";
            AutomationProperties.SetName(gear, "Параметры Windows");
            Press(gear, "settings");
            DockPanel.SetDock(gear, System.Windows.Controls.Dock.Right);
            foot.Children.Add(gear);
            if (s.Battery != null && s.Battery.Has)
            {
                string charge = s.Battery.Percent + " %" + (s.Battery.Charging ? " · заряжается" : "");
                var bat = new StackPanel { Orientation = Orientation.Horizontal, Children = { BarGlyphs.Icon(TopBarRules.BatteryGlyph(s.Battery.Percent, s.Battery.Charging), 16, BarTheme.Label), BarGlyphs.Text(charge, 12, BarTheme.Label) } };
                ((FrameworkElement)bat.Children[1]).Margin = new Thickness(12, 0, 0, 1);
                Border b = TopBarView.Hoverable(bat);
                b.Height = 32; b.Margin = new Thickness(0);
                b.ToolTip = s.Battery.Tip;
                Press(b, "battery");
                DockPanel.SetDock(b, System.Windows.Controls.Dock.Left);
                foot.Children.Add(b);
            }
            var footer = new Border
            {
                Height = 48, CornerRadius = new CornerRadius(0, 0, Tokens.Radius.Block, Tokens.Radius.Block), Background = BarTheme.Footer,
                BorderBrush = BarTheme.Separator, BorderThickness = new Thickness(0, 1, 0, 0), Child = foot
            };
            Root = new StackPanel { Width = W, Children = { main, footer } };
        }

        static FrameworkElement Chevron() { return BarGlyphs.Icon(TopBarRules.GlyphRight, 12, BarTheme.Label2); }

        // Строка: значок 16 (или без него), подпись, справа — шеврон или переключатель; подсветка — как у кнопок полосы
        Border Row(string glyph, string label, FrameworkElement right, string tip, string what)
        {
            var text = BarGlyphs.Text(label, 12, BarTheme.Label);
            text.Margin = new Thickness(glyph != null ? 12 : 0, 0, 8, 1);
            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (glyph != null) left.Children.Add(BarGlyphs.Icon(glyph, 16, BarTheme.Label));
            left.Children.Add(text);
            var line = new DockPanel { LastChildFill = true };
            right.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(right, System.Windows.Controls.Dock.Right);
            line.Children.Add(right);
            line.Children.Add(left);
            Border b = TopBarView.Hoverable(line);
            b.Height = RowH;
            b.Margin = new Thickness(0);
            b.ToolTip = tip;
            AutomationProperties.SetName(b, label);
            Press(b, what);
            return b;
        }

        void Press(Border b, string what)
        {
            b.MouseEnter += delegate { TopBarView.Glow(b, true); };
            b.MouseLeave += delegate { TopBarView.Glow(b, false); };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; TopBarView.Glow(b, BarTheme.Alpha("press")); };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; TopBarView.Glow(b, b.IsMouseOver); if (Act != null) Act(what); };
        }

        // «Не беспокоить» переключили (по слову core.txt) — переключатель меняет вид
        public void SetFocus(bool on)
        {
            if (on == focusOn) return;
            focusOn = on;
            if (focusSwitch != null) focusSwitch.Set(on);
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

    // Переключатель Windows 11: дорожка 40 × 20, выключен — рамка и точка 12 слева, включён — залит акцентом, точка
    // справа (цвета текста на акценте). Точка переезжает за 167 мс (Fluent); «меньше движения» — сразу.
    class Toggle
    {
        public const double TrackW = 40, TrackH = 20, Dot = 12, Inset = 4;
        public readonly Border Root;
        readonly Ellipse dot;
        readonly TranslateTransform dx = new TranslateTransform();
        bool on;

        public Toggle(bool value)
        {
            dot = new Ellipse { Width = Dot, Height = Dot, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Inset - 1, 0, 0, 0), RenderTransform = dx };
            Root = new Border { Width = TrackW, Height = TrackH, CornerRadius = new CornerRadius(TrackH / 2), BorderThickness = new Thickness(1), Child = dot, IsHitTestVisible = false };
            on = !value;
            Set(value, false);
        }

        public void Set(bool value) { Set(value, true); }

        void Set(bool value, bool animate)
        {
            if (value == on) return;
            on = value;
            Root.Background = on ? (Brush)BarAccent.Brush : Brushes.Transparent;
            Root.BorderBrush = on ? (Brush)BarAccent.Brush : BarTheme.Label2;
            dot.Fill = on ? BarAccent.Text : BarTheme.Label2;
            double to = on ? TrackW - 2 * Inset - Dot : 0;
            if (!animate || !Ui.Live(Root)) { dx.BeginAnimation(TranslateTransform.XProperty, null); dx.X = to; return; }
            dx.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(to, Fluent.Ms(Tokens.Motion.FastMs)) { EasingFunction = Bezier.Fluent });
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
            var temp = BarGlyphs.Text(w.TempText, 28, BarTheme.Label);
            temp.FontFamily = Ui.DisplayFont;
            temp.FontWeight = FontWeights.SemiBold;
            temp.LineHeight = 34;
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
    // Как у Windows 11: сегодняшняя дата, месяц со стрелками ‹ ›, неделя с понедельника, сегодня — кружок цвета акцента.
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
            Border next = Arrow(TopBarRules.GlyphRight, 1), prev = Arrow(TopBarRules.GlyphLeft, -1);   // ‹ ›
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
    // Как AppBar дока (Taskbar.cs), только у верхнего края. Кто держит место — BarClaim: окно полосы приходит со своим
    // жетоном, и закрывающееся окно отдаёт только своё место — место нового окна (вид включили снова, пока прежнее
    // уезжало) оно не тронет. Ответ Windows на ABM_NEW проверяется: «нет» — окно пробует ещё раз (таймер, TaskbarCreated),
    // а пока места не держит. Автоскрытие — ABM_SETAUTOHIDEBAREX у верхнего края главного монитора, места 0; отказала
    // Windows (там уже есть другая скрывающаяся полоса) — просто места не держим. Где полоса — в файле topbar.txt рядом
    // с настройками: если док упал, не успев её отдать, следующий запуск отдаёт её за него. При выходе, ошибке и конце
    // сеанса — сразу (Program.cs).
    static class TopAppBar
    {
        [StructLayout(LayoutKind.Sequential)]
        struct APPBARDATA { public int Size; public IntPtr Hwnd; public uint Callback, Edge; public int L, T, R, B; public IntPtr Param; }
        [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
        [StructLayout(LayoutKind.Sequential)] struct MonRect { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MONITORINFOEX { public int Size; public MonRect Monitor, Work; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; }
        delegate bool MonitorProc(IntPtr mon, IntPtr hdc, IntPtr rect, IntPtr data);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromRect(ref MonRect r, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFOEX info);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorProc proc, IntPtr data);

        const uint ABM_NEW = 0, ABM_REMOVE = 1, ABM_QUERYPOS = 2, ABM_SETPOS = 3, ABM_WINDOWPOSCHANGED = 9, ABM_SETAUTOHIDEBAREX = 0x0C, ABE_TOP = 1;

        public static readonly uint Callback = RegisterWindowMessage("devtxt_dock_topbar");

        static readonly object gate = new object();
        static readonly BarClaim claim = new BarClaim(Send);
        static bool dirty = true, hideWas, autoHide;   // autoHide — Windows приняла полосу скрывающейся (снять перед ABM_REMOVE)
        static bool rebind;                            // сменилась раскладка мониторов: скрывающуюся полосу — заново
        static PxRect band, monitorWas, autoHideMon;
        static string autoHideDev;                     // монитор скрывающейся полосы (имя устройства, \\.\DISPLAY1) — снимать её там, где он сейчас
        static int heightWas;
        static string markerDir;
        static long tokens;

        public static bool Registered { get { return claim.Registered; } }
        public static bool Maybe { get { return claim.Maybe; } }
        public static bool AutoHide { get { return autoHide; } }
        public static long Owner { get { return claim.Owner; } }
        public static PxRect Band { get { return band; } }

        // Жетон нового окна полосы
        public static long NewToken() { return System.Threading.Interlocked.Increment(ref tokens); }

        static string Marker(string dir) { return dir == null ? null : System.IO.Path.Combine(dir, "topbar.txt"); }

        static APPBARDATA Data(IntPtr hwnd) { return new APPBARDATA { Size = Marshal.SizeOf(typeof(APPBARDATA)), Hwnd = hwnd, Callback = Callback, Edge = ABE_TOP }; }

        // Все сообщения Windows о месте сверху идут здесь, одним путём: msg окну hwnd с прямоугольником rect (что Windows
        // вернула — в нём же) и param (у ABM_SETAUTOHIDEBAREX — включить или снять). --selftest подставляет свою «Windows»
        // (Fake) и проверяет, что и в каком порядке ушло при смене окна полосы.
        internal delegate IntPtr Shell(uint msg, IntPtr hwnd, ref PxRect rect, IntPtr param);
        internal static Shell Fake;
        // Мониторы для снятия скрывающейся полосы: имя монитора под прямоугольником и где монитор с этим именем сейчас.
        // Вместе с Fake --selftest подставляет и их (нет — монитор не узнать).
        internal delegate string DeviceAt(PxRect rect);
        internal delegate bool DeviceRect(string device, out PxRect rect);
        internal static DeviceAt FakeDeviceAt;
        internal static DeviceRect FakeDeviceRect;
        internal const uint MsgNew = ABM_NEW, MsgRemove = ABM_REMOVE, MsgQueryPos = ABM_QUERYPOS, MsgSetPos = ABM_SETPOS, MsgMoved = ABM_WINDOWPOSCHANGED, MsgAutoHide = ABM_SETAUTOHIDEBAREX;

        static IntPtr Call(uint msg, IntPtr hwnd, ref PxRect rect, IntPtr param)
        {
            Shell fake = Fake;
            if (fake != null) return fake(msg, hwnd, ref rect, param);
            APPBARDATA d = Data(hwnd);
            d.L = rect.L; d.T = rect.T; d.R = rect.R; d.B = rect.B;
            d.Param = param;
            try
            {
                IntPtr res = SHAppBarMessage(msg, ref d);
                rect = new PxRect(d.L, d.T, d.R, d.B);
                return res;
            }
            catch { return IntPtr.Zero; }
        }

        // ABM_NEW и ABM_REMOVE для BarClaim; ответ Windows (у ABM_NEW: не ноль — принято)
        static bool Send(uint msg, IntPtr hwnd)
        {
            var r = new PxRect();
            return Call(msg, hwnd, ref r, IntPtr.Zero) != IntPtr.Zero;
        }

        public static void Dirty() { Dirty(false); }

        // display — сменили разрешение или главный монитор (WM_DISPLAYCHANGE): скрывающаяся полоса регистрируется у
        // Windows заново, даже если прямоугольник главного монитора тот же (главным сделали другой монитор того же
        // размера — прежняя регистрация осталась бы у старого). Снимается прежняя — у прежнего монитора (AutoHideAt).
        public static void Dirty(bool display) { lock (gate) { dirty = true; if (display) rebind = true; } }

        // Где снимать скрывающуюся полосу: у монитора, где её ставили, — там, где он сейчас. Главным могли сделать
        // другой монитор того же размера: прежний прямоугольник теперь у него, и снятие по нему ушло бы не тому монитору,
        // а у прежнего осталась бы скрывающаяся полоса до перезапуска Проводника. Монитора больше нет или не узнать — по
        // прежнему прямоугольнику.
        static PxRect AutoHideAt()
        {
            PxRect r;
            return RectOf(autoHideDev, out r) ? r : autoHideMon;
        }

        // Имя монитора под прямоугольником (MonitorFromRect); не узнать — null
        static string DeviceOf(PxRect r)
        {
            if (Fake != null) { DeviceAt fake = FakeDeviceAt; return fake != null ? fake(r) : null; }
            try
            {
                var rc = new MonRect { L = r.L, T = r.T, R = r.R, B = r.B };
                IntPtr mon = MonitorFromRect(ref rc, 0);   // MONITOR_DEFAULTTONULL
                var info = new MONITORINFOEX { Size = Marshal.SizeOf(typeof(MONITORINFOEX)) };
                return mon != IntPtr.Zero && GetMonitorInfo(mon, ref info) && !string.IsNullOrEmpty(info.Device) ? info.Device : null;
            }
            catch { return null; }
        }

        // Где сейчас монитор с этим именем (EnumDisplayMonitors: только свой процесс, ничего чужого не ждёт)
        static bool RectOf(string device, out PxRect r)
        {
            r = new PxRect();
            if (device == null) return false;
            if (Fake != null) { DeviceRect fake = FakeDeviceRect; return fake != null && fake(device, out r); }
            PxRect found = new PxRect();
            bool ok = false;
            try
            {
                EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr mon, IntPtr hdc, IntPtr rect, IntPtr data)
                {
                    var info = new MONITORINFOEX { Size = Marshal.SizeOf(typeof(MONITORINFOEX)) };
                    if (!GetMonitorInfo(mon, ref info) || !string.Equals(info.Device, device, StringComparison.OrdinalIgnoreCase)) return true;
                    found = new PxRect(info.Monitor.L, info.Monitor.T, info.Monitor.R, info.Monitor.B);
                    ok = found.Width > 0 && found.Height > 0;
                    return false;
                }, IntPtr.Zero);
            }
            catch { ok = false; }
            r = found;
            return ok;
        }

        // Проводник перезапущен (TaskbarCreated): прежнее «да» не считается, следующий Sync регистрирует заново. Только у
        // окна-владельца (token): уезжающее старое окно место нового не сбрасывает.
        public static void Lost(long token)
        {
            lock (gate)
            {
                if (token == 0 || claim.Owner != token) return;
                claim.Lost();
                autoHide = false;
                rebind = false;
                dirty = true;
            }
        }

        // Занять место сверху для окна token (hwnd): полоса высотой height у верхнего края monitor; hide — автоскрытие:
        // места не занимать, а сказать Windows, что у верхнего края скрывающаяся полоса. true — Windows приняла окно
        // (место поставлено или отдано); false — не приняла: места нет, окно попробует позже. Одно и то же второй раз
        // Windows не передаётся.
        public static bool Sync(long token, IntPtr hwnd, string dir, PxRect monitor, int height, bool hide)
        {
            lock (gate)
            {
                if (token == 0 || hwnd == IntPtr.Zero || height <= 0) return false;
                bool had = claim.Registered && claim.Owner == token;
                // Место держит прежнее окно (его ещё не закрыли): сначала оно перестаёт быть скрывающейся полосой — Claim отдаст и место
                if (claim.Maybe && claim.Owner != token && autoHide) { SetAutoHide(claim.Hwnd, AutoHideAt(), false); autoHide = false; }
                if (!claim.Claim(token, hwnd)) { band = new PxRect(); dirty = true; autoHide = false; return false; }
                if (!had)
                {
                    dirty = true;
                    autoHide = false;
                    markerDir = dir;
                    try { string f = Marker(dir); if (f != null) { Directory.CreateDirectory(dir); File.WriteAllText(f, hwnd.ToInt64().ToString()); } } catch { }
                }
                if (!dirty && height == heightWas && hide == hideWas && monitor.Same(monitorWas)) return true;
                dirty = false;
                bool again = rebind;
                rebind = false;
                heightWas = height; hideWas = hide; monitorWas = monitor;
                if (hide)
                {
                    // Места не занимать: пустая полоса у верхнего края (занятое раньше отдаётся) и скрывающаяся — если Windows согласна
                    Pos(hwnd, new PxRect(monitor.L, monitor.T, monitor.R, monitor.T));
                    claim.Placed = true;
                    // Другой монитор или сменилась раскладка мониторов — скрывающаяся полоса снимается и ставится заново
                    if (autoHide && (again || !autoHideMon.Same(monitor))) { SetAutoHide(hwnd, AutoHideAt(), false); autoHide = false; }
                    if (!autoHide) { autoHide = SetAutoHide(hwnd, monitor, true); autoHideMon = monitor; autoHideDev = autoHide ? DeviceOf(monitor) : null; }
                    band = TopBarRules.Propose(monitor, height);
                    return true;
                }
                if (autoHide) { SetAutoHide(hwnd, AutoHideAt(), false); autoHide = false; }
                PxRect q = TopBarRules.Propose(monitor, height);
                Call(ABM_QUERYPOS, hwnd, ref q, IntPtr.Zero);
                band = Pos(hwnd, TopBarRules.Settle(q, monitor, height));
                claim.Placed = true;
                return true;
            }
        }

        // ABM_SETPOS: что Windows поставила
        static PxRect Pos(IntPtr hwnd, PxRect r)
        {
            Call(ABM_SETPOS, hwnd, ref r, IntPtr.Zero);
            return r;
        }

        static bool SetAutoHide(IntPtr hwnd, PxRect monitor, bool on)
        {
            return Call(ABM_SETAUTOHIDEBAREX, hwnd, ref monitor, new IntPtr(on ? 1 : 0)) != IntPtr.Zero;
        }

        // Окно полосы сдвинулось или поднялось: Windows держит полосы в правильном порядке
        public static void Moved(long token)
        {
            lock (gate)
            {
                if (!claim.Maybe || claim.Owner != token) return;
                var r = new PxRect();
                Call(ABM_WINDOWPOSCHANGED, claim.Hwnd, ref r, IntPtr.Zero);
            }
        }

        // Окно token отдаёт своё место (закрылось): место другого окна не трогается
        public static bool Release(long token)
        {
            lock (gate)
            {
                if (token == 0 || claim.Owner != token) return false;
                return DropLocked();
            }
        }

        // Отдать место, чьё бы оно ни было: выход дока, ошибка, конец сеанса
        public static bool Remove() { lock (gate) return DropLocked(); }

        static bool DropLocked()
        {
            if (autoHide && claim.Hwnd != IntPtr.Zero) SetAutoHide(claim.Hwnd, AutoHideAt(), false);
            autoHide = false;
            rebind = false;
            bool had = claim.Drop();
            dirty = true;
            band = new PxRect();
            try { string f = Marker(markerDir); if (f != null && File.Exists(f)) File.Delete(f); } catch { }
            return had;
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
                    if (!IsWindow(old)) Send(ABM_REMOVE, old);
                }
                File.Delete(f);
            }
            catch { }
        }
    }

    // Сеть читается не больше одного раза сразу: пачка сообщений Windows (VPN, Wi-Fi, выход из сна) — одно чтение и ещё
    // одно после него, а не по чтению на каждое сообщение. Всё — в потоке окна полосы; само чтение — в фоновом.
    class NetGate
    {
        bool busy, again;

        // true — начать чтение; false — чтение уже идёт: по его концу будет ещё одно
        public bool Ask() { if (busy) { again = true; return false; } busy = true; return true; }

        // Чтение кончилось. true — прочитать ещё раз (пока читали, сеть снова сменилась)
        public bool Done() { if (again) { again = false; return true; } busy = false; return false; }
    }

    // Подключена ли сеть и через Wi-Fi ли: есть работающее подключение со шлюзом. name — имя сети Wi-Fi (для быстрых
    // настроек: «Wi-Fi: Дом ›»); null — не Wi-Fi или не узнать. Зовётся в фоновом потоке (MTA): список сетей Windows
    // (NetworkListManager, ThreadingModel Both) создаётся и отпускается в нём же.
    static class BarNet
    {
        public static void Read(out bool up, out bool wireless, out string name)
        {
            up = wireless = false;
            name = null;
            Guid wifi = Guid.Empty;
            try
            {
                foreach (var n in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    var t = n.NetworkInterfaceType;
                    if (t == System.Net.NetworkInformation.NetworkInterfaceType.Loopback || t == System.Net.NetworkInformation.NetworkInterfaceType.Tunnel) continue;
                    if (n.GetIPProperties().GatewayAddresses.Count == 0) continue;
                    up = true;
                    if (t != System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211) continue;
                    wireless = true;
                    Guid g;
                    if (wifi == Guid.Empty && Guid.TryParse(n.Id, out g)) wifi = g;   // Id адаптера в Windows — его GUID
                }
            }
            catch { }
            if (wifi != Guid.Empty) name = NetworkName(wifi);
        }

        // Список сетей Windows (netlistmgr.h): методы — в порядке таблицы, до последнего нужного
        [ComImport, Guid("DCB00000-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface INetworkListManager
        {
            [return: MarshalAs(UnmanagedType.IUnknown)] object GetNetworks(int flags);   // не нужен: место в таблице методов
            [return: MarshalAs(UnmanagedType.IUnknown)] object GetNetwork(Guid id);     // то же
            [return: MarshalAs(UnmanagedType.Interface)] IEnumNetworkConnections GetNetworkConnections();
        }

        [ComImport, Guid("DCB00006-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface IEnumNetworkConnections
        {
            void NewEnum();   // не нужен: место в таблице методов
            [PreserveSig] int Next(uint count, [MarshalAs(UnmanagedType.Interface)] out INetworkConnection item, out uint fetched);
        }

        [ComImport, Guid("DCB00005-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface INetworkConnection
        {
            [return: MarshalAs(UnmanagedType.Interface)] INetwork GetNetwork();
            short IsConnectedToInternet();
            short IsConnected();
            int GetConnectivity();
            Guid GetConnectionId();
            Guid GetAdapterId();
        }

        [ComImport, Guid("DCB00002-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface INetwork
        {
            [return: MarshalAs(UnmanagedType.BStr)] string GetName();
        }

        static readonly Guid NetworkListManager = new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B");

        // Имя сети, к которой подключён адаптер, — как его пишет Windows в «Параметрах» (список сетей, NetworkListManager;
        // у Wi-Fi это имя сети). Не wlanapi: там имя Wi-Fi с Windows 11 24H2 отдаётся только с доступом к расположению и
        // спрашивает о нём человека. null — не нашлось.
        static string NetworkName(Guid adapter)
        {
            object nlm = null;
            IEnumNetworkConnections list = null;
            try
            {
                nlm = Activator.CreateInstance(Type.GetTypeFromCLSID(NetworkListManager));
                list = ((INetworkListManager)nlm).GetNetworkConnections();
                for (int i = 0; i < 64 && list != null; i++)
                {
                    INetworkConnection c;
                    uint got;
                    if (list.Next(1, out c, out got) != 0 || got == 0 || c == null) return null;
                    try
                    {
                        if (c.GetAdapterId() != adapter || c.IsConnected() == 0) continue;
                        INetwork n = c.GetNetwork();
                        try
                        {
                            string s = n == null ? null : n.GetName();
                            if (string.IsNullOrEmpty(s) || s.Trim().Length == 0) return null;
                            s = s.Trim();
                            return s.Length <= 32 ? s : s.Substring(0, 31) + "…";   // имя Wi-Fi не длиннее 32: строка панели не переполняется
                        }
                        finally { if (n != null) Marshal.ReleaseComObject(n); }
                    }
                    finally { Marshal.ReleaseComObject(c); }
                }
                return null;
            }
            catch { return null; }
            finally
            {
                if (list != null) try { Marshal.ReleaseComObject(list); } catch { }
                if (nlm != null) try { Marshal.ReleaseComObject(nlm); } catch { }
            }
        }
    }

    // ───────── Стекло верхней полосы ─────────
    // Акрил Windows прямо на окне полосы (WCA_ACCENT_POLICY, ACCENT_ENABLE_ACRYLICBLURBEHIND — как подложка дока в
    // Glass.cs); отдельной подложки нет. WPF рисует прозрачный фон (CompositionTarget.BackgroundColor), рамка DWM растянута
    // на всё окно (DwmExtendFrameIntoClientArea −1), углы не скругляются (DWMWCP_DONOTROUND). Без стекла (Windows 10,
    // «Эффекты прозрачности» выключены, высокая контрастность) акцент снимается, а фон полосы сплошной (BarTheme.Solid).
    static class BarGlass
    {
        [StructLayout(LayoutKind.Sequential)] struct AccentPolicy { public int State, Flags; public uint Gradient; public int Animation; }
        [StructLayout(LayoutKind.Sequential)] struct CompositionData { public int Attribute; public IntPtr Data; public int Size; }
        [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int L, R, T, B; }
        [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref CompositionData data);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS m);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        const int WCA_ACCENT_POLICY = 19, ACCENT_DISABLED = 0, ACCENT_ENABLE_ACRYLICBLURBEHIND = 4, DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_DONOTROUND = 1;

        public static void Prepare(IntPtr hwnd)
        {
            var m = new MARGINS { L = -1, R = -1, T = -1, B = -1 };
            try { DwmExtendFrameIntoClientArea(hwnd, ref m); } catch { }
            int corner = DWMWCP_DONOTROUND;
            try { DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, 4); } catch { }
        }

        // Акрил с тонировкой tint (без флага своей тонировки: с ним Windows 11 рисует его почти непрозрачным) или без стекла
        public static void Accent(IntPtr hwnd, bool on, Color tint)
        {
            var accent = new AccentPolicy
            {
                State = on ? ACCENT_ENABLE_ACRYLICBLURBEHIND : ACCENT_DISABLED, Flags = 0,
                Gradient = on ? (uint)tint.A << 24 | (uint)tint.B << 16 | (uint)tint.G << 8 | tint.R : 0
            };
            int size = Marshal.SizeOf(accent);
            IntPtr data = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(accent, data, false);
                var cd = new CompositionData { Attribute = WCA_ACCENT_POLICY, Data = data, Size = size };
                SetWindowCompositionAttribute(hwnd, ref cd);
            }
            catch { }
            finally { Marshal.FreeHGlobal(data); }
        }
    }

    // ───────── Окно полосы ─────────
    // Создаёт и закрывает его DockWindow (SyncTopBar), только у настоящего дока. WS_POPUP, поверх окон (Topmost — один
    // раз), не берёт фокус (кроме Ctrl+Alt+F2) и не видно в Alt+Tab. Стекло — акрил Windows на самом окне (BarGlass),
    // вырез под остров — регион окна: он режет и рисование, и стекло, и щелчки (щелчки уходят острову). Место сверху —
    // TopAppBar под жетоном этого окна: сначала место (развёрнутые окна встают под полосу), потом выезд. Появляется,
    // выезжая сверху (333 мс: окно двигается каждый кадр), уходит обратно вверх (167 мс, кривая Exit) — при включении и
    // выключении, при полном экране и после него, при автоскрытии. Часть окна выше монитора регионом срезается.
    class TopBarWindow : Window
    {
        const int WM_SETTINGCHANGE = 0x1A, WM_DISPLAYCHANGE = 0x7E, WM_DPICHANGED = 0x2E0, WM_WINDOWPOSCHANGED = 0x47, WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3,
            WM_DWMCOLORIZATIONCOLORCHANGED = 0x320, WM_TIMECHANGE = 0x1E, WM_POWERBROADCAST = 0x218, WM_HOTKEY = 0x312;
        const int ABN_POSCHANGED = 1, ABN_FULLSCREENAPP = 2;
        const int GWL_STYLE = -16, GWL_EXSTYLE = -20, SM_CMONITORS = 80, RGN_DIFF = 4, HotKeyId = 0xB0F2;
        const long WS_POPUP = 0x80000000L, WS_CAPTION = 0x00C00000L, WS_THICKFRAME = 0x00040000L, WS_SYSMENU = 0x00080000L, WS_MINIMIZEBOX = 0x00020000L,
            WS_MAXIMIZEBOX = 0x00010000L, WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_NOACTIVATE = 0x08000000;
        const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_FRAMECHANGED = 0x20, SWP_NOOWNERZORDER = 0x200, SWP_ASYNCWINDOWPOS = 0x4000, MOD_NOREPEAT = 0x4000;
        static readonly IntPtr HWND_TOPMOST = new IntPtr(-1), HWND_NOTOPMOST = new IntPtr(-2);

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr hwnd, IntPtr rgn, bool redraw);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
        [DllImport("gdi32.dll")] static extern int CombineRgn(IntPtr dest, IntPtr a, IntPtr b, int mode);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);

        readonly DockWindow dock;
        readonly Store store;
        readonly DockHub hub;
        readonly TopBarView view;
        readonly TopBarState state = new TopBarState();
        readonly long token = TopAppBar.NewToken();   // чьё место у Windows: только этого окна
        static int liveBars;   // окна полосы, ещё не закрытые: новое могло открыться, пока прежнее уезжает
        readonly BarMoves moves = new BarMoves();
        readonly Stopwatch clock = Stopwatch.StartNew();
        IntPtr me;
        PxRect band, mon;
        int barH;
        double scale = 1, offset;   // offset — где окно относительно своего места, точки экрана: 0 — на месте, HiddenPx — за верхним краем
        bool closed, letGo, rendered, netUp, wireless, focus, glassOn, hotkey, placed;
        bool game, fsApp, away, hidden;   // game — правило игры дока; fsApp — Windows сказала «полный экран», и это правда; away — одно из них
        IntPtr fsHwnd;                    // окно, по которому принят полный экран (fsApp)
        bool fsLoose;                     // полный экран пережил TaskbarCreated: держится, только пока его окно впереди (TopBarRules.FullscreenKept)
        string regionWas, netName;        // netName — имя сети Wi-Fi для быстрых настроек (null — не Wi-Fi или не узнать)
        readonly NetGate netGate = new NetGate();
        // Последнее, что прочитано о сети (в этом запуске дока): новое окно полосы показывает его, пока читает своё
        static bool lastUp = true, lastWireless;
        static string lastName;
        uint dpiSaid;                     // о каком масштабе главного монитора уже записано в журнал (док запущен с другим)

        // Движение окна: откуда, куда, когда началось, сколько длится, по какой кривой и что потом
        double moveFrom, moveTo;
        long moveStart;
        int moveMs, moveId;
        Bezier moveCurve = Bezier.Fluent;
        Action moveDone;
        bool moving;

        // Автоскрытие: двадцать раз в секунду — где курсор (только пока оно включено); место не дали — ещё раз через 3 с;
        // часы — на смене минуты; уход при выключении — запасной таймер, если кадров не будет
        readonly DispatcherTimer edge = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        readonly DispatcherTimer retry = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(TopBarRules.RetryMs) };
        readonly DispatcherTimer minute = new DispatcherTimer(), leaveGuard = new DispatcherTimer();
        long edgeSince = -1, lastOver;

        // Открытое меню или панель (одно за раз) и чья это кнопка
        Window popup;
        Border popupFor;
        string popupKind, pressing;   // чьё меню открыто (family, app, window, system, clock…) и какое сейчас открывается
        QuickView quick;
        readonly List<Window> fading = new List<Window>();   // закрытые, но ещё гаснущие меню и панели

        // Программа впереди: окно, процесс, файл, имя; рабочий стол — «Проводник». У приложения из Магазина процесс и файл —
        // самого приложения внутри рамки, frontApp — его AUMID; frontHost — рамка, а приложения в ней не нашлось.
        IntPtr front;
        uint frontPid;
        string frontPath, frontExe = "", frontName = "", frontTitle, frontApp;
        bool frontDesktop, frontHost;
        readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        // Остров kapsula.txt: его окно (0 — неизвестно) и раскрыт ли он
        long islandHwnd;
        bool islandExpanded;

        // Клавиатура (Ctrl+Alt+F2): полоса на время берёт фокус; before — окно, которому его вернуть; keyAt — пункт с рамкой;
        // handedOff — выбранный пункт меню сам увёл фокус (TopBarRules.HandsOff): по закрытии меню его не возвращать
        bool keyboard, handedOff;
        IntPtr before;
        string keyAt;

        public TopBarWindow(DockWindow dock, Store store, DockHub hub)
        {
            this.dock = dock;
            this.store = store;
            this.hub = hub;
            Title = "dock.txt — верхняя полоса";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;   // не layered: акрил — на самом окне, вырез — регион окна
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;               // один раз: таймером не переподнимается — остров kapsula.txt держится выше сам
            WindowStartupLocation = WindowStartupLocation.Manual;
            FontFamily = Ui.TextFont;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            scale = Win.SystemScale();
            barH = TopBarRules.Height(scale);
            // Тема панели задач Windows: полоса, её меню и панели — светлые или тёмные (BarTheme); высокая контрастность —
            // системные цвета, полоса сплошная
            BarTheme.SetContrast(SystemParameters.HighContrast);
            BarTheme.Set(BarTheme.SystemLight());
            liveBars++;
            BarTheme.Attach(true);
            BarAccent.Refresh();
            view = new TopBarView(TopBarRules.Pixel(scale)) { Scale = scale };   // вырез — по целым точкам экрана
            view.Restyle();
            view.Root.Focusable = true;          // Ctrl+Alt+F2: клавиши приходят полосе
            view.Root.FocusVisualStyle = null;   // рамка фокуса — своя (TopBarView.FocusRing)
            Content = view.Root;
            view.Pressed = Pressed;
            view.Hovered = Hovered;
            view.Wheel = delegate(int d) { dock.BarWheel(d); };   // колесо над состоянием — громкость ±2 %
            view.Middle = delegate { dock.BarMute(); };
            // Щелчок по пустому месту полосы закрывает открытое меню, как в строке меню Win32. Сама Windows его не закроет:
            // полоса фокус не берёт (MA_NOACTIVATE), и меню не узнаёт, что щёлкнули мимо (Deactivated не приходит).
            view.Empty = delegate
            {
                if (closed || letGo) return;
                if (popup != null) ClosePopup();
                if (keyboard) LeaveKeyboard(true);   // ClosePopup обнуляет popup: Closed меню сам из клавиатуры не выведет
            };
            view.CutChanged = ApplyRegion;
            view.Tips(true, HoverMs);
            edge.Tick += delegate { EdgeTick(); };
            retry.Tick += delegate { if (!closed && !letGo) { Place(); TryHotKey(); } };
            minute.Tick += delegate { MinuteTick(); };
            leaveGuard.Tick += delegate { leaveGuard.Stop(); CloseNow(); };
            // Сеть — в фоне: пока читается (10–40 мс, раньше выезда полосы), на ней последнее известное
            netUp = lastUp; wireless = lastWireless; netName = lastName;
            QueueNet();
            System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += NetChanged;
            System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += NetAvailable;
            SetFront(IntPtr.Zero, 0, ExplorerPath, "explorer", true, null, null, false);   // пока Windows не сказала, что впереди, — рабочий стол
            // Окно сразу на своём месте, но за верхним краем (регион пуст): выедет после первого кадра
            PxRect m;
            if (Win.PrimaryMonitor(out m)) { mon = m; band = TopBarRules.Propose(m, barH); }
            Left = band.L / scale;
            Top = band.T / scale;
            Width = Math.Max(1, band.Width / scale);
            Height = Math.Max(1, barH / scale);
            offset = HiddenPx;

            SourceInitialized += delegate { Init(); };
            ContentRendered += delegate
            {
                if (rendered) return;
                rendered = true;
                lastOver = clock.ElapsedMilliseconds;
                if (!away && !letGo && !(store.TopBarAutoHide && hidden)) Arrive();
            };
            PreviewKeyDown += OnKey;
            Deactivated += delegate { if (keyboard && popup == null) Dispatcher.BeginInvoke(new Action(delegate { if (keyboard && popup == null && !IsActive) LeaveKeyboard(false); })); };
            // Закрыть полосу снаружи (WM_CLOSE: taskkill без /F) — это выключить её: вид «нет» сохраняется, док остаётся
            // работать. Сама по себе полоса закрывается только через Dismiss. Закрыли всё-таки (конец сеанса, выход
            // приложения) — док это видит (Gone) и вид не трогает.
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                if (letGo || closed) return;
                e.Cancel = true;
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { dock.BarOff(this); }));
            };
            Closed += delegate { Cleanup(); };
        }

        // Окно закрыто (или закрывается): док больше ничего у него не просит
        internal bool Gone { get { return closed || letGo; } }

        // Ctrl+Alt+F2 правда за этой полосой (RegisterHotKey удалась): так и публикуется в dock.keys
        internal bool HotKeyOn { get { return hotkey && !Gone; } }

        double HiddenPx { get { return -(barH + 2); } }

        // Через сколько мс наведения Windows показывает подсказку (MouseHoverTime в «Параметрах»)
        static int HoverMs { get { return (int)SystemParameters.MouseHoverTime.TotalMilliseconds; } }

        void Init()
        {
            me = new WindowInteropHelper(this).Handle;
            // WS_POPUP без рамки; WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE (не в Alt+Tab, щелчок не забирает фокус); TOPMOST — Topmost
            long style = GetWindowLongPtr(me, GWL_STYLE).ToInt64();
            SetWindowLongPtr(me, GWL_STYLE, new IntPtr((style & ~(WS_CAPTION | WS_THICKFRAME | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX)) | WS_POPUP));
            long ex = GetWindowLongPtr(me, GWL_EXSTYLE).ToInt64();
            SetWindowLongPtr(me, GWL_EXSTYLE, new IntPtr((ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE) & ~WS_EX_APPWINDOW));
            SetWindowPos(me, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
            HwndSource src = HwndSource.FromHwnd(me);
            if (src != null)
            {
                if (src.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;   // сквозь фон WPF — акрил
                src.AddHook(Hook);
            }
            BarGlass.Prepare(me);
            ApplyGlass();
            TryHotKey();
            offset = HiddenPx;
            Place();
            SyncAutoHide();
            ArmMinute();
            DpiCheck();
        }

        void Later(Action a) { Dispatcher.BeginInvoke(a); }

        // Ctrl+Alt+F2 — за этой полосой. Не вышло (сочетание держит другая программа) — ещё раз на смене минуты и при
        // повторе места; вышло или пропало — док публикует это в dock.keys.
        void TryHotKey()
        {
            if (hotkey || closed || letGo || me == IntPtr.Zero) return;
            hotkey = RegisterHotKey(me, HotKeyId, (uint)TopBarRules.HotKeyMods | MOD_NOREPEAT, (uint)TopBarRules.HotKeyVk);
            if (hotkey) dock.BarKeysChanged();
        }

        void FreeHotKey()
        {
            if (!hotkey) return;
            hotkey = false;
            try { UnregisterHotKey(me, HotKeyId); } catch { }
            dock.BarKeysChanged();
        }

        // Док выключает полосу (animated — уезжает вверх) или уходит сам (сразу). Всё, что тикает, останавливается сразу,
        // прежние движения отменяются и новые не начинаются; окно закрывается по концу своего ухода (и запасным таймером,
        // если кадров не будет), а место у Windows отдаёт только своё — по жетону. Ctrl+Alt+F2 отдаётся сразу: вид могли
        // включить снова, пока эта полоса уезжает, и новой полосе сочетание нужно уже сейчас.
        internal void Dismiss(bool animated)
        {
            if (closed) return;
            if (letGo && animated) return;   // уже уходит
            letGo = true;
            edge.Stop();
            retry.Stop();
            minute.Stop();
            FreeHotKey();
            LeaveKeyboard(false);
            ClosePopup(true);
            int id = moves.Leave();
            if (animated && rendered && IsVisible && !Ui.ReducedMotion && me != IntPtr.Zero && offset > HiddenPx + 0.5)
            {
                leaveGuard.Interval = TimeSpan.FromMilliseconds(Fluent.LeaveMs + 300);
                leaveGuard.Start();
                Move(id, HiddenPx, Fluent.LeaveMs, Bezier.Exit, CloseNow);
            }
            else
            {
                StopMoving();
                CloseNow();
            }
        }

        void CloseNow()
        {
            leaveGuard.Stop();
            if (closed) return;
            letGo = true;
            try { Close(); } catch { }
        }

        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            // Уезжающее насовсем окно ничего не делает: место у Windows уже может быть у нового окна полосы
            if (TopBarRules.HookSkips(closed || letGo, msg == WM_MOUSEACTIVATE)) return IntPtr.Zero;
            uint m = (uint)msg;
            if (m == TopAppBar.Callback && m != 0)
            {
                int code = w.ToInt32();
                if (code == ABN_POSCHANGED) { TopAppBar.Dirty(); Later(Place); }
                else if (code == ABN_FULLSCREENAPP) { bool on = l != IntPtr.Zero; Later(delegate { FullscreenApp(on); }); }
                return IntPtr.Zero;
            }
            // Проводник перезапущен: место регистрируется заново. TaskbarCreated бывает и ложным (его рассылают уборка за
            // 0.7.x, другие программы, сам Проводник при смене масштаба): тогда Проводник о полном экране помнит и
            // ABN_FULLSCREENAPP(TRUE) снова не пришлёт. Поэтому полный экран не сбрасывается сразу, а держится, пока его
            // окно впереди (fsLoose); стало впереди другое окно — полоса возвращается: новый Проводник о полном экране мог
            // и не знать и FALSE не прислать. Игру в стороне держит правило игры дока.
            if (m == TaskbarMode.TaskbarCreated && m != 0)
            {
                TopAppBar.Lost(token);
                if (fsApp) fsLoose = true;
                Later(delegate { CheckFullscreen(); Place(); SyncAway(); });
                return IntPtr.Zero;
            }
            switch (msg)
            {
                case WM_SETTINGCHANGE:
                    // Тема («ImmersiveColorSet»), прозрачность, контрастность, акцент — тема читается заново при любой смене
                    // настроек (чтение дешёвое, перекраска — только если правда другая); «intl» — язык и формат времени
                    bool intl = Intl(l);
                    Later(delegate { if (intl) CultureCheck(); ThemeCheck(); DpiCheck(); });
                    break;
                case WM_DWMCOLORIZATIONCOLORCHANGED: Later(ThemeCheck); break;
                // Другое разрешение или главный монитор. WM_DPICHANGED приходит только окнам с масштабом по мониторам — у
                // дока (WPF без манифеста PerMonitorV2) его не бывает; новый масштаб главного монитора док видит только
                // после перезапуска, и об этом пишет журнал (DpiCheck). Скрывающаяся полоса регистрируется заново
                // (TopAppBar.Dirty(true)): главным могли сделать другой монитор того же размера.
                case WM_DPICHANGED:
                case WM_DISPLAYCHANGE: TopAppBar.Dirty(true); Later(delegate { Place(); DpiCheck(); }); break;
                case WM_WINDOWPOSCHANGED: if (!moving) TopAppBar.Moved(token); break;   // на выезде — один раз в конце
                case WM_MOUSEACTIVATE: handled = true; return new IntPtr(MA_NOACTIVATE);
                case WM_TIMECHANGE: Later(delegate { if (!closed) { Render(); ArmMinute(); } }); break;
                case WM_POWERBROADCAST: Later(delegate { if (!closed) dock.BarPower(); }); break;
                case WM_HOTKEY: if (w.ToInt32() == HotKeyId) { handled = true; Later(EnterKeyboard); } break;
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

        // ───────── Место ─────────
        // Занять место сверху у Windows (с автоскрытием — не занимать) и встать туда. Панель задач Windows внизу не
        // трогается: где верхней полосе встать рядом с ней, решает сама Windows (ABM_QUERYPOS). Windows не приняла окно —
        // полоса всё равно на экране (поверх окон), а место просится снова через 3 с и по TaskbarCreated.
        void Place()
        {
            if (closed || me == IntPtr.Zero) return;
            PxRect m;
            if (!Win.PrimaryMonitor(out m)) return;
            mon = m;
            scale = Scale;
            int h = TopBarRules.Height(scale);
            bool tucked = offset <= HiddenPx + 0.5;
            barH = h;
            if (tucked && !moving) offset = HiddenPx;   // спрятанная остаётся спрятанной и при новой высоте
            placed = !letGo && TopAppBar.Sync(token, me, store.Dir, mon, barH, store.TopBarAutoHide);
            PxRect got = TopAppBar.Band;
            band = placed && !store.TopBarAutoHide && got.Width > 0 && got.Height > 0 ? got : TopBarRules.Propose(mon, barH);
            if (placed || letGo) retry.Stop();
            else if (!retry.IsEnabled) retry.Start();
            view.Scale = scale;
            view.Center = TopBarRules.IslandCenter(mon, band, scale);   // остров — по середине монитора, даже если Windows сузила полосу
            view.Root.Width = band.Width / scale;
            SetWindowPos(me, IntPtr.Zero, band.L, band.T + (int)Math.Round(offset), band.Width, band.Height, SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
            view.Layout();   // вырез Layout считает заново из ширины острова и новой ширины полосы
            ApplyRegion();
        }

        // Масштаб главного монитора сменился, пока док работает: док его не подхватит (масштаб у него — каким был при
        // запуске), Windows растянет полосу картинкой до перезапуска дока. Журнал говорит об этом один раз на каждое новое
        // значение (TopBarRules.ScaleNote); вернули как было — молчит.
        void DpiCheck()
        {
            if (closed) return;
            uint now = Win.PrimaryDpiNow();
            string note = TopBarRules.ScaleNote(now, Win.SystemDpi());
            if (note == null) { dpiSaid = 0; return; }
            if (now == dpiSaid) return;
            dpiSaid = now;
            dock.BarLog(note);
        }

        // Настройки поменялись: автоскрытие — место у Windows отдаётся или занимается снова
        internal void ApplySettings()
        {
            if (closed || letGo) return;
            Place();
            SyncAutoHide();
        }

        // Регион окна: видимая часть полосы (уехавшее вверх окно не заходит на монитор над главным) без выреза под остров.
        // Тот же регион второй раз Windows не передаётся.
        void ApplyRegion()
        {
            if (closed || me == IntPtr.Zero) return;
            int w = Math.Max(0, band.Width), h = Math.Max(0, band.Height);
            int top = (int)Math.Max(0, Math.Min(h, -Math.Round(offset)));
            PxRect cut = view.CutoutPx;
            bool hole = cut.Width > 0 && top < h;
            string key = w + "," + h + "," + top + (hole ? "," + cut.L + "," + cut.R : "");
            if (key == regionWas) return;
            IntPtr rgn = top < h ? CreateRectRgn(0, top, w, h) : CreateRectRgn(0, 0, 0, 0);
            if (rgn == IntPtr.Zero) return;
            if (hole)
            {
                IntPtr notch = CreateRectRgn(Math.Max(0, cut.L), 0, Math.Min(w, cut.R), h);
                if (notch != IntPtr.Zero) { CombineRgn(rgn, rgn, notch, RGN_DIFF); DeleteObject(notch); }
            }
            if (SetWindowRgn(me, rgn, true) == 0) { DeleteObject(rgn); return; }   // удалось — регион теперь у Windows
            regionWas = key;
        }

        // ───────── Выезд ─────────
        // show — сверху на место (333 мс, Fluent), иначе вверх за край (167 мс, Exit). Окно двигается каждый кадр.
        // done — по приезде, только если за это время не начали другое движение.
        void Slide(bool show, Action done)
        {
            int id = moves.Start();
            if (id == 0) return;   // полоса уходит насовсем: ни автоскрытие, ни полный экран её больше не двигают
            Move(id, show ? 0 : HiddenPx, show ? Fluent.BarMs : Fluent.LeaveMs, show ? Bezier.Fluent : Bezier.Exit, done);
        }

        // Появиться: сверху на место, потом встать под окно острова (если оно известно)
        void Arrive()
        {
            Slide(true, delegate { Restack(true); });
        }

        void Move(int id, double to, int ms, Bezier curve, Action done)
        {
            moveId = id;
            moveFrom = offset;
            moveTo = to;
            moveMs = ms;
            moveCurve = curve;
            moveDone = done;
            moveStart = clock.ElapsedMilliseconds;
            if (Ui.ReducedMotion || !rendered || me == IntPtr.Zero || Math.Abs(to - offset) < 0.5) { Finish(); return; }
            if (!moving) { moving = true; CompositionTarget.Rendering += MoveFrame; }
        }

        void MoveFrame(object s, EventArgs e)
        {
            if (closed) { StopMoving(); return; }
            double t = moveMs > 0 ? (clock.ElapsedMilliseconds - moveStart) / (double)moveMs : 1;
            if (t >= 1) { Finish(); return; }
            SetOffset(moveFrom + (moveTo - moveFrom) * moveCurve.Ease(t));
        }

        void Finish()
        {
            StopMoving();
            SetOffset(moveTo);
            if (me != IntPtr.Zero) TopAppBar.Moved(token);   // окно встало: Windows узнаёт об этом один раз, а не каждый кадр
            Action done = moveDone;
            moveDone = null;
            if (done != null && moves.Done(moveId)) Later(done);
        }

        void StopMoving()
        {
            if (!moving) return;
            moving = false;
            CompositionTarget.Rendering -= MoveFrame;
        }

        void SetOffset(double px)
        {
            offset = px;
            if (me == IntPtr.Zero || closed) return;
            SetWindowPos(me, IntPtr.Zero, band.L, band.T + (int)Math.Round(offset), 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
            ApplyRegion();
        }

        // ───────── Остров ─────────
        // Остров раскрылся или полоса только что показалась — полоса встаёт прямо под окно острова. Его окно должно быть
        // поверх всех (иначе полоса, встав за ним, перестала бы быть поверх окон); неизвестно — полоса сама не поднимается.
        internal void IslandWindow(bool expanded, long hwnd)
        {
            if (closed) return;
            bool grew = expanded && !islandExpanded;
            islandExpanded = expanded;
            islandHwnd = hwnd;
            if (grew && TopBarRules.Shown(away, store.TopBarAutoHide, hidden)) Restack(false);
        }

        void Restack(bool justShown)
        {
            if (closed || me == IntPtr.Zero || !TopBarRules.UnderIsland(islandExpanded, justShown, islandHwnd)) return;
            IntPtr isl = new IntPtr(islandHwnd);
            if (!Win.Alive(isl) || (Win.ExStyle(isl) & WS_EX_TOPMOST) == 0) return;
            SetWindowPos(me, isl, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        }

        // ───────── Автоскрытие ─────────
        // ABM_SETAUTOHIDEBAREX — в TopAppBar; курсор — только пока автоскрытие включено (без хуков)
        void SyncAutoHide()
        {
            if (closed || letGo) return;
            if (store.TopBarAutoHide) { lastOver = clock.ElapsedMilliseconds; if (!edge.IsEnabled) edge.Start(); }
            else { edge.Stop(); edgeSince = -1; SetHidden(false); }
        }

        bool Busy { get { return popup != null || keyboard; } }

        // Правила 0.8 (TopBarRules.Reveal, Conceal): выезд — курсор 350 мс подряд у самого верхнего края монитора в ширине
        // полосы, кнопки мыши отпущены (GetAsyncKeyState — вопрос о кнопках, не хук), полного экрана нет; уход — 700 мс
        // не над полосой и без открытого меню
        void EdgeTick()
        {
            if (closed || letGo || !rendered || band.Width <= 0) return;
            if (!store.TopBarAutoHide) { edge.Stop(); return; }
            POINT c;
            if (!GetCursorPos(out c)) return;
            long now = clock.ElapsedMilliseconds;
            bool inX = c.X >= band.L && c.X < band.R;
            if (hidden)
            {
                bool atEdge = inX && c.Y >= mon.T - 1 && c.Y <= mon.T + 1;
                if (!atEdge || away) { edgeSince = -1; return; }
                bool buttons = Win.KeyDown(0x01) || Win.KeyDown(0x02) || Win.KeyDown(0x04);   // тянут окно за заголовок — не выезжать
                if (buttons || edgeSince < 0) edgeSince = now;
                if (!TopBarRules.Reveal(now - edgeSince, buttons, away)) return;
                edgeSince = -1;
                lastOver = now;
                SetHidden(false);
                return;
            }
            edgeSince = -1;
            bool over = inX && c.Y >= band.T - 1 && c.Y < band.B + 2;
            if (over || Busy) lastOver = now;
            if (TopBarRules.Conceal(over, Busy, now - lastOver)) SetHidden(true);
        }

        void SetHidden(bool hide)
        {
            if (hidden == hide) return;
            hidden = hide;
            if (hide) ClosePopup();
            if (away || !rendered || letGo) return;
            if (hide) Slide(false, null);
            else Arrive();
        }

        // ───────── Полный экран ─────────
        // Игра или видео на весь экран: правило игры дока (SetAway) или ABN_FULLSCREENAPP, если окно впереди правда
        // закрывает монитор. Полоса уезжает (167 мс) и прячется, меню закрываются, от края не выезжает; потом
        // возвращается (333 мс). Место у Windows не меняется: развёрнутые окна не прыгают.
        internal void SetAway(bool on)
        {
            if (closed) return;
            game = on;
            SyncAway();
        }

        void FullscreenApp(bool on)
        {
            if (closed || letGo) return;
            bool accept = false;
            IntPtr fg = IntPtr.Zero;
            if (on)
            {
                fg = Win.Foreground();
                PxRect r;
                accept = Win.WindowRect(fg, out r) && TopBarRules.FullscreenAccept(true, r, mon, Win.ClassOf(fg));
            }
            fsHwnd = accept ? fg : IntPtr.Zero;
            fsLoose = false;   // Проводник сам сказал, что сейчас: его слово снова в силе
            if (fsApp != accept) { fsApp = accept; SyncAway(); }
            dock.BarGame();   // правило игры дока (core.family или своя проверка) пересматривается тоже
        }

        // Полный экран, по которому полоса ушла, ещё есть (TopBarRules.FullscreenHolds)? Окно закрыли, свернули или оно
        // больше не на весь монитор — полоса возвращается, не дожидаясь ABN_FULLSCREENAPP(FALSE). После TaskbarCreated
        // (fsLoose) — ещё и когда впереди стало другое окно. Пока полного экрана нет — ничего не спрашивается; пока он
        // есть — раз в секунду IsWindow, IsIconic и GetWindowRect (после TaskbarCreated — и кто впереди).
        void CheckFullscreen()
        {
            if (!fsApp || closed || letGo) return;
            PxRect r;
            Win.WindowRect(fsHwnd, out r);   // не узнать — пустой: монитор не закрывает
            bool ahead = true;
            if (fsLoose)
            {
                IntPtr fg = Win.Foreground();
                ahead = TopBarRules.FullscreenAhead(fg.ToInt64(), Win.RootOwner(fg).ToInt64(), fsHwnd.ToInt64(), Win.RootOwner(fsHwnd).ToInt64());
            }
            if (TopBarRules.FullscreenKept(Win.Alive(fsHwnd), Win.Minimized(fsHwnd), r, mon, fsLoose, ahead)) return;
            fsApp = false;
            fsHwnd = IntPtr.Zero;
            fsLoose = false;
            SyncAway();
        }

        // Раз в секунду (DockWindow.Tick) — то, о чём Windows может и не сообщить: полный экран, по которому полоса ушла,
        // и программа впереди (её окно закрыли, пока впереди панель задач; приложение Магазина вошло в рамку позже)
        internal void Recheck()
        {
            if (closed || letGo) return;
            CheckFullscreen();
            RecheckFront();
        }

        void SyncAway()
        {
            if (closed || letGo) return;
            bool now = game || fsApp;
            if (now == away) return;
            away = now;
            if (away)
            {
                LeaveKeyboard(false);
                ClosePopup(true);
                edgeSince = -1;
                Slide(false, delegate { if (away && !closed && !letGo) Hide(); });
                return;
            }
            if (!IsVisible) { Show(); if (me != IntPtr.Zero) Win.ShowQuiet(me); }
            if (rendered && !(store.TopBarAutoHide && hidden)) Arrive();
        }

        // ───────── Стекло, тема, язык ─────────
        void ApplyGlass()
        {
            if (closed || me == IntPtr.Zero) return;
            bool on = GlassBackdrop.Supported && GlassBackdrop.TransparencyOn() && !BarTheme.Contrast;
            BarGlass.Accent(me, on, BarTheme.Of("glass", BarTheme.Light));   // светлый акрил у светлой полосы
            glassOn = on;
            view.SetGlass(on);
        }

        // WM_SETTINGCHANGE со словом «intl»: сменили язык или формат даты и времени в «Параметрах»
        static bool Intl(IntPtr l)
        {
            if (l == IntPtr.Zero) return false;
            try { return string.Equals(Marshal.PtrToStringUni(l), "intl", StringComparison.OrdinalIgnoreCase); } catch { return false; }
        }

        // Часы — в новом языке и формате сразу, без перезапуска дока
        void CultureCheck()
        {
            if (closed) return;
            // Язык потока док сам не задаёт: после ClearCachedData CurrentCulture — уже новые региональные параметры
            CultureInfo.CurrentCulture.ClearCachedData();
            view.SetCulture(CultureInfo.CurrentCulture);
            Render();
        }

        // Тема панели задач Windows или высокая контрастность сменились — полоса перекрашивается на месте; открытые меню
        // и панели закрываются (они собраны в прежних цветах). Акцент и прозрачность могли смениться вместе с ними.
        void ThemeCheck()
        {
            if (closed) return;
            bool contrast = BarTheme.SetContrast(SystemParameters.HighContrast);
            bool light = BarTheme.Set(BarTheme.SystemLight());
            if (contrast || light) { ClosePopup(true); view.Restyle(); }
            ApplyGlass();
            BarAccent.Refresh();
        }

        // ───────── Что показывать ─────────
        // Сеть сменилась (сообщение приходит в чужом потоке): прочитать её — в фоне и не больше одного раза сразу (NetGate)
        void NetChanged(object s, EventArgs e) { Later(QueueNet); }
        void NetAvailable(object s, System.Net.NetworkInformation.NetworkAvailabilityEventArgs e) { Later(QueueNet); }

        void QueueNet()
        {
            if (!closed && netGate.Ask()) ReadNetAsync();
        }

        // Чтение — в фоновом потоке (адаптеры и список сетей Windows могут отвечать долго: полоса не замирает), в поток
        // окна возвращается только прочитанное. Не прочиталось — на полосе остаётся прежнее.
        void ReadNetAsync()
        {
            try
            {
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    bool up = false, wl = false, ok = false;
                    string name = null;
                    try { BarNet.Read(out up, out wl, out name); ok = true; } catch { }
                    try { Dispatcher.BeginInvoke(new Action(delegate { NetRead(ok, up, wl, name); })); } catch { }
                });
            }
            catch { while (netGate.Done()) { } }   // фоновый поток не дали — следующая смена сети попробует снова
        }

        void NetRead(bool ok, bool up, bool wl, string name)
        {
            if (closed) return;
            if (ok)
            {
                netUp = lastUp = up;
                wireless = lastWireless = wl;
                netName = lastName = name;
                Render();
            }
            if (netGate.Done()) ReadNetAsync();   // пока читали, сеть снова сменилась
        }

        // Док присылает раз в секунду и когда что-то изменилось: звук, батарея, остров, «Не беспокоить». island —
        // видимая ширина острова в полосе из kapsula.island; NaN — kapsula.txt не сообщала: выреза нет.
        internal void Feed(bool hasVolume, double level, bool muted, BatteryInfo battery, double island, bool quiet)
        {
            if (closed) return;
            state.HasVolume = hasVolume; state.Volume = level; state.Muted = muted;
            state.Battery = battery ?? BatteryInfo.From(0, 255, 255);
            state.Island = island;   // NaN — kapsula.txt не сообщала: выреза нет (никакой ширины «по умолчанию»)
            focus = quiet;
            if (quick != null) { quick.SetVolume(level, muted); quick.SetFocus(quiet); }
            Render();
        }

        void Render()
        {
            state.NetUp = netUp; state.Wireless = wireless;
            state.Now = DateTime.Now;
            view.Apply(state);
        }

        // Часы меняются ровно на смене минуты (и сразу после WM_TIMECHANGE)
        void ArmMinute()
        {
            minute.Stop();
            if (closed || letGo) return;
            minute.Interval = TimeSpan.FromMilliseconds(TopBarRules.ToNextMinute(DateTime.Now));
            minute.Start();
        }

        void MinuteTick()
        {
            minute.Stop();
            if (closed) return;
            Render();
            ArmMinute();
            TryHotKey();   // Ctrl+Alt+F2 держала другая программа — может быть, уже отпустила
        }

        // ───────── Программа впереди ─────────
        // Впереди стало другое окно (док слушает Windows: Win.WatchForeground, WinEvent EVENT_SYSTEM_FOREGROUND — это не
        // перехватчик ввода). Окна и меню самого дока, остров, панель задач и «Пуск» не считаются (TopBarRules.FrontKind).
        internal void Front(IntPtr fg)
        {
            if (closed) return;
            CheckFullscreen();   // впереди другое окно: полный экран, по которому полоса ушла, может, уже кончился
            uint pid = Win.ProcessOf(fg);
            string cls = Win.ClassOf(fg);
            string kind = TopBarRules.FrontKind(fg == IntPtr.Zero, pid != 0 && pid == Win.Self, islandHwnd != 0 && fg.ToInt64() == islandHwnd, cls);
            if (kind == "skip") return;
            if (kind == "desktop") { SetFront(fg, pid, ExplorerPath, "explorer", true, null, null, false); return; }
            // Приложение из Магазина: окно — рамка общего процесса ApplicationFrameHost.exe; программа — приложение внутри
            // неё (его процесс, файл и AUMID). Не нашлось — рамка остаётся рамкой (host): по ней ни завершить, ни окна.
            uint inner;
            string innerPath, path;
            bool frame = Win.FrameApp(fg, out inner, out innerPath), host = frame && inner == 0;
            if (frame && !host) { pid = inner; path = innerPath; }
            else path = Win.ExeOf(pid);
            string exe = "";
            try { if (path != null) exe = System.IO.Path.GetFileNameWithoutExtension(path); } catch { }
            if (host) exe = TopBarRules.FrameHost;
            string app = host ? null : Packaged.OfProcess(pid);
            if (app == null && frame) app = Packaged.OfWindow(fg);   // свёрнутая рамка сама знает, чья она
            SetFront(fg, pid, path, exe, false, Win.Title(fg), app, frame);
        }

        // Программа на полосе устарела (TopBarRules.FrontRecheck): окно закрыли — то, что впереди сейчас, а если и там
        // никого (панель задач, пусто) — «Проводник»; рамка Магазина без приложения — спросить рамку ещё раз. Раз в
        // секунду (Recheck) и при открытии меню программы.
        void RecheckFront()
        {
            if (closed) return;
            string r = TopBarRules.FrontRecheck(frontDesktop || front == IntPtr.Zero, frontHost, Win.Alive(front));
            if (r == "again") Front(front);   // приложение уже вошло в рамку — его процесс, файл и «Завершить задачу»
            else if (r == "desktop")
            {
                Front(Win.Foreground());
                if (TopBarRules.FrontGone(frontDesktop, front.ToInt64(), Win.Alive(front))) SetFront(IntPtr.Zero, 0, ExplorerPath, "explorer", true, null, null, false);
            }
        }

        static string ExplorerPath { get { return Environment.ExpandEnvironmentVariables(@"%WINDIR%\explorer.exe"); } }

        // frame — окно-рамка приложения из Магазина: подпись — его название из «Пуска» или заголовок окна, не описание файла
        void SetFront(IntPtr fg, uint pid, string path, string exe, bool desktop, string title, string app, bool frame)
        {
            // Ни файла, ни заголовка (процесс не дал себя прочитать) — на полосе остаётся прежняя программа
            if (!desktop && TopBarRules.FrontName(null, exe, title).Length == 0) return;
            bool host = TopBarRules.IsFrameHost(exe);
            bool same = frontName.Length > 0 && desktop == frontDesktop && TopBarRules.SameFront(path, app, title, pid, host && app == null, frontPath, frontApp, frontTitle, frontPid);
            front = fg;
            frontPid = pid;
            frontPath = path;
            frontExe = exe ?? "";
            frontDesktop = desktop;
            frontTitle = title;
            frontApp = app;
            frontHost = host;
            if (same) return;
            string desc = null, name = null;
            if (!desktop && !frame && path != null) { try { desc = FileVersionInfo.GetVersionInfo(path).FileDescription; } catch { } }
            if (!desktop && app != null) name = Packaged.Name(app);   // как в «Пуске», если список приложений уже собран
            frontName = TopBarRules.AppName(name ?? TopBarRules.FrontName(desc, frame ? TopBarRules.FrameHost : exe, title), desktop);
            view.SetApp(frontName, AppIcon(desktop ? null : app, path, frontName));   // подпись — Motion.Swap, значок — сразу
        }

        // Значок программы — 16 точек: у приложения из Магазина — по его AUMID (как в «Пуске»), иначе из файла
        // (Shell.Extract); по одному разу на программу; нет ни того, ни другого — плитка с буквой
        FrameworkElement AppIcon(string app, string path, string name)
        {
            ImageSource img = null;
            string key = !string.IsNullOrEmpty(app) ? "app:" + app : path;
            if (!string.IsNullOrEmpty(key) && !icons.TryGetValue(key, out img))
            {
                int px = (int)Math.Round(TopBarRules.IconPx * scale);
                if (!string.IsNullOrEmpty(app)) { try { img = Packaged.Extract(app, px); } catch { img = null; } }
                if (img == null && !string.IsNullOrEmpty(path)) { try { img = Shell.Extract(path, px); } catch { img = null; } }
                if (icons.Count > 64) icons.Clear();
                icons[key] = img;
            }
            if (img == null) return Glyphs.LetterTile(name, TopBarRules.IconPx / 0.92, DemoLook.Tint(name));
            var i = new Image { Source = img, Width = TopBarRules.IconPx, Height = TopBarRules.IconPx, Stretch = Stretch.Uniform, SnapsToDevicePixels = true };
            RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            return i;
        }

        // Окна программы на панели задач: у приложения из Магазина — по его AUMID (у всех его рамок он свой, а файл рамки
        // общий), у прочих — по файлу; у Проводника — только окна папок (CabinetWClass). Рамка без приложения и без AUMID
        // (host) — ничего: по её файлу нашлись бы окна всех приложений Магазина.
        static List<IntPtr> AppWindows(string path, string app, bool explorer, bool host)
        {
            var list = new List<IntPtr>();
            bool byApp = !string.IsNullOrEmpty(app);
            if (!byApp && (host || string.IsNullOrEmpty(path))) return list;
            foreach (WinInfo w in Win.Taskbar())
            {
                if (byApp ? !string.Equals(w.App, app, StringComparison.OrdinalIgnoreCase) : !string.Equals(w.Path, path, StringComparison.OrdinalIgnoreCase)) continue;
                if (explorer && Win.ClassOf(w.Hwnd) != "CabinetWClass") continue;
                list.Add(w.Hwnd);
            }
            return list;
        }

        // ───────── Меню и панели ─────────
        // Меню открывается по нажатию, как строка меню Win32 (можно зажать, провести и отпустить на пункте); второе
        // нажатие на тот же пункт закрывает
        void Pressed(string what, Border button)
        {
            if (closed || letGo) return;
            // В режиме клавиатуры по пункту с открытым меню щёлкнули мышью (или экранный диктор нажал его): ClosePopup
            // обнуляет popup, и Closed меню сам из клавиатуры не выведет — как и щелчок по пустому месту (view.Empty)
            if (button != null && popup != null && popupFor == button) { ClosePopup(); if (keyboard) LeaveKeyboard(true); return; }
            pressing = what;
            switch (what)
            {
                case "family": FamilyMenu(button); break;
                case "app": AppMenu(button); break;
                case "window": WindowMenu(button); break;
                case "system": Quick(button); break;
                case "clock": Calendar(button); break;
                case "weather": WeatherPanel(button); break;
                case "bin": BinMenu(button); break;
                case "bar": BarMenu(); break;
            }
            pressing = null;
        }

        // Курсор пришёл на другой пункт, пока открыто меню: переход на его меню, не щёлкая (прежнее гаснет под новым)
        void Hovered(string what, Border button)
        {
            if (closed || popup == null || popupFor == null || popupFor == button || button == null) return;
            if (!TopBarRules.HoverSwitch(popupKind, what)) return;
            if (keyboard) { keyAt = what; view.FocusRing(button); }
            Pressed(what, button);
        }

        // Закрыть открытое меню или панель: гаснет за 83 мс (Fluent.Leave, как меню kit.txt по Esc); now — сразу
        // (полный экран, смена темы, выключение полосы)
        void ClosePopup() { ClosePopup(false); }

        // Прежнее меню при переходе: гаснет за 83 мс по той же кривой, что проявляется новое, потом закрывается
        void SwapOut()
        {
            Window w = popup;
            popup = null;
            popupFor = null;
            popupKind = null;
            quick = null;
            if (w == null) return;
            var box = w.Content as FrameworkElement;
            var f = w as BarFlyout;
            if (f != null) box = f.Frame;
            if (box == null || !Ui.Live(box)) { try { w.Close(); } catch { } return; }
            fading.Add(w);
            w.Closed += delegate { fading.Remove(w); };
            w.IsHitTestVisible = false;
            Fluent.SwapOut(box, delegate { try { w.Close(); } catch { } });
        }

        void ClosePopup(bool now)
        {
            Window w = popup;
            popup = null;
            popupFor = null;
            popupKind = null;
            quick = null;
            view.Closed();
            view.Tips(true, HoverMs);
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

        // Новое меню вместо прежнего. true — прежнее было открыто: это переход, новое проявляется без выезда, а прежнее
        // гаснет за те же 83 мс (Fluent.SwapOut) — ни одного кадра без меню. Гаснущие после прошлого закрытия
        // убираются сразу. Пока меню открыто, подсказок у пунктов нет.
        bool Opened(Window w, Border b)
        {
            bool swap = popup != null && popup.IsVisible;
            handedOff = false;
            foreach (Window x in fading.ToArray()) { try { x.Close(); } catch { } }
            fading.Clear();
            if (swap) SwapOut();
            else ClosePopup(true);
            popup = w;
            popupFor = b;
            popupKind = pressing;
            view.Opened(b);
            view.Tips(false, HoverMs);
            w.PreviewKeyDown += MenuKey;
            w.Closed += delegate
            {
                if (popup != w) return;
                popup = null; popupFor = null; popupKind = null; quick = null;
                view.Closed();
                view.Tips(true, HoverMs);
                lastOver = clock.ElapsedMilliseconds;
                // Пункт выбран с клавиатуры — фокус возвращается туда, где был; если пункт сам его увёл (запустил
                // программу, свернул окно) — нет. Решается оборотом позже: меню kit.txt закрывается раньше, чем выполняет
                // пункт (PopMenu: Shut(), потом действие; плитки питания — так же), и без анимаций Windows Closed
                // приходит прямо из Close() — handedOff пункт ставит уже после. Открыли за это время новое меню — решит его Closed.
                if (!keyboard) { handedOff = false; return; }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (popup != null) return;
                    if (keyboard) LeaveKeyboard(!handedOff);
                    handedOff = false;
                }));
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
            TopBarMenus.ShowBelow(menu, x, right, BarBottom, anchor, swap, band.L / scale, band.R / scale);
        }

        // Панель пункта what — по правому краю пункта (TopBarRules.RightAligned: погода, состояние, часы), как в снимках
        void ShowFlyout(BarFlyout f, Border b, string what)
        {
            bool right = TopBarRules.RightAligned(what);
            Point at = b.PointToScreen(new Point(0, 0));
            double x = at.X / scale + (right ? b.ActualWidth : 0);
            double anchor = Anchor(b);
            bool swap = Opened(f, b);
            f.OpenBelow(x, right, BarBottom, anchor, swap, band.L / scale, band.R / scale);
        }

        double BarBottom { get { return (band.B + Math.Round(offset)) / scale; } }

        // Меню core.txt: «Программы…» (kapsula.txt, library.toggle — только пока она на связи), «Приложения dev.txt…»,
        // «Уборка компьютера…», «Параметры Windows», «Диспетчер задач» и плитки питания. Без хаба — через CoreApp.
        void FamilyMenu(Border b)
        {
            var menu = new PopMenu();
            bool core = hub != null && hub.Has("core", "show") || CoreApp.Installed, metla = hub != null && hub.Has("metla", "show"), kapsula = hub != null && hub.Has("kapsula", "library.toggle");
            TopBarMenus.Family(menu, TopBarRules.CoreRows(core, metla, kapsula), Run, delegate { try { menu.Close(); } catch { } });
            Point at = b.PointToScreen(new Point(0, 0));
            ShowMenu(menu, b, at.X / scale, false);
        }

        // Меню программы впереди: «Новое окно», «Показать в папке», раздел нашего приложения из хаба (<app>.menu: пункт
        // уходит ему командой menu.run), «Свернуть все окна», «Закрыть все окна», «Завершить задачу» (со второго нажатия).
        // У Проводника «Завершить задачу» нет, а «Закрыть все окна» закрывает только окна папок. Что за программа — на
        // момент открытия меню.
        void AppMenu(Border b)
        {
            RecheckFront();   // окно программы могли закрыть, а приложение Магазина — войти в свою рамку
            string path = frontPath, aumid = frontApp;
            uint pid = frontPid;
            bool file = false, host = frontHost;
            try { file = !string.IsNullOrEmpty(path) && File.Exists(path); } catch { }
            bool explorerNow = frontDesktop || string.Equals(frontExe, "explorer", StringComparison.OrdinalIgnoreCase);
            BarApp app = TopBarRules.AppCaps(frontName, frontExe, frontDesktop, aumid, file, pid, Win.Self, AppWindows(path, aumid, explorerNow, host).Count > 0);
            var menu = new PopMenu();
            TopBarMenus.Fill(menu, TopBarRules.AppRows(app, TopBarRules.For(dock.BarSections(), app.Exe)), false, frontName, delegate(string act)
            {
                handedOff = TopBarRules.HandsOff(act);
                Safe(delegate { AppAct(act, app, path, aumid, pid, host); });
            });
            Point at = b.PointToScreen(new Point(0, 0));
            ShowMenu(menu, b, at.X / scale, false);
        }

        // Пункт меню программы — для того, что было впереди при открытии меню (app — что можно, AppCaps)
        void AppAct(string act, BarApp app, string path, string aumid, uint pid, bool host)
        {
            string to, key;
            if (TopBarRules.HubAct(act, out to, out key)) { if (hub != null) hub.Send(to, "menu.run", HubLink.Msg("key", key)); return; }
            switch (act)
            {
                case "new":
                    if (!app.CanNew) return;
                    if (!string.IsNullOrEmpty(aumid)) Packaged.Open(aumid);   // упакованное — как из «Пуска»
                    else using (Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })) { }
                    return;
                case "reveal": if (app.CanReveal) Shell.Reveal(path); return;
                case "minall": foreach (IntPtr h in AppWindows(path, aumid, app.Explorer, host)) Win.Minimize(h); return;
                case "close": case "closefolders": foreach (IntPtr h in AppWindows(path, aumid, app.Explorer, host)) Win.Close(h); return;
                case "kill":
                    if (!app.CanKill) return;   // ни Проводник, ни рамка Магазина, ни сам док
                    // Пока спрашивали «Точно?», программа могла выйти, а её номер — достаться другому процессу: того не трогаем
                    if (!TopBarRules.KillSame(path, Win.ExeOf(pid), pid, Win.Self)) return;
                    using (Process p = Process.GetProcessById((int)pid)) p.Kill();
                    return;
            }
        }

        // Меню «Окно» — для окна впереди, запомненного при открытии меню. Пункт: меню закрывается, окно выходит вперёд,
        // потом сочетание Windows (SendInput, без хука): Win+←, Win+→, Win+Z, Win+Shift+→. «Поверх всех окон» — флаг
        // WS_EX_TOPMOST окна (галочка). «Все окна» — переключатель smena.txt, без неё — Win+Tab.
        void WindowMenu(Border b)
        {
            IntPtr t = !frontDesktop && Win.Alive(front) ? front : IntPtr.Zero;
            bool has = t != IntPtr.Zero;
            var menu = new PopMenu();
            List<BarRow> rows = TopBarRules.WindowRows(has, has && Win.Maximized(t), has && (Win.ExStyle(t) & WS_EX_TOPMOST) != 0, Math.Max(1, GetSystemMetrics(SM_CMONITORS)));
            TopBarMenus.Fill(menu, rows, false, null, delegate(string act) { handedOff = TopBarRules.HandsOff(act); Safe(delegate { WindowAct(t, act); }); });
            Point at = b.PointToScreen(new Point(0, 0));
            ShowMenu(menu, b, at.X / scale, false);
        }

        void WindowAct(IntPtr t, string act)
        {
            if (act == "all" && hub != null && hub.Has("smena", "switcher.show")) { hub.Send("smena", "switcher.show", null); return; }
            if (act != "all" && !Win.Alive(t)) return;
            switch (act)
            {
                case "min": Win.Minimize(t); return;
                case "max": Win.Maximize(t); return;
                case "restore": Win.Restore(t); return;
                case "topmost":
                    // Чужое окно: без ожидания (SWP_ASYNCWINDOWPOS) — зависшая программа не останавливает полосу
                    bool on = (Win.ExStyle(t) & WS_EX_TOPMOST) != 0;
                    SetWindowPos(t, on ? HWND_NOTOPMOST : HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS);
                    return;
            }
            int vk;
            bool shift;
            if (!TopBarRules.WindowChord(act, out vk, out shift)) return;
            // Сочетание — только окну-цели: она должна выйти вперёд (Windows могла не дать — тогда ничего), и перед
            // нажатием впереди всё ещё она или её диалог (TopBarRules.ChordTarget). «Все окна» (Win+Tab) — без цели.
            IntPtr target = act == "all" ? IntPtr.Zero : t;
            if (target != IntPtr.Zero && !Win.Focus(target)) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
            {
                IntPtr fg = Win.Foreground();
                if (!TopBarRules.ChordTarget(target.ToInt64(), fg.ToInt64(), Win.RootOwner(fg).ToInt64())) return;
                WinChord.Press(vk, shift);
            }));
        }

        // Правый щелчок по пустому месту полосы: автоскрытие (галочка), параметры дока в core.txt, выключить полосу
        void BarMenu()
        {
            var menu = new PopMenu();
            TopBarMenus.Fill(menu, TopBarRules.BarRows(store.TopBarAutoHide), false, null, delegate(string act) { handedOff = TopBarRules.HandsOff(act); Safe(delegate { BarAct(act); }); });
            POINT p;
            GetCursorPos(out p);
            ShowMenu(menu, null, p.X / scale, false);
        }

        void BarAct(string act)
        {
            switch (act)
            {
                case "autohide": store.TopBarAutoHide = !store.TopBarAutoHide; store.Save(); dock.SettingsChanged(); return;
                case "docksettings": dock.BarOpenSettings(); return;
                case "off": dock.BarOff(this); return;
            }
        }

        void Quick(Border b)
        {
            var s = new QuickState
            {
                NetUp = netUp, Wireless = wireless, NetName = netName, HasVolume = state.HasVolume, Volume = state.Volume, Muted = state.Muted, Battery = state.Battery,
                Focus = focus, FocusReal = dock.BarFocusReal
            };
            var q = new QuickView(s);
            q.Act = QuickAct;
            q.Volume = delegate(double v) { dock.BarVolume(v); };
            var f = new BarFlyout(q.Root);
            ShowFlyout(f, b, "system");
            quick = q;
        }

        // Быстрые настройки: сеть сами не переключаем (это делают только системные службы с правами) — открываем её
        // страницу в «Параметрах». «Не беспокоить» — общее для семьи через core.txt; без него — страница уведомлений.
        // Панель закрывается сама (ClosePopup), и её Closed полосу из клавиатуры уже не выведет: это делает пункт, без
        // возврата фокуса — он ушёл «Параметрам» или панели Windows.
        void QuickAct(string what)
        {
            switch (what)
            {
                case "mute": dock.BarMute(); return;
                case "focus":
                    if (dock.BarFocusToggle()) return;
                    ClosePopup(); LeaveKeyboard(false); Open("ms-settings:notifications"); return;
                case "network": ClosePopup(); LeaveKeyboard(false); Open("ms-settings:network"); return;
                case "quick": ClosePopup(); LeaveKeyboard(false); WinChord.Press('A'); return;   // Win+A — быстрые настройки Windows
                case "battery": ClosePopup(); LeaveKeyboard(false); Open("ms-settings:batterysaver"); return;
                case "settings": ClosePopup(); LeaveKeyboard(false); Open("ms-settings:"); return;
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

        // Щелчок по погоде — панель с ней; ссылка внизу — виджеты Windows (Win+W)
        void WeatherPanel(Border b)
        {
            WeatherInfo w = view.Extras.Weather;
            if (w == null) return;
            var v = new WeatherView(w);
            v.Widgets = delegate { ClosePopup(); LeaveKeyboard(false); WinChord.Press('W'); };
            ShowFlyout(new BarFlyout(v.Root), b, "weather");
        }

        // Корзина — то же меню, что у бака дока (сведение, открыть, очистить через metla.txt…). Каждый её пункт открывает
        // окно (Проводника или metla.txt) — фокус уводит сам (handedOff)
        void BinMenu(Border b)
        {
            if (b == null) return;
            PopMenu menu = dock.BarBinMenu(delegate { handedOff = true; });
            Point at = b.PointToScreen(new Point(0, 0));
            ShowMenu(menu, b, at.X / scale, false);
        }

        void Calendar(Border b)
        {
            var c = new CalendarView(DateTime.Now, view.Extras.Calendar);
            c.Notifications = delegate { ClosePopup(); LeaveKeyboard(false); WinChord.Press('N'); };   // центр уведомлений Windows
            ShowFlyout(new BarFlyout(c.Root), b, "clock");
        }

        static void Open(string uri)
        {
            try { using (Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })) { } } catch { }
        }

        // Программа не ответила или не дала себя тронуть — как у панели задач, ничего не происходит
        static void Safe(Action a)
        {
            try { a(); } catch { }
        }

        void Run(string act) { handedOff = TopBarRules.HandsOff(act); Safe(delegate { Do(act); }); }

        void Do(string act)
        {
            if (act.StartsWith("session:")) { Session.Run(act.Substring(8)); return; }
            switch (act)
            {
                case "library": if (hub != null) hub.Send("kapsula", "library.toggle", null); return;
                case "apps":
                    if (hub != null && hub.Has("core", "show")) hub.Send("core", "show", HubLink.Msg("page", "apps"));
                    else if (CoreApp.Installed) using (Process.Start(CoreApp.Path, "--page apps")) { }
                    return;
                case "metla": if (hub != null) hub.Send("metla", "show", null); return;
                case "settings": Open("ms-settings:"); return;
                case "taskmgr": using (Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true })) { } return;
            }
        }

        // ───────── Клавиатура: Ctrl+Alt+F2 ─────────
        // RegisterHotKey (не хук). Полоса на время берёт фокус, рамка фокуса — на core.txt; ←/→ — по пунктам (по кругу),
        // Enter, пробел и ↓ — открыть меню пункта; в меню ↑↓, Home, End, Enter — его собственные, ←/→ — меню соседнего
        // пункта; Esc — закрыть и вернуть фокус окну, где он был. Сочетание ещё раз — то же, что Esc.
        void EnterKeyboard()
        {
            if (closed || letGo || away) return;
            if (keyboard) { ClosePopup(); LeaveKeyboard(true); return; }
            if (store.TopBarAutoHide && hidden) SetHidden(false);
            IntPtr fg = Win.Foreground();
            before = Win.ProcessOf(fg) == Win.Self ? IntPtr.Zero : fg;
            keyboard = true;
            keyAt = TopBarRules.PillOrder[0];
            Win.Focus(me);
            try { Activate(); } catch { }
            Keyboard.Focus(view.Root);
            view.FocusRing(view.FaceOf(keyAt));
        }

        void LeaveKeyboard(bool restore)
        {
            if (!keyboard) return;
            keyboard = false;
            view.FocusRing(null);
            IntPtr was = before;
            before = IntPtr.Zero;
            lastOver = clock.ElapsedMilliseconds;
            bool own = Win.ProcessOf(Win.Foreground()) == Win.Self;
            bool back = TopBarRules.GiveBack(restore, Win.Alive(was), Win.Minimized(was), own);
            if (back) Win.Focus(was);
            else if (TopBarRules.PassFocus(restore, back, own)) Win.Focus(Win.NextApp());   // вернуть некуда — верхнему окну, не полосе
        }

        static string KeyName(KeyEventArgs e)
        {
            Key k = e.Key == Key.System ? e.SystemKey : e.Key;
            switch (k)
            {
                case Key.Left: return "Left";
                case Key.Right: return "Right";
                case Key.Down: return "Down";
                case Key.Enter: return "Enter";
                case Key.Space: return "Space";
                case Key.Escape: return "Escape";
            }
            return null;
        }

        // Клавиши на самой полосе
        void OnKey(object s, KeyEventArgs e)
        {
            if (!keyboard) return;
            string act = TopBarRules.KeyAct(KeyName(e), false);
            if (act == null) return;
            e.Handled = true;
            if (act == "leave") { LeaveKeyboard(true); return; }
            if (act == "open") { OpenKey(keyAt); return; }
            keyAt = TopBarRules.Step(view.Order, keyAt, act == "prev" ? -1 : 1);
            view.FocusRing(view.FaceOf(keyAt));
        }

        // Клавиши в открытом меню или панели: ←/→ — меню соседнего пункта (и у меню, открытого мышью, как в строке меню
        // Win32), Esc с Ctrl+Alt+F2 — закрыть и вернуть фокус; без него Esc — у самого меню
        void MenuKey(object s, KeyEventArgs e)
        {
            string act = TopBarRules.KeyAct(KeyName(e), true);
            if (act == null || (act == "leave" && !keyboard)) return;
            // Меню полосы по правому щелчку — не пункт строки: ←/→ в нём ничего не делают, как в контекстном меню Windows
            if (act != "leave" && !TopBarRules.IsPill(popupKind)) return;
            e.Handled = true;
            if (act == "leave") { ClosePopup(); LeaveKeyboard(true); return; }
            string next = TopBarRules.Step(view.Order, keyboard && keyAt != null ? keyAt : popupKind, act == "prev" ? -1 : 1);
            if (next != null) OpenKey(next);
        }

        void OpenKey(string what)
        {
            Border face = view.FaceOf(what);
            if (face == null) return;
            keyAt = what;
            if (keyboard) view.FocusRing(face);
            Pressed(what, face);
        }

        // ───────── Для проверок (test.state) ─────────
        internal Dictionary<string, object> TestState()
        {
            return HubLink.Msg("on", true, "view", "topbar", "registered", TopAppBar.Registered && TopAppBar.Owner == token, "owner", TopAppBar.Owner == token, "maybe", TopAppBar.Maybe,
                "placed", placed, "autoHideBar", TopAppBar.AutoHide, "away", away, "game", game, "fullscreenApp", fsApp, "glass", glassOn, "rect", new object[] { band.L, band.T, band.R, band.B },
                "offset", offset, "notch", view.NotchWidth, "island", state.Island, "islandHwnd", islandHwnd, "expanded", islandExpanded,
                "autoHide", store.TopBarAutoHide, "hidden", hidden, "popup", popup != null, "popupKind", popupKind, "app", frontName, "keyboard", keyboard, "hotkey", hotkey,
                "light", BarTheme.Light, "weather", view.Weather.IsVisible ? view.WeatherText : null, "bin", view.Bin.Visibility == Visibility.Visible ? (view.BinFullShown ? "full" : "empty") : null);
        }

        // Всё, что тикает и слушает, останавливается здесь и один раз: таймеры, кадры, сеть, горячая клавиша, меню.
        // Место у Windows отдаётся только своё (жетон): если вид уже включили снова, новое окно держит своё.
        void Cleanup()
        {
            if (closed) return;
            closed = true;
            letGo = true;
            edge.Stop(); retry.Stop(); minute.Stop(); leaveGuard.Stop();
            StopMoving();
            view.Stop();
            view.CutChanged = null;
            keyboard = false;
            Window w = popup;
            popup = null;
            if (w != null) { try { w.Close(); } catch { } }
            foreach (Window x in fading.ToArray()) { try { x.Close(); } catch { } }
            fading.Clear();
            System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged -= NetChanged;
            System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged -= NetAvailable;
            FreeHotKey();
            TopAppBar.Release(token);   // место сверху отдаётся сразу: развёрнутые окна снова до верха
            if (--liveBars == 0) BarTheme.Attach(false);   // «полоса есть» снимается, только если нового окна полосы ещё нет
        }
    }
}
