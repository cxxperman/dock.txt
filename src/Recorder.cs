// dock.txt. Recorder.cs — короткие сцены дока в кадры PNG для GIF в README (ключ --record папка [--scene имя]).
// Данные только выдуманные (как у --demo и --shot): значки, корзина, меню приложений и верхняя полоса — те же, что
// в снимках. Окно дока и меню на экран не выходят: всё стоит в одном невидимом окне далеко за краем экрана, которое
// не берёт фокус и не попадает в Alt+Tab и на панель задач. Движение настоящее: идут те же кадры, пружины и анимации,
// что на экране, а курсор выдуманный — по тем же путям, по которым ходят наведение и щелчки. Кадр снимается
// RenderTargetBitmap 25 раз в секунду по часам: если снимок кадра не успел, следующий номер повторяет его, и запись
// идёт с той же скоростью, что и на экране. Хаб, реестр, диск (кроме папки с кадрами) и Проводник не трогаются.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace DevTxt.DockApp
{
    // Сцена: что в кадре, его размер, сколько длится и что происходит в момент t (мс от начала)
    class RecScene
    {
        public Grid Root;
        public double W, H, Scale = 2;
        public int Ms;
        public Action<long> Step;
        public readonly RecPointer Pointer = new RecPointer();
        readonly List<KeyValuePair<long, Action>> events = new List<KeyValuePair<long, Action>>();
        int fired;

        // Разовое событие: щелчок, появление окна, буква в поиске. События идут по времени, каждое — один раз.
        public void At(long ms, Action a)
        {
            int i = events.Count;
            while (i > 0 && events[i - 1].Key > ms) i--;
            events.Insert(i, new KeyValuePair<long, Action>(ms, a));
        }

        public void Run(long t)
        {
            while (fired < events.Count && events[fired].Key <= t) events[fired++].Value();
            if (Step != null) Step(t);
        }

        // Курсор — поверх всего кадра
        public void AddPointer()
        {
            Panel.SetZIndex(Pointer.Root, 1000);
            Root.Children.Add(Pointer.Root);
        }
    }

    // Нарисованный курсор: обычная стрелка Windows, при нажатии чуть сжимается
    class RecPointer
    {
        public readonly Canvas Root = new Canvas { IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Width = 0, Height = 0 };
        readonly TranslateTransform at = new TranslateTransform();
        readonly ScaleTransform press = new ScaleTransform(1, 1);

        public RecPointer()
        {
            var arrow = new Path
            {
                Data = Geometry.Parse("M0,0 L0,17 L4.1,13.1 L7,19.6 L9.8,18.4 L6.9,12 L12.4,12 Z"), Fill = Brushes.White, Stroke = Brushes.Black, StrokeThickness = 1.1,
                StrokeLineJoin = PenLineJoin.Round, RenderTransform = press,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 1.5, Direction = 270, Opacity = 0.45, Color = Colors.Black }
            };
            Root.Children.Add(arrow);
            Root.RenderTransform = at;
        }

        public void Move(Point p) { at.X = p.X; at.Y = p.Y; }
        public void Press(bool down) { press.ScaleX = press.ScaleY = down ? 0.86 : 1; }
        public bool Visible { set { Root.Visibility = value ? Visibility.Visible : Visibility.Hidden; } }
    }

    // Общий вид выдуманного: обои под снимками и записью и цвет плитки каждой выдуманной программы — один везде
    // (док, меню приложений, верхняя полоса и её «…»)
    static class DemoLook
    {
        // Выдуманные обои: тёмная основа, по ней сине-фиолетовый градиент (как у снимка верхней полосы) и розоватое
        // свечение снизу справа — стекло дока над ними окрашивается, как над настоящими обоями
        public static Grid Wallpaper()
        {
            var g = new Grid { Background = new SolidColorBrush(Tokens.Dark.Surface), IsHitTestVisible = false };
            g.Children.Add(new Border { Background = new LinearGradientBrush(Ui.Alpha(Tokens.Palette.Blue, 0.62), Ui.Alpha(Tokens.Palette.Purple, 0.62), 20) });
            var glow = new RadialGradientBrush(Ui.Alpha(Tokens.Palette.Pink, 0.38), Ui.Alpha(Tokens.Palette.Pink, 0)) { Center = new Point(0.82, 1.05), GradientOrigin = new Point(0.82, 1.05), RadiusX = 0.55, RadiusY = 0.9 };
            g.Children.Add(new Border { Background = glow });
            return g;
        }

        // Цвет плитки: у выдуманных программы дока — по их месту в выдуманном доке, у остальных — по имени
        public static int Tint(string name)
        {
            if (string.IsNullOrEmpty(name)) return 0;
            int i = Array.IndexOf(DockWindow.DemoPins, name);
            if (i >= 0) return i;
            i = Array.IndexOf(DockWindow.DemoRunning, name);
            if (i >= 0) return DockWindow.DemoPins.Length + i;
            int sum = 0;
            foreach (char c in name) sum += c;
            return sum;
        }
    }

    static class Recorder
    {
        public static readonly string[] Scenes = { "hero", "bin", "menu", "topbar", "attention" };
        public const int FrameMs = 40;   // 25 кадров в секунду

        // Имя сцены из --scene: без него — hero; незнакомое — null
        public static string SceneName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "hero";
            return Array.IndexOf(Scenes, name) >= 0 ? name : null;
        }

        // Путь курсора по опорным точкам: t, x, y, t, x, y… Между точками — плавно разгоняется и тормозит.
        public static Point Track(double t, params double[] k)
        {
            if (t <= k[0]) return new Point(k[1], k[2]);
            for (int i = 0; i + 5 < k.Length; i += 3)
            {
                if (t > k[i + 3]) continue;
                double u = Smooth((t - k[i]) / Math.Max(1, k[i + 3] - k[i]));
                return new Point(k[i + 1] + (k[i + 4] - k[i + 1]) * u, k[i + 2] + (k[i + 5] - k[i + 2]) * u);
            }
            return new Point(k[k.Length - 2], k[k.Length - 1]);
        }

        public static double Smooth(double u)
        {
            u = Math.Max(0, Math.Min(1, u));
            return u * u * (3 - 2 * u);
        }

        // Записывает сцену в папку: 0001.png, 0002.png… Код выхода 0 — всё записано; 2 — незнакомая сцена; 1 — не вышло.
        public static int Run(Application app, string folder, string name)
        {
            string scene = SceneName(name);
            if (scene == null) { Console.Error.WriteLine("нет такой сцены: " + name + " (есть " + string.Join(", ", Scenes) + ")"); return 2; }
            Directory.CreateDirectory(folder);
            // Прежние кадры этой папки (только 0001.png и т. п.) убираются, чтобы короткая запись не смешалась с длинной
            foreach (string f in Directory.GetFiles(folder, "*.png"))
                if (Regex.IsMatch(System.IO.Path.GetFileName(f), @"^\d{4}\.png$")) File.Delete(f);

            RecScene s = Build(scene);
            TextElement.SetFontFamily(s.Root, Ui.TextFont);
            TextOptions.SetTextFormattingMode(s.Root, TextFormattingMode.Ideal);
            s.AddPointer();

            // Невидимое окно: далеко за краем любого монитора, без фокуса, без Alt+Tab и панели задач
            var host = new Window
            {
                Title = "dock.txt — запись", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = false,
                WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, Width = s.W, Height = s.H, Background = Ui.Bg, Content = s.Root,
                FontFamily = Ui.TextFont
            };
            host.SourceInitialized += delegate { Win.MakeBar(new WindowInteropHelper(host).Handle); };

            int pw = (int)Math.Round(s.W * s.Scale), ph = (int)Math.Round(s.H * s.Scale), total = s.Ms / FrameMs, written = 0, result = 1;
            var rtb = new RenderTargetBitmap(pw, ph, 96 * s.Scale, 96 * s.Scale, PixelFormats.Pbgra32);
            // Сжатие в PNG — в фоне, в несколько потоков: снимок кадра на главном потоке не ждёт диска
            var queue = new BlockingCollection<KeyValuePair<byte[], int[]>>(24);
            var workers = new List<Thread>();
            Exception failure = null;
            for (int i = 0; i < Math.Max(2, Math.Min(4, Environment.ProcessorCount - 1)); i++)
            {
                var th = new Thread(delegate()
                {
                    foreach (var job in queue.GetConsumingEnumerable())
                    {
                        try
                        {
                            BitmapSource bmp = BitmapSource.Create(pw, ph, 96 * s.Scale, 96 * s.Scale, PixelFormats.Pbgra32, null, job.Key, pw * 4);
                            var enc = new PngBitmapEncoder();
                            enc.Frames.Add(BitmapFrame.Create(bmp));
                            byte[] png;
                            using (var ms = new MemoryStream()) { enc.Save(ms); png = ms.ToArray(); }
                            foreach (int n in job.Value) File.WriteAllBytes(System.IO.Path.Combine(folder, n.ToString("0000") + ".png"), png);
                        }
                        catch (Exception e) { failure = e; }
                    }
                });
                th.IsBackground = true;
                th.Start();
                workers.Add(th);
            }

            var clock = Stopwatch.StartNew();
            long start = -1;
            EventHandler frame = null;
            Action finish = delegate
            {
                CompositionTarget.Rendering -= frame;
                queue.CompleteAdding();
                foreach (Thread th in workers) th.Join();
                result = failure == null ? 0 : 1;
                if (failure != null) Console.Error.WriteLine(failure);
                try { host.Close(); } catch { }
                app.Shutdown();
            };
            frame = delegate
            {
                if (start < 0) start = clock.ElapsedMilliseconds;
                long t = clock.ElapsedMilliseconds - start;
                s.Run(t);
                int due = Math.Min(total, (int)(t / FrameMs) + 1);
                if (due <= written) return;
                s.Root.UpdateLayout();
                rtb.Clear();
                rtb.Render(s.Root);
                var px = new byte[pw * ph * 4];
                rtb.CopyPixels(px, pw * 4, 0);
                var numbers = new int[due - written];
                for (int i = 0; i < numbers.Length; i++) numbers[i] = written + 1 + i;
                written = due;
                queue.Add(new KeyValuePair<byte[], int[]>(px, numbers));
                if (written >= total) finish();
            };
            host.ContentRendered += delegate { CompositionTarget.Rendering += frame; };
            // Что-то пошло не так и кадры не идут — не висим вечно
            var guard = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(s.Ms + 30000) };
            guard.Tick += delegate { guard.Stop(); Console.Error.WriteLine("запись не закончилась вовремя"); result = 1; app.Shutdown(); };
            guard.Start();
            host.Show();
            app.Run();
            return result;
        }

        static RecScene Build(string scene)
        {
            if (scene == "topbar") return TopBarView.Record();
            // Выдуманный док, как у --demo; вид «Док», в герое — с увеличением под курсором
            var store = new Store(null);
            store.View = "dock";
            store.Magnify = scene == "hero";
            var dock = new DockWindow(true, store, false, true);
            return dock.Record(scene);
        }
    }

    // ───────── Сцены дока ─────────
    partial class DockWindow
    {
        bool recording;   // стадия дока стоит в кадре записи (--record): окно дока не показывается, а движение идёт

        const double RecMargin = 22;   // поле кадра вокруг дока (и над подписью) — небольшое: GIF шириной 720

        // Кадр: док внизу, на выдуманных обоях (DemoLook), полоса — стекло, сквозь которое видны обои.
        // shift — на сколько середина дока левее середины кадра (справа нужно место под подпись бака).
        Grid RecordRoot(double w, double h, double shift, out double ox, out double oy)
        {
            Content = null;
            recording = true;
            var root = new Grid { Width = w, Height = h, ClipToBounds = true };
            root.Children.Add(DemoLook.Wallpaper());
            panel.Background = glassFill;
            stage.HorizontalAlignment = HorizontalAlignment.Left; stage.VerticalAlignment = VerticalAlignment.Top;
            ox = (w - winW) / 2 - shift; oy = h - winH;
            stage.Margin = new Thickness(ox, oy, 0, 0);
            root.Children.Add(stage);
            return root;
        }

        // Ширина полосы: в покое или самая большая, когда значки растут под курсором (курсор над каждым местом по очереди)
        double RecSpan(bool magnified)
        {
            Place(true);
            double rest = panelRight - panelLeft;
            if (!magnified || !store.Magnify || Ui.ReducedMotion) return rest;
            double widest = rest, keepU = cursorU, keepA = amount;
            amount = 1;
            for (int i = 0; i < slots.Count; i++) { cursorU = RestCentre(i); Place(true); widest = Math.Max(widest, panelRight - panelLeft); }
            amount = keepA; cursorU = keepU;
            Place(true);
            return widest;
        }

        // Высота кадра, у которого верх — на top (в координатах окна дока): от него до низа окна дока
        double RecHeight(double top) { return winH - top; }

        // Середина места в покое, в координатах окна дока
        double RecX(int index) { return Origin + RestCentre(index); }

        int RecItem(string key) { return slots.FindIndex(delegate(Slot s) { return s.Kind == SlotKind.Item && s.Item != null && s.Item.Key == key; }); }

        // Нажатие и отпускание левой кнопки — как StripDown и StripUp, только курсор выдуманный
        void RecPress(Slot s)
        {
            Release();
            pressed = s;
            Go(s.Press, PressScale, PressDownMs);
            Kick();
        }

        // Курсор над доком: где он — то и под ним (Frame смотрит на fake), в кадре — стрелка там же
        void RecCursor(RecScene sc, double ox, double oy, Point p)
        {
            fake = p;
            StartLoop();
            sc.Pointer.Move(new Point(ox + p.X, oy + p.Y));
        }

        internal RecScene Record(string scene)
        {
            if (scene == "bin") return RecordBin();
            if (scene == "menu") return RecordMenu();
            if (scene == "attention") return RecordAttention();
            return RecordHero();
        }

        // Герой: курсор проходит по доку, значки растут под ним; щелчок по незапущенному — значок прыгает, пока не
        // появится окно, под ним загорается точка; курсор уходит — док опадает
        RecScene RecordHero()
        {
            var sc = new RecScene { Ms = 6000 };
            // Сверху — до подписи над выросшим значком и чуть выше; по бокам — выросший док и поле
            double frameTop = baseline - size * MaxScale - TipGap - TipH - RecMargin;
            sc.W = RecSpan(true) + 2 * RecMargin; sc.H = RecHeight(frameTop);
            double ox, oy;
            sc.Root = RecordRoot(sc.W, sc.H, 0, out ox, out oy);
            int first = slots.FindIndex(delegate(Slot s) { return s.Kind == SlotKind.Item; });
            int last = slots.FindLastIndex(delegate(Slot s) { return s.Kind == SlotKind.Item; });
            int target = RecItem("demo-5");   // «Заметки»: закреплены, не запущены
            Slot slot = slots[target];
            double y = baseline - size / 2, x1 = RecX(first), x2 = RecX(last), xt = RecX(target);
            // Курсор входит слева на высоте значков, в конце уходит вверх, за подпись
            double[] path = { 0, Math.Max(-ox + 4, x1 - size * 2.2), y, 600, x1, y, 2300, x2, y, 3200, xt, y, 4800, xt, y, 5600, xt + size * 1.2, frameTop + 8 };
            sc.Step = delegate(long t) { RecCursor(sc, ox, oy, Recorder.Track(t, path)); };
            sc.At(3350, delegate { sc.Pointer.Press(true); RecPress(slot); });
            // Отпустили: в настоящем доке здесь Shell.Launch — в записи программа «запускается» понарошку
            sc.At(3470, delegate { sc.Pointer.Press(false); Release(); Bounce(slot); });
            // Окно появилось и вышло вперёд: прыжки допрыгивают, под значком — точка
            sc.At(4150, delegate
            {
                var h = new IntPtr(300);
                slot.Item.Windows.Add(h);
                demoTitles[h] = slot.Item.Name;
                fg = h;
                SyncDots();
            });
            return sc;
        }

        // Корзина: файл летит с «рабочего стола» к баку, крышка приподнимается, файл исчезает в нём; щелчок — меню бака
        RecScene RecordBin()
        {
            bin = BinInfo.From(HubLink.Msg("count", 12, "bytes", 1395864371L));   // как --bin full
            Rebuild();
            var sc = new RecScene { Ms = 6000 };
            int b = slots.FindIndex(delegate(Slot s) { return s.Kind == SlotKind.Bin; });
            Slot binSlot = slots[b];
            // Меню бака — то же, что по щелчку, только в кадре, а не в своём окне; место под него — заранее (собирается
            // ещё раз при щелчке: в корзине к тому времени на файл больше)
            PopMenu menu = BuildMenu(binSlot);
            var box = (FrameworkElement)menu.Content;
            menu.Content = null;
            box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            // Сверху — до верха меню над баком и поле; справа поле шире: подпись бака в две строки выходит за полосу
            const double right = 72;
            sc.W = RecSpan(false) + RecMargin + right;
            sc.H = RecHeight(baseline - size - 6 - (box.DesiredSize.Height - 36) - RecMargin);
            double ox, oy;
            sc.Root = RecordRoot(sc.W, sc.H, (right - RecMargin) / 2, out ox, out oy);

            // Файл в руке — как картинка, которую Проводник несёт под курсором: листок с загнутым углом
            var file = RecFile();
            Panel.SetZIndex(file, 900);
            sc.Root.Children.Add(file);
            var fileAt = new TranslateTransform();
            var fileScale = new ScaleTransform(1, 1, 0, 0);
            file.RenderTransform = new TransformGroup { Children = { fileScale, fileAt } };

            double xb = RecX(b), yb = baseline - size / 2;
            double frameTop = -oy;   // верх кадра в координатах окна дока
            Point from = new Point(Math.Max(-ox + 60, xb - 520), frameTop + 80), bend = new Point(xb - 200, frameTop + 50), to = new Point(xb, yb);
            double[] after = { 2900, xb, yb, 3500, xb, yb, 4400, xb - size * 0.2, yb - size * 0.15, 6000, xb - size * 0.2, yb - size * 0.15 };
            bool carrying = true;
            sc.Step = delegate(long t)
            {
                Point p;
                if (t < 2900)
                {
                    // Дуга от верхнего угла к баку: разгон, полёт, торможение над ним
                    double u = Recorder.Smooth((t - 300) / 1800.0);
                    double a = 1 - u;
                    p = new Point(a * a * from.X + 2 * a * u * bend.X + u * u * to.X, a * a * from.Y + 2 * a * u * bend.Y + u * u * to.Y);
                }
                else p = Recorder.Track(t, after);
                RecCursor(sc, ox, oy, p);
                if (carrying)
                {
                    // Над доком с файлами — как FilesOver: над баком крышка приподнята, над остальным — нет
                    Slot at = InZone(p) ? SlotAt(p.X) : null;
                    SetBinDropHot(at != null && !at.Leaving && at.Kind == SlotKind.Bin);
                }
                fileAt.X = ox + p.X - 56; fileAt.Y = oy + p.Y - 34;   // листок — слева от курсора: бак и его крышку не закрывает
            };
            // Отпустили над баком: файл уходит в корзину Windows (в записи — понарошку), крышка закрывается
            sc.At(2900, delegate
            {
                carrying = false;
                SetBinDropHot(false);
                var shrink = new DoubleAnimation(1, 0.2, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
                fileScale.CenterX = 56; fileScale.CenterY = 34;   // сжимается к курсору — в бак
                fileScale.BeginAnimation(ScaleTransform.ScaleXProperty, shrink);
                fileScale.BeginAnimation(ScaleTransform.ScaleYProperty, shrink);
                file.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(220)));
            });
            // metla.txt прислала новое содержимое корзины: на один файл больше
            sc.At(3150, delegate { bin = BinInfo.From(HubLink.Msg("count", 13, "bytes", 1395864371L + 48213)); Rebuild(); });
            sc.At(3700, delegate { sc.Pointer.Press(true); RecPress(binSlot); });
            sc.At(3820, delegate
            {
                sc.Pointer.Press(false);
                Release();
                // Как OpenMenu: меню вырастает над баком, подпись уступает ему место
                menuOpen = true;
                ShowTip();
                PopMenu now = BuildMenu(binSlot);
                box = (FrameworkElement)now.Content;
                now.Content = null;
                box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                box.HorizontalAlignment = HorizontalAlignment.Left; box.VerticalAlignment = VerticalAlignment.Top;
                box.Margin = new Thickness(ox + binSlot.Centre - (box.DesiredSize.Width - 36) / 2, oy + baseline - size * binSlot.Now - 6 - (box.DesiredSize.Height - 36), 0, 0);
                double maxLeft = sc.W - 8 - (box.DesiredSize.Width - 36);
                if (box.Margin.Left > maxLeft) box.Margin = new Thickness(maxLeft, box.Margin.Top, 0, 0);
                Panel.SetZIndex(box, 800);
                sc.Root.Children.Add(box);
                Motion.GrowFrom(box, new Point(0.5, 1));
            });
            return sc;
        }

        static FrameworkElement RecFile()
        {
            var page = new Path
            {
                Data = Geometry.Parse("M0,0 L22,0 L32,10 L32,40 L0,40 Z"), Fill = Ui.Solid(Color.FromRgb(0xF4, 0xF4, 0xF6)), Stroke = Ui.Solid(Color.FromRgb(0xB8, 0xB8, 0xC0)), StrokeThickness = 1,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 8, ShadowDepth = 2, Direction = 270, Opacity = 0.4, Color = Colors.Black }
            };
            var fold = new Path { Data = Geometry.Parse("M22,0 L22,10 L32,10 Z"), Fill = Ui.Solid(Color.FromRgb(0xD6, 0xD6, 0xDE)) };
            var lines = new Path { Data = Geometry.Parse("M6,17 H26 M6,22 H26 M6,27 H26 M6,32 H18"), Stroke = Ui.Solid(Color.FromRgb(0xA0, 0xA4, 0xB0)), StrokeThickness = 1.4 };
            return new Canvas
            {
                Width = 32, Height = 40, Children = { page, fold, lines }, Opacity = 0.9, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
            };
        }

        // Меню приложений: щелчок по кнопке в доке — меню проявляется поверх рабочего стола, в поиске набирается запрос,
        // сетка оставляет найденное
        RecScene RecordMenu()
        {
            // Кадр — меню и док под ним: шесть колонок значков, без пустоты сверху
            var sc = new RecScene { Ms = 4400, W = 1080, H = 600, Scale = 1.5 };
            double ox, oy;
            sc.Root = RecordRoot(sc.W, sc.H, 0, out ox, out oy);
            int launcher = slots.FindIndex(delegate(Slot s) { return s.Kind == SlotKind.Launcher; });
            Slot button = slots[launcher];
            double y = baseline - size / 2, xl = RecX(launcher);
            double[] path = { 0, xl + 260, y - 150, 600, xl, y };
            AppMenuView view = null;
            bool opened = false;
            sc.Step = delegate(long t)
            {
                Point p = Recorder.Track(t, path);
                if (opened) sc.Pointer.Move(new Point(ox + p.X, oy + p.Y));   // меню поверх дока: до дока курсор больше не достаёт
                else RecCursor(sc, ox, oy, p);
            };
            sc.At(700, delegate { sc.Pointer.Press(true); RecPress(button); });
            sc.At(820, delegate
            {
                sc.Pointer.Press(false);
                Release();
                // Как ToggleApps: подпись гаснет, меню — во весь экран поверх всего (здесь — во весь кадр)
                opened = true;
                fake = new Point(-5000, -5000);
                SetHover(-1);
                view = new AppMenuView(sc.W, sc.H, AppCatalog.Demo(), AppCatalog.DemoPinned(), false);
                TextElement.SetFontFamily(view.Root, Ui.TextFont);
                Panel.SetZIndex(view.Root, 500);
                // Как у окна меню: появление начинается, когда содержимое разложено (Loaded)
                AppMenuView v = view;
                v.Root.Opacity = Ui.ReducedMotion ? 1 : 0;   // до первого кадра появления — не мелькнуть целиком
                v.Root.Loaded += delegate { v.Enter(); };
                sc.Root.Children.Add(view.Root);
            });
            string query = "кал";
            for (int i = 0; i < query.Length; i++)
            {
                string part = query.Substring(0, i + 1);
                sc.At(1700 + i * 380, delegate { view.Box.Text = part; });
            }
            return sc;
        }

        // Внимание: окно программы просит внимания — значок подпрыгивает (Attention.Hops), потом под ним черта цвета акцента
        RecScene RecordAttention()
        {
            var sc = new RecScene { Ms = 4000 };
            double frameTop = baseline - size * (1 + BounceHeight) - RecMargin;   // над прыжком значка — поле, выше пусто
            sc.W = RecSpan(false) + 2 * RecMargin; sc.H = RecHeight(frameTop);
            double ox, oy;
            sc.Root = RecordRoot(sc.W, sc.H, 0, out ox, out oy);
            sc.Pointer.Visible = false;   // курсор тут ни при чём: просит сама программа
            int n = RecItem("demo-2");   // Discord, запущен, окно не впереди
            Slot slot = slots[n];
            // Как ShellFlush с сообщением Windows «окно мигает»: прыжок, потом черта под значком
            sc.At(700, delegate
            {
                IntPtr h = slot.Item.Windows[slot.Item.Windows.Count - 1];
                long now = clock.ElapsedMilliseconds;
                if (attention.Flash(h, fg, now)) AskFor(h, now);   // впереди — выдуманное окно Браузера, не настоящее
                SyncDots();
            });
            return sc;
        }
    }

    // ───────── Сцена верхней полосы ─────────
    partial class TopBarView
    {
        // Верхняя полоса с выдуманными данными, как у --topbar --shot: щелчок по кнопке семьи — меню core.txt; курсор
        // ведут вправо вдоль значков — меню переходит на кнопку «…» с остальными программами без щелчка (как в строке
        // меню Mac; переход наведением бывает только между кнопками полосы, не значками программ)
        internal static RecScene Record()
        {
            const double w = 1000, scale = 2;
            BarTheme.Set(false);
            BarTheme.Attach(true);
            BarAccent.Brush.Color = BarAccent.Fallback;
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
            view.SetApps(Demo(6), false);
            view.SetTray(DemoTray(), 3);

            var bar = new Grid { Width = w, Height = TopBarRules.HeightDip, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, ClipToBounds = true };
            bar.Children.Add(view.Root);
            TextElement.SetFontFamily(bar, Ui.TextFont);
            bar.Measure(new Size(w, TopBarRules.HeightDip));
            bar.Arrange(new Rect(0, 0, w, TopBarRules.HeightDip));
            bar.UpdateLayout();
            view.Layout();
            bar.UpdateLayout();
            bar.Children.Add(ShotIsland(w, view.NotchWidth, view.NotchCenter, false));

            // Меню семьи и панель «…» — те же, что по щелчку; место под самое высокое из них — заранее
            var familyMenu = new PopMenu();
            TopBarMenus.Family(familyMenu, TopBarRules.CoreRows(true, true), null, null);
            FrameworkElement family = Take(familyMenu);
            FrameworkElement more = BarFlyout.Box(view.OverflowPanel(view.Hidden));
            family.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            more.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double tallest = 0;
            foreach (FrameworkElement b in new[] { family, more }) tallest = Math.Max(tallest, b.DesiredSize.Height - b.Margin.Top - b.Margin.Bottom);
            double h = TopBarRules.HeightDip + BarFlyout.Gap + tallest + 28;

            // Под полосой и под ней самой — те же выдуманные обои, что под доком (DemoLook), во весь кадр
            var root = new Grid { Width = w, Height = h, ClipToBounds = true };
            root.Children.Add(DemoLook.Wallpaper());
            root.Children.Add(bar);
            var under = new Grid { Margin = new Thickness(0, TopBarRules.HeightDip, 0, 0), ClipToBounds = true };
            root.Children.Add(under);
            var sc = new RecScene { Ms = 5200, W = w, H = h, Scale = scale, Root = root };

            Func<Border, Rect> boundsOf = delegate(Border e) { return new Rect(e.TranslatePoint(new Point(0, 0), bar), new Size(e.ActualWidth, e.ActualHeight)); };
            Rect fam = boundsOf(view.Family), dots = boundsOf(view.AppsMore);
            double cy = TopBarRules.HeightDip / 2;
            // Открыть под кнопкой: как ShowMenu / ShowFlyout — Fluent.Enter, при переходе — без выезда и роста
            Action<FrameworkElement, Rect, bool> open = delegate(FrameworkElement box, Rect anchor, bool swap)
            {
                Thickness m = box.Margin;
                double visW = box.DesiredSize.Width - m.Left - m.Right;
                double x = Math.Max(4, Math.Min(w - visW - 4, anchor.X));
                box.HorizontalAlignment = HorizontalAlignment.Left;
                box.VerticalAlignment = VerticalAlignment.Top;
                box.Margin = new Thickness(x, BarFlyout.Gap, 0, 0);
                under.Children.Clear();   // прежнее меню при переходе уходит сразу (ClosePopup(true))
                under.Children.Add(box);
                Fluent.Enter(box, Fluent.Origin(anchor.X + anchor.Width / 2, x, visW), swap);
            };

            double[] path = { 0, fam.Right + 160, cy + 70, 800, fam.X + fam.Width / 2, cy, 2100, fam.X + fam.Width / 2, cy, 3300, dots.X + dots.Width / 2, cy, 5200, dots.X + dots.Width / 2 + 6, cy + 40 };
            Border hot = null;          // кнопка под курсором
            AppCell hotCell = null;     // значок под курсором
            bool familyOpen = false, swapped = false;
            sc.Step = delegate(long t)
            {
                Point p = Recorder.Track(t, path);
                if (t > 3300) p = Recorder.Track(t, 3300, dots.X + dots.Width / 2, cy, 4000, dots.X + dots.Width / 2 + 10, cy + 60, 5200, dots.X + dots.Width / 2 + 10, cy + 60);
                sc.Pointer.Move(p);
                bool onBar = p.Y >= 0 && p.Y < TopBarRules.HeightDip;
                // Наведение: подсветка кнопки (Button.MouseEnter) и значка (AppCell.Hover)
                Border b = !onBar ? null : fam.Contains(p) ? view.Family : dots.Contains(p) ? view.AppsMore : null;
                if (b != hot)
                {
                    if (hot != null && hot != view.open) Glow(hot, false);
                    hot = b;
                    if (hot != null) Glow(hot, true);
                    // Открыто меню семьи, курсор пришёл на «…» — переход наведением (Hovered → Pressed)
                    if (hot == view.AppsMore && familyOpen && !swapped && TopBarRules.HoverSwitch("family", "apps"))
                    {
                        swapped = true;
                        view.Opened(view.AppsMore);
                        open(more, dots, true);
                    }
                }
                AppCell c = null;
                if (onBar)
                    foreach (UIElement e in view.appsRow.Children)
                    {
                        var cell = e as Border;
                        if (cell == null || !(cell.Tag is AppCell) || cell.Visibility != Visibility.Visible) continue;
                        if (boundsOf(cell).Contains(p)) c = (AppCell)cell.Tag;
                    }
                if (c != hotCell)
                {
                    if (hotCell != null) { hotCell.Hover = false; hotCell.Shade(); }
                    hotCell = c;
                    if (hotCell != null) { hotCell.Hover = true; hotCell.Shade(); }
                }
            };
            sc.At(1000, delegate { sc.Pointer.Press(true); });
            sc.At(1110, delegate
            {
                sc.Pointer.Press(false);
                familyOpen = true;
                view.Opened(view.Family);
                open(family, fam, false);
            });
            return sc;
        }
    }
}
