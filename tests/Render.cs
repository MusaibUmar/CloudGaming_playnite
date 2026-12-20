using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CloudAvailability;

// Builds the cloud statistics screen and settings page outside Playnite (real data) and saves PNGs, to catch layout and binding errors.
//   tests\render.ps1 <out dir>
static class Render
{
    [STAThread]
    static int Main(string[] a)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            var p = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA"), "Playnite", new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(p) ? Assembly.LoadFrom(p) : null;
        };
        Sources.JsonOverride = (t, ty) => Newtonsoft.Json.JsonConvert.DeserializeObject(t, ty);
        var src = new Sources(Path.Combine(Path.GetTempPath(), "cloudavail_tests", "data"));
        var gb = new CloudSettings { GamePassCountry = "GB", PsPlusCountry = "GB", LunaRegion = "GB" };
        var cat = src.Build(gb);
        var rep = new Report { CloudSource = src.CloudSource, Errors = src.Errors, Included = Report.Plan(CloudAvailabilityPlugin.CloudLibrary(cat, gb)) };
        foreach (var t in new[] { "DREDGE", "Hollow Knight", "Fortnite", "The Alters" })
            rep.Rows.Add(new Func<Row, Row>(r => { r.Store = "steam"; return r; })(Row.Make(t, t, "Steam", null, cat.Find(t, null), new HashSet<string> { "steam" })));
        rep.Rows.Add(Row.Make("mhw", "Monster Hunter Wilds", "PlayStation", null, cat.Find("Monster Hunter Wilds", null), new HashSet<string> { "playstation" }));
        rep.Rows[rep.Rows.Count - 1].Store = "playstation";
        foreach (var t in new[] { "Cyberpunk 2077", "Hollow Knight" })
            rep.Rows.Add(new Func<Row, Row>(r => { r.Store = "gog"; return r; })(Row.Make("gog" + t, t, "GOG", null, cat.Find(t, null), new HashSet<string> { "gog" })));
        Save(new StatsView(() => rep, () => { }), 1100, 3400, Path.Combine(a[0], "stats.png"), dark: true);

        // Dark theme, like Playnite's default: the theme's TextBrush must reach every text.
        var vm = new CloudSettingsViewModel(null);
        vm.SourceNames = () => new List<string> { "Epic", "GOG", "PlayStation", "Steam", "Xbox" };
        vm.Settings.UntaggedSources.Add("PlayStation");
        vm.Country = "IN";
        vm.ApplyAvailability(src.Availability(vm.Settings, "IN"));
        vm.Move(vm.Choices.First(c => c.Service.Code == "jio"), 0);  // reorder, as a drag would
        Save(new CloudSettingsView(setup: true) { DataContext = vm }, 720, 1000, Path.Combine(a[0], "setup.png"), dark: true);
        vm.Country = "GB";
        vm.ApplyAvailability(src.Availability(vm.Settings, "GB"));
        vm.Settings.Quiet = false;
        vm.Quiet = false;
        Save(new CloudSettingsView { DataContext = vm }, 720, 1700, Path.Combine(a[0], "settings.png"), dark: true);
        // Again with Advanced opened (a tap on its header), the chart list dragged into a new order.
        vm.Settings.StatsChartOrder = new List<string> { "venn", "headline" };
        var open = new CloudSettingsView { DataContext = vm };
        Find(open.Content as DependencyObject, t => t.Text.StartsWith("Advanced"))?.RaiseEvent(
            new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
        Save(open, 720, 1900, Path.Combine(a[0], "settings_advanced.png"), dark: true);
        Console.WriteLine("rendered");
        return 0;
    }

    static TextBlock Find(DependencyObject d, Func<TextBlock, bool> match)
    {
        if (d is TextBlock t && match(t)) return t;
        foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>())
            if (Find(c, match) is TextBlock f) return f;
        return null;
    }

    static void Save(FrameworkElement el, int w, int h, string file, bool dark = false)
    {
        var host = new Border { Background = dark ? new SolidColorBrush(Color.FromRgb(0x1F, 0x22, 0x28)) : Brushes.White, Width = w, Height = h };
        host.Resources["TextBrush"] = dark ? Brushes.WhiteSmoke : Brushes.Black;
        host.Child = el;
        host.Measure(new Size(w, h)); host.Arrange(new Rect(0, 0, w, h)); host.UpdateLayout();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(host);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
        using (var f = File.Create(file)) enc.Save(f);
    }
}
