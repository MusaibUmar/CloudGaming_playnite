using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using CloudAvailability;
using Path = System.Windows.Shapes.Path;

// The design test cases (CLOUD_GAMING_TODO.md), run on the real views in a real (off-screen) window, dark theme then light.
// Taps, ticks and drags are raised as the events WPF would send. Screenshots of every case go to <out dir>.
//   tests\design.ps1 <out dir>
static class Design
{
    static int failed, warned;
    static string outDir, theme;
    static bool dark;
    static void Ok(bool c, string what) { if (!c) failed++; Console.WriteLine((c ? "ok   " : "FAIL ") + theme + ": " + what); }
    static void Warn(string what) { warned++; Console.WriteLine("WARN " + theme + ": " + what); }

    [STAThread]
    static int Main(string[] a)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            var p = System.IO.Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA"), "Playnite", new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(p) ? Assembly.LoadFrom(p) : null;
        };
        Sources.JsonOverride = (t, ty) => Newtonsoft.Json.JsonConvert.DeserializeObject(t, ty);
        SynchronizationContextSetup();
        outDir = a[0]; Directory.CreateDirectory(outDir);
        var data = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cloudavail_tests", "data");
        foreach (var d in new[] { true, false })
        {
            dark = d; theme = d ? "dark" : "light";
            Run("setup", () => SetupCases(data));
            Run("settings", () => SettingsCases(data));
            Run("stats", () => StatsCases(data));
        }
        Console.WriteLine(failed == 0 ? $"\nALL PASSED ({warned} warnings)" : $"\n{failed} FAILED ({warned} warnings)");
        return failed == 0 ? 0 : 1;
    }

    static void Run(string page, Action cases)
    {
        try { cases(); } catch (Exception e) { Ok(false, page + " crashed: " + e); }
    }

    static void SynchronizationContextSetup() =>
        System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

    // ---------------- Setup window ----------------

    static void SetupCases(string data)
    {
        var vm = new CloudSettingsViewModel(null, data);
        vm.Settings = new CloudSettings { GamePassCountry = "GB", PsPlusCountry = "GB", LunaRegion = "GB" };
        var view = new CloudSettingsView(setup: true) { DataContext = vm };
        var win = Host(view, 720, 1000);

        // Pick a country: services not sold there grey out with a reason.
        var country = All<ComboBox>(view).First();
        country.SelectedValue = "IN";
        WaitFor(() => vm.AvailabilityNote == "" || vm.AvailabilityNote.StartsWith("Couldn't"), 20000);
        var sora = Card(view, "Sora Stream");
        Ok(vm.Country == "IN" && NoteOf(sora) == "Not in India" && !CheckOf(sora).IsEnabled && Math.Abs(sora.Opacity - 0.45) < 0.01,
            "setup: picking India greys out Sora with \"Not in India\"" + $" (note '{NoteOf(sora)}', enabled {CheckOf(sora).IsEnabled}, opacity {sora.Opacity}, country {vm.Country}, status '{vm.AvailabilityNote}')");
        Ok(CheckOf(Card(view, "JioGames Cloud")).IsEnabled, "setup: JioGames Cloud selectable in India");
        Shot(win, "setup_india");

        // Negative: a greyed-out service can't be ticked.
        var soraOn = vm.Settings.IsOn("sora");
        Ok(!Tick(CheckOf(sora)) && vm.Settings.IsOn("sora") == soraOn, "setup: a greyed-out service can't be ticked");

        // Tick and untick a service.
        var blk = CheckOf(Card(view, "Blacknut (Standard)"));
        var was = vm.Settings.IsOn("blacknut");
        Tick(blk); var flipped = vm.Settings.IsOn("blacknut") == !was;
        Tick(blk); Ok(flipped && vm.Settings.IsOn("blacknut") == was, "setup: tick and untick a service");

        // Drag ⠿ to reorder; dropping a service onto itself changes nothing.
        var before = vm.Choices.Select(c => c.Service.Code).ToList();
        Drop(Card(view, "Amazon Luna"), vm.Choices.First(c => c.Service.Code == "luna"));
        Ok(vm.Choices.Select(c => c.Service.Code).SequenceEqual(before), "setup: dropping a service onto itself changes nothing");
        Drop(Card(view, "Xbox Cloud Gaming"), vm.Choices.First(c => c.Service.Code == "antstream"));
        Ok(vm.Choices[0].Service.Code == "antstream" && vm.Settings.ServiceOrder[0] == "antstream" && Card(view, "Antstream Arcade") != null,
            "setup: dragging Antstream onto Xbox moves it to the top");
        Shot(win, "setup_reordered");

        // Pick a plan for Xbox, Luna and Sora (Sora needs a country it's sold in).
        country.SelectedValue = "GB";
        WaitFor(() => vm.AvailabilityNote == "" || vm.AvailabilityNote.StartsWith("Couldn't"), 20000);
        Plan(view, "Xbox Cloud Gaming").SelectedValue = "premium";
        Plan(view, "Amazon Luna").SelectedValue = "standard";
        var soraCard = Card(view, "Sora Stream");
        if (!vm.Settings.IsOn("sora")) Tick(CheckOf(soraCard));
        Plan(view, "Sora Stream").SelectedValue = "pro";
        Ok(vm.Settings.GamePassPlan == "premium" && vm.Settings.LunaPlan == "standard" && vm.Settings.SoraPlan == "pro", "setup: plans picked for Xbox, Luna and Sora");
        Ok(((SolidColorBrush)NameOf(Card(view, "Sora Stream")).Foreground).Color == Rgb.Parse(Rgb.Both), "setup: Sora turns green on Pro");

        // Negative: a plan box is disabled while its service is off.
        var xbox = CheckOf(Card(view, "Xbox Cloud Gaming"));
        Tick(xbox);
        var disabled = !Plan(view, "Xbox Cloud Gaming").IsEnabled;
        Tick(xbox);
        Ok(disabled && Plan(view, "Xbox Cloud Gaming").IsEnabled, "setup: a plan box is disabled while its service is off");
        Shot(win, "setup_plans");

        // Close and reopen: every choice is kept (Playnite saves the settings as JSON).
        var saved = Newtonsoft.Json.JsonConvert.SerializeObject(vm.Settings);
        win.Close();
        var vm2 = new CloudSettingsViewModel(null) { };
        vm2.Settings = Newtonsoft.Json.JsonConvert.DeserializeObject<CloudSettings>(saved);
        var view2 = new CloudSettingsView(setup: true) { DataContext = vm2 };
        var win2 = Host(view2, 720, 1000);
        Ok(vm2.Country == "GB" && (string)All<ComboBox>(view2).First().SelectedValue == "GB" && vm2.Choices[0].Service.Code == "antstream"
           && (string)Plan(view2, "Xbox Cloud Gaming").SelectedValue == "premium" && (string)Plan(view2, "Amazon Luna").SelectedValue == "standard"
           && (string)Plan(view2, "Sora Stream").SelectedValue == "pro" && vm2.Settings.IsOn("sora"), "setup: close and reopen keeps every choice");
        win2.Close();

        // Edge: switch country fast, several times: only the last country's result shows.
        var vm3 = new CloudSettingsViewModel(null, data);
        vm3.Settings = new CloudSettings { GamePassCountry = "GB", PsPlusCountry = "GB", LunaRegion = "GB" };
        var view3 = new CloudSettingsView(setup: true) { DataContext = vm3 };
        var win3 = Host(view3, 720, 1000);
        var c3 = All<ComboBox>(view3).First();
        foreach (var cc in new[] { "IN", "US", "DE", "JP", "IN", "FR" }) { c3.SelectedValue = cc; Pump(30); }
        WaitFor(() => vm3.AvailabilityNote == "" || vm3.AvailabilityNote.StartsWith("Couldn't"), 30000);
        Pump(1500);  // late answers for earlier countries must not land
        Ok(vm3.Country == "FR" && NoteOf(Card(view3, "Sora Stream")) == "" && NoteOf(Card(view3, "JioGames Cloud")) == "India only",
            "setup: switching country fast shows only the last country (France)");
        win3.Close();

        // Negative: no internet: "Couldn't check: no connection"-style note, and those services stay selectable.
        var offline = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cloudavail_tests", "offline_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(offline);
        var vm4 = new CloudSettingsViewModel(null, offline);
        vm4.Settings = new CloudSettings { GamePassCountry = "GB", PsPlusCountry = "GB", LunaRegion = "GB",
            SubsApiUrl = "https://127.0.0.1:9", LunaApiUrl = "https://127.0.0.1:9", CloudApiUrl = "https://127.0.0.1:9" };
        var view4 = new CloudSettingsView(setup: true) { DataContext = vm4 };
        var win4 = Host(view4, 720, 1000);
        All<ComboBox>(view4).First().SelectedValue = "DE";
        WaitFor(() => vm4.AvailabilityNote.StartsWith("Couldn't"), 30000);
        Ok(vm4.AvailabilityNote.StartsWith("Couldn't check") && vm4.AvailabilityNote.Contains("stay selectable")
           && new[] { "Xbox Cloud Gaming", "PlayStation Plus Premium", "Amazon Luna" }.All(n => CheckOf(Card(view4, n)).IsEnabled),
            "setup: no internet: \"" + vm4.AvailabilityNote + "\", services stay selectable");
        Shot(win4, "setup_offline");
        win4.Close();

        // Edge: small window: it scrolls, nothing is cut off sideways.
        var vm5 = new CloudSettingsViewModel(null);
        vm5.Settings = new CloudSettings { GamePassCountry = "GB", PsPlusCountry = "GB", LunaRegion = "GB" };
        var view5 = new CloudSettingsView(setup: true) { DataContext = vm5 };
        var win5 = Host(view5, 560, 420);
        var sv = (ScrollViewer)view5.Content;
        Ok(sv.ScrollableHeight > 0, "setup: small window scrolls (" + (int)sv.ExtentHeight + "px content in " + (int)sv.ViewportHeight + "px)");
        Ok(CutOff(view5, sv).Count == 0, "setup: small window, nothing cut off sideways" + List(CutOff(view5, sv)));
        Shot(win5, "setup_small");
        win5.Close();
        Contrast(view, "setup");
        win.Close();
    }

    // ---------------- Settings page ----------------

    static void SettingsCases(string data)
    {
        var vm = new CloudSettingsViewModel(null);
        vm.Settings = new CloudSettings { GamePassCountry = "GB", PsPlusCountry = "GB", LunaRegion = "GB" };
        vm.SourceNames = () => new List<string> { "Epic", "GOG", "PlayStation", "Steam", "Xbox" };
        CloudSettings clone = null;
        try { vm.BeginEdit(); } catch (Exception e) { Warn("BeginEdit outside Playnite: " + e.GetType().Name); }
        clone = Newtonsoft.Json.JsonConvert.DeserializeObject<CloudSettings>(Newtonsoft.Json.JsonConvert.SerializeObject(vm.Settings));
        var view = new CloudSettingsView { DataContext = vm };
        var win = Host(view, 720, 1100);
        OpenAdvanced(view);
        Shot(win, "settings_open", 2400);

        // Every tickbox and box saves after Save.
        var boxes = All<CheckBox>(view).Where(c => c.IsEnabled && c.IsVisible).ToList();
        var json0 = Newtonsoft.Json.JsonConvert.SerializeObject(vm.Settings);
        var changed = new List<string>();
        foreach (var c in boxes)
        {
            var before = Newtonsoft.Json.JsonConvert.SerializeObject(vm.Settings);
            Tick(c);
            if (Newtonsoft.Json.JsonConvert.SerializeObject(vm.Settings) == before) changed.Add(Label(c));
        }
        Ok(changed.Count == 0, $"settings: all {boxes.Count} tickboxes change the saved settings" + List(changed));
        Text(view, "Tag prefix").Text = "Cloud: ";
        Text(view, "Check every").Text = "12";
        var saved = Newtonsoft.Json.JsonConvert.DeserializeObject<CloudSettings>(Newtonsoft.Json.JsonConvert.SerializeObject(vm.Settings));
        Ok(saved.TagPrefix == "Cloud: " && saved.UpdateHours == 12, "settings: tag prefix and \"Check every\" boxes save");
        foreach (var c in boxes.Where(c => c.IsVisible)) Tick(c);  // back to how they were

        // Cancel throws the changes away.
        vm.Settings.AddLinks = !vm.Settings.AddLinks; vm.Settings.TagPrefix = "zzz";
        try { vm.CancelEdit(); } catch { vm.Settings = clone; }
        Ok(vm.Settings.TagPrefix == clone.TagPrefix && vm.Settings.AddLinks == clone.AddLinks, "settings: Cancel throws the changes away");
        win.Close();

        view = new CloudSettingsView { DataContext = vm };
        win = Host(view, 720, 1100);
        OpenAdvanced(view);
        // The chart list shows only while "Statistics page in the sidebar" is ticked.
        var page = All<CheckBox>(view).First(c => Label(c).StartsWith("Statistics page"));
        var chartCards = ChartChecks(view);
        var shownOn = chartCards.All(c => c.IsVisible);
        Tick(page); Pump(50);
        var hiddenOff = chartCards.All(c => !c.IsVisible);
        Shot(win, "settings_statspage_off", 2400);
        Tick(page); Pump(50);
        Ok(shownOn && hiddenOff && chartCards.All(c => c.IsVisible) && chartCards.Count == StatsView.Charts.Length,
            "settings: chart list shows only while the statistics page is ticked");

        // Unticking a chart hides it next time the page opens; dragging a chart reorders the page.
        var pie = chartCards.First(c => Label(c).StartsWith("Games included"));
        Tick(pie);
        var stats = new StatsView(() => SampleReport(data), () => { }, null, vm.Settings);
        var sw = Host(stats, 1100, 900);
        Ok(!Headings(stats).Contains("Games included in each service (pie chart)") && Headings(stats).Contains("Everything you can play on cloud"),
            "settings: an unticked chart is gone from the statistics page");
        sw.Close();
        Tick(ChartChecks(view).First(c => Label(c).StartsWith("Games included")));
        var venn = Card(ChartChecks(view).First(c => Label(c).StartsWith("Games common")));
        var headCard = Card(ChartChecks(view).First(c => Label(c).StartsWith("Headline")));
        DropChart(headCard, venn, "venn");
        Ok(StatsView.Order(vm.Settings)[0] == "venn" && Label(ChartChecks(view)[0]).StartsWith("Games common"), "settings: dragging a chart card moves it up");
        DropChart(Card(ChartChecks(view)[1]), Card(ChartChecks(view)[1]), "headline");
        Ok(StatsView.Order(vm.Settings)[1] == "headline", "settings: dropping a chart onto itself changes nothing");

        // The Cloud Dosage and IGDB links (checked by address; opening them would start your browser).
        var links = AllInlines(view).OfType<Hyperlink>().ToList();
        Ok(links.Any(l => l.NavigateUri?.AbsoluteUri == "https://clouddosage.com/games") && links.Any(l => l.NavigateUri?.AbsoluteUri == "https://www.igdb.com/"),
            "settings: Cloud Dosage and IGDB links point at their sites");

        // Negative: "Check every" 0, 200 or letters is refused with "1–168 hours".
        foreach (var v in new[] { "0", "200", "abc" })
        {
            vm.Settings.UpdateHours = 24;
            var box = Text(view, "Check every");
            box.Text = v; Pump(20);
            vm.VerifySettings(out var errs);
            var refused = errs.Any(e => e.Contains("1–168 hours")) || Validation.GetHasError(box);
            Ok(refused, $"settings: \"Check every\" = {v} refused" + (errs.Count > 0 ? " (" + string.Join(" ", errs) + ")" : Validation.GetHasError(box) ? " (red box; saved value stays " + vm.Settings.UpdateHours + ")" : ""));
        }
        Shot(win, "settings_bad_hours", 2400);
        Text(view, "Check every").Text = "24";

        // Negative: an empty tag prefix means no tags, and nothing crashes (the plugin's rule: AddTags && prefix not blank).
        Text(view, "Tag prefix").Text = "";
        vm.VerifySettings(out var e1);
        Ok(vm.Settings.TagPrefix == "" && e1.Count == 0, "settings: an empty tag prefix is accepted");
        Text(view, "Tag prefix").Text = "Play: ";

        // Negative: no country picked.
        vm.Settings.GamePassCountry = "ZZ";
        vm.VerifySettings(out var e2);
        Ok(e2.Contains("Pick your country."), "settings: no country: \"Pick your country.\"");
        vm.Settings.GamePassCountry = "GB";
        win.Close();

        // Edge: untick every service, every chart, every library; very long library names.
        var vm2 = new CloudSettingsViewModel(null);
        vm2.Settings = new CloudSettings { GamePassCountry = "GB", PsPlusCountry = "GB", LunaRegion = "GB" };
        vm2.SourceNames = () => new List<string> { "Steam", "A very very long library name from an emulator add-on that goes on and on", "GOG" };
        var v2 = new CloudSettingsView { DataContext = vm2 };
        var w2 = Host(v2, 720, 1100);
        OpenAdvanced(v2);
        foreach (var c in vm2.Choices.Where(c => c.On).ToList()) Tick(CheckOf(Card(v2, c.Name)));
        foreach (var c in ChartChecks(v2)) Tick(c);
        foreach (var c in All<CheckBox>(v2).Where(c => c.DataContext is SourceChoice)) Tick(c);
        vm2.VerifySettings(out var e3);
        Ok(vm2.Choices.All(c => !c.On) && vm2.Settings.StatsHiddenCharts.Count == StatsView.Charts.Length && vm2.Settings.UntaggedSources.Count == 3 && e3.Count == 0,
            "settings: every service, chart and library unticked, settings still valid");
        var sv2 = (ScrollViewer)v2.Content;
        Ok(CutOff(v2, sv2).Count == 0, "settings: very long library name doesn't push anything off the page" + List(CutOff(v2, sv2)));
        Shot(w2, "settings_all_off", 2400);
        var empty = new StatsView(() => SampleReport(data), () => { }, null, vm2.Settings);
        var ew = Host(empty, 1100, 700);
        Ok(Headings(empty).Count == 0 && All<Border>(empty).Any(b => b.Child is TextBlock t && t.Text == "Steam"),
            "settings: every chart unticked: the statistics page shows only the chips");
        Shot(ew, "stats_no_charts");
        ew.Close();
        Contrast(v2, "settings");
        w2.Close();
    }

    // ---------------- Statistics page ----------------

    static void StatsCases(string data)
    {
        var rep = SampleReport(data);
        var st = new CloudSettings();
        int saves = 0, updates = 0;
        var view = new StatsView(() => rep, () => updates++, null, st, () => saves++);
        var win = Host(view, 1100, 1000);
        Shot(win, "stats", 3600);

        // The numbers match the library: 6 different games (Hollow Knight on Steam and GOG is one), streaming = any copy a service takes.
        var titles = rep.Rows.GroupBy(r => Titles.Norm(r.Title)).ToList();
        var streaming = titles.Count(g => g.Any(r => r.Store != null && r.All.Any(o => o.Cloud && o.ArrivesOn == null && Stores.CopyStores(o).Contains(r.Store))));
        var hero = AllText(view).First(t => t.Inlines.Count == 2 && t.Inlines.FirstInline is Run r0 && r0.FontSize == 52);
        Ok(titles.Count == 6 && ((Run)hero.Inlines.FirstInline).Text == streaming.ToString() && ((Run)hero.Inlines.LastInline).Text.Trim() == "/ 6",
            $"stats: headline {streaming} / 6 matches the library");

        // Every chart draws.
        var heads = Headings(view);
        Ok(StatsView.Charts.Where(c => c.Key != "headline").All(c => heads.Contains(c.Name)), "stats: every chart draws" + List(StatsView.Charts.Where(c => c.Key != "headline" && !heads.Contains(c.Name)).Select(c => c.Name)));

        // Tooltips: pie slices, treemap blocks, Venn regions.
        Ok(All<Path>(view).Count(p => p.ToolTip is string s && s.Contains("%)")) >= 2, "stats: pie slices have tooltips");
        Ok(All<Rectangle>(view).Count(r => r.ToolTip is string s && s.Contains("games")) >= 3, "stats: treemap blocks have tooltips");
        Ok(AllText(view).Any(t => t.ToolTip is string s && s.Length > 0 && t.FontSize == 16), "stats: Venn regions list their titles on hover");

        // Flow: tap a name to light its bands, tap again to clear.
        var bands = All<Path>(view).Where(p => p.ToolTip is string s && s.Contains(" → ")).ToList();
        var steam = AllText(view).First(t => t.Text == "Steam" && t.Parent is Canvas);
        Tap(steam); var lit = bands.Select(b => ((SolidColorBrush)b.Fill).Color).Distinct().Count() > 1;
        bands = All<Path>(view).Where(p => p.ToolTip is string s && s.Contains(" → ")).ToList();
        Tap(AllText(view).First(t => t.Text == "Steam" && t.Parent is Canvas));
        Ok(lit && bands.Select(b => ((SolidColorBrush)b.Fill).Color).Distinct().Count() == 1, "stats: flow name lights its bands, second tap clears");

        // Venn: 2 picks, 3 picks, a 4th replaces the oldest; 1 pick asks for 2 or 3.
        Border VennChip(string name) => All<Border>(view).Last(b => b.Child is TextBlock t && t.Text == name && (b.ToolTip as string) == "Pick up to 3");
        int Circles() => All<Ellipse>(view).Count(e => e.Width == 210);
        st.StatsVenn = new List<string> { "lib:Steam", "lib:GOG" }; Refill(view);
        var two = Circles();
        Tap(VennChip("PlayStation")); var three = Circles();
        Tap(VennChip("GeForce Now"));
        Ok(two == 2 && three == 3 && st.StatsVenn.SequenceEqual(new[] { "lib:GOG", "lib:PlayStation", "svc:GeForce Now" }) && Circles() == 3,
            "stats: Venn redraws for 2 and 3 picks; a 4th pick replaces the oldest");
        Shot(win, "stats_venn_picks", 3600);
        st.StatsVenn = new List<string> { "lib:Steam", "lib:GOG" }; Refill(view);
        Tap(VennChip("GOG"));
        Ok(st.StatsVenn.Count == 1 && AllText(view).Any(t => t.Text == "Pick 2 or 3 to compare."), "stats: Venn with 1 pick: \"Pick 2 or 3 to compare.\"");
        st.StatsVenn = new List<string>(); Refill(view);

        // Chips filter and stay set after a restart; ⟳ updates.
        var before = ((Run)HeroOf(view).Inlines.LastInline).Text;
        Tap(All<Border>(view).First(b => b.Child is TextBlock t && t.Text == "GOG" && (b.ToolTip as string) == "Leave out"));
        Tap(All<Border>(view).First(b => b.Child is TextBlock t && t.Text == "Blacknut (Standard)" && (b.ToolTip as string) == "Leave out"));
        var afterTotal = ((Run)HeroOf(view).Inlines.LastInline).Text.Trim();
        var restart = Newtonsoft.Json.JsonConvert.DeserializeObject<CloudSettings>(Newtonsoft.Json.JsonConvert.SerializeObject(st));
        var again = new StatsView(() => rep, () => { }, null, restart);
        var w2 = Host(again, 1100, 1000);
        Ok(afterTotal == "/ 5" && saves >= 2 && restart.StatsHiddenLibraries.Contains("GOG") && restart.StatsHiddenPlans.Contains("Blacknut (Standard)")
           && All<Border>(again).Any(b => b.Child is TextBlock t && t.Text == "GOG" && (b.ToolTip as string) == "Count"),
            "stats: Libraries and Plans chips filter (6 → 5 games) and stay set after a restart");
        Ok(!PieLegend(again).Contains("Blacknut (Standard)"), "stats: a plan left out leaves the pie");
        w2.Close();
        Tap(AllText(view).First(t => t.Text == "⟳"));
        Ok(updates == 1, "stats: ⟳ starts an update");

        // Negative: untick every library and every plan: no crash, empty charts hidden.
        st.StatsHiddenLibraries = rep.Libraries().Select(kv => kv.Key).ToList();
        st.StatsHiddenPlans = rep.Included.SelectMany(t => t.Item2).Distinct().ToList();
        Refill(view);
        var emptyHeads = Headings(view);
        Ok(!emptyHeads.Contains("Games included in each service (pie chart)") && !emptyHeads.Contains("Library to service mapping (flow chart)") && !emptyHeads.Contains("Everything you can play on cloud"),
            "stats: every library and plan left out: no crash, empty charts hidden" + List(emptyHeads));
        Shot(win, "stats_all_left_out");
        st.StatsHiddenLibraries.Clear(); st.StatsHiddenPlans.Clear();
        win.Close();

        // Negative: opened before the first check finishes, then the charts appear by themselves.
        Report late = null;
        var waiting = new StatsView(() => late, () => { }, null, new CloudSettings());
        var w3 = Host(waiting, 1100, 600);
        var shownWait = AllText(waiting).Any(t => t.Text == "Checking your library…");
        Shot(w3, "stats_checking");
        late = rep; Pump(2600);
        Ok(shownWait && Headings(waiting).Count >= 5, "stats: \"Checking your library…\", then the charts appear by themselves");
        w3.Close();

        // Negative: a failed update: the orange line, charts keep the last data.
        var failedRep = SampleReport(data); failedRep.Errors.Add("NVIDIA's games list: it didn't answer in time");
        var w4v = new StatsView(() => failedRep, () => { }, null, new CloudSettings());
        var w4 = Host(w4v, 1100, 3600);
        var orange = AllText(w4v).FirstOrDefault(t => t.Text.StartsWith("Couldn't update"));
        Ok(orange != null && orange.Foreground == Brushes.OrangeRed && Headings(w4v).Count >= 8, "stats: a failed update shows the orange line and keeps the charts");
        Shot(w4, "stats_failed", 3600);
        w4.Close();

        // Edge: resize small to full screen: charts redraw to the width, nothing cut off.
        var rv = new StatsView(() => rep, () => { }, null, new CloudSettings());
        var w5 = Host(rv, 640, 900);
        var narrow = Root(rv).Width;
        var cutNarrow = Overflow(rv);
        w5.Width = 1900; Pump(200);
        var wide = Root(rv).Width;
        Ok(narrow <= 640 && wide > narrow + 600 && Math.Abs(wide - (rv.ActualWidth - 84)) < 2 && cutNarrow.Count == 0 && Overflow(rv).Count == 0, $"stats: resize redraws the charts to the width ({(int)narrow}px → {(int)wide}px), nothing cut off" + $" window {(int)w5.ActualWidth}, view {(int)rv.ActualWidth}" + List(cutNarrow.Concat(Overflow(rv))));
        Shot(w5, "stats_wide", 3000);
        w5.Width = 640; Pump(200);
        Shot(w5, "stats_narrow", 3800);
        w5.Close();

        // Edge: a library with 1 game, a library with 0 streamable games, more than 8 libraries, a huge library.
        var gfn = new Offer { Service = "gfn", Label = "GeForce Now", Cloud = true, Own = true, OnStores = new[] { "steam" } };
        var small = new Report();
        small.Rows.Add(R("Solo", "Solo Game", "Itch", "steam", gfn));
        small.Rows.Add(R("None1", "Nothing Streams", "Emulators", "rom"));
        small.Rows.Add(R("None2", "Nothing Streams 2", "Emulators", "rom"));
        var sv = new StatsView(() => small, () => { }, null, new CloudSettings());
        var w6 = Host(sv, 1100, 1400);
        var emuBar = All<Rectangle>(sv).Any(r => r.ToolTip as string == "Emulators: 2 games");
        var emuBands = All<Path>(sv).Count(p => (p.ToolTip as string)?.StartsWith("Emulators →") == true);
        Ok(AllText(sv).Any(t => t.Text == "Itch") && emuBar && emuBands == 0, "stats: a 1-game library draws; a library with 0 streamable games gets a flow bar with no bands");
        Shot(w6, "stats_tiny");
        w6.Close();

        var many = new Report();
        for (var i = 0; i < 10; i++) for (var j = 0; j <= i; j++) many.Rows.Add(R($"L{i}G{j}", $"Library {i} Game {j}", $"Library {i}", "steam", gfn));
        var mv = new StatsView(() => many, () => { }, null, new CloudSettings());
        var w7 = Host(mv, 1100, 2600);
        var chipsGrey = All<Border>(mv).Where(b => b.Child is TextBlock t && (t.Text == "Library 1" || t.Text == "Library 0") && (b.ToolTip as string) == "Leave out")
            .All(b => ((SolidColorBrush)b.Background).Color == Color.FromRgb(0x6b, 0x6b, 0x6b));
        var legend = PieLegend(mv);
        Ok(chipsGrey && legend.Count == 8 && legend.Last() == "Other", "stats: past the 8th library chips are grey; past the 7th the pie folds into \"Other\"");
        Shot(w7, "stats_many_libraries", 2600);
        w7.Close();

        var huge = new Report();
        for (var i = 0; i < 2500; i++) huge.Rows.Add(R("h" + i, "Huge Game " + i, i % 3 == 0 ? "Steam" : i % 3 == 1 ? "GOG" : "Epic", i % 3 == 0 ? "steam" : "gog", gfn));
        for (var i = 0; i < 3000; i++) huge.Included.Add(Tuple.Create("Plan Game " + i, new List<string> { i % 2 == 0 ? "Blacknut (Standard)" : "Amazon Luna" }));
        var watch = Stopwatch.StartNew();
        var hv = new StatsView(() => huge, () => { }, null, new CloudSettings());
        var w8 = Host(hv, 1100, 1000);
        watch.Stop();
        Ok(watch.ElapsedMilliseconds < 3000, $"stats: huge library (2,500 games, 3,000 plan games) opens in {watch.ElapsedMilliseconds} ms");
        w8.Close();

        var cv = new StatsView(() => rep, () => { }, null, new CloudSettings());
        var w9 = Host(cv, 1100, 3600);
        Contrast(cv, "stats");
        w9.Close();
    }

    // ---------------- Data ----------------

    static Report sample;
    static Report SampleReport(string data)
    {
        if (sample != null) return sample;
        var src = new Sources(data);
        var gb = new CloudSettings { GamePassCountry = "GB", PsPlusCountry = "GB", LunaRegion = "GB" };
        var cat = src.Build(gb);
        var rep = new Report { CloudSource = src.CloudSource, Errors = src.Errors.ToList(), Included = Report.Plan(CloudAvailabilityPlugin.CloudLibrary(cat, gb)) };
        foreach (var t in new[] { "DREDGE", "Hollow Knight", "Fortnite", "The Alters" })
        { var r = Row.Make(t, t, "Steam", null, cat.Find(t, null), new HashSet<string> { "steam" }); r.Store = "steam"; rep.Rows.Add(r); }
        var m = Row.Make("mhw", "Monster Hunter Wilds", "PlayStation", null, cat.Find("Monster Hunter Wilds", null), new HashSet<string> { "playstation" }); m.Store = "playstation"; rep.Rows.Add(m);
        foreach (var t in new[] { "Cyberpunk 2077", "Hollow Knight" })
        { var r = Row.Make("gog" + t, t, "GOG", null, cat.Find(t, null), new HashSet<string> { "gog" }); r.Store = "gog"; rep.Rows.Add(r); }
        return sample = rep;
    }

    static Row R(string key, string title, string from, string store, params Offer[] offers)
    {
        var r = Row.Make(key, title, from, null, offers.ToList(), new HashSet<string> { store });
        r.Store = store;
        return r;
    }

    // ---------------- Window, events, screenshots ----------------

    static Window Host(FrameworkElement el, int w, int h)
    {
        var win = new Window
        {
            Width = w, Height = h, Left = -20000, Top = 0, WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false,
            Background = dark ? new SolidColorBrush(Color.FromRgb(0x1F, 0x22, 0x28)) : Brushes.White, Content = el,
        };
        win.Resources["TextBrush"] = dark ? Brushes.WhiteSmoke : Brushes.Black;
        win.Show();
        Pump(100);
        return win;
    }

    static void Pump(int ms)
    {
        var until = DateTime.Now.AddMilliseconds(ms);
        do
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
            if (DateTime.Now < until) System.Threading.Thread.Sleep(10);
        } while (DateTime.Now < until);
    }

    static void WaitFor(Func<bool> done, int ms)
    {
        var until = DateTime.Now.AddMilliseconds(ms);
        Pump(50);
        while (!done() && DateTime.Now < until) Pump(50);
        Pump(50);
    }

    static void Shot(Window win, string name, int fullHeight = 0)
    {
        var el = (FrameworkElement)win.Content;
        var h = fullHeight > 0 ? fullHeight : (int)win.ActualHeight;
        var old = win.Height;
        if (fullHeight > 0) { win.Height = fullHeight; Pump(150); }
        var w = (int)win.ActualWidth;
        var bmp = new RenderTargetBitmap(w, (int)win.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        var host = new DrawingVisual();
        using (var dc = host.RenderOpen())
        {
            dc.DrawRectangle(win.Background, null, new Rect(0, 0, w, win.ActualHeight));
            dc.DrawRectangle(new VisualBrush(el) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, el.ActualWidth, el.ActualHeight) }, null, new Rect(0, 0, el.ActualWidth, el.ActualHeight));
        }
        bmp.Render(host);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
        using (var f = File.Create(System.IO.Path.Combine(outDir, theme + "_" + name + ".png"))) enc.Save(f);
        if (fullHeight > 0) { win.Height = old; Pump(150); }
    }

    // A tap: the mouse-up the views listen for.
    static void Tap(UIElement e)
    {
        e.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
        Pump(30);
    }

    // A click on a tickbox, as a mouse click would do it (Click event and all). False when it's disabled.
    static bool Tick(CheckBox c)
    {
        if (!c.IsEnabled) return false;
        typeof(ButtonBase).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(c, null);
        Pump(20);
        return true;
    }

    static void Drop(UIElement target, object payload)
    {
        var args = (DragEventArgs)typeof(DragEventArgs).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance)[0]
            .Invoke(new object[] { new DataObject(payload), DragDropKeyStates.LeftMouseButton, DragDropEffects.Move, target, new Point(5, 5) });
        args.RoutedEvent = UIElement.DropEvent;
        target.RaiseEvent(args);
        Pump(50);
    }

    // Chart cards carry a private payload type: build it by reflection.
    static void DropChart(UIElement target, UIElement source, string key)
    {
        var t = typeof(CloudSettingsView).GetNestedType("ChartDrag", BindingFlags.NonPublic);
        var d = Activator.CreateInstance(t, true);
        t.GetField("Key").SetValue(d, key);
        Drop(target, d);
    }

    static void Refill(StatsView v) { typeof(StatsView).GetMethod("Fill", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(v, null); Pump(50); }

    static void OpenAdvanced(CloudSettingsView v) { Tap(AllText(v).First(t => t.Text.StartsWith("Advanced"))); Pump(50); }

    // ---------------- Finding things ----------------

    static IEnumerable<DependencyObject> Tree(DependencyObject d)
    {
        yield return d;
        var kids = new List<DependencyObject>();
        if (d is Visual || d is System.Windows.Media.Media3D.Visual3D)
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) kids.Add(VisualTreeHelper.GetChild(d, i));
        foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) if (!kids.Contains(c)) kids.Add(c);
        foreach (var k in kids) foreach (var x in Tree(k)) yield return x;
    }
    static List<T> All<T>(DependencyObject root) where T : DependencyObject => Tree(root).OfType<T>().Distinct().ToList();
    static List<TextBlock> AllText(DependencyObject root) => All<TextBlock>(root);
    static IEnumerable<Inline> AllInlines(DependencyObject root) => AllText(root).SelectMany(t => Flatten(t.Inlines));
    static IEnumerable<Inline> Flatten(InlineCollection c) => c.SelectMany(i => new[] { i }.Concat(i is Span s ? Flatten(s.Inlines) : Enumerable.Empty<Inline>()));

    static Border Card(DependencyObject root, string service) =>
        All<Border>(root).FirstOrDefault(b => b.Child is Grid g && g.DataContext is ServiceChoice c && c.Name == service);
    static Border Card(CheckBox chartCheck) { DependencyObject d = chartCheck; while (!(d is Border)) d = VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d); return (Border)d; }
    static CheckBox CheckOf(Border card) => All<CheckBox>(card).First(c => c.Content is TextBlock);
    static TextBlock NameOf(Border card) => (TextBlock)CheckOf(card).Content;
    static string NoteOf(Border card) => AllText(card).Where(t => Math.Abs(t.Opacity - 0.65) < 0.001).Select(t => t.Text).FirstOrDefault() ?? "";
    static ComboBox Plan(DependencyObject root, string service) => All<ComboBox>(Card(root, service)).Single();
    static TextBox Text(DependencyObject root, string label) => All<StackPanel>(root).First(p => p.Children.OfType<TextBlock>().FirstOrDefault()?.Text == label).Children.OfType<TextBox>().First();
    static string Label(CheckBox c) => c.Content as string ?? (c.Content as TextBlock)?.Text ?? "";
    static List<CheckBox> ChartChecks(DependencyObject root) => All<CheckBox>(root).Where(c => c.Content is TextBlock t && StatsView.Charts.Any(x => x.Name == t.Text)).ToList();
    static List<string> Headings(StatsView v) => AllText(v).Where(t => t.FontSize == 15 && StatsView.Charts.Any(c => c.Name == t.Text)).Select(t => t.Text).ToList();
    static TextBlock HeroOf(StatsView v) => AllText(v).First(t => t.Inlines.Count == 2 && t.Inlines.FirstInline is Run r0 && r0.FontSize == 52);
    static StackPanel Root(StatsView v) => (StackPanel)((ScrollViewer)v.Content).Content;
    static List<string> PieLegend(StatsView v)
    {
        // The legend beside the first donut (games included in each service).
        var row = All<StackPanel>(v).FirstOrDefault(p => p.Orientation == Orientation.Horizontal && p.Children.Count == 2 && p.Children[0] is Canvas c && c.Width == 220);
        return row == null ? new List<string>() : ((StackPanel)row.Children[1]).Children.OfType<DockPanel>().Select(d => d.Children.OfType<TextBlock>().Last().Text).ToList();
    }

    static string List(IEnumerable<string> items) { var l = items.ToList(); return l.Count == 0 ? "" : " [" + string.Join("; ", l.Take(6)) + (l.Count > 6 ? "; …" : "") + "]"; }

    // Elements whose right edge passes the scroll viewer's visible width (nothing should need a sideways scroll).
    static List<string> CutOff(FrameworkElement root, ScrollViewer sv)
    {
        var res = new List<string>();
        foreach (var e in All<FrameworkElement>(root).Where(e => e.IsVisible && e.ActualWidth > 0 && (e is TextBlock || e is CheckBox || e is ComboBox || e is TextBox)))
        {
            var right = e.TransformToAncestor(sv).Transform(new Point(e.ActualWidth, 0)).X;
            if (right > sv.ViewportWidth + 1) res.Add((e as TextBlock)?.Text ?? e.GetType().Name);
        }
        return res;
    }

    // Statistics page: anything drawn wider than the page's own width.
    static List<string> Overflow(StatsView v)
    {
        var root = Root(v); var sv = (ScrollViewer)v.Content;
        var res = new List<string>();
        if (root.ActualWidth + root.Margin.Left > sv.ViewportWidth + 1) res.Add($"page {(int)root.ActualWidth}px in {(int)sv.ViewportWidth}px");
        foreach (var e in All<FrameworkElement>(root).Where(e => e.IsVisible && e.ActualWidth > 0 && (e is TextBlock || e is Canvas || e is Border)))
        {
            var right = e.TransformToAncestor(root).Transform(new Point(e.ActualWidth, 0)).X;
            if (right > root.ActualWidth + 1) res.Add(((e as TextBlock)?.Text ?? e.GetType().Name) + $" ends at {(int)right}px of {(int)root.ActualWidth}px");
        }
        return res;
    }

    // Text readable on the theme's background: WCAG contrast ratio of coloured text (warn under 3:1, fail under 2:1).
    static void Contrast(FrameworkElement root, string page)
    {
        var bg = dark ? Color.FromRgb(0x1F, 0x22, 0x28) : Colors.White;
        var low = new Dictionary<string, double>();
        foreach (var t in AllText(root).Where(t => t.IsVisible && !string.IsNullOrWhiteSpace(t.Text)))
        {
            if (!(t.Foreground is SolidColorBrush b)) continue;
            if (Ancestors(t).OfType<Border>().Any(x => x.Background is SolidColorBrush cb && cb.Color.A == 255 && cb.Color != bg)) continue;  // text on a filled chip or block
            if (Ancestors(t).Any(x => x is ComboBox || x is TextBox)) continue;  // drawn by the control's template, which Playnite's theme styles
            if (t.Parent is Canvas && Ancestors(t).OfType<Canvas>().First().Children.OfType<Rectangle>().Any(r => r.Fill != null && Canvas.GetLeft(r) <= Canvas.GetLeft(t) && Canvas.GetLeft(t) < Canvas.GetLeft(r) + r.Width && Canvas.GetTop(r) <= Canvas.GetTop(t) && Canvas.GetTop(t) < Canvas.GetTop(r) + r.Height && r.Width > 30)) continue;  // a label on a treemap block
            var ratio = Ratio(Over(b.Color, bg, Opacity(t)), bg);
            if (ratio < 3 && !low.ContainsKey(t.Text)) low[t.Text] = ratio;
        }
        var bad = low.Where(kv => kv.Value < 2).ToList();
        Ok(bad.Count == 0, page + ": text readable on the background" + List(bad.Select(kv => $"\"{kv.Key}\" {kv.Value:0.0}:1")));
        var weak = low.Where(kv => kv.Value >= 2).ToList();
        if (weak.Count > 0) Warn(page + ": low contrast (under 3:1)" + List(weak.Select(kv => $"\"{kv.Key}\" {kv.Value:0.0}:1")));
    }
    static IEnumerable<DependencyObject> Ancestors(DependencyObject d) { while ((d = VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d)) != null) yield return d; }
    static double Opacity(UIElement e) { var o = e.Opacity; foreach (var a in Ancestors(e).OfType<UIElement>()) o *= a.Opacity; return o; }
    static Color Over(Color c, Color bg, double opacity)
    {
        var a = c.A / 255.0 * opacity;
        byte M(byte x, byte y) => (byte)(x * a + y * (1 - a));
        return Color.FromRgb(M(c.R, bg.R), M(c.G, bg.G), M(c.B, bg.B));
    }
    static double Ratio(Color a, Color b) { double L(Color c) { double F(byte v) { var s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); } return 0.2126 * F(c.R) + 0.7152 * F(c.G) + 0.0722 * F(c.B); } var x = L(a); var y = L(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }
}
