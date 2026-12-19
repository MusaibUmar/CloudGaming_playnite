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
            Note("Tell it what you use. Your subscriptions' cloud games go in an All Cloud Games library, and your own games get tagged with the services that stream your copy. You can change all of this later in the add-on's settings.");
            CountrySection("1  Your country");
            ServicesSection("2  Your services");
            Header("3  Notifications");
            Check("Quiet", "Quiet: never show notifications (recommended)");
            Note("Untick to get alerts when one of your games starts streaming somewhere, for the services with \"Alerts\" ticked above.");
        }

        private void Full()
        {
            CountrySection("Your country", first: true);
            ServicesSection("Your services");

            Header("Your games");
            Check("Settings.AddTags", "Tag games with the services that stream your copy (and the cloud games library with its services)");
            Label("Tag prefix:");
            Text("Settings.TagPrefix", 200);
            Check("Settings.AddLinks", "Add play links to your games (in your service order)");
            LibrariesSection();
            Check("Settings.SkipCatalogueGames", "Skip games added by the PS Plus, Game Pass and Luna catalogue plugins");
            Check("Settings.ShowStatsPage", "Show the \"Cloud Games Statistics\" page in the sidebar (restart Playnite to apply)");

            Header("Notifications");
            Check("Quiet", "Quiet: never show notifications");
            Note("When not quiet, only services with \"Alerts\" ticked above notify you.");
            Check("Settings.NotifyArrivals", "When one of your games starts streaming with your copy somewhere");

            Header("Advanced");
            Label("Leave out cloud games with these genres or themes (comma-separated, e.g. RPG, Horror, Sport):");
            Text("Settings.ExcludeGenres");
            Label("Check for changes every this many hours (1–168):");
            Text("Settings.UpdateHours", 60);
            Check("Settings.CheckForUpdates", "Tell me when a new version of this add-on is available (not in quiet mode)");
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
            Note("Tick what you use. Drag ⠿ to put your favourites on top: links and tags follow this order. Greyed out = not available in your country.");
            var included = new StackPanel();
            var own = new StackPanel();
            SubHeader("Play without owning the game", "Their cloud games go in your library as \"All Cloud Games\". If you use our Game Pass, PS Plus or Luna plugin, turn that service off here.");
            panel.Children.Add(included);
            SubHeader("Bring your own game", "Streams games you own on a store it supports. A PlayStation or Switch copy doesn't count for PC services.");
            panel.Children.Add(own);
            DataContextChanged += (_, __) => { lists = new[] { included, own }; FillServices(); };
        }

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
            panel.Children.Add(new TextBlock { Text = note, Opacity = 0.65, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
        }

        // Libraries whose games get no tags or links (e.g. emulated games, or a store you don't care about).
        private void LibrariesSection()
        {
            Label("Tag games from these libraries:");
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

        private UIElement ServiceRow(ServiceChoice c)
        {
            var grid = new Grid { DataContext = c };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var handle = new TextBlock { Text = "⠿", FontSize = 16, Margin = new Thickness(2, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.SizeAll, Opacity = 0.6, ToolTip = "Drag to reorder" };
            var on = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Content = new TextBlock { Text = c.Name, FontWeight = FontWeights.SemiBold } };
            on.SetBinding(ToggleButton.IsCheckedProperty, new Binding("On") { Mode = BindingMode.TwoWay });
            on.SetBinding(IsEnabledProperty, new Binding("Available"));
            var info = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.65, TextTrimming = TextTrimming.CharacterEllipsis };
            info.Inlines.Add(new Run(c.Kind));
            var note = new Run();
            note.SetBinding(Run.TextProperty, new Binding("Note") { StringFormat = "   {0}", Mode = BindingMode.OneWay });
            info.Inlines.Add(note);
            on.SetResourceReference(ForegroundProperty, "TextBrush");
            var alerts = new CheckBox { Content = "Alerts", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0), ToolTip = "Notify me about this service (when not in quiet mode)" };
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
            card.SetBinding(OpacityProperty, new Binding("Available") { Converter = new AvailableOpacity() });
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

        private void Check(string path, string text)
        {
            var c = new CheckBox { Content = text, Margin = new Thickness(0, 5, 0, 0) };
            c.SetResourceReference(ForegroundProperty, "TextBrush");
            c.SetBinding(ToggleButton.IsCheckedProperty, new Binding(path) { Mode = BindingMode.TwoWay });
            panel.Children.Add(c);
        }

        private void Text(string path, double width = 520)
        {
            var t = new TextBox { Width = width, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(4, 2, 4, 2) };
            t.SetBinding(TextBox.TextProperty, new Binding(path) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            panel.Children.Add(t);
        }
    }
}
