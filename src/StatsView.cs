using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace CloudAvailability
{
    // Sidebar screen, laid out like Playnite's Statistics: how many of the games you own each cloud service can stream.
    public class StatsView : UserControl
    {
        private static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x3D, 0x8E, 0xDB));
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
            var root = new StackPanel { Margin = new Thickness(20, 12, 20, 20) };
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            head.Children.Add(new TextBlock { Text = "Cloud Games Statistics", FontSize = 22, VerticalAlignment = VerticalAlignment.Center });
            if (update != null)
            {
                var b = new Button { Content = "Update now", Padding = new Thickness(14, 3, 14, 3), Margin = new Thickness(20, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                b.Click += (_, __) => { update(); Fill(); };
                head.Children.Add(b);
            }
            root.Children.Add(head);
            Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            if (r == null)
            {
                var err = error?.Invoke();
                root.Children.Add(new TextBlock { Text = err != null ? "The last check failed: " + err + ". Press Update now to try again."
                    : "Checking your library… the numbers appear here by themselves in a moment.", TextWrapping = TextWrapping.Wrap });
                wait.Start();
                return;
            }

            var libs = r.Libraries();
            var hidden = hiddenList();
            void Pick(Action change) { change(); save?.Invoke(); Fill(); }
            var pick = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
            pick.Children.Add(new TextBlock { Text = "Libraries:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
            foreach (var kv in libs)
            {
                var name = kv.Key;
                var c = new CheckBox { Content = $"{name} ({kv.Value})", IsChecked = !hidden.Contains(name), Margin = new Thickness(0, 4, 18, 4), VerticalContentAlignment = VerticalAlignment.Center };
                c.SetResourceReference(ForegroundProperty, "TextBrush");
                c.Click += (_, __) => Pick(() => { hidden.Remove(name); if (c.IsChecked != true) hidden.Add(name); });
                pick.Children.Add(c);
            }
            foreach (var (label, every) in new[] { ("All", true), ("None", false) })
            {
                var b = new Button { Content = label, Padding = new Thickness(10, 1, 10, 1), Margin = new Thickness(0, 4, 8, 4) };
                b.Click += (_, __) => Pick(() => { hidden.Clear(); if (!every) hidden.AddRange(libs.Select(kv => kv.Key)); });
                pick.Children.Add(b);
            }
            root.Children.Add(pick);
            Func<Row, bool> chosen = x => !hidden.Contains(x.From);
            var lib = r.Owned(chosen);
            var mine = lib.Count(g => g.Cloud.Any(g.Streams));
            var services = Report.WithYourCopy(lib);
            root.Children.Add(Band(hidden.Count == 0 ? "Your library" : "Your library: " + string.Join(", ", libs.Select(kv => kv.Key).Where(n => !hidden.Contains(n)).DefaultIfEmpty("no libraries picked"))));

            var cols = new WrapPanel();
            var overview = Column("Overview");
            Line(overview, "Games you own", lib.Count, -1);
            Line(overview, "Stream with your copy", mine, lib.Count);
            Line(overview, "Can't stream with your copy", lib.Count - mine, lib.Count);
            cols.Children.Add(Wrap(overview, 260));

            var top = Column("Games you can stream with your copy");
            var rank = 1;
            foreach (var kv in services.Take(3))
            {
                var p = new StackPanel { Margin = new Thickness(0, 4, 0, 8) };
                p.Children.Add(new TextBlock { Text = $"{rank++}. {kv.Key}", FontSize = 16 });
                p.Children.Add(new TextBlock { Text = $"{kv.Value} game{(kv.Value == 1 ? "" : "s")} · {Pct(kv.Value, lib.Count)}", Opacity = 0.75 });
                var bar = new Grid { Height = 6, Margin = new Thickness(0, 3, 0, 0), Background = new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80)) };
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(kv.Value, GridUnitType.Star) });
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, lib.Count - kv.Value), GridUnitType.Star) });
                bar.Children.Add(new Border { Background = Accent, CornerRadius = new CornerRadius(3) });
                p.Children.Add(bar);
                top.Children.Add(p);
            }
            if (services.Count == 0) top.Children.Add(new TextBlock { Text = "None of your copies stream on the services you picked.", TextWrapping = TextWrapping.Wrap, Opacity = 0.75 });
            cols.Children.Add(Wrap(top, 300));

            var byLib = Column("Games from libraries that can stream");
            foreach (var t in r.ByLibrary(chosen)) Line(byLib, t.Item1, t.Item2, t.Item3);
            cols.Children.Add(Wrap(byLib, 300));
            root.Children.Add(cols);

            if (r.Errors.Count > 0)
                root.Children.Add(new TextBlock { Text = "Couldn't update: " + string.Join("; ", r.Errors) + ". " + Report.Unchanged, Foreground = Brushes.OrangeRed, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        }

        private static Border Band(string text) => new Border
        {
            Background = new LinearGradientBrush(Color.FromRgb(0x2A, 0x5F, 0x9E), Color.FromArgb(0x40, 0x2A, 0x5F, 0x9E), 0),
            Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(0, 0, 0, 12),
            Child = new TextBlock { Text = text, FontSize = 15, Foreground = Brushes.White },
        };

        private static StackPanel Column(string title)
        {
            var c = new StackPanel();
            c.Children.Add(new Border { BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x50, 0x80, 0x80, 0x80)), Margin = new Thickness(0, 0, 0, 8),
                                        Child = new TextBlock { Text = title, FontSize = 15, Margin = new Thickness(0, 0, 0, 4) } });
            return c;
        }

        private static Border Wrap(StackPanel col, double width) => new Border { Width = width, Margin = new Thickness(0, 0, 28, 16), Child = col };

        // name   count   pct (pct left out when of < 0)
        private static void Line(StackPanel col, string name, int count, int of)
        {
            var g = new Grid { Margin = new Thickness(6, 2, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            g.Children.Add(new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = name });
            var n = new TextBlock { Text = count.ToString(), TextAlignment = TextAlignment.Right };
            Grid.SetColumn(n, 1); g.Children.Add(n);
            if (of >= 0) { var p = new TextBlock { Text = Pct(count, of), TextAlignment = TextAlignment.Right, Opacity = 0.75 }; Grid.SetColumn(p, 2); g.Children.Add(p); }
            col.Children.Add(g);
        }

        private static string Pct(int n, int of) => of <= 0 ? "0%" : Math.Round(100.0 * n / of) + "%";
    }
}
