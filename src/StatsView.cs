using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CloudAvailability
{
    // Sidebar screen: a headline number, then the charts the user picked in settings. Drawn with plain WPF shapes (no chart library).
    public class StatsView : UserControl
    {
        // Every chart the page can show, in the default order: its heading, and the RGB-rule colour of that heading (null: plain text).
        // Settings shows the same names and colours; keys are saved in CloudSettings.StatsHiddenCharts and StatsChartOrder.
        public static readonly (string Key, string Name, string Kind)[] Charts =
        {
            ("headline", "Headline number", null),
            ("services", "Streamable games on each service", "own"),
            ("libraries", "Streamable games on each library", "own"),
            ("playable", "Everything you can play on cloud", "both"),
            ("treemap", "Everything you can play on cloud in block chart", "both"),
            ("pie_included", "Games included in each service (pie chart)", "plan"),
            ("flow", "Library to service mapping (flow chart)", "own"),
            ("pie_library", "Streamable games on each library (pie chart)", "own"),
            ("venn", "Games common between services and libraries", "both"),
        };

        // The user's order (dragged in settings), then any chart it doesn't name yet, in the default order.
        public static List<string> Order(CloudSettings s) => (s.StatsChartOrder ?? new List<string>()).Where(k => Charts.Any(c => c.Key == k))
            .Concat(Charts.Select(c => c.Key)).Distinct().ToList();
        public static Brush KindBrush(string kind, CloudSettings s) => kind == null ? null : new SolidColorBrush(Rgb.Parse(Rgb.Hex(kind, s)) ?? Colors.Gray);

        private double W = 600;  // the page width, set from the window on each fill
        private static readonly Color[] Cats = { C(0x338ced), C(0xe76624), C(0x00a888), C(0xd28e05), C(0xe24d8b), C(0x0aac23), C(0x9887ef), C(0xeb6263) };
        // Hues outside the RGB rule, for things that aren't services (Venn circles, library slices), so red, green and blue keep their meaning.
        private static readonly Color[] Others = { C(0xf76b15), C(0x8e4ec6), C(0xffc53d), C(0xd6409f), C(0xa18072), C(0x6e7781), C(0x5b5bd6), C(0x9c9c9c) };
        private static readonly SolidColorBrush Accent = new SolidColorBrush(Cats[0]);
        private static readonly SolidColorBrush Aqua = new SolidColorBrush(Cats[2]);
        private static readonly SolidColorBrush Grey = new SolidColorBrush(C(0x6b6b6b));
        private static readonly SolidColorBrush Owned = new SolidColorBrush(C(0xffc53d));  // a green service's games you own (yellow), beside its plan games in green
        private static readonly SolidColorBrush Neutral = new SolidColorBrush(C(0x6e7781));  // libraries and totals: no RGB meaning
        private static readonly Brush Track = new SolidColorBrush(Color.FromArgb(0x26, 0x80, 0x80, 0x80));
        private static readonly Brush Dim = new SolidColorBrush(C(0x8a8a8a));  // muted text, still 3:1 or more on dark and light themes
        private static readonly Brush Line = new SolidColorBrush(Color.FromArgb(0x50, 0x80, 0x80, 0x80));
        private static readonly Brush Band = new SolidColorBrush(Color.FromArgb(0x40, 0x9c, 0x9c, 0x9c));
        private static readonly Brush Faint = new SolidColorBrush(Color.FromArgb(0x10, 0x9c, 0x9c, 0x9c));
        private readonly Func<Report> get;
        private readonly Action update;
        private readonly Func<string> error;
        private readonly CloudSettings s;  // the plugin's live settings: libraries and plans left out, charts, Venn picks
        private readonly Action save;
        private readonly System.Windows.Threading.DispatcherTimer wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };

        public StatsView(Func<Report> get, Action update, Func<string> error = null, CloudSettings settings = null, Action save = null)
        {
            this.get = get; this.update = update; this.error = error; this.save = save ?? (() => { });
            s = settings ?? new CloudSettings();
            if (s.StatsHiddenLibraries == null) s.StatsHiddenLibraries = new List<string>();  // old saves
            if (s.StatsHiddenPlans == null) s.StatsHiddenPlans = new List<string>();
            if (s.StatsHiddenCharts == null) s.StatsHiddenCharts = new List<string>();
            if (s.StatsVenn == null) s.StatsVenn = new List<string>();
            wait.Tick += (_, __) => { if (get() != null) { wait.Stop(); Fill(); } };  // the first check finishes in the background
            Unloaded += (_, __) => wait.Stop();
            // Use the whole width: redraw when the page gets noticeably wider or narrower.
            SizeChanged += (_, e) => { if (Math.Abs(PageWidth(e.NewSize.Width) - W) > 24) Fill(); };
            SetResourceReference(TextElement.ForegroundProperty, "TextBrush");
            Fill();
            Loaded += (_, __) => { if (Light() != light) Fill(); };  // the theme is only known once the page is in the window
        }

        // Light themes: coloured text (yellow, orange, light green...) darkened until it reads on white (3:1). Fills keep their colour.
        private bool light;
        private bool Light() => TryFindResource("TextBrush") is SolidColorBrush tb && 0.299 * tb.Color.R + 0.587 * tb.Color.G + 0.114 * tb.Color.B < 128;
        private SolidColorBrush Ink(SolidColorBrush b)
        {
            if (!light || b == null) return b;
            var c = b.Color;
            double L(Color x) { double F(byte v) { var s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); } return 0.2126 * F(x.R) + 0.7152 * F(x.G) + 0.0722 * F(x.B); }
            for (var i = 0; i < 12 && 1.05 / (L(c) + 0.05) < 3; i++) c = Color.FromRgb((byte)(c.R * 0.88), (byte)(c.G * 0.88), (byte)(c.B * 0.88));
            return new SolidColorBrush(c);
        }

        private void Fill()
        {
            var r = get();
            light = Light();
            W = PageWidth(ActualWidth);
            var root = new StackPanel { Margin = new Thickness(32, 20, 32, 28), Width = W, HorizontalAlignment = HorizontalAlignment.Left };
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
            // Redrawn after every tap: keep the scroll position, or each tap would jump back to the top.
            var was = (Content as ScrollViewer)?.VerticalOffset ?? 0;
            var sv = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
            Content = sv;
            if (was > 0) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() => sv.ScrollToVerticalOffset(was)));
            if (r == null)
            {
                var err = error?.Invoke();
                root.Children.Add(Muted(err != null ? "Last check failed: " + err : "Checking your library…"));
                wait.Start();
                return;
            }

            // Two rows of chips: which libraries and which plans count.
            void Toggles(string title, IEnumerable<string> names, List<string> hidden, double below, Func<string, SolidColorBrush> colourOf)
            {
                var list = names.ToList();
                if (list.Count == 0) return;
                Heading(root, title);
                var pick = new WrapPanel { Margin = new Thickness(0, 0, 0, below) };
                foreach (var name in list)
                    pick.Children.Add(Chip(name, !hidden.Contains(name), colourOf(name), () => { if (!hidden.Remove(name)) hidden.Add(name); save(); Fill(); }));
                root.Children.Add(pick);
            }
            var hidden = s.StatsHiddenLibraries;
            var planNames = r.Included.SelectMany(t => t.Item2).GroupBy(n => n).OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
            // Each library keeps one colour (by library size, so filtering doesn't repaint them), from hues outside the RGB rule.
            var libNames = r.Libraries().Select(kv => kv.Key).ToList();
            libColour = libNames.Select((l, i) => (l, i)).ToDictionary(t => t.l, t => t.i < Others.Length ? new SolidColorBrush(Others[t.i]) : Grey);
            Toggles("Libraries", libNames, hidden, 12, Lib);
            Toggles("Plans", planNames, s.StatsHiddenPlans, 4, Svc);
            if (planNames.Count > 0)
            {
                var key = new WrapPanel();
                foreach (var (kind, text) in CloudSettingsView.Kinds)
                {
                    var b = new SolidColorBrush(Rgb.Parse(Rgb.Hex(kind, s)) ?? Colors.Gray);
                    key.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = b, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
                    key.Children.Add(new TextBlock { Text = text, Foreground = Ink(b), FontSize = 11, Margin = new Thickness(0, 0, 16, 0) });
                }
                root.Children.Add(key);
            }
            root.Children.Add(new Border { Height = 26 });
            Func<Row, bool> chosen = x => !hidden.Contains(x.From);
            var lib = r.Owned(chosen);
            var mine = lib.Count(g => g.Cloud.Any(g.Streams));
            var off = new HashSet<string>(s.StatsHiddenCharts);
            var draw = new Dictionary<string, Action>();

            draw["headline"] = () =>
            {
                var hero = new TextBlock { Margin = new Thickness(0, 0, 0, 2) };
                hero.Inlines.Add(new Run(mine.ToString()) { FontSize = 52, FontWeight = FontWeights.Light });
                hero.Inlines.Add(new Run("  / " + lib.Count) { FontSize = 22, Foreground = Dim });
                root.Children.Add(hero);
                root.Children.Add(Muted("of your games stream with your copy"));
                root.Children.Add(Bar(new[] { (mine, (Brush)Neutral) }, lib.Count, 8, new Thickness(0, 10, 0, 34)));
            };

            var services = Report.WithYourCopy(lib);
            draw["services"] = () => { if (services.Count > 0) Rows(root, "services", services.Select(kv => Tuple.Create(kv.Key, kv.Value, lib.Count)), Svc, true); };
            var byLib = r.ByLibrary(chosen);
            draw["libraries"] = () => Rows(root, "libraries", byLib, Lib, true);

            var all = r.Everything(chosen, plan => !s.StatsHiddenPlans.Contains(plan));
            // Per service: (your games, games your plans include that you don't own), biggest first.
            var per = all.SelectMany(p => p.Own.Concat(p.Plan)).Distinct()
                .Select(s => (s, mine: all.Count(p => p.Mine && p.On(s)), inc: all.Count(p => !p.Mine && p.On(s))))
                .OrderByDescending(t => t.mine + t.inc).ThenBy(t => t.s).ToList();

            draw["playable"] = () => { if (per.Count > 0) Playable(root, per); };
            draw["treemap"] = () => { if (per.Count > 0) Treemap(root, per); };
            draw["pie_included"] = () => { if (all.Any(p => p.Plan.Count > 0)) Pie(root, "pie_included", per.Select(t => (t.s, all.Count(p => p.Plan.Contains(t.s)))), total: false, nameColour: Svc, ownHues: true); };
            draw["flow"] = () => Flow(root, r.Rows.Where(chosen).ToList());
            draw["pie_library"] = () => { if (byLib.Any(t => t.Item2 > 0)) Pie(root, "pie_library", byLib.Select(t => (t.Item1, t.Item2)), nameColour: Lib); };
            draw["venn"] = () => Venn(root, all, r.Libraries().Select(kv => kv.Key).Where(l => !hidden.Contains(l)).ToList(), per.Select(t => t.s).ToList());
            foreach (var key in Order(s).Where(k => !off.Contains(k))) draw[key]();

            if (r.Errors.Count > 0)
                root.Children.Add(new TextBlock { Text = "Couldn't update: " + string.Join("; ", r.Errors) + ". " + Report.Unchanged, Foreground = Brushes.OrangeRed, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
        }

        // The RGB rule: a service name's colour says what it needs (red: own the game, green: either, blue: plan games only).
        private SolidColorBrush Svc(string name) => Rgb.ByName(name, s) ?? Neutral;
        // Only a green service has two kinds of game to tell apart (your copies and its plan's); red and blue get one solid colour.
        private bool Split(string name) => Rgb.Codes.TryGetValue(name, out var code) && Rgb.Kind(code, s) == "both";
        private Dictionary<string, SolidColorBrush> libColour = new Dictionary<string, SolidColorBrush>();
        private SolidColorBrush Lib(string name) => libColour.TryGetValue(name, out var b) ? b : Neutral;

        // ---------- Charts ----------

        // name · n / of, and a thin bar, per row.
        private void Rows(StackPanel root, string key, IEnumerable<Tuple<string, int, int>> rows, Func<string, SolidColorBrush> colourOf, bool colourName)
        {
            ChartHead(root, key);
            foreach (var t in rows)
            {
                root.Children.Add(NameCount(t.Item1, t.Item2.ToString(), " / " + t.Item3, colourName ? Ink(colourOf(t.Item1)) : null));
                root.Children.Add(Bar(new[] { (t.Item2, (Brush)colourOf(t.Item1)) }, t.Item3, 4, new Thickness(0, 5, 0, 14)));
            }
            Gap(root);
        }

        // Per service: your games (green) and plan games you don't own (blue), on one scale.
        private void Playable(StackPanel root, List<(string s, int mine, int inc)> per)
        {
            ChartHead(root, "playable");
            if (per.Any(t => Split(t.s))) Legend(root, new[] { ("Your owned games (green services)", (Brush)Owned) });
            var max = per.Max(t => t.mine + t.inc);
            foreach (var t in per)
            {
                var c = Svc(t.s);
                root.Children.Add(NameCount(t.s, (t.mine + t.inc).ToString("N0"), "", Ink(c)));
                var parts = Split(t.s) ? new[] { (t.mine, (Brush)Owned), (t.inc, c) } : new[] { (t.mine + t.inc, (Brush)c) };
                root.Children.Add(Bar(parts, max, 6, new Thickness(0, 5, 0, 14), track: false));
            }
            Gap(root);
        }

        // One block per service sized by what you can play there; its lighter part is your own games.
        private void Treemap(StackPanel root, List<(string s, int mine, int inc)> per)
        {
            ChartHead(root, "treemap");
            const double h = 340;
            var canvas = new Canvas { Width = W, Height = h, Margin = new Thickness(0, 0, 0, 8), ClipToBounds = true };
            var items = per.Where(t => t.mine + t.inc > 0).ToList();
            var rects = Squarify(items.Select(t => (double)(t.mine + t.inc)).ToList(), new Rect(0, 0, W, h));
            for (var i = 0; i < items.Count; i++)
            {
                var t = items[i]; var rc = rects[i]; var col = Svc(t.s).Color;
                if (rc.IsEmpty) continue;
                var share = Split(t.s) ? (double)t.mine / (t.mine + t.inc) : 0;
                var wide = rc.Width >= rc.Height;
                var a = wide ? new Rect(rc.X, rc.Y, rc.Width * share, rc.Height) : new Rect(rc.X, rc.Y, rc.Width, rc.Height * share);
                var b = wide ? new Rect(rc.X + a.Width, rc.Y, rc.Width - a.Width, rc.Height) : new Rect(rc.X, rc.Y + a.Height, rc.Width, rc.Height - a.Height);
                Block(canvas, a, Owned, $"{t.s}: {t.mine:N0} of your games");
                Block(canvas, b, new SolidColorBrush(col), Split(t.s) ? $"{t.s}: {t.inc:N0} in your plan" : $"{t.s}: {t.mine + t.inc:N0} games");
                Place(canvas, new Rectangle { Width = rc.Width, Height = rc.Height, Stroke = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)), StrokeThickness = 2, IsHitTestVisible = false }, rc.X, rc.Y);  // blocks of one colour sit side by side
                if (rc.Width > 70 && rc.Height > 34)
                {
                    var label = new TextBlock { Foreground = Brushes.White, IsHitTestVisible = false, TextTrimming = TextTrimming.CharacterEllipsis, Width = rc.Width - 12 };
                    label.Inlines.Add(new Run(t.s) { FontWeight = FontWeights.SemiBold });
                    label.Inlines.Add(new LineBreak());
                    label.Inlines.Add(new Run((t.mine + t.inc).ToString("N0")) { Foreground = new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xFF, 0xFF)) });
                    Place(canvas, label, rc.X + 7, rc.Y + 5);
                }
            }
            root.Children.Add(canvas);
            if (items.Any(t => Split(t.s))) Legend(root, new[] { ("Your owned games (green services)", (Brush)Owned) });
            Gap(root);
        }

        private static void Block(Canvas c, Rect r, Brush fill, string tip)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            Place(c, new Rectangle { Width = r.Width, Height = r.Height, Fill = fill, ToolTip = tip }, r.X, r.Y);
        }

        // Donut with a legend; at most 8 slices (the rest fold into "Other"), never a slice of 0.
        // Services: slices in the service's RGB colour, a shade lighter for each further service of that colour. Libraries: the other hues.
        // ownHues: the one exception to the RGB rule (user, 21 Dec): slices get distinct hues so same-colour services can be told apart; names stay RGB.
        private void Pie(StackPanel root, string key, IEnumerable<(string name, int n)> values, bool total = true, Func<string, SolidColorBrush> nameColour = null, bool ownHues = false)
        {
            ChartHead(root, key);
            var pairs = values.Where(p => p.n > 0).OrderByDescending(p => p.n).ToList();
            if (pairs.Count > 8) pairs = pairs.Take(7).Concat(new[] { ("Other", pairs.Skip(7).Sum(p => p.n)) }).ToList();
            var sum = (double)pairs.Sum(p => p.n);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            const double size = 220, r2 = size / 2, r1 = r2 * 0.58;
            var canvas = new Canvas { Width = size, Height = size };
            var a = -Math.PI / 2;
            var gap = pairs.Count > 1 ? 0.012 : 0;  // a sliver of background between slices
            var legend = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(36, 0, 0, 0), Width = Math.Min(320, W - size - 36) };
            for (var i = 0; i < pairs.Count; i++)
            {
                var (name, n) = pairs[i];
                var sweep = n / sum * 2 * Math.PI;
                var fill = new SolidColorBrush(nameColour == null || ownHues || name == "Other" ? Others[i]
                    : Tint(nameColour(name).Color, Math.Min(0.6, 0.14 * pairs.Take(i).Count(q => nameColour(q.Item1).Color == nameColour(name).Color))));
                canvas.Children.Add(new Path { Fill = fill, Data = Slice(r2, r2, r1, r2, a + gap, a + sweep - gap), ToolTip = $"{name}: {n:N0} ({Math.Round(100 * n / sum)}%)" });
                a += sweep;
                var g = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                var dot = new Ellipse { Width = 10, Height = 10, Fill = fill, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
                var count = new TextBlock { Text = n.ToString("N0"), Foreground = Dim };
                DockPanel.SetDock(dot, Dock.Left); DockPanel.SetDock(count, Dock.Right);
                g.Children.Add(dot); g.Children.Add(count);
                var label = new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis };
                if (nameColour != null && name != "Other") label.Foreground = Ink(nameColour(name));
                g.Children.Add(label);
                legend.Children.Add(g);
            }
            if (total) Centre(canvas, new TextBlock { Text = sum.ToString("N0"), FontSize = 26, FontWeight = FontWeights.Light }, r2, r2);  // off when a game can count in two slices
            row.Children.Add(canvas); row.Children.Add(legend);
            root.Children.Add(row);
            Gap(root);
        }

        private static Geometry Slice(double cx, double cy, double r1, double r2, double a0, double a1)
        {
            if (a1 - a0 >= 2 * Math.PI - 1e-3) a1 = a0 + 2 * Math.PI - 1e-3;  // one slice: an arc can't close on itself
            Point P(double r, double ang) => new Point(cx + r * Math.Cos(ang), cy + r * Math.Sin(ang));
            var large = a1 - a0 > Math.PI;
            var f = new PathFigure { StartPoint = P(r2, a0), IsClosed = true };
            f.Segments.Add(new ArcSegment(P(r2, a1), new Size(r2, r2), 0, large, SweepDirection.Clockwise, true));
            f.Segments.Add(new LineSegment(P(r1, a1), true));
            f.Segments.Add(new ArcSegment(P(r1, a0), new Size(r1, r1), 0, large, SweepDirection.Counterclockwise, true));
            return new PathGeometry(new[] { f });
        }

        // Libraries on the left, each bar all your games in it; bands go to the services that stream that copy.
        // The part of a bar with no band can't stream. A game on several services splits its band between them.
        // Tap a library or service to light up its bands; tap it again to clear.
        private void Flow(StackPanel root, List<Row> rows)
        {
            var flows = new Dictionary<(string lib, string svc), double>();
            var size = new Dictionary<string, int>();
            foreach (var r in rows)
            {
                size[r.From] = size.TryGetValue(r.From, out var n) ? n + 1 : 1;
                var on = Report.StreamsCopy(r);
                foreach (var s in on) flows[(r.From, s)] = (flows.TryGetValue((r.From, s), out var v) ? v : 0) + 1.0 / on.Count;
            }
            if (flows.Count == 0) return;
            ChartHead(root, "flow");
            var left = size.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).Select(kv => kv.Key).ToList();
            var right = flows.GroupBy(f => f.Key.svc).OrderByDescending(g => g.Sum(f => f.Value)).Select(g => g.Key).ToList();
            const double pad = 16, nodeW = 12, x0 = 130; var x1 = W - 140;
            var h = Math.Max(260, 30.0 * Math.Max(left.Count, right.Count));
            var k = (h - pad * (left.Count - 1)) / size.Values.Sum();
            var canvas = new Canvas { Width = W, Height = h, Margin = new Thickness(0, 0, 0, 8), Background = Brushes.Transparent };
            var bands = new List<(Path path, string lib, string svc)>();
            string picked = null;
            void Light(string node)
            {
                picked = picked == node ? null : node;
                foreach (var b in bands)
                    b.path.Fill = picked == null ? Band : b.lib == picked ? Fade(Lib(b.lib)) : b.svc == picked ? Fade(Svc(b.svc)) : Faint;
            }
            TextBlock Name(string text, double width, TextAlignment align, Brush colour = null)
            {
                var t = new TextBlock { Text = text, Width = width, TextAlignment = align, TextTrimming = TextTrimming.CharacterEllipsis, Cursor = Cursors.Hand };
                if (colour != null) t.Foreground = Ink(colour as SolidColorBrush) ?? colour;
                t.MouseLeftButtonUp += (_, __) => Light(text);
                return t;
            }
            Rectangle Node(string name, double height, Brush fill, string tip)
            {
                var n = new Rectangle { Width = nodeW, Height = Math.Max(1, height), Fill = fill, RadiusX = 2, RadiusY = 2, Cursor = Cursors.Hand, ToolTip = tip };
                n.MouseLeftButtonUp += (_, __) => Light(name);
                return n;
            }

            var leftTop = new Dictionary<string, double>(); double y = 0;
            foreach (var l in left)
            {
                leftTop[l] = y;
                Place(canvas, Node(l, size[l] * k, Lib(l), $"{l}: {size[l]} games"), x0, y);
                Place(canvas, Name(l, x0 - 10, TextAlignment.Right, Lib(l)), 0, y + size[l] * k / 2 - 9);
                y += size[l] * k + pad;
            }
            var svcSize = right.ToDictionary(s => s, s => flows.Where(f => f.Key.svc == s).Sum(f => f.Value) * k);
            var rightTop = new Dictionary<string, double>(); y = Math.Max(0, (h - svcSize.Values.Sum() - pad * (right.Count - 1)) / 2);
            foreach (var s in right)
            {
                rightTop[s] = y;
                Place(canvas, Node(s, svcSize[s], Svc(s), s), x1, y);
                Place(canvas, Name(s, W - x1 - nodeW - 10, TextAlignment.Left, Svc(s)), x1 + nodeW + 10, y + svcSize[s] / 2 - 9);
                y += svcSize[s] + pad;
            }
            // Bands start at the top of each library's bar (the rest stays empty) and stack up on each service in library order.
            foreach (var l in left)
                foreach (var s in right)
                {
                    if (!flows.TryGetValue((l, s), out var v)) continue;
                    var bh = v * k;
                    double ya = leftTop[l], yb = rightTop[s], xa = x0 + nodeW, xb = x1, mx = (xa + xb) / 2;
                    leftTop[l] += bh; rightTop[s] += bh;
                    var f = new PathFigure { StartPoint = new Point(xa, ya), IsClosed = true };
                    f.Segments.Add(new BezierSegment(new Point(mx, ya), new Point(mx, yb), new Point(xb, yb), true));
                    f.Segments.Add(new LineSegment(new Point(xb, yb + bh), true));
                    f.Segments.Add(new BezierSegment(new Point(mx, yb + bh), new Point(mx, ya + bh), new Point(xa, ya + bh), true));
                    var p = new Path { Data = new PathGeometry(new[] { f }), Fill = Band, ToolTip = $"{l} → {s}" };
                    canvas.Children.Insert(0, p);
                    bands.Add((p, l, s));
                }
            root.Children.Add(canvas);
            root.Children.Add(Muted("The part of a library with no band can't stream your copy. Tap a name to highlight it."));
            Gap(root);
        }

        private static Brush Fade(SolidColorBrush b) => new SolidColorBrush(Color.FromArgb(0xB3, b.Color.R, b.Color.G, b.Color.B));

        // How 2 or 3 libraries or services the user picks share games; each region's number counts the games only there (hover for titles).
        // Picks are saved as "lib:Steam" / "svc:GeForce Now"; with none saved yet, the 3 biggest services.
        private void Venn(StackPanel root, List<Report.Playable> all, List<string> libs, List<string> services)
        {
            ChartHead(root, "venn");
            var options = libs.Select(l => "lib:" + l).Concat(services.Select(x => "svc:" + x)).ToList();
            var saved = s.StatsVenn.Where(options.Contains).ToList();
            var keys = saved.Count > 0 ? saved : services.Take(3).Select(x => "svc:" + x).ToList();
            SolidColorBrush Own(string k) => k.StartsWith("lib:") ? Lib(k.Substring(4)) : Svc(k.Substring(4));
            var circle = new List<Color>();
            foreach (var k in keys)
                circle.Add(circle.Contains(Own(k).Color) ? Others.First(o => !circle.Contains(o) && !keys.Any(q => Own(q).Color == o)) : Own(k).Color);
            var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
            foreach (var o in options)
            {
                var i = keys.IndexOf(o);
                chips.Children.Add(Chip(o.Substring(4), i >= 0, i >= 0 ? new SolidColorBrush(circle[i]) : Accent, offText: Ink(Own(o)), toggle: () =>
                {
                    var next = keys.ToList();
                    if (!next.Remove(o)) { next.Add(o); if (next.Count > 3) next.RemoveAt(0); }  // a 4th pick replaces the oldest
                    s.StatsVenn = next; save(); Fill();
                }, tip: "Pick up to 3"));
            }
            root.Children.Add(chips);
            if (keys.Count < 2) { root.Children.Add(Muted("Pick 2 or 3 to compare.")); Gap(root); return; }
            var picked = keys.Select(k => k.Substring(4)).ToList();
            bool In(Report.Playable p, string k) => k.StartsWith("lib:") ? p.Libs.Contains(k.Substring(4)) : p.On(k.Substring(4));
            const double u = 105, cy = 175; var cx = W / 2;  // one unit = u pixels; y grows upward in units
            Point At(double x, double y) => new Point(cx + x * u, cy - y * u);
            var sets = keys.Select(k => new HashSet<Report.Playable>(all.Where(p => In(p, k)))).ToList();
            var three = picked.Count == 3;
            var centres = three ? new[] { (-0.55, 0.3), (0.55, 0.3), (0.0, -0.6) } : new[] { (-0.55, 0.0), (0.55, 0.0) };
            var canvas = new Canvas { Width = W, Height = three ? 380 : 260, Margin = new Thickness(0, 0, 0, 8) };
            for (var i = 0; i < picked.Count; i++)
            {
                var c = circle[i];
                var p = At(centres[i].Item1, centres[i].Item2);
                Place(canvas, new Ellipse { Width = 2 * u, Height = 2 * u, Fill = new SolidColorBrush(Color.FromArgb(0x48, c.R, c.G, c.B)), Stroke = new SolidColorBrush(c), StrokeThickness = 2, IsHitTestVisible = false }, p.X - u, p.Y - u);
            }
            List<Report.Playable> Only(params int[] inside) => all.Where(g => Enumerable.Range(0, picked.Count).All(i => sets[i].Contains(g) == inside.Contains(i))).ToList();
            var regions = three
                ? new[] { ((-1.0, 0.55), Only(0)), ((1.0, 0.55), Only(1)), ((0.0, -1.05), Only(2)), ((0.0, 0.75), Only(0, 1)), ((-0.6, -0.45), Only(0, 2)), ((0.6, -0.45), Only(1, 2)), ((0.0, -0.05), Only(0, 1, 2)) }
                : new[] { ((-1.0, 0.0), Only(0)), ((1.0, 0.0), Only(1)), ((0.0, 0.0), Only(0, 1)) };
            foreach (var ((x, y), games) in regions)
            {
                var titles = games.Select(g => g.Title).OrderBy(t => t).ToList();
                var t = new TextBlock { Text = games.Count.ToString("N0"), FontSize = 16, FontWeight = FontWeights.SemiBold,
                    ToolTip = titles.Count == 0 ? null : string.Join("\n", titles.Take(12)) + (titles.Count > 12 ? "\n…" : "") };
                var p = At(x, y); Centre(canvas, t, p.X, p.Y);
            }
            var names = three ? new[] { (-1.25, 1.42), (1.25, 1.42), (0.0, -1.75) } : new[] { (-0.9, 1.15), (0.9, 1.15) };
            for (var i = 0; i < picked.Count; i++)
            {
                var p = At(names[i].Item1, names[i].Item2);
                Centre(canvas, new TextBlock { Text = picked[i], Foreground = Ink(Own(keys[i])) }, p.X, p.Y);
            }
            root.Children.Add(canvas);
            Gap(root);
        }

        // ---------- Pieces ----------

        // Squarified treemap: values largest first, laid out in rows along the shorter side.
        public static List<Rect> Squarify(List<double> values, Rect area)
        {
            var res = new List<Rect>();
            var total = values.Sum();
            if (total <= 0) return values.Select(_ => Rect.Empty).ToList();
            var a = values.Select(v => v * area.Width * area.Height / total).ToList();
            double Worst(List<double> row, double side) { var s = row.Sum(); return Math.Max(side * side * row.Max() / (s * s), s * s / (side * side * row.Min())); }
            var i = 0;
            while (i < a.Count)
            {
                var side = Math.Min(area.Width, area.Height);
                var row = new List<double> { a[i] }; var j = i + 1;
                while (j < a.Count && Worst(row.Concat(new[] { a[j] }).ToList(), side) <= Worst(row, side)) row.Add(a[j++]);
                var sum = row.Sum();
                if (area.Width >= area.Height)
                {
                    var w = sum / area.Height; var y = area.Y;
                    foreach (var v in row) { res.Add(new Rect(area.X, y, w, v / w)); y += v / w; }
                    area = new Rect(area.X + w, area.Y, Math.Max(0, area.Width - w), area.Height);
                }
                else
                {
                    var hh = sum / area.Width; var x = area.X;
                    foreach (var v in row) { res.Add(new Rect(x, area.Y, v / hh, hh)); x += v / hh; }
                    area = new Rect(area.X, area.Y + hh, area.Width, Math.Max(0, area.Height - hh));
                }
                i = j;
            }
            return res;
        }

        private static Grid NameCount(string name, string count, string of, Brush nameColour = null)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var label = new TextBlock { Text = name, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = name };
            if (nameColour != null) label.Foreground = nameColour;
            g.Children.Add(label);
            var n = new TextBlock();
            n.Inlines.Add(new Run(count) { FontSize = 14 });
            if (of.Length > 0) n.Inlines.Add(new Run(of) { Foreground = Dim });
            Grid.SetColumn(n, 1); g.Children.Add(n);
            return g;
        }

        // Segments laid end to end on a track that stands for `of`.
        private Grid Bar(IEnumerable<(int n, Brush colour)> parts, int of, double height, Thickness margin, bool track = true)
        {
            var bar = new Grid { Height = height, Margin = margin };
            if (track) bar.Children.Add(new Border { Background = Track, CornerRadius = new CornerRadius(height / 2) });
            var fill = new StackPanel { Orientation = Orientation.Horizontal };
            var list = parts.Where(p => p.n > 0).ToList();
            var scale = of > 0 ? (W - 2.0 * list.Count) / of : 0;
            for (var i = 0; i < list.Count; i++)
            {
                double l = i == 0 ? height / 2 : 0, r = i == list.Count - 1 ? height / 2 : 0;
                fill.Children.Add(new Border { Background = list[i].colour, Width = Math.Max(1, list[i].n * scale), Margin = new Thickness(0, 0, r > 0 ? 0 : 2, 0), CornerRadius = new CornerRadius(l, r, r, l) });
            }
            bar.Children.Add(fill);
            return bar;
        }

        private void Legend(StackPanel root, IEnumerable<(string name, Brush colour)> items)
        {
            var w = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            foreach (var (name, colour) in items)
            {
                w.Children.Add(new Ellipse { Width = 10, Height = 10, Fill = colour, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
                w.Children.Add(new TextBlock { Text = name, Foreground = Dim, Margin = new Thickness(0, 0, 18, 0) });
            }
            root.Children.Add(w);
        }

        // A rounded toggle: filled when on, outlined when off.
        private static Border Chip(string text, bool on, SolidColorBrush colour, Action toggle, string tip = null, Brush offText = null)
        {
            var c = new Border
            {
                CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 4, 12, 5), Margin = new Thickness(0, 0, 8, 8),
                BorderThickness = new Thickness(1), BorderBrush = on ? colour : Line, Background = on ? colour : Brushes.Transparent,
                Cursor = Cursors.Hand, ToolTip = tip ?? (on ? "Leave out" : "Count"),
            };
            var t = new TextBlock { Text = text, Opacity = on || offText != null ? 1 : 0.6 };
            var light = 0.299 * colour.Color.R + 0.587 * colour.Color.G + 0.114 * colour.Color.B > 170;  // yellow and the like need dark text
            if (on) t.Foreground = light ? new SolidColorBrush(C(0x1f2228)) : Brushes.White; else if (offText != null) t.Foreground = offText;
            c.Child = t;
            c.MouseLeftButtonUp += (_, __) => toggle();
            return c;
        }

        // A chart's heading: its name from Charts, in its RGB-rule colour.
        private void ChartHead(StackPanel root, string key)
        {
            var c = Charts.First(x => x.Key == key);
            var t = new TextBlock { Text = c.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) };
            if (KindBrush(c.Kind, s) is SolidColorBrush b) t.Foreground = Ink(b);
            root.Children.Add(t);
        }
        private static void Heading(StackPanel root, string title) =>
            root.Children.Add(new TextBlock { Text = title.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.SemiBold, Opacity = 0.55, Margin = new Thickness(0, 0, 0, 10) });
        private static void Gap(StackPanel root) => root.Children.Add(new Border { Height = 28 });
        private static TextBlock Muted(string text) => new TextBlock { Text = text, Opacity = 0.6, TextWrapping = TextWrapping.Wrap };
        private static void Place(Canvas c, UIElement e, double x, double y) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); c.Children.Add(e); }
        private static void Centre(Canvas c, FrameworkElement e, double x, double y)
        {
            e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Place(c, e, x - e.DesiredSize.Width / 2, y - e.DesiredSize.Height / 2);
        }
        private static double PageWidth(double page) => Math.Max(520, (double.IsNaN(page) || page <= 0 ? 664 : page) - 64 - 20);  // margins and a scrollbar
        private static Color C(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        private static Color Tint(Color c, double k = 0.35) => Color.FromRgb((byte)(c.R + (255 - c.R) * k), (byte)(c.G + (255 - c.G) * k), (byte)(c.B + (255 - c.B) * k));
    }
}
