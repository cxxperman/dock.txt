// dock.txt. Consent.cs — маленькие окна с вопросом: «Включить компактную панель Windows?» один раз при первом запуске
// 0.8 (ConsentRules в Habits.cs) и «Панель задач пропала», когда панели Проводника нет 15 секунд подряд (ShellGoneWatch).
// Окна родные для Windows 11 (Ui.Native: рамка, Mica), элементы — из kit.txt (Btn, Ui.T). Две кнопки: главная (акцент)
// последней, как в Windows; ни одна не нажимается по Enter сама, Esc и крестик — «нет». Что делать по ответу, решает
// DockWindow; не вышло — окно остаётся и пишет почему. --shot файл.png --consent [--light] [--note «текст»] и
// --shot файл.png --shellgone [--note «текст»] рисуют их содержимое (Program.cs).
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DevTxt.DockApp
{
    // Содержимое окна-вопроса: значок и заголовок, текст, две кнопки справа внизу
    static class DialogView
    {
        public const double Width = 440;

        public static Grid Build(string title, string text, string noLabel, string yesLabel, Action no, Action yes)
        {
            TextBlock note;
            return Build(title, text, noLabel, yesLabel, no, yes, out note);
        }

        // note — строка под текстом (сначала скрыта): почему главная кнопка не сработала
        public static Grid Build(string title, string text, string noLabel, string yesLabel, Action no, Action yes, out TextBlock note)
        {
            var root = new Grid { Width = Width };
            root.Children.Add(Ui.Backdrop());
            root.Children.Add(Ui.Signature());
            var stack = new StackPanel { Margin = new Thickness(24, 24, 24, 20) };
            // Длинный заголовок переносится, а не обрезается; справа — место под крестик окна
            var head = new DockPanel { Margin = new Thickness(0, 0, 24, 12), LastChildFill = true };
            var sprite = Ui.Sprite(DockWindow.DockSprite, 24);
            sprite.Margin = new Thickness(0, 2, 12, 0);
            sprite.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(sprite, Dock.Left);
            head.Children.Add(sprite);
            var caption = Ui.T(title, Tokens.Size.Title, Ui.Label, FontWeights.SemiBold);
            caption.TextWrapping = TextWrapping.Wrap;
            caption.TextTrimming = TextTrimming.None;
            caption.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(caption);
            stack.Children.Add(head);
            var body = Ui.T(text, Tokens.Size.Body, Ui.Label2, FontWeights.Normal);
            body.TextWrapping = TextWrapping.Wrap;
            body.TextTrimming = TextTrimming.None;
            body.LineHeight = 20;
            stack.Children.Add(body);
            note = Ui.T("", Tokens.Size.Body, Ui.Label, FontWeights.SemiBold);
            note.TextWrapping = TextWrapping.Wrap;
            note.TextTrimming = TextTrimming.None;
            note.LineHeight = 20;
            note.Margin = new Thickness(0, 12, 0, 0);
            note.Visibility = Visibility.Collapsed;
            stack.Children.Add(note);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) };
            var noBtn = new Btn();
            noBtn.Set(noLabel, null, true, no);
            noBtn.Root.Margin = new Thickness(0, 0, 8, 0);
            var yesBtn = new Btn();
            yesBtn.Set(yesLabel, Ui.Accent, true, yes);
            buttons.Children.Add(noBtn.Root);
            buttons.Children.Add(yesBtn.Root);
            stack.Children.Add(buttons);
            root.Children.Add(stack);
            return root;
        }

        // Снимок содержимого: светлая или тёмная тема, как у окон Windows. note — строка «почему не вышло» (null — нет).
        public static void Shot(string title, string text, string noLabel, string yesLabel, string note, bool light, string file)
        {
            Ui.ApplyTheme(light);
            TextBlock line;
            Grid root = Build(title, text, noLabel, yesLabel, null, null, out line);
            if (!string.IsNullOrEmpty(note)) { line.Text = note; line.Visibility = Visibility.Visible; }
            System.Windows.Documents.TextElement.SetFontFamily(root, Ui.TextFont);
            root.Measure(new Size(Width, double.PositiveInfinity));
            Program.Save(root, Width, Math.Ceiling(root.DesiredSize.Height), 1.5, file);
        }
    }

    // Окно-вопрос. Yes — главная кнопка сработала. ByPerson — окно закрыл человек: кнопкой, крестиком, Esc, Alt+F4 или
    // из панели задач; окно, закрытое выходом дока или Windows, — не ответ. Act — что делает главная кнопка (null —
    // просто закрыть): вернула причину — окно остаётся и показывает её под текстом, кнопки работают дальше.
    class DialogWindow : Window
    {
        public bool Yes, ByPerson;
        public Func<string> Act;
        readonly TextBlock note;

        const int WM_SYSCOMMAND = 0x0112, SC_CLOSE = 0xF060;

        public DialogWindow(string title, string text, string noLabel, string yesLabel)
        {
            Title = title;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = true;
            Topmost = true;
            Ui.Native(this, false);
            ResizeMode = ResizeMode.NoResize;
            var root = DialogView.Build(title, text, noLabel, yesLabel, delegate { Dismiss(); }, delegate { Confirm(); }, out note);
            System.Windows.Documents.TextElement.SetFontFamily(root, Ui.TextFont);
            // Шапку окно рисует само: перетаскивать за пустое место, крестик — как у окон Windows 11
            var close = Ui.CaptionButtons(this, Dismiss);
            close.Children.RemoveAt(0);   // «Свернуть» маленькому вопросу ни к чему
            root.Children.Add(close);
            root.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch { } };
            Content = root;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; Dismiss(); } };
            // Alt+F4 и «Закрыть окно» в панели задач приходят как SC_CLOSE — это тоже человек
            SourceInitialized += delegate
            {
                var src = System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(this).Handle);
                if (src != null) src.AddHook(delegate(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
                {
                    if (msg == WM_SYSCOMMAND && (w.ToInt64() & 0xFFF0) == SC_CLOSE) ByPerson = true;
                    return IntPtr.Zero;
                });
            };
        }

        // «Нет»: вторая кнопка, крестик, Esc
        void Dismiss() { ByPerson = true; Close(); }

        // Главная кнопка: Act не возразил — закрыть с «да»; возразил — показать почему и ждать дальше
        void Confirm()
        {
            string no = null;
            if (Act != null) try { no = Act(); } catch (Exception e) { no = e.Message; }
            if (no != null)
            {
                note.Text = no;
                note.Visibility = Visibility.Visible;
                return;
            }
            Yes = true;
            ByPerson = true;
            Close();
        }
    }

    // «Включить компактную панель Windows?» — один раз, если панель ещё обычная (ConsentRules.Ask)
    static class ConsentView
    {
        public const string Title = "Включить компактную панель Windows?";
        public const string Body = "Панель задач станет тонкой полосой внизу экрана и будет выезжать, когда нужна. Для этого Проводник перезапустится: открытые папки закроются, копирование файлов прервётся. Вернуть обычную можно на странице dock.txt в core.txt.";
        public const string YesLabel = "Включить", NoLabel = "Не сейчас";

        public static DialogWindow Window() { return new DialogWindow(Title, Body, NoLabel, YesLabel); }

        public static void Shot(string file, bool light, string note) { DialogView.Shot(Title, Body, NoLabel, YesLabel, note, light, file); }
    }

    // «Панель задач пропала» — панели Проводника нет 15 секунд подряд (ShellGoneWatch). Сам док Проводник не трогает.
    static class ShellGoneView
    {
        public const string Title = "Панель задач пропала";
        public const string Body = "Панели задач Windows нет уже 15 секунд. Обычно её возвращает перезапуск Проводника: открытые папки закроются, программы останутся.";
        public const string YesLabel = "Перезапустить Проводник", NoLabel = "Закрыть";

        public static DialogWindow Window() { return new DialogWindow(Title, Body, NoLabel, YesLabel); }

        public static void Shot(string file, bool light, string note) { DialogView.Shot(Title, Body, NoLabel, YesLabel, note, light, file); }
    }
}
