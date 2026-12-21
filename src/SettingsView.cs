using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace CloudAvailability
{
    // Built in code (no XAML) so the plugin compiles with plain csc, like the other plugins in this folder.
    // Colours come from the Playnite theme (TextBrush) or are see-through greys, so dark and light themes both read.
    public class CloudSettingsView : UserControl
    {
        private static readonly Brush Card = new SolidColorBrush(Color.FromArgb(0x18, 0x80, 0x80, 0x80));
        private static readonly Brush CardLine = new SolidColorBrush(Color.FromArgb(0x50, 0x80, 0x80, 0x80));
        private static readonly Brush DropLine = new SolidColorBrush(Color.FromRgb(0x3D, 0x8B, 0xFD));
        private StackPanel panel = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        private readonly bool setup;

        public CloudSettingsView(bool setup = false)
        {
            this.setup = setup;
            SetResourceReference(TextElement.ForegroundProperty, "TextBrush");
            if (setup) Setup(); else Full();
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        private CloudSettingsViewModel Vm => DataContext as CloudSettingsViewModel;

        // First start: country, services, notifications. Everything else keeps its default.
        private void Setup()
        {
            Title("Welcome to ALL Cloud Gaming");
            Note("Pick your country and services. You can change them later in settings.");
            CountrySection("Country");
            ServicesSection("Services");
            Header("Notifications");
            Check("Quiet", "Never show notifications");
        }

        private void Full()
        {
            CountrySection("Country", first: true);
            ServicesSection("Services");

            Header("Your games");
            Check("Settings.AddTags", "Tag games with where they stream");
            Check("Settings.AddLinks", "Add play links");
            LibrariesSection();

            Header("Notifications");
            Check("Quiet", "Never show notifications");

            // Advanced starts folded: a tap on its header opens it.
            var main = panel;
            var adv = new StackPanel { Visibility = Visibility.Collapsed };
            panel = adv;
            var head = new TextBlock { Text = "Advanced  ▸", FontWeight = FontWeights.SemiBold, FontSize = 16, Margin = new Thickness(0, 22, 0, 8), Cursor = Cursors.Hand };
            head.MouseLeftButtonUp += (_, __) =>
            {
                var open = adv.Visibility != Visibility.Visible;
                adv.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                head.Text = open ? "Advanced  ▾" : "Advanced  ▸";
            };
            main.Children.Add(head);
            main.Children.Add(adv);
            Inline("Tag prefix", "Settings.TagPrefix", 160);
            Inline("Check every", "Settings.UpdateHours", 50, "hours");
            Check("Settings.CheckForUpdates", "Tell me about new versions");
            ColoursSection();
            ChartsSection(Check("Settings.ShowStatsPage", "Statistics page in the sidebar (after a restart)"));
            panel = main;
            // Cloud Dosage's and IGDB's terms: apps showing their data credit and link to them.
            var credit = new TextBlock { Margin = new Thickness(0, 12, 0, 0), Opacity = 0.7 };
            System.Windows.Documents.Hyperlink Link(string text, string url)
            {
                var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(text)) { NavigateUri = new System.Uri(url) };
                link.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "TextBrush");
                link.RequestNavigate += (s, e) => { try { System.Diagnostics.Process.Start(e.Uri.AbsoluteUri); } catch { } };
                return link;
            }
            credit.Inlines.Add("Cloud streaming data from ");
            credit.Inlines.Add(Link("Cloud Dosage", "https://clouddosage.com/games"));
            credit.Inlines.Add(". Game details from ");
            credit.Inlines.Add(Link("IGDB.com", "https://www.igdb.com"));
            credit.Inlines.Add(".");
            panel.Children.Add(credit);
        }

        // ---------- Sections ----------

        private void CountrySection(string title, bool first = false)
        {
            Header(title, first);
            var c = new ComboBox { Width = 300, HorizontalAlignment = HorizontalAlignment.Left, DisplayMemberPath = "Value", SelectedValuePath = "Key", IsTextSearchEnabled = true };
            c.SetBinding(ItemsControl.ItemsSourceProperty, new Binding("CountryList") { Mode = BindingMode.OneTime });
            c.SetBinding(Selector.SelectedValueProperty, new Binding("Country") { Mode = BindingMode.TwoWay });
            panel.Children.Add(c);
            var note = Note("");
            note.SetBinding(TextBlock.TextProperty, new Binding("AvailabilityNote"));
        }

        private void ServicesSection(string title)
        {
            Header(title);
            Note("Drag ⠿ to reorder. Links and tags follow this order.");
            var included = new StackPanel();
            var own = new StackPanel();
            SubHeader("Included in your plan", "Using our Game Pass, PS Plus or Luna plugin? Turn that service off here.");
            panel.Children.Add(included);
            SubHeader("Bring your own game", null);
            panel.Children.Add(own);
            Grid.SetIsSharedSizeScope(panel, true);  // service rows share one name-column width
            DataContextChanged += (_, __) => { lists = new[] { included, own }; FillServices(); };
        }

        public static readonly (string Kind, string Text)[] Kinds = { ("own", "You own the game"), ("both", "Your owned games + plan"), ("plan", "Service games only") };
        private StackPanel[] lists;
        private void FillServices()
        {
            if (Vm == null || lists == null) return;
            foreach (var l in lists) l.Children.Clear();
            Vm.Choices.CollectionChanged -= OnReorder;
            Vm.Choices.CollectionChanged += OnReorder;
            foreach (var c in Vm.Choices) lists[c.Service.Own ? 1 : 0].Children.Add(ServiceRow(c));
        }
        private void OnReorder(object s, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => FillServices();

        private void SubHeader(string text, string note)
        {
            panel.Children.Add(new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 0) });
            if (note != null) panel.Children.Add(new TextBlock { Text = note, Opacity = 0.65, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
            else ((TextBlock)panel.Children[panel.Children.Count - 1]).Margin = new Thickness(0, 10, 0, 6);
        }

        // Libraries whose games get no tags or links (e.g. emulated games, or a store you don't care about).
        private void LibrariesSection()
        {
            Label("Libraries");
            var wrap = new WrapPanel();
            panel.Children.Add(wrap);
            DataContextChanged += (_, __) =>
            {
                wrap.Children.Clear();
                if (Vm == null) return;
                foreach (var src in Vm.SourceChoices)
                {
                    var c = new CheckBox { Content = src.Name, Width = 170, Margin = new Thickness(0, 4, 0, 0), DataContext = src };
                    c.SetBinding(ToggleButton.IsCheckedProperty, new Binding("Tagged") { Mode = BindingMode.TwoWay });
                    c.SetResourceReference(ForegroundProperty, "TextBrush");
                    wrap.Children.Add(c);
                }
                if (wrap.Children.Count == 0) wrap.Children.Add(new TextBlock { Text = "(no libraries yet)", Opacity = 0.65 });
            };
        }

        // The statistics page's charts, one tickbox each; shown only while the page itself is on.
        private void ChartsSection(CheckBox page)
        {
            var box = chartBox = new StackPanel { Margin = new Thickness(26, 6, 0, 0) };
            panel.Children.Add(box);
            void Shown() => box.Visibility = page.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            page.Checked += (_, __) => Shown();
            page.Unchecked += (_, __) => Shown();
            DataContextChanged += (_, __) => { FillCharts(box); Shown(); };
        }

        // One card per chart, like the service list: drag ⠿ to set the page's order, tick to show it. Names use the RGB colours.
        private class ChartDrag { public string Key; }
        private StackPanel chartBox;
        private void FillCharts(StackPanel box)
        {
            box.Children.Clear();
            if (Vm == null) return;
            var st = Vm.Settings;
            var off = st.StatsHiddenCharts ?? (st.StatsHiddenCharts = new List<string>());
            foreach (var key in StatsView.Order(st))
            {
                var chart = StatsView.Charts.First(x => x.Key == key);
                var row = new DockPanel();
                var handle = new TextBlock { Text = "⠿", FontSize = 16, Margin = new Thickness(2, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.SizeAll, Opacity = 0.6, ToolTip = "Drag to reorder" };
                var name = new TextBlock { Text = chart.Name };
                if (StatsView.KindBrush(chart.Kind, st) is Brush b) name.Foreground = b;
                var on = new CheckBox { Content = name, IsChecked = !off.Contains(key), VerticalAlignment = VerticalAlignment.Center };
                on.SetResourceReference(ForegroundProperty, "TextBrush");
                on.Click += (_, __) => { off.Remove(key); if (on.IsChecked != true) off.Add(key); };
                row.Children.Add(handle); row.Children.Add(on);
                var card = new Border { Child = row, Background = Card, BorderBrush = CardLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4),
                                        Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 0, 4), AllowDrop = true, MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 420 };
                handle.MouseLeftButtonDown += (_, e) => { DragDrop.DoDragDrop(card, new ChartDrag { Key = key }, DragDropEffects.Move); e.Handled = true; };
                card.DragOver += (_, e) => { card.BorderBrush = DropLine; e.Effects = DragDropEffects.Move; e.Handled = true; };
                card.DragLeave += (_, __) => card.BorderBrush = CardLine;
                card.Drop += (_, e) =>
                {
                    card.BorderBrush = CardLine;
                    if (!(e.Data.GetData(typeof(ChartDrag)) is ChartDrag d) || d.Key == key) return;
                    var order = StatsView.Order(st);
                    order.Remove(d.Key);
                    order.Insert(order.IndexOf(key), d.Key);
                    st.StatsChartOrder = order;
                    FillCharts(box);
                };
                box.Children.Add(card);
            }
        }

        // The three RGB-rule colours: type a hex value or tap a swatch. Service names everywhere follow them.
        private void ColoursSection()
        {
            Label("Colours");
            var box = new StackPanel();
            panel.Children.Add(box);
            DataContextChanged += (_, __) =>
            {
                box.Children.Clear();
                if (Vm == null) return;
                foreach (var (kind, text) in Kinds)
                {
                    var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 3) };
                    var label = new TextBlock { Text = text, Width = 180, VerticalAlignment = VerticalAlignment.Center };
                    var hex = new TextBox { Width = 80, Padding = new Thickness(4, 2, 4, 2), Text = Rgb.Hex(kind, Vm.Settings), VerticalAlignment = VerticalAlignment.Center };
                    void Paint() { if (Rgb.Parse(hex.Text) is Color col) label.Foreground = new SolidColorBrush(col); }
                    hex.TextChanged += (_, ___) =>
                    {
                        var v = hex.Text.Trim();
                        if (kind == "own") Vm.Settings.ColourOwn = v; else if (kind == "both") Vm.Settings.ColourBoth = v; else Vm.Settings.ColourPlan = v;
                        Paint(); FillServices(); if (chartBox != null) FillCharts(chartBox);
                    };
                    Paint();
                    row.Children.Add(label); row.Children.Add(hex);
                    foreach (var sw in Rgb.Swatches)
                    {
                        var dot = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = new SolidColorBrush(Rgb.Parse(sw).Value), Margin = new Thickness(8, 0, 0, 0), Cursor = Cursors.Hand, ToolTip = sw };
                        dot.MouseLeftButtonUp += (_, ___) => hex.Text = sw;
                        row.Children.Add(dot);
                    }
                    box.Children.Add(row);
                }
            };
        }

        private UIElement ServiceRow(ServiceChoice c)
        {
            var grid = new Grid { DataContext = c };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 190, SharedSizeGroup = "ServiceName" });  // fits the longest name in the theme's font
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var handle = new TextBlock { Text = "⠿", FontSize = 16, Margin = new Thickness(2, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.SizeAll, Opacity = 0.6, ToolTip = "Drag to reorder" };
            var name = new TextBlock { Text = c.Name, FontWeight = FontWeights.SemiBold, Foreground = Rgb.Brush(c.Service.Code, Vm.Settings) };  // the RGB rule
            var on = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Content = name };
            on.SetBinding(ToggleButton.IsCheckedProperty, new Binding("On") { Mode = BindingMode.TwoWay });
            on.SetBinding(IsEnabledProperty, new Binding("Available"));
            var info = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.65, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(12, 0, 0, 0) };
            var note = new Run();
            note.SetBinding(Run.TextProperty, new Binding("Note") { Mode = BindingMode.OneWay });
            info.Inlines.Add(note);
            on.SetResourceReference(ForegroundProperty, "TextBrush");
            var alerts = new CheckBox { Content = "Alerts", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0), ToolTip = "Notify me about this service" };
            alerts.SetBinding(ToggleButton.IsCheckedProperty, new Binding("Alerts") { Mode = BindingMode.TwoWay });
            alerts.SetBinding(IsEnabledProperty, new Binding("CanAlert"));
            alerts.SetResourceReference(ForegroundProperty, "TextBrush");
            // Alerts are about your own games streaming with your copy; Xbox and PlayStation also stream copies you own.
            if (setup || !(c.Service.Own || c.Service.Code == "xbox" || c.Service.Code == "playstation" || c.Service.Code == "sora")) alerts.Visibility = Visibility.Collapsed;

            // The plan picks which of the service's games go in the cloud games library.
            var mid = new DockPanel();
            var plans = c.Service.Code == "xbox" ? "XboxPlans" : c.Service.Code == "luna" ? "LunaPlans" : c.Service.Code == "sora" ? "SoraPlans" : null;
            if (plans != null && Vm != null)
            {
                var plan = new ComboBox { Width = 180, Margin = new Thickness(8, 0, 0, 0), DisplayMemberPath = "Value", SelectedValuePath = "Key", VerticalAlignment = VerticalAlignment.Center, ToolTip = "Your plan" };
                plan.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(plans) { Source = Vm });
                plan.SetBinding(Selector.SelectedValueProperty, new Binding(plans == "XboxPlans" ? "Settings.GamePassPlan" : plans == "LunaPlans" ? "Settings.LunaPlan" : "Settings.SoraPlan") { Source = Vm, Mode = BindingMode.TwoWay });
                plan.SetBinding(IsEnabledProperty, new Binding("On"));
                plan.SelectionChanged += (_, __) => name.Foreground = Rgb.Brush(c.Service.Code, Vm.Settings);  // Sora Pro is green, Standard blue
                DockPanel.SetDock(plan, Dock.Right);
                mid.Children.Add(plan);
            }
            mid.Children.Add(info);
            Grid.SetColumn(on, 1); Grid.SetColumn(mid, 2); Grid.SetColumn(alerts, 3);
            grid.Children.Add(handle); grid.Children.Add(on); grid.Children.Add(mid); grid.Children.Add(alerts);

            var card = new Border
            {
                Child = grid, Background = Card, BorderBrush = CardLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 0, 0, 4), AllowDrop = true,
            };
            card.SetBinding(OpacityProperty, new Binding("Available") { Source = c, Converter = new AvailableOpacity() });  // the card sits outside the grid's DataContext
            handle.MouseLeftButtonDown += (_, e) => { DragDrop.DoDragDrop(card, c, DragDropEffects.Move); e.Handled = true; };
            card.DragOver += (_, e) => { card.BorderBrush = DropLine; e.Effects = DragDropEffects.Move; e.Handled = true; };
            card.DragLeave += (_, __) => card.BorderBrush = CardLine;
            card.Drop += (_, e) =>
            {
                card.BorderBrush = CardLine;
                if (e.Data.GetData(typeof(ServiceChoice)) is ServiceChoice dragged && dragged != c) Vm.Move(dragged, Vm.Choices.IndexOf(c));
            };
            return card;
        }

        private class AvailableOpacity : IValueConverter
        {
            public object Convert(object v, System.Type t, object p, System.Globalization.CultureInfo c) => v is bool b && !b ? 0.45 : 1.0;
            public object ConvertBack(object v, System.Type t, object p, System.Globalization.CultureInfo c) => Binding.DoNothing;
        }

        // ---------- Small builders ----------

        private void Title(string text) => panel.Children.Add(new TextBlock { Text = text, FontSize = 22, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        private void Header(string text, bool first = false) => panel.Children.Add(new TextBlock
        { Text = text, FontWeight = FontWeights.SemiBold, FontSize = 16, Margin = new Thickness(0, first ? 0 : 22, 0, 8) });
        private TextBlock Note(string text)
        {
            var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = 0.7, Margin = new Thickness(0, 2, 0, 8) };
            panel.Children.Add(t);
            return t;
        }
        private void Label(string text) => panel.Children.Add(new TextBlock { Text = text, Margin = new Thickness(0, 8, 0, 4), TextWrapping = TextWrapping.Wrap });

        private CheckBox Check(string path, string text)
        {
            var c = new CheckBox { Content = text, Margin = new Thickness(0, 5, 0, 0) };
            c.SetResourceReference(ForegroundProperty, "TextBrush");
            c.SetBinding(ToggleButton.IsCheckedProperty, new Binding(path) { Mode = BindingMode.TwoWay });
            panel.Children.Add(c);
            return c;
        }

        // label [box] suffix, on one line
        private void Inline(string label, string path, double width, string suffix = null)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            var t = new TextBox { Width = width, Padding = new Thickness(4, 2, 4, 2) };
            t.SetBinding(TextBox.TextProperty, new Binding(path) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            row.Children.Add(t);
            if (suffix != null) row.Children.Add(new TextBlock { Text = suffix, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) });
            panel.Children.Add(row);
        }
    }
}
