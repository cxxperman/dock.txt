// dock.txt. Rework.cs — окошко «dock.txt закрыт на доработку»: один раз при запуске настоящего дока (ReworkRules.Ask)
// предлагает вернуть панель задач Windows как по умолчанию. Окно родное для Windows 11 (Ui.Native: рамка, Mica),
// элементы — из kit.txt (Btn, Ui.T). Что выбрали — Restore; сам возврат делает DockWindow.RestoreWindows.
// --shot файл.png --rework рисует его содержимое в файл (Program.cs).
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DevTxt.DockApp
{
    static class ReworkView
    {
        public const double Width = 440;
        public const string Title = "dock.txt закрыт на доработку";
        public const string Body = "Пока он дорабатывается, можно вернуть панель задач Windows как по умолчанию: обычная панель, док выключится и не будет запускаться с Windows. Проводник перезапустится — открытые папки закроются.";
        public const string RestoreLabel = "Вернуть как было", KeepLabel = "Оставить";

        // Содержимое окна: значок и заголовок, текст, две кнопки справа внизу — главная (акцент) последней, как в Windows
        public static Grid Build(Action restore, Action keep)
        {
            var root = new Grid { Width = Width };
            root.Children.Add(Ui.Backdrop());
            root.Children.Add(Ui.Signature());
            var stack = new StackPanel { Margin = new Thickness(24, 24, 24, 20) };
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            var sprite = Ui.Sprite(DockWindow.DockSprite, 24);
            sprite.Margin = new Thickness(0, 0, 12, 0);
            sprite.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(sprite);
            var title = Ui.T(Title, Tokens.Size.Title, Ui.Label, FontWeights.SemiBold);
            title.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(title);
            stack.Children.Add(head);
            var body = Ui.T(Body, Tokens.Size.Body, Ui.Label2, FontWeights.Normal);
            body.TextWrapping = TextWrapping.Wrap;
            body.TextTrimming = TextTrimming.None;
            body.LineHeight = 20;
            stack.Children.Add(body);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) };
            var no = new Btn();
            no.Set(KeepLabel, null, true, keep);
            no.Root.Margin = new Thickness(0, 0, 8, 0);
            var yes = new Btn();
            yes.Set(RestoreLabel, Ui.Accent, true, restore);
            buttons.Children.Add(no.Root);
            buttons.Children.Add(yes.Root);
            stack.Children.Add(buttons);
            root.Children.Add(stack);
            return root;
        }

        public static void Shot(string file)
        {
            var root = Build(null, null);
            TextElementFont(root);
            root.Measure(new Size(Width, double.PositiveInfinity));
            Program.Save(root, Width, Math.Ceiling(root.DesiredSize.Height), 1.5, file);
        }

        static void TextElementFont(FrameworkElement e) { System.Windows.Documents.TextElement.SetFontFamily(e, Ui.TextFont); }
    }

    // Окно с вопросом. Restore — нажали «Вернуть как было»; иначе («Оставить», крестик, Esc) — оставить как есть.
    class ReworkWindow : Window
    {
        public bool Restore;

        public ReworkWindow()
        {
            Title = ReworkView.Title;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = true;
            Topmost = true;
            Ui.Native(this, false);
            ResizeMode = ResizeMode.NoResize;
            var root = ReworkView.Build(delegate { Restore = true; Close(); }, delegate { Close(); });
            System.Windows.Documents.TextElement.SetFontFamily(root, Ui.TextFont);
            // Шапку окно рисует само: перетаскивать за пустое место, крестик — как у окон Windows 11
            var close = Ui.CaptionButtons(this, Close);
            close.Children.RemoveAt(0);   // «Свернуть» маленькому вопросу ни к чему
            root.Children.Add(close);
            root.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch { } };
            Content = root;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        }
    }
}
