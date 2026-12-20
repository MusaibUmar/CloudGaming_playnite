using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace CloudAvailability
{
    // Sidebar screen: one headline number, then a bar per service and per library. Numbers carry the page; words stay out of the way.
    public class StatsView : UserControl
    {
        private static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x33, 0x8C, 0xED));
        private static readonly Brush Aqua = new SolidColorBrush(Color.FromRgb(0x00, 0xA8, 0x88));
        private static readonly Brush Track = new SolidColorBrush(Color.FromArgb(0x26, 0x80, 0x80, 0x80));
        private static readonly Brush Dim = new SolidColorBrush(Color.FromArgb(0xA0, 0x90, 0x90, 0x90));
        private static readonly Brush Line = new SolidColorBrush(Color.FromArgb(0x50, 0x80, 0x80, 0x80));
        private readonly Func<Report> get;
        private readonly Action update;
        private readonly Func<string> error;
        private readonly Func<List<string>> hiddenList;  // libraries left out, kept in the plugin's settings
        private readonly Action save;
        private readonly System.Windows.Threading.DispatcherTimer wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };

        public StatsView(Func<Report> get, Action update, Func<string> error = null, Func<List<string>> hiddenList = null, Action save = null)
        {
            this.get = get; this.update = update; this.error = error; this.save = save;
            var mine = new List<string>();
            this.hiddenList = hiddenList ?? (() => mine);
            wait.Tick += (_, __) => { if (get() != null) { wait.Stop(); Fill(); } };  // the first check finishes in the background
            Unloaded += (_, __) => wait.Stop();
            SetResourceReference(TextElement.ForegroundProperty, "TextBrush");
            Fill();
        }

        private void Fill()
        {
            var r = get();
            var root = new StackPanel { Margin = new Thickness(32, 20, 32, 28), Width = 600, HorizontalAlignment = HorizontalAlignment.Left };
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 18), LastChildFill = true };
            if (update != null)
            {
                var b = new TextBlock { Text = "⟳", FontSize = 20, Opacity = 0.6, Cursor = Cursors.Hand, ToolTip = "Update now", VerticalAlignment = VerticalAlignment.Center };
                b.MouseEnter += (_, __) => b.Opacity = 1;
                b.MouseLeave += (_, __) => b.Opacity = 0.6;
                b.MouseLeftButtonUp += (_, __) => { update(); Fill(); };
                DockPanel.SetDock(b, Dock.Right);
                head.Children.Add(b);
            }
            head.Children.Add(new TextBlock { Text = "Cloud Games Statistics", FontSize = 22, FontWeight = FontWeights.Light, VerticalAlignment = VerticalAlignment.Center });
            root.Children.Add(head);
            Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            if (r == null)
            {
                var err = error?.Invoke();
                root.Children.Add(Muted(err != null ? "Last check failed: " + err : "Checking your library…"));
                wait.Start();
                return;
            }

            var libs = r.Libraries();
            var hidden = hiddenList();
            var pick = new WrapPanel { Margin = new Thickness(0, 0, 0, 26) };
            foreach (var kv in libs)
            {
                var name = kv.Key;
                pick.Children.Add(Chip(name, !hidden.Contains(name), () =>
                {
                    if (!hidden.Remove(name)) hidden.Add(name);
                    save?.Invoke(); Fill();
                }));
            }
            root.Children.Add(pick);
            Func<Row, bool> chosen = x => !hidden.Contains(x.From);
            var lib = r.Owned(chosen);
            var mine = lib.Count(g => g.Cloud.Any(g.Streams));

            // Headline: 51 / 93, with one bar under it.
            var hero = new TextBlock { Margin = new Thickness(0, 0, 0, 2) };
            hero.Inlines.Add(new Run(mine.ToString()) { FontSize = 52, FontWeight = FontWeights.Light });
            hero.Inlines.Add(new Run("  / " + lib.Count) { FontSize = 22, Foreground = Dim });
            root.Children.Add(hero);
            root.Children.Add(Muted("of your games stream with your copy"));
            root.Children.Add(Bar(mine, lib.Count, Accent, 8, new Thickness(0, 10, 0, 34)));

            var services = Report.WithYourCopy(lib);
            if (services.Count > 0) Section(root, "Services", services.Select(kv => Tuple.Create(kv.Key, kv.Value, lib.Count)), Accent);
            Section(root, "Libraries", r.ByLibrary(chosen), Aqua);

            if (r.Errors.Count > 0)
                root.Children.Add(new TextBlock { Text = "Couldn't update: " + string.Join("; ", r.Errors) + ". " + Report.Unchanged, Foreground = Brushes.OrangeRed, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
        }

        // A small heading, then per row: name · n / of, and a thin bar.
        private static void Section(StackPanel root, string title, IEnumerable<Tuple<string, int, int>> rows, Brush colour)
        {
            root.Children.Add(new TextBlock { Text = title.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.SemiBold, Opacity = 0.55, Margin = new Thickness(0, 0, 0, 10) });
            foreach (var t in rows)
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.Children.Add(new TextBlock { Text = t.Item1, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = t.Item1 });
                var n = new TextBlock();
                n.Inlines.Add(new Run(t.Item2.ToString()) { FontSize = 14 });
                n.Inlines.Add(new Run(" / " + t.Item3) { Foreground = Dim });
                Grid.SetColumn(n, 1); g.Children.Add(n);
                root.Children.Add(g);
                root.Children.Add(Bar(t.Item2, t.Item3, colour, 4, new Thickness(0, 5, 0, 14)));
            }
            root.Children.Add(new Border { Height = 20 });
        }

        private static Grid Bar(int n, int of, Brush colour, double height, Thickness margin)
        {
            var bar = new Grid { Height = height, Margin = margin };
            bar.Children.Add(new Border { Background = Track, CornerRadius = new CornerRadius(height / 2) });
            var fill = new Grid();
            fill.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, n), GridUnitType.Star) });
            fill.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, of - n), GridUnitType.Star) });
            if (n > 0) fill.Children.Add(new Border { Background = colour, CornerRadius = new CornerRadius(height / 2) });
            bar.Children.Add(fill);
            return bar;
        }

        // A rounded toggle: filled when the library counts, outlined when left out.
        private static Border Chip(string text, bool on, Action toggle)
        {
            var c = new Border
            {
                CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 4, 12, 5), Margin = new Thickness(0, 0, 8, 8),
                BorderThickness = new Thickness(1), BorderBrush = on ? Accent : Line, Background = on ? Accent : Brushes.Transparent,
                Cursor = Cursors.Hand, ToolTip = on ? "Leave out" : "Count",
            };
            var t = new TextBlock { Text = text, Opacity = on ? 1 : 0.6 };
            if (on) t.Foreground = Brushes.White;
            c.Child = t;
            c.MouseLeftButtonUp += (_, __) => toggle();
            return c;
        }

        private static TextBlock Muted(string text) => new TextBlock { Text = text, Opacity = 0.6, TextWrapping = TextWrapping.Wrap };
    }
}
