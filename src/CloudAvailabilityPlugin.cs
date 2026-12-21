using Playnite.SDK;
using Playnite.SDK.Data;
using Playnite.SDK.Events;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace CloudAvailability
{
    // Games you own get tags and links for the cloud services that stream your copy (GeForce Now, Boosteroid, ...).
    // Subscription cloud games (Xbox Cloud Gaming, PS Plus Premium, Luna, Blacknut, ...) become this library's games.
    public class CloudAvailabilityPlugin : LibraryPlugin
    {
        private static readonly ILogger logger = LogManager.GetLogger();
        private static readonly Guid SteamLibrary = Guid.Parse("cb91dfc9-b977-43bf-8e70-55f46e410fab");
        private static readonly HashSet<Guid> OurCatalogues = new HashSet<Guid>
        {
            Guid.Parse("16a71e6a-5e20-411d-8f90-4c9b45aa8985"), // Game Pass Catalogue
            Guid.Parse("c9f55bb3-5e73-4894-bfde-bcdadc28f558"), // PS Plus Catalogue
            Guid.Parse("8e6edfad-5ea7-40e8-a7b9-7d53be7898ef"), // Amazon Luna (Cloud)
            Guid.Parse("ab027925-ad9e-4ede-ab6a-e2710053830d"), // Luna library
        };
        private static readonly Regex SteamLink = new Regex(@"store\.steampowered\.com/app/(\d+)", RegexOptions.Compiled);
        private const string LinkMark = "▶ ";  // links whose name starts with this are managed by the plugin

        private readonly string dataDir, stateFile;
        private readonly UpdateChecker updates;
        private int running, again;  // again: a forced run was asked for while one ran (settings saved mid-run)
        public volatile Report LastReport;
        public volatile string LastError;  // shown on the stats screen while there's no report

        public CloudSettingsViewModel settings { get; set; }
        private CloudSettings S => settings.Settings;

        public override Guid Id { get; } = Guid.Parse("2f7c1d0e-6a3b-4c59-9b1e-5c0a7d3e8f41");
        public override string Name => LibraryName;
        public override LibraryClient Client { get; } = null;
        public override string LibraryIcon { get; } = Path.Combine(Path.GetDirectoryName(typeof(CloudAvailabilityPlugin).Assembly.Location), "icon.png");
        private const string LibraryName = "All Cloud Games";
        private const string OldLibraryName = "Cloud Gaming";  // before 19 Dec 2026: our games move to the new name
        private const string Coming = "Coming soon", Leaving = "Leaving soon", Gone = "Not streaming any more";
        private static readonly HashSet<string> Dated = new HashSet<string> { "xbox", "playstation", "luna" };  // leaving / coming tags only for these

        public CloudAvailabilityPlugin(IPlayniteAPI api) : base(api)
        {
            dataDir = GetPluginUserDataPath();
            settings = new CloudSettingsViewModel(this, dataDir);
            settings.SourceNames = () => PlayniteApi.Database.Sources.Select(x => x.Name).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().OrderBy(n => n).ToList();
            stateFile = Path.Combine(dataDir, "state.json");
            updates = new UpdateChecker(api, dataDir, Path.GetDirectoryName(typeof(CloudAvailabilityPlugin).Assembly.Location));
            Properties = new LibraryPluginProperties { HasSettings = true };
        }

        public override ISettings GetSettings(bool firstRunSettings) => settings;
        public override UserControl GetSettingsView(bool firstRunSettings) => new CloudSettingsView { DataContext = settings };

        public override void OnApplicationStarted(OnApplicationStartedEventArgs args)
        {
            if (S.CheckForUpdates && !S.Quiet) updates.CheckInBackground();
            if (!S.SetupDone) ShowSetup();  // updates when it closes
            else UpdateInBackground(force: false);
        }

        public void ShowSetup()
        {
            var w = PlayniteApi.Dialogs.CreateWindow(new WindowCreationOptions { ShowCloseButton = true, ShowMinimizeButton = false });
            w.Title = "ALL Cloud Gaming: setup";
            w.Width = 720; w.Height = 820;
            w.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            w.Owner = PlayniteApi.Dialogs.GetCurrentAppWindow();
            settings.BeginEdit();
            var save = new Button { Content = "Save", Padding = new Thickness(24, 4, 24, 4), Margin = new Thickness(20), HorizontalAlignment = HorizontalAlignment.Right };
            var saved = false;
            save.Click += (_, __) =>
            {
                if (!settings.VerifySettings(out var errors)) { PlayniteApi.Dialogs.ShowErrorMessage(string.Join("\n", errors), "ALL Cloud Gaming"); return; }
                saved = true; w.Close();
            };
            var dock = new DockPanel();
            DockPanel.SetDock(save, Dock.Bottom);
            dock.Children.Add(save);
            dock.Children.Add(new CloudSettingsView(setup: true) { DataContext = settings });
            w.Content = dock;
            w.Closed += (_, __) =>
            {
                if (!saved) settings.CancelEdit();  // closed = keep defaults, don't ask again
                S.SetupDone = true;
                settings.EndEdit();  // saves and updates
            };
            w.Show();
        }
        public override void OnLibraryUpdated(OnLibraryUpdatedEventArgs args) { if (S.SetupDone) UpdateInBackground(force: true); }  // before setup is saved: wait for it, not the defaults

        // Update() alone adds and removes this library's games, so a Playnite library update and our own run can't both add one.
        // Returning what's there keeps Playnite from marking them uninstalled.
        public override IEnumerable<GameMetadata> GetGames(LibraryGetGamesArgs args) =>
            PlayniteApi.Database.Games.Where(g => g.PluginId == Id).Select(g => new GameMetadata { GameId = g.GameId, Name = g.Name, IsInstalled = g.IsInstalled }).ToList();

        // Play opens the first "Play on" link: the user's top-ranked service that has the game.
        public override IEnumerable<PlayController> GetPlayActions(GetPlayActionsArgs args)
        {
            if (args.Game.PluginId != Id) yield break;
            var url = (args.Game.Links ?? new ObservableCollection<Link>()).Where(l => l.Name?.StartsWith(LinkMark + "Play on ") == true).Select(l => SafeUrl(l.Url)).FirstOrDefault(u => u != null);
            if (url == null) yield break;
            yield return new AutomaticPlayController(args.Game) { Name = "Play in the browser", Type = AutomaticPlayActionType.Url, Path = url, TrackingMode = TrackingMode.Default };
        }

        // Play links come from our servers and the services' own lists. Even if one of those were tampered with, only plain https
        // to the services' own sites reaches the browser: never a file, a program, another site (phishing) or a password in the link.
        private static readonly string[] ServiceSites = { "xbox.com", "playstation.com", "geforcenow.com", "boosteroid.com", "antstream.com", "blacknut.com", "jiogames.com", "sorastream.com" };
        private static readonly HashSet<string> LunaSites = new HashSet<string>(  // every Luna country's site (our Luna API, 19 Dec 2026)
            new[] { "com", "ca", "co.uk", "de", "es", "fr", "it", "nl", "pl", "se", "com.be" }.Select(t => "luna.amazon." + t));
        private static string Https(string url) =>
            Uri.TryCreate(url ?? "", UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(u.UserInfo) && u.IsDefaultPort ? u.AbsoluteUri : null;
        public static string SafeUrl(string url) =>
            Https(url) is string s && new Uri(s).Host.ToLowerInvariant() is var h && (LunaSites.Contains(h) || ServiceSites.Any(d => h == d || h.EndsWith("." + d))) ? s : null;

        public override IEnumerable<MainMenuItem> GetMainMenuItems(GetMainMenuItemsArgs args)
        {
            const string section = "@ALL Cloud Gaming";
            yield return new MainMenuItem { MenuSection = section, Description = "Update now", Action = _ => UpdateWithProgress() };
            yield return new MainMenuItem { MenuSection = section, Description = "Remove this plugin's tags and links", Action = _ => RemoveAll() };
            yield return new MainMenuItem { MenuSection = section, Description = "Setup", Action = _ => ShowSetup() };
            yield return new MainMenuItem { MenuSection = section, Description = "Settings", Action = _ => PlayniteApi.MainView.OpenPluginSettings(Id) };
        }

        public override IEnumerable<SidebarItem> GetSidebarItems()
        {
            if (!S.ShowStatsPage) yield break;  // Playnite asks once at startup, so this applies after a restart
            yield return new SidebarItem
            {
                Title = "Cloud Games Statistics",
                Type = SiderbarItemType.View,
                Icon = new TextBlock { Text = "☁", FontSize = 22, FontFamily = new System.Windows.Media.FontFamily("Segoe UI Symbol") },
                Opened = () => new StatsView(() => LastReport, () => UpdateWithProgress(showSummary: false), () => LastError, S, () => SavePluginSettings(S)),
            };
        }

        public override IEnumerable<GameMenuItem> GetGameMenuItems(GetGameMenuItemsArgs args)
        {
            if (args.Games.Count != 1) yield break;
            var g = args.Games[0];
            var links = (g.Links ?? new ObservableCollection<Link>()).Where(l => l.Name?.StartsWith(LinkMark) == true).ToList();
            foreach (var l in links)
                if (SafeUrl(l.Url) is string url)  // anyone can add a "▶ " link: only plain https reaches the browser, never a file or program
                    yield return new GameMenuItem { MenuSection = "Where to play", Description = l.Name.Substring(LinkMark.Length), Action = _ => System.Diagnostics.Process.Start(url) };
        }

        // ---------- Update ----------

        public void UpdateInBackground(bool force) => Task.Run(() => SafeUpdate(force, null));

        private void UpdateWithProgress(bool showSummary = true)
        {
            PlayniteApi.Dialogs.ActivateGlobalProgress(p => SafeUpdate(true, p),
                new GlobalProgressOptions("ALL Cloud Gaming: checking cloud services and subscriptions…", false) { IsIndeterminate = true });
            var r = LastReport;
            if (r != null && showSummary)
                PlayniteApi.Dialogs.ShowMessage(r.Summary() + (r.Errors.Count > 0 ? "\n\nCouldn't update:\n• " + string.Join("\n• ", r.Errors) + "\n\n" + Report.Unchanged : ""), "ALL Cloud Gaming");
        }

        private void SafeUpdate(bool force, GlobalProgressActionArgs progress)
        {
            if (force) Interlocked.Exchange(ref again, 1);
            if (Interlocked.Exchange(ref running, 1) == 1) return;  // one run at a time; the running one repeats if `again` is set
            try
            {
                force = Interlocked.Exchange(ref again, 0) == 1;
                var state = LoadState();
                if (!force && LastReport != null && state.LastRun != null && DateTime.UtcNow - state.LastRun.Value < TimeSpan.FromHours(Math.Max(1, S.UpdateHours))) return;
                Update(state);
            }
            catch (Exception e)
            {
                logger.Error(e, "Where to play update failed");
                LastError = Sources.Friendly(e);
                if (!S.Quiet) PlayniteApi.Notifications.Add(new NotificationMessage("CloudAvailability_error", "ALL Cloud Gaming: the update failed: " + LastError + ". Nothing in your library was changed.", NotificationType.Error));
            }
            finally
            {
                Interlocked.Exchange(ref running, 0);
                if (Volatile.Read(ref again) == 1) UpdateInBackground(force: true);  // asked for while this one ran: the new settings apply now
            }
        }

        private void Update(State state)
        {
            var sources = new Sources(dataDir);
            var cat = sources.Build(S);
            var report = new Report { Errors = sources.Errors, CloudSource = sources.CloudSource, CatalogTitles = cat.Count };
            var db = PlayniteApi.Database;

            var games = db.Games.Where(g => g.PluginId != Id && !OurCatalogues.Contains(g.PluginId)).ToList();
            // Stores you own each title on, across duplicate copies (a Steam copy and a PlayStation copy of one game).
            var owned = new Dictionary<string, HashSet<string>>();
            string StoreOf(Game g) => g.PluginId == SteamLibrary ? "steam" : Stores.Of(g.Source?.Name, g.GameId);
            string Same(Game g) => Titles.Norm(g.Name) is var n && n.Length > 0 ? n : "id:" + g.Id;  // no letters or digits left: itself only
            foreach (var g in games)
            {
                var store = StoreOf(g);
                if (store == null) continue;
                var n = Same(g);
                if (!owned.TryGetValue(n, out var set)) owned[n] = set = new HashSet<string>();
                set.Add(store);
            }
            var none = new HashSet<string>();
            foreach (var g in games)
            {
                owned.TryGetValue(Same(g), out var mine);
                // Only services that stream your copy: subscription games are this library's own entries.
                var row = Row.Make("lib:" + g.Id, g.Name, g.Source?.Name ?? "Library", g, cat.Find(g.Name, SteamIdOf(g)).Where(o => o.Own).ToList(), mine ?? none);
                row.Store = StoreOf(g);
                report.Rows.Add(row);
            }

            foreach (var r in report.Rows)  // the user's order: links, report
            {
                r.Offers = r.Offers.OrderBy(o => S.Rank(o.Service)).ToList();
                r.Buy = r.Buy.OrderBy(o => S.Rank(o.Service)).ToList();
            }
            Seed(state);
            var wanted = CloudLibrary(cat, S);
            report.Included = Report.Plan(wanted);
            // A failed source must not take its tags off your games or empty the library: change nothing until all load.
            if (sources.Errors.Count == 0)
            {
                OnUi(() => Apply(report.Rows.Where(r => r.Game != null).ToList(), state));  // with links or tags off, this removes ours
                SyncLibrary(cat, state, wanted);
            }
            else logger.Warn("library and tags not changed: " + string.Join("; ", sources.Errors));
            Notify(report, state);
            state.LastRun = DateTime.UtcNow;
            SaveState(state);
            LastReport = report;
        }

        public static string SteamIdOf(Game g)
        {
            if (g.PluginId == SteamLibrary && Regex.IsMatch(g.GameId ?? "", @"^\d+$")) return g.GameId;
            foreach (var l in g.Links ?? new ObservableCollection<Link>())
            {
                var m = SteamLink.Match(l.Url ?? "");
                if (m.Success) return m.Groups[1].Value;
            }
            return null;
        }

        // Short tag per offer: "Play: GeForce Now", "Play: Xbox Cloud Gaming", ... plus "Leaving soon" / "Coming soon" (Xbox, PlayStation, Luna only).
        public static IEnumerable<string> TagNames(List<Offer> offers, DateTime today)
        {
            foreach (var o in offers)
            {
                var dated = Dated.Contains(o.Service);
                if (o.ArrivesOn != null) { if (dated) yield return Coming; continue; }
                yield return Service.All.FirstOrDefault(x => x.Code == o.Service && !o.Own)?.Name ?? o.Label;
                if (dated && o.LastDay != null && DateTime.TryParse(o.LastDay, out var d) && (d - today.Date).TotalDays < 30 && d >= today.Date) yield return Leaving;
            }
        }

        // The cloud games library: one game per title across subscription services (not stream-your-own), the user's order first.
        // A coming offer counts only while no service streams the game yet.
        public static Dictionary<string, List<Offer>> CloudLibrary(Catalog cat, CloudSettings s) =>
            cat.Offers.Where(o => o.Cloud && !o.Own && o.Title != null && s.IsOn(o.Service))
                .GroupBy(o => "cloud:" + Titles.Norm(o.Title))
                .ToDictionary(g => g.Key, g => (g.Any(o => o.ArrivesOn == null) ? g.Where(o => o.ArrivesOn == null) : g).OrderBy(o => s.Rank(o.Service)).ToList());

        // IGDB's summary as Playnite's HTML description, with the credit IGDB's terms ask for.
        private static string Describe(IgdbGame d) => string.IsNullOrWhiteSpace(d?.summary) ? null :
            string.Concat(d.summary.Replace("\r", "").Split(new[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries)
                .Select(p => "<p>" + System.Net.WebUtility.HtmlEncode(p.Trim()).Replace("\n", "<br>") + "</p>")) + "<p><i>Details from IGDB.com</i></p>";
        private static string Cover(IgdbGame d) => d?.cover != null && d.cover.StartsWith("https://images.igdb.com/igdb/image/upload/") ? Https(d.cover) : null;
        private static ReleaseDate? Released(IgdbGame d) =>
            DateTime.TryParseExact(d?.released ?? "", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var r)
                ? new ReleaseDate(r.Year, r.Month, r.Day) : (ReleaseDate?)null;
        private static HashSet<MetadataProperty> Props(IEnumerable<string> names) =>
            names == null ? null : new HashSet<MetadataProperty>(names.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => new MetadataNameProperty(n.Trim())));

        // Existing library games: fill only what's empty, so the user's edits and Playnite's metadata downloads stay.
        private bool Fill(Game g, IgdbGame d)
        {
            if (d == null) return false;
            var db = PlayniteApi.Database;
            var changed = false;
            void Ids(List<Guid> current, IEnumerable<string> names, Func<string, Guid> add, Action<List<Guid>> set)
            {
                var ids = (names ?? new List<string>()).Where(n => !string.IsNullOrWhiteSpace(n)).Select(add).Distinct().ToList();
                if ((current == null || current.Count == 0) && ids.Count > 0) { set(ids); changed = true; }
            }
            if (string.IsNullOrEmpty(g.Description) && Describe(d) != null) { g.Description = Describe(d); changed = true; }
            if (g.ReleaseDate == null && Released(d) != null) { g.ReleaseDate = Released(d); changed = true; }
            Ids(g.GenreIds, d.genres, n => db.Genres.Add(n).Id, v => g.GenreIds = v);
            Ids(g.DeveloperIds, d.developers, n => db.Companies.Add(n).Id, v => g.DeveloperIds = v);
            Ids(g.PublisherIds, d.publishers, n => db.Companies.Add(n).Id, v => g.PublisherIds = v);
            Ids(g.FeatureIds, d.modes, n => db.Features.Add(n).Id, v => g.FeatureIds = v);
            return changed;
        }

        // A coming game is added with "Coming soon". Games that leave every service go, unless played:
        // those stay with "Not streaming any more", so playtime isn't lost.
        private void SyncLibrary(Catalog cat, State st, Dictionary<string, List<Offer>> wanted)
        {
            var db = PlayniteApi.Database;
            var prefix = S.AddTags && (S.TagPrefix ?? "").Trim().Length > 0 ? S.TagPrefix : null;
            // ~3,450 in Dec 2026. Far more means a tampered or broken source: don't flood the library.
            if (wanted.Count > 15000) { logger.Error("cloud games library: " + wanted.Count + " games, not changed"); return; }
            List<Link> Links(List<Offer> offers) => offers.Where(o => SafeUrl(o.Url) != null).GroupBy(o => o.Service).Select(g => g.First())
                .Select(o => OurLink(st, LinkMark + (o.ArrivesOn != null ? Service.All.First(x => x.Code == o.Service).Name + " (coming soon)" : "Play on " + TagNames(new List<Offer> { o }, DateTime.Today).First()), SafeUrl(o.Url))).ToList();
            // Each service is a platform ("Blacknut", "Amazon Luna", ...), so the library can be filtered and grouped by it.
            List<string> Platforms(List<Offer> offers) => offers.Select(o => Service.All.FirstOrDefault(x => x.Code == o.Service)?.Name).Where(n => n != null).Distinct().ToList();
            List<string> Tags(List<Offer> offers) => prefix == null ? new List<string>() : TagNames(offers, DateTime.Today).Distinct().Select(t => prefix + t).Select(t => { st.OurTags.Add(t); return t; }).ToList();

            // Every database change runs on Playnite's UI thread: changed from a background thread, Playnite's own lists
            // crash ("Collection was modified"), which happened on the first big import. New games go in batches so the
            // window stays responsive; their covers download in the background and are added afterwards.
            HashSet<Guid> managed = null;
            OnUi(() => { using (db.BufferedUpdate())
            {
                managed = OurTagIds(st);
                var source = db.Sources.Add(LibraryName).Id;
                foreach (var g in db.Games.Where(x => x.PluginId == Id).ToList())
                {
                    var have = wanted.TryGetValue(g.GameId, out var offers);
                    wanted.Remove(g.GameId);
                    if (!have && g.Playtime == 0 && !g.Favorite) { db.Games.Remove(g); continue; }  // played or favourite: kept, tagged "Not streaming any more"
                    var tags = (g.TagIds ?? new List<Guid>()).Where(id => !managed.Contains(id))
                        .Concat((have ? Tags(offers) : prefix == null ? new List<string>() : new List<string> { prefix + Gone }).Select(n => OurTag(st, n))).Distinct().ToList();
                    var links = (g.Links ?? new ObservableCollection<Link>()).Where(l => !IsOurLink(st, l)).Concat(have ? Links(offers) : new List<Link>()).ToList();
                    var playable = have && offers.Any(o => o.ArrivesOn == null);
                    var filled = have && Fill(g, cat.DetailsFor(offers[0].Title));
                    var sourceId = g.Source?.Name == OldLibraryName ? source : g.SourceId;
                    var platforms = have ? Platforms(offers).Select(n => db.Platforms.Add(n).Id).ToList() : g.PlatformIds ?? new List<Guid>();
                    if (!filled && g.SourceId == sourceId && g.IsInstalled == playable && new HashSet<Guid>(platforms).SetEquals(g.PlatformIds ?? new List<Guid>()) && new HashSet<Guid>(tags).SetEquals(g.TagIds ?? new List<Guid>())
                        && links.Select(l => l.Name + l.Url).SequenceEqual((g.Links ?? new ObservableCollection<Link>()).Select(l => l.Name + l.Url))) continue;
                    g.TagIds = tags;
                    g.SourceId = sourceId;
                    g.PlatformIds = platforms;
                    g.Links = new ObservableCollection<Link>(links);
                    g.IsInstalled = playable;  // "installed" = Play works; a coming game can't be played yet
                    db.Games.Update(g);
                }
            } });
            var covers = new List<Tuple<Guid, string>>();
            foreach (var batch in wanted.Select((kv, i) => new { kv, i }).GroupBy(x => x.i / 100, x => x.kv).ToList())
                OnUi(() => { using (db.BufferedUpdate()) foreach (var kv in batch)
                {
                    var d = cat.DetailsFor(kv.Value[0].Title);
                    var added = db.ImportGame(new GameMetadata
                    {
                        GameId = kv.Key, Name = kv.Value[0].Title, Source = new MetadataNameProperty(LibraryName), IsInstalled = kv.Value[0].ArrivesOn == null,
                        Tags = new HashSet<MetadataProperty>(Tags(kv.Value).Select(t => new MetadataNameProperty(t))),
                        Links = Links(kv.Value),
                        Platforms = Props(Platforms(kv.Value)),
                        Description = Describe(d), ReleaseDate = Released(d),
                        Genres = Props(d?.genres), Developers = Props(d?.developers), Publishers = Props(d?.publishers), Features = Props(d?.modes),
                    }, this);
                    if (added != null && Cover(d) is string cover) covers.Add(Tuple.Create(added.Id, cover));
                } });
            // Our tags nobody uses any more (old "Play: Game Pass" and the like) go too. Never a tag we didn't make.
            OnUi(() => { using (db.BufferedUpdate())
            {
                var used = new HashSet<Guid>(db.Games.SelectMany(x => x.TagIds ?? new List<Guid>()));
                foreach (var id in managed.Where(id => !used.Contains(id)).ToList()) { st.OurTags.Remove(db.Tags.Get(id)?.Name); db.Tags.Remove(id); }
            } });
            AddCovers(covers);
        }

        // Covers of newly added games: downloaded here (background), added to the database on the UI thread, 20 at a time.
        private void AddCovers(List<Tuple<Guid, string>> covers)
        {
            if (covers.Count == 0) return;
            var db = PlayniteApi.Database;
            var tmp = Path.Combine(Path.GetTempPath(), "AllCloudGaming_covers");
            Directory.CreateDirectory(tmp);
            using (var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 5 * 1024 * 1024 })
                foreach (var batch in covers.Select((c, i) => new { c, i }).GroupBy(x => x.i / 20, x => x.c).ToList())
                {
                    var files = new List<Tuple<Guid, string>>();
                    foreach (var c in batch)
                    {
                        try
                        {
                            var bytes = http.GetByteArrayAsync(c.Item2).GetAwaiter().GetResult();
                            var file = Path.Combine(tmp, c.Item1 + Path.GetExtension(new Uri(c.Item2).AbsolutePath));
                            File.WriteAllBytes(file, bytes);
                            files.Add(Tuple.Create(c.Item1, file));
                        }
                        catch (Exception e) { logger.Warn(e, "cover not downloaded: " + c.Item2); }
                    }
                    OnUi(() => { using (db.BufferedUpdate()) foreach (var f in files)
                    {
                        var g = db.Games.Get(f.Item1);
                        if (g != null && string.IsNullOrEmpty(g.CoverImage)) { g.CoverImage = db.AddFile(f.Item2, g.Id); db.Games.Update(g); }
                    } });
                    foreach (var f in files) try { File.Delete(f.Item2); } catch { }
                }
        }

        // Runs a database change on Playnite's UI thread (straight away if already there, e.g. in tests or menus).
        private void OnUi(Action a)
        {
            var d = PlayniteApi.MainView?.UIDispatcher;
            if (d == null || d.CheckAccess()) a(); else d.Invoke(a);
        }

        // Your games: only our own tags and links change (see OurTagIds); everything else on the game is left as it is.
        private void Apply(List<Row> rows, State st)
        {
            var db = PlayniteApi.Database;
            var prefix = S.TagPrefix ?? "";
            var tagsOn = S.AddTags && prefix.Trim().Length > 0;
            using (db.BufferedUpdate())
            {
                var managed = OurTagIds(st);
                var untagged = new HashSet<string>(S.UntaggedSources ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
                foreach (var r in rows)
                {
                    var g = db.Games.Get(r.Game.Id);  // fresh: an edit you made during the update isn't written over
                    if (g == null) continue;
                    var changed = false;
                    var offers = untagged.Contains(g.Source?.Name ?? "") ? new List<Offer>() : r.Offers;  // removes ours from those libraries
                    {
                        var wanted = tagsOn ? TagNames(offers, DateTime.Today).Distinct().Select(n => OurTag(st, prefix + n)).ToList() : new List<Guid>();
                        foreach (var id in wanted) managed.Add(id);
                        var keep = (g.TagIds ?? new List<Guid>()).Where(id => !managed.Contains(id)).ToList();
                        var now = keep.Concat(wanted).Distinct().ToList();
                        if (!now.OrderBy(x => x).SequenceEqual((g.TagIds ?? new List<Guid>()).OrderBy(x => x))) { g.TagIds = now; changed = true; }
                    }
                    {
                        var wantedLinks = offers.Where(o => S.AddLinks && SafeUrl(o.Url) != null && o.ArrivesOn == null)
                            .Select(o => OurLink(st, LinkMark + (o.Cloud ? "Play on " + o.Label : o.Label), SafeUrl(o.Url))).ToList();
                        var old = (g.Links ?? new ObservableCollection<Link>()).ToList();
                        var kept = old.Where(l => !IsOurLink(st, l)).ToList();
                        var current = old.Where(l => IsOurLink(st, l)).Select(l => l.Name + l.Url).OrderBy(x => x);
                        if (!current.SequenceEqual(wantedLinks.Select(l => l.Name + l.Url).OrderBy(x => x)))
                        { g.Links = new ObservableCollection<Link>(kept.Concat(wantedLinks)); changed = true; }
                    }
                    if (changed) db.Games.Update(g);
                }
                // Our tags no game uses any more (prefix changed, tags off, service gone) go; never a tag we didn't make.
                var used = new HashSet<Guid>(db.Games.SelectMany(x => x.TagIds ?? new List<Guid>()));
                foreach (var id in managed.Where(id => !used.Contains(id)).ToList()) { st.OurTags.Remove(db.Tags.Get(id)?.Name); db.Tags.Remove(id); }
            }
        }

        // ---------- What is ours ----------
        // Exactly the tag and link names this add-on made, kept in state.json; never a prefix match, so your own
        // "Play: later" tag or "▶ Trailer" link is never touched. If state.json is lost, ours are left behind, never yours taken.
        private HashSet<Guid> OurTagIds(State st) =>
            new HashSet<Guid>(PlayniteApi.Database.Tags.Where(t => t.Name != null && st.OurTags.Contains(t.Name)).Select(t => t.Id));
        private Guid OurTag(State st, string name) { st.OurTags.Add(name); return PlayniteApi.Database.Tags.Add(name).Id; }
        private static Link OurLink(State st, string name, string url) { st.OurLinks.Add(name); return new Link(name, url); }
        private static bool IsOurLink(State st, Link l) => l?.Name != null && st.OurLinks.Contains(l.Name);

        // Installs from before 19 Dec 2026 didn't record theirs: take the names this add-on can make, and its "▶ " links.
        private void Seed(State st)
        {
            if (st.Seeded) return;
            var prefix = S.TagPrefix ?? "";
            if (prefix.Trim().Length > 0)
                foreach (var n in Service.All.Select(x => x.Name).Concat(new[] { "Blacknut", "Xbox Cloud", "PlayStation Cloud", "Nintendo Cloud", "GeForce Now",
                             "Boosteroid", "Sora Stream Pro", "Luna Standard", "Luna Premium", Coming, Leaving, Gone }))
                    if (PlayniteApi.Database.Tags.Any(t => t.Name == prefix + n)) st.OurTags.Add(prefix + n);
            foreach (var l in PlayniteApi.Database.Games.SelectMany(g => g.Links ?? new ObservableCollection<Link>()).Where(l => l?.Name?.StartsWith(LinkMark) == true))
                st.OurLinks.Add(l.Name);
            st.Seeded = true;
        }

        private void RemoveAll()
        {
            if (Interlocked.Exchange(ref running, 1) == 1)  // an update is changing the same tags: wait for it
            { PlayniteApi.Dialogs.ShowMessage("An update is running. Try again in a minute.", "ALL Cloud Gaming"); return; }
            try { RemoveOurs(); } finally { Interlocked.Exchange(ref running, 0); }
        }

        private void RemoveOurs()
        {
            var db = PlayniteApi.Database;
            var st = LoadState();
            Seed(st);
            using (db.BufferedUpdate())
            {
                var managed = OurTagIds(st);
                foreach (var g in db.Games.ToList())
                {
                    var tags = (g.TagIds ?? new List<Guid>()).Where(id => !managed.Contains(id)).ToList();
                    var links = (g.Links ?? new ObservableCollection<Link>()).Where(l => !IsOurLink(st, l)).ToList();
                    if (tags.Count != (g.TagIds?.Count ?? 0) || links.Count != (g.Links?.Count ?? 0))
                    {
                        g.TagIds = tags;
                        g.Links = new ObservableCollection<Link>(links);
                        db.Games.Update(g);
                    }
                }
                foreach (var id in managed) db.Tags.Remove(id);
            }
            var n = st.OurTags.Count;
            st.OurTags.Clear(); st.OurLinks.Clear();
            SaveState(st);
            PlayniteApi.Dialogs.ShowMessage("Removed the " + n + " tags and the links this add-on made. Your own tags and links were not touched.", "ALL Cloud Gaming");
        }

        // ---------- Alerts ----------

        private void Notify(Report report, State state)
        {
            var first = state.Seen.Count == 0;
            var arrived = new List<string>();
            var seen = new Dictionary<string, List<string>>();  // only games still in the library, so state.json doesn't grow forever
            foreach (var r in report.Rows)
            {
                var all = r.All.ToList();
                var keys = all.Select(o => o.Key).ToList();
                state.Seen.TryGetValue(r.Key, out var before);
                foreach (var o in Alerts.Arrived(all, before, first || before == null).Where(o => S.Alerts(o.Service)))
                    arrived.Add($"{r.Title}: {(o.ArrivesOn != null ? "coming to " + o.Label + " on " + o.ArrivesOn : "now on " + o.Label)}{(r.Buy.Contains(o) ? " (needs: " + Stores.Needs(o.Service) + ")" : "")}");
                seen[r.Key] = keys;
            }
            state.Seen = seen;
            if (arrived.Count > 0) Post("CloudAvailability_arrived", "ALL Cloud Gaming: " + arrived.Count + " new", arrived);
            report.NewThisRun = arrived;
        }

        private void Post(string id, string head, List<string> lines)
        {
            if (S.Quiet) return;  // quiet = no notifications at all; the report still shows what's new
            PlayniteApi.Notifications.Add(new NotificationMessage(id + "_" + DateTime.UtcNow.Ticks,
                head + ": " + string.Join("; ", lines.Take(6)) + (lines.Count > 6 ? $" and {lines.Count - 6} more" : ""),
                NotificationType.Info));
        }

        // ---------- State and report ----------

        public class State
        {
            public DateTime? LastRun { get; set; }
            public Dictionary<string, List<string>> Seen { get; set; } = new Dictionary<string, List<string>>();
            public HashSet<string> OurTags { get; set; } = new HashSet<string>();   // tag names this add-on made
            public HashSet<string> OurLinks { get; set; } = new HashSet<string>();  // link names this add-on made
            public bool Seeded { get; set; }
        }

        private State LoadState()
        {
            try { return File.Exists(stateFile) ? Serialization.FromJsonFile<State>(stateFile) ?? new State() : new State(); }
            catch (Exception e) { logger.Warn(e, "state unreadable, starting over"); return new State(); }
        }

        private void SaveState(State s)
        {
            Directory.CreateDirectory(dataDir);
            File.WriteAllText(stateFile + ".tmp", Serialization.ToJson(s));
            if (File.Exists(stateFile)) File.Delete(stateFile);
            File.Move(stateFile + ".tmp", stateFile);
        }

    }

    public class Row
    {
        public string Key, Title, From;
        public string Store;  // the store this library copy is from (null: a source we can't tell)
        public Game Game;
        public List<Offer> Offers = new List<Offer>();  // playable now: in a catalogue, or your copy is on a store the service accepts
        public List<Offer> Buy = new List<Offer>();     // stream-your-own services that would take a copy from another store

        public static Row Make(string key, string title, string from, Game game, List<Offer> found, ICollection<string> ownedStores)
        {
            var now = found.Where(o => !o.Own || Stores.CopyStores(o).Any(ownedStores.Contains)).ToList();
            return new Row
            {
                Key = key, Title = title, From = from, Game = game, Offers = now,
                Buy = found.Where(o => !now.Contains(o) && Stores.CopyStores(o).Length > 0).ToList(),
            };
        }
        public IEnumerable<Offer> All => Offers.Concat(Buy);
    }

    // One game you own: copies of one title on several stores merge (their stores add up), and only cloud offers available now count.
    public class OwnedGame
    {
        public string Title;
        public ICollection<string> Stores;
        public List<Offer> Cloud;
        public bool Streams(Offer o) => CloudAvailability.Stores.CopyStores(o).Any(Stores.Contains);  // with your own copy
    }

    public class Report
    {
        public List<Row> Rows = new List<Row>();
        public List<string> Errors = new List<string>();
        public List<string> NewThisRun = new List<string>();
        public string CloudSource;
        public int CatalogTitles;
        public DateTime At = DateTime.Now;

        public static string Name(Offer o)
        {
            var n = CloudAvailabilityPlugin.TagNames(new List<Offer> { o }, DateTime.Today).First();
            Rgb.Codes[n] = o.Service;
            return n;
        }

        private static List<KeyValuePair<string, int>> Tally(IEnumerable<IEnumerable<Offer>> perGame) => perGame
            .SelectMany(offers => offers.Select(Name).Distinct())
            .GroupBy(n => n).Select(g => new KeyValuePair<string, int>(g.Key, g.Count()))
            .OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).ToList();

        // Library names (Playnite sources) with how many copies each has.
        public List<KeyValuePair<string, int>> Libraries() => Rows.GroupBy(r => r.From)
            .Select(g => new KeyValuePair<string, int>(g.Key, g.Count())).OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).ToList();

        // Games you own, from the copies `include` keeps (all by default): only those copies' stores count.
        public List<OwnedGame> Owned(Func<Row, bool> include = null) => Rows.Where(r => include == null || include(r))
            .GroupBy(r => Titles.Norm(r.Title) is var n && n.Length > 0 ? n : r.Key)
            .Select(g => new OwnedGame
            {
                Title = g.First().Title,
                Stores = new HashSet<string>(g.Select(r => r.Store).Where(x => x != null)),
                Cloud = g.SelectMany(r => r.All).Where(o => o.Cloud && o.ArrivesOn == null).Distinct().ToList(),
            }).ToList();

        // Per cloud service: games you own that it streams with your copy, and games it has in a subscription (no copy needed).
        public static List<KeyValuePair<string, int>> WithYourCopy(List<OwnedGame> games) => Tally(games.Select(g => g.Cloud.Where(g.Streams)));
        public static List<KeyValuePair<string, int>> InSubscriptions(List<OwnedGame> games) => Tally(games.Select(g => g.Cloud.Where(o => !o.Own)));

        // Library copies whose own store streams somewhere, per Playnite library (shows e.g. how few GOG copies stream).
        // Highest number of streaming copies first.
        public List<Tuple<string, int, int>> ByLibrary(Func<Row, bool> include = null) => Rows.Where(r => include == null || include(r)).GroupBy(r => r.From)
            .Select(g => Tuple.Create(g.Key, g.Count(r => r.Store != null && r.All.Any(o => o.Cloud && o.ArrivesOn == null && Stores.CopyStores(o).Contains(r.Store))), g.Count()))
            .OrderByDescending(t => t.Item2).ThenByDescending(t => t.Item3).ThenBy(t => t.Item1).ToList();


        // Games your plans include (the cloud games library): title and the services that have it now.
        public List<Tuple<string, List<string>>> Included = new List<Tuple<string, List<string>>>();
        public static List<Tuple<string, List<string>>> Plan(Dictionary<string, List<Offer>> library) => library.Values
            .Where(v => v.Any(o => o.ArrivesOn == null))
            .Select(v => Tuple.Create(v[0].Title, v.Where(o => o.ArrivesOn == null).Select(Name).Distinct().ToList())).ToList();

        // Every game you can play, merged by title: the libraries you own it in, services that stream your copy, and plans that include it.
        public class Playable
        {
            public string Title;
            public HashSet<string> Libs = new HashSet<string>(), Own = new HashSet<string>(), Plan = new HashSet<string>();
            public bool Mine => Libs.Count > 0;
            public bool On(string service) => Own.Contains(service) || Plan.Contains(service);
        }
        public List<Playable> Everything(Func<Row, bool> include = null, Func<string, bool> plan = null)
        {
            var all = new Dictionary<string, Playable>();
            Playable At(string title, string key)
            {
                var k = Titles.Norm(title) is var n && n.Length > 0 ? n : key;
                if (!all.TryGetValue(k, out var p)) all[k] = p = new Playable { Title = title };
                return p;
            }
            foreach (var r in Rows.Where(r => include == null || include(r))) At(r.Title, r.Key).Libs.Add(r.From);
            foreach (var g in Owned(include)) At(g.Title, g.Title).Own.UnionWith(g.Cloud.Where(g.Streams).Select(Name).Select(Canon));
            foreach (var t in Included) At(t.Item1, t.Item1).Plan.UnionWith(t.Item2.Where(n => plan == null || plan(n)));
            return all.Values.Where(p => p.Mine || p.Plan.Count > 0).ToList();
        }

        // A plan service's stream-your-own name back to the plan's ("Sora Stream Pro" -> "Sora Stream", "PlayStation Cloud" -> "PlayStation Plus Premium"),
        // so one service is one block: its plan games and your own copies together.
        public static string Canon(string name) => Rgb.Codes.TryGetValue(name, out var code) && Service.All.FirstOrDefault(x => x.Code == code && !x.Own) is Service sv ? sv.Name : name;

        // Per library copy: the services that stream that copy (for the flow chart).
        public static List<string> StreamsCopy(Row r) => r.Store == null ? new List<string>() :
            r.All.Where(o => o.Cloud && o.ArrivesOn == null && Stores.CopyStores(o).Contains(r.Store)).Select(Name).Distinct().ToList();

        public const string Unchanged = "Nothing was changed; it tries again next time.";

        public string Summary()
        {
            var lib = Owned();
            return $"{lib.Count(g => g.Cloud.Any(g.Streams))} of {lib.Count} games you own stream on a cloud service with your copy.";
        }
    }
}
