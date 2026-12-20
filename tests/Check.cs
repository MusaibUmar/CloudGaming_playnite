using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CloudAvailability;

// Unit checks for the matching and alert rules, then a live run: real cloud index + our public APIs, a sample "library".
//   tests\run.ps1
static class Check
{
    static int failed;
    static void Ok(bool c, string what) { if (!c) { failed++; Console.WriteLine("FAIL " + what); } else Console.WriteLine("ok   " + what); }

    static int Main(string[] a)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            var p = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA"), "Playnite", new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(p) ? Assembly.LoadFrom(p) : null;
        };
        Sources.JsonOverride = (text, type) => Newtonsoft.Json.JsonConvert.DeserializeObject(text, type);
        Units();
        if (a.Length > 0) Live(a[0]);
        Console.WriteLine(failed == 0 ? "\nALL PASSED" : $"\n{failed} FAILED");
        return failed == 0 ? 0 : 1;
    }

    static void Units()
    {
        var tiles = StatsView.Squarify(new List<double> { 50, 30, 15, 5 }, new System.Windows.Rect(0, 0, 600, 300));
        Ok(tiles.Count == 4 && Math.Abs(tiles.Sum(t => t.Width * t.Height) - 600 * 300) < 1 && tiles.All(t => t.Right <= 600.01 && t.Bottom <= 300.01)
            && Math.Abs(tiles[0].Width * tiles[0].Height - 0.5 * 600 * 300) < 1, "treemap tiles fill the area, sized by value");
        var mix = new Report { Included = new List<Tuple<string, List<string>>> { Tuple.Create("DREDGE", new List<string> { "Xbox Cloud Gaming" }), Tuple.Create("Tetris", new List<string> { "Blacknut" }) } };
        mix.Rows.Add(new Row { Key = "a", Title = "Dredge", From = "Steam" });
        var every = mix.Everything();
        Ok(every.Count == 2 && every.Single(g => g.Mine).Plan.Contains("Xbox Cloud Gaming") && !every.Single(g => g.Title == "Tetris").Mine, "owned and plan games merge by title");
        var sora = new Report { Included = new List<Tuple<string, List<string>>> { Tuple.Create("Plan Game", new List<string> { "Sora Stream" }) } };
        var proCopy = Row.Make("p", "Pro Game", "Steam", null, new List<Offer> { new Offer { Service = "sora", Label = "Sora Stream Pro", Cloud = true, Own = true, OnStores = new[] { "steam" } } }, new HashSet<string> { "steam" });
        proCopy.Store = "steam"; sora.Rows.Add(proCopy);
        var soraAll = sora.Everything();
        Ok(soraAll.Count(g => g.On("Sora Stream")) == 2 && !soraAll.Any(g => g.On("Sora Stream Pro")), "Sora Pro copies and Sora plan games are one service");
        Ok(Titles.Norm("DOOM Eternal - Standard Edition (PC)") == Titles.Norm("DOOM Eternal"), "edition and brackets stripped");
        Ok(Titles.Norm("Like a Dragon: Infinite Wealth PS4 & PS5") == Titles.Norm("Like a Dragon: Infinite Wealth"), "PS4 & PS5 suffix");
        Ok(Titles.Norm("Monster Sanctuary (Windows Version)") == Titles.Norm("Monster Sanctuary"), "windows version");
        Ok(Titles.Norm("Pokémon™ Legends") == "pokemonlegends", "accents and trademark");
        Ok(Titles.Norm("Dark Souls Remastered") != Titles.Norm("Dark Souls"), "remaster is a different game");
        Ok(Titles.Norm("Ori and the Will") == Titles.Norm("Ori & the Will"), "& = and");

        // Errors in plain words; our own checks keep their message.
        string F(Exception e) => Sources.Friendly(e);
        var h = typeof(System.Net.Http.HttpRequestException);
        Ok(F((Exception)Activator.CreateInstance(h, "Response status code does not indicate success: 503 (Service Unavailable).")) == "its server had a problem (503)"
           && F((Exception)Activator.CreateInstance(h, "Response status code does not indicate success: 404 (Not Found).")) == "the address wasn't found (404)"
           && F((Exception)Activator.CreateInstance(h, "An error occurred while sending the request.")).StartsWith("couldn't connect")
           && F(new AggregateException(new System.Threading.Tasks.TaskCanceledException())) == "it didn't answer in time"
           && F(new DataProblem("NVIDIA's games list: only 12 games")) == "NVIDIA's games list: only 12 games"
           && F(new Newtonsoft.Json.JsonReaderException("Unexpected character")) == "it sent data we couldn't read", "errors in plain words");

        var cat = new Catalog();
        cat.Add("Hades", "1145360", new Offer { Service = "gfn", Label = "GeForce Now", Url = "https://g", Cloud = true });
        cat.Add("Hades - Deluxe Edition", null, new Offer { Service = "luna", Label = "Luna Standard", Url = "https://x", Cloud = true });
        cat.Add("Hades II", null, new Offer { Service = "luna", Label = "Luna Standard", Cloud = true });
        var f = cat.Find("Hades", "1145360");
        Ok(f.Count == 2 && f.Any(o => o.Service == "gfn") && f.Any(o => o.Service == "luna"), "steam id + title both used");
        Ok(cat.Find("Some other name", "1145360").Count == 1, "steam id alone matches");
        Ok(cat.Find("Hades II", null).Count == 1, "sequel not confused");

        // Bring your own game: playable now only with a copy from a store the service accepts.
        Ok(Stores.Of("Steam") == "steam" && Stores.Of("EA app") == "ea" && Stores.Of("Ubisoft Connect") == "ubisoft" && Stores.Of("PlayStation") == "playstation"
           && Stores.Of("Battle.net") == "battlenet" && Stores.Of("Xbox") == "xbox" && Stores.Of("itch.io") == null, "store of a library source");
        Ok(Stores.Of("Xbox", "CONSOLE_123_Game") == "xboxconsole" && Stores.Of("Xbox", "9NBLGGH4R315") == "xbox"
           && Stores.CopyStores(new Offer { Service = "xbox" }).Contains("xboxconsole"), "Xbox console copies count for Xbox Cloud");
        var gfn = new Offer { Service = "gfn", Label = "GeForce Now", Cloud = true, Own = true, OnStores = new[] { "steam", "epic" } };
        var gp = new Offer { Service = "luna", Label = "Luna Standard", Cloud = true };
        var steamRow = Row.Make("a", "X", "Steam", null, new List<Offer> { gfn, gp }, new HashSet<string> { "steam" });
        var psRow = Row.Make("b", "X", "PlayStation", null, new List<Offer> { gfn, gp }, new HashSet<string> { "playstation" });
        Ok(steamRow.Offers.Count == 2 && steamRow.Buy.Count == 0, "Steam copy: GeForce Now playable now");
        Ok(psRow.Offers.SequenceEqual(new[] { gp }) && psRow.Buy.SequenceEqual(new[] { gfn }), "PlayStation copy: GeForce Now needs a PC copy");
        Ok(Row.Make("d", "X", "GOG", null, new List<Offer> { gfn }, new HashSet<string> { "gog" }).Offers.Count == 0, "GOG copy: not on GeForce Now unless NVIDIA lists the GOG version");
        var cat4 = new Catalog();
        cat4.Add("Cyberpunk 2077", "1091500", new Offer { Service = "gfn", Label = "GeForce Now", Url = "https://cd", Cloud = true, Own = true });  // Cloud Dosage
        cat4.Add("Gone From GFN", null, new Offer { Service = "gfn", Label = "GeForce Now", Cloud = true, Own = true });
        cat4.Add("Hollow Knight", null, new Offer { Service = "luna", Label = "Luna Standard", Cloud = true });
        Offer Official(string svc, params string[] stores) => new Offer { Service = svc, Label = svc, Cloud = true, Own = true, OnStores = stores, Url = "https://official" };
        cat4.ReplaceService("gfn", new[] {
            new KeyValuePair<string, Offer>("Cyberpunk 2077™", Official("gfn", "gog", "steam")),
            new KeyValuePair<string, Offer>("Hollow Knight", Official("gfn", "steam")),
            new KeyValuePair<string, Offer>("Hollow Knight (Xbox)", Official("gfn", "xbox")) });
        Ok(cat4.Find("Gone From GFN", null).Count == 0 && cat4.Find("Cyberpunk 2077", null).Single().Url == "https://official"
           && cat4.Find("Something else", "1091500").Single().Url == "https://official", "official list replaces Cloud Dosage's; Steam ids still match");
        Ok(cat4.Find("Hollow Knight", null).Single(o => o.Service == "gfn").OnStores.OrderBy(x => x).SequenceEqual(new[] { "steam", "xbox" })
           && cat4.Find("Hollow Knight", null).Any(o => o.Service == "luna"), "one entry per store merges into one offer; other services untouched");
        var gogOwned = new HashSet<string> { "gog" };
        bool Gfn(string t, HashSet<string> st) => Row.Make("e", t, "x", null, cat4.Find(t, null), st).Offers.Any(o => o.Service == "gfn");
        Ok(Gfn("Cyberpunk 2077", gogOwned) && !Gfn("Hollow Knight", gogOwned) && Gfn("Hollow Knight", new HashSet<string> { "steam" }),
           "GeForce Now per-game stores: GOG Cyberpunk yes, GOG Hollow Knight no, Steam Hollow Knight yes");

        var cat3 = new Catalog();
        cat3.Add("Avowed", "2457220", new Offer { Service = "xbox", Label = "Xbox Cloud", Cloud = true, Own = true });          // Cloud Dosage: stream your own
        cat3.Add("Avowed", null, new Offer { Service = "xbox", Label = "Xbox Cloud Gaming", Cloud = true, LastDay = "2026-12-20" });  // our Game Pass data
        cat3.Add("Fable", null, new Offer { Service = "xbox", Label = "Xbox Cloud Gaming", Cloud = true, ArrivesOn = "soon" });
        cat3.Add("Avowed", null, new Offer { Service = "luna", Label = "Luna Standard", Cloud = true });
        cat3.Add("Retro Game", null, new Offer { Service = "blacknut", Label = "Blacknut", Cloud = true });
        cat3.Add("Hades", null, new Offer { Service = "gfn", Label = "GeForce Now", Cloud = true, Own = true, OnStores = new[] { "steam" } });
        cat3.Add("Lego Party", null, new Offer { Service = "playstation", Label = "PlayStation Plus Premium", Cloud = true, ArrivesOn = "2026-12-22" });
        cat3.Add("LEGO Party! PS4 & PS5", null, new Offer { Service = "playstation", Label = "PlayStation Plus Premium", Cloud = true });
        Ok(cat3.Find("Avowed", "2457220").Count(o => o.Service == "xbox") == 2, "Game Pass cloud and stream-your-own Xbox both kept");
        var lib = CloudAvailabilityPlugin.CloudLibrary(cat3, new CloudSettings { HiddenServices = new List<string> { "blacknut" }, ServiceOrder = new List<string> { "luna", "xbox" } });
        Ok(lib.Keys.OrderBy(k => k).SequenceEqual(new[] { "cloud:avowed", "cloud:fable", "cloud:legoparty" }), "cloud library: subscription games only, services that are off left out: " + string.Join(", ", lib.Keys));
        Ok(lib["cloud:avowed"].Select(o => o.Service).SequenceEqual(new[] { "luna", "xbox" }), "one game for both services, the user's order first");
        Ok(lib["cloud:fable"].Single().ArrivesOn != null && lib["cloud:legoparty"].Single().ArrivesOn == null, "coming only until it streams");

        var now = new List<Offer> { new Offer { Service = "gfn", Own = true }, new Offer { Service = "boosteroid", Own = true } };
        Ok(Alerts.Arrived(now, new[] { "gfn" }, false).Single().Service == "boosteroid", "arrival found");
        Ok(Alerts.Arrived(now, null, true).Count == 0, "first run is only a baseline");
        var today = new DateTime(2026, 12, 17);
        Ok(CloudAvailabilityPlugin.SafeUrl("https://play.geforcenow.com/games?game-id=1") != null
           && new[] { "https://www.xbox.com/play/games/9NBLGGH4R315", "https://luna.amazon.co.uk/game/x", "https://luna.amazon.com.be/game/x", "https://www.sorastream.com/en-US/games/1" }
                  .All(u => CloudAvailabilityPlugin.SafeUrl(u) != null)
           && new[] { "file:///C:/Windows/System32/calc.exe", @"C:\Windows\System32\calc.exe", "javascript:alert(1)", "http://www.xbox.com/",
                      "https://user:pw@www.xbox.com/", "ms-settings:", "", null, "https://evil.example/xbox.com", "https://xbox.com.evil.net/",
                      "https://notxbox.com/", "https://luna.amazon.evil.com/", "https://www.xbox.com:8443/" }.All(u => CloudAvailabilityPlugin.SafeUrl(u) == null),
           "links: only https to the services' own sites (no files, programs, other sites, http, passwords or odd ports)");

        var tags = CloudAvailabilityPlugin.TagNames(new List<Offer> {
            new Offer { Service = "gfn", Label = "GeForce Now", Own = true, LastDay = "2026-12-20" }, new Offer { Service = "xbox", Label = "Xbox Cloud Gaming", LastDay = "2026-12-20" },
            new Offer { Service = "xbox", Label = "Xbox Cloud", Own = true },
            new Offer { Service = "playstation", Label = "PlayStation Plus Premium", ArrivesOn = "2027-01-05" }, new Offer { Service = "blacknut", Label = "Blacknut", ArrivesOn = "2027-01-05" } }, today).ToList();
        Ok(tags.SequenceEqual(new[] { "GeForce Now", "Xbox Cloud Gaming", "Leaving soon", "Xbox Cloud", "Coming soon" }), "tag names (leaving/coming: Xbox, PlayStation, Luna only): " + string.Join(", ", tags));
        var rep = new Report();
        var g1 = new Offer { Service = "gfn", Label = "GeForce Now", Cloud = true, Own = true, OnStores = new[] { "steam" } };
        rep.Rows.Add(Row.Make("3", "C", "Steam", null, new List<Offer> { g1, new Offer { Service = "luna", Label = "Luna Standard", Cloud = true } }, new HashSet<string> { "steam" }));
        rep.Rows[0].Store = "steam";
        Ok(Report.WithYourCopy(rep.Owned()).Single().Key == "GeForce Now", "library counts your own copies");
        rep.Rows.Add(Row.Make("4", "D", "Epic", null, new List<Offer> { g1, new Offer { Service = "xbox", Label = "Xbox Cloud", Cloud = true } }, new HashSet<string> { "epic" }));
        rep.Rows[1].Store = "epic";
        var copy = Report.WithYourCopy(rep.Owned()); var subs = Report.InSubscriptions(rep.Owned());
        Ok(copy.Single().Key == "GeForce Now" && copy[0].Value == 1 && subs.Select(kv => kv.Key).OrderBy(k => k).SequenceEqual(new[] { "Amazon Luna", "Xbox Cloud Gaming" }),
           "Epic copy: GeForce Now lists Steam only, so not counted; Game Pass Xbox Cloud is a subscription, not your copy");
        Rules();
    }

    // Every ownership rule, one game at a time: does it stream WITH YOUR COPY, and is it in a subscription?
    static void Rules()
    {
        bool Copy(Offer o, params string[] stores) => Report.WithYourCopy(Owned(o, stores)).Count == 1;
        bool Sub(Offer o, params string[] stores) => Report.InSubscriptions(Owned(o, stores)).Count == 1;
        var gpXbox = new Offer { Service = "xbox", Label = "Xbox Cloud", Cloud = true };               // in Game Pass (our data)
        var ownXbox = new Offer { Service = "xbox", Label = "Xbox Cloud", Cloud = true, Own = true };  // Cloud Dosage: stream your own
        var ps = new Offer { Service = "playstation", Label = "PlayStation Cloud", Cloud = true, Own = true };
        var nin = new Offer { Service = "nintendo", Label = "Nintendo Cloud", Cloud = true, Own = true };
        var boostSteam = new Offer { Service = "boosteroid", Label = "Boosteroid", Cloud = true, Own = true, OnStores = new[] { "steam", "rockstar" } };
        var boostNoId = new Offer { Service = "boosteroid", Label = "Boosteroid", Cloud = true, Own = true };  // not in Boosteroid's own list
        var gfnNotListed = new Offer { Service = "gfn", Label = "GeForce Now", Cloud = true, Own = true };
        var gfnGog = new Offer { Service = "gfn", Label = "GeForce Now", Cloud = true, Own = true, OnStores = new[] { "gog", "steam" } };
        var luna = new Offer { Service = "luna", Label = "Luna Standard", Cloud = true };

        Ok(!Copy(gpXbox, "steam") && Sub(gpXbox, "steam"), "Xbox Cloud: Game Pass game you own on Steam = subscription only, not your copy");
        Ok(Copy(gpXbox, "xbox") && Copy(ownXbox, "xboxconsole") && Copy(ownXbox, "xbox"), "Xbox Cloud: Xbox copies (PC app or console) count");
        Ok(!Copy(ownXbox, "steam", "epic", "playstation") && !Sub(ownXbox, "steam"), "Xbox Cloud stream-your-own: no other store counts");
        Ok(Copy(ps, "playstation") && !Copy(ps, "steam", "xbox", "nintendo"), "PlayStation Cloud: PlayStation copies only");
        Ok(Copy(nin, "nintendo") && !Copy(nin, "steam", "playstation", "xbox"), "Nintendo Cloud: Nintendo copies only");
        Ok(Copy(boostSteam, "steam") && Copy(boostSteam, "rockstar") && !Copy(boostSteam, "epic", "gog") && !Copy(boostNoId, "steam"), "Boosteroid: only the stores its own list gives");
        Ok(!Copy(gfnNotListed, "steam", "epic", "gog", "xbox"), "GeForce Now: a game not in NVIDIA's list never counts");
        Ok(Copy(gfnGog, "gog") && Copy(gfnGog, "steam") && !Copy(gfnGog, "epic", "battlenet", "xbox"), "GeForce Now: only the stores NVIDIA lists");
        Ok(!Copy(luna, "steam", "epic") && Sub(luna, "steam"), "Luna: a subscription catalogue, never 'your copy'");
        Ok(!Copy(gpXbox, new string[0]) && !Copy(ps), "no known store (e.g. a manually added game): nothing with your copy");

        var rep = new Report();
        var both = new HashSet<string> { "steam", "gog" };
        var hk = new Offer { Service = "gfn", Label = "GeForce Now", Cloud = true, Own = true, OnStores = new[] { "steam" } };
        rep.Rows.Add(Row.Make("s", "Hollow Knight", "Steam", null, new List<Offer> { hk }, both)); rep.Rows[0].Store = "steam";
        rep.Rows.Add(Row.Make("g", "Hollow Knight", "GOG", null, new List<Offer> { hk }, both)); rep.Rows[1].Store = "gog";
        rep.Rows.Add(Row.Make("j1", "ダーク", "Playnite", null, new List<Offer>(), new HashSet<string>()));
        rep.Rows.Add(Row.Make("j2", "ソウル", "Playnite", null, new List<Offer>(), new HashSet<string>()));
        var owned = rep.Owned();
        Ok(owned.Count == 3 && Report.WithYourCopy(owned).Single().Value == 1, "Steam + GOG copies of one game count once; titles with no Latin letters stay apart");
        var byLib = rep.ByLibrary();
        Ok(byLib[0].Item1 == "Steam" && byLib.Last().Item2 == 0, "by library: most streaming copies first");
        Ok(byLib.Single(t => t.Item1 == "Steam").Item2 == 1 && byLib.Single(t => t.Item1 == "GOG").Item2 == 0, "by library: the GOG copy doesn't stream, the Steam copy does");
        var gogOnly = rep.Owned(r => r.From == "GOG");
        Ok(gogOnly.Count == 1 && Report.WithYourCopy(gogOnly).Count == 0 && rep.ByLibrary(r => r.From == "GOG").Single().Item1 == "GOG",
           "library filter: GOG alone = Hollow Knight doesn't stream (the Steam copy isn't counted)");
        Ok(rep.Owned(r => r.From == "Steam").Count == 1 && Report.WithYourCopy(rep.Owned(r => r.From == "Steam")).Single().Value == 1, "library filter: Steam alone streams it");
        Ok(rep.Owned(r => false).Count == 0 && rep.Libraries().Count == 3, "no library picked = nothing counted; three libraries listed");
        Ok(Row.Make("w", "X", "Steam", null, new List<Offer> { gfnNotListed, boostNoId }, new HashSet<string> { "steam" }).All.Count() == 0,
           "no offer at all without proof a copy streams");
    }

    static List<OwnedGame> Owned(Offer o, string[] stores)
    {
        var rep = new Report();  // one copy per store, as Playnite would have them
        foreach (var st in stores.DefaultIfEmpty(null))
        {
            rep.Rows.Add(Row.Make("x" + st, "Game", st ?? "Playnite", null, new List<Offer> { o }, new HashSet<string>(stores)));
            rep.Rows[rep.Rows.Count - 1].Store = st;
        }
        return rep.Owned();
    }

    // Patching igdb.json from /igdb.changes.json: offline (fresh cache files), then a copy the changes don't reach (downloads whole).
    static void IgdbChanges(string dir, CloudSettings s)
    {
        Sources.ToJsonOverride = o => Newtonsoft.Json.JsonConvert.SerializeObject(o);
        var d = Path.Combine(dir, "igdb_changes_test");
        if (Directory.Exists(d)) Directory.Delete(d, true);
        Directory.CreateDirectory(d);
        void Seed(string etag)
        {
            File.WriteAllText(Path.Combine(d, "igdb.json"), "{\"games\":{\"1\":{\"name\":\"A\"},\"2\":{\"name\":\"B\"}},\"titles\":{\"x\":\"1\"}}");
            File.WriteAllText(Path.Combine(d, "igdb.json.etag"), etag);
            File.WriteAllText(Path.Combine(d, "igdb.changes.json"), "{\"latest\":\"ccc\",\"steps\":[" +
                "{\"from\":\"zzz\",\"to\":\"aaa\",\"games\":{},\"titles\":{},\"del_games\":[],\"del_titles\":[]}," +
                "{\"from\":\"aaa\",\"to\":\"bbb\",\"games\":{\"3\":{\"name\":\"C\"}},\"titles\":{},\"del_games\":[\"1\"],\"del_titles\":[]}," +
                "{\"from\":\"bbb\",\"to\":\"ccc\",\"games\":{\"2\":{\"name\":\"B2\"}},\"titles\":{\"y\":\"3\"},\"del_games\":[],\"del_titles\":[\"x\"]}]}");
        }
        Seed("W/\"aaa\"");
        var f = new Sources(d).Igdb(s);
        Ok(f.games.Count == 2 && !f.games.ContainsKey("1") && f.games["2"].name == "B2" && f.games["3"].name == "C"
           && f.titles.Count == 1 && f.titles["y"] == "3" && File.ReadAllText(Path.Combine(d, "igdb.json.etag")) == "\"ccc\"", "IGDB changes: two steps applied to our copy, nothing downloaded");
        var again = new Sources(d).Igdb(s);
        Ok(again.games.Count == 2 && again.games["2"].name == "B2", "IGDB changes: the patched copy reads back");
        Seed("\"qqq\"");
        File.SetLastWriteTimeUtc(Path.Combine(d, "igdb.json"), DateTime.UtcNow.AddDays(-2));
        Ok(new Sources(d).Igdb(s).games.Count > 10000, "IGDB changes: a copy the changes don't reach downloads the whole file");
    }

    static void Live(string dir)
    {
        var s = new CloudSettings { GamePassCountry = "GB", PsPlusCountry = "GB", LunaRegion = "GB", UpdateHours = 6 };
        // Before /clouddosage/index.json is deployed: use this PC's sync.py output if there is one (unset = the live copy)
        var localIndex = Environment.GetEnvironmentVariable("CLOUD_INDEX");
        if (!string.IsNullOrEmpty(localIndex)) s.CloudIndexPath = localIndex;
        // Before /sora.json is deployed: SORA_JSON = API_cloudgaming's data/exports/sora.json, put in the download cache as fresh.
        var localSora = Environment.GetEnvironmentVariable("SORA_JSON");
        if (!string.IsNullOrEmpty(localSora)) { Directory.CreateDirectory(dir); File.Copy(localSora, Path.Combine(dir, "sora.json"), true); File.SetLastWriteTimeUtc(Path.Combine(dir, "sora.json"), DateTime.UtcNow); }
        var src = new Sources(dir);
        var cat = src.Build(s);
        Console.WriteLine($"\nlive catalogue: {cat.Count} titles; errors: {string.Join("; ", src.Errors)}");
        Ok(src.Errors.Count == 0 && cat.Count > 8000, "all sources loaded");
        foreach (var (title, steam) in new[] { ("Cyberpunk 2077", "1091500"), ("Hollow Knight", "367520"), ("DREDGE", null), ("Monster Hunter Wilds", null),
                                               ("Fortnite", null), ("The Alters", null), ("LEGO Party!", null), ("A game that does not exist 123", null) })
        {
            var offers = cat.Find(title, steam);
            Console.WriteLine($"  {title,-32} {string.Join(" | ", offers.Select(o => o.Label + (o.LastDay != null ? " until " + o.LastDay : "") + (o.ArrivesOn != null ? " from " + o.ArrivesOn : "")))}");
        }
        Ok(cat.Find("Cyberpunk 2077", "1091500").Any(o => o.Service == "gfn"), "Cyberpunk on GeForce Now");
        bool OnGfn(string t, string store) => Row.Make("x", t, store, null, cat.Find(t, null), new HashSet<string> { store }).Offers.Any(o => o.Service == "gfn");
        Ok(OnGfn("Cyberpunk 2077", "gog") && !OnGfn("Hollow Knight", "gog") && OnGfn("Hollow Knight", "steam"), "NVIDIA store list: GOG Cyberpunk streams, GOG Hollow Knight doesn't");
        Ok(OnGfn("Marvel Rivals", "steam") && OnGfn("Hollow Knight: Silksong", "xbox") && !OnGfn("Hollow Knight: Silksong", "epic"), "NVIDIA live list: Marvel Rivals on Steam, Silksong on Xbox PC, not Epic");
        int Subs(CloudSettings x, string svc) => new Sources(dir).Build(x).Offers.Count(o => o.Service == svc && !o.Own && o.ArrivesOn == null);
        CloudSettings Gb() => new CloudSettings { GamePassCountry = "GB", PsPlusCountry = "GB", LunaRegion = "GB", UpdateHours = 6 };
        var ess = Gb(); ess.GamePassPlan = "essential"; var old = Gb(); old.GamePassPlan = "pc_game_pass"; var prime = Gb(); prime.LunaPlan = "standard";
        var ult = Subs(Gb(), "xbox");
        Console.WriteLine($"  Xbox Cloud Gaming: Ultimate {ult}, Essential {Subs(ess, "xbox")}; Luna Premium {Subs(Gb(), "luna")}, Standard {Subs(prime, "luna")}; PS Plus Premium {Subs(Gb(), "playstation")}");
        Ok(ult > 300 && Subs(ess, "xbox") < ult && Subs(old, "xbox") == ult, "Game Pass plan: Essential streams fewer; an old PC Game Pass save reads as Ultimate");
        Ok(Subs(prime, "luna") > 0 && Subs(prime, "luna") < Subs(Gb(), "luna") && Subs(Gb(), "playstation") > 100, "Luna plan filters; PS Plus Premium cloud games loaded");
        var hk = cat.DetailsFor("Hollow Knight");
        Console.WriteLine($"  IGDB details: {cat.Details.Count} games; Hollow Knight: {string.Join(", ", hk?.genres ?? new List<string>())} | {hk?.cover}");
        Ok(cat.Details.Count > 10000 && hk?.genres?.Count > 0 && hk.cover?.StartsWith("https://images.igdb.com/") == true, "IGDB details from our cloud gaming API");
        IgdbChanges(dir, s);
        var cloudLib = CloudAvailabilityPlugin.CloudLibrary(cat, s);
        Console.WriteLine($"  library games with IGDB details: {cloudLib.Count(kv => cat.DetailsFor(kv.Value[0].Title) != null)} of {cloudLib.Count}");
        foreach (var svc in new[] { "xbox", "playstation", "luna", "blacknut", "antstream", "sora" })
        {
            var mine = cloudLib.Where(kv => kv.Value.Any(o => o.Service == svc)).ToList();
            var miss = mine.Where(kv => cat.DetailsFor(kv.Value[0].Title) == null).Select(kv => kv.Value[0].Title).ToList();
            Console.WriteLine($"  IGDB {svc}: {mine.Count - miss.Count} of {mine.Count}; missing e.g. {string.Join(" | ", miss.Take(Environment.GetEnvironmentVariable("SHOW_MISSING") != null ? 60 : 6))}");
        }
        Console.WriteLine($"  cloud games library: {cloudLib.Count} games, {cloudLib.Count(kv => kv.Value[0].ArrivesOn != null)} coming");
        Ok(cloudLib.ContainsKey("cloud:avowed") && !cloudLib.Values.Any(l => l.Any(o => o.Own)), "cloud library from live data: Avowed in, no stream-your-own offers");
        // How much each rule keeps, so a silent drop (NVIDIA list renamed, ids missing) shows up here.
        var probe = new[] { "Cyberpunk 2077", "Hollow Knight", "DREDGE", "Stardew Valley", "Portal 2", "Hollow Knight: Silksong", "Marvel Rivals", "Starfield", "Forza Horizon 5" };
        var listed = probe.Count(t => cat.Find(t, null).Any(o => o.Service == "gfn" && o.OnStores != null));
        Console.WriteLine($"  GeForce Now games with NVIDIA store data: {listed} of {probe.Count(t => cat.Find(t, null).Any(o => o.Service == "gfn"))}");
        Ok(listed >= 8, "NVIDIA store list matches most well-known GeForce Now games");
        bool OnBoost(string t, string store) => Row.Make("x", t, store, null, cat.Find(t, null), new HashSet<string> { store }).Offers.Any(o => o.Service == "boosteroid");
        Console.WriteLine("  GTA V: " + string.Join(" | ", cat.Find("Grand Theft Auto V Enhanced", null).Select(o => o.Service + " " + string.Join("/", o.OnStores ?? new string[0]) + " " + o.Url)));
        Console.WriteLine("  Marvel Rivals: " + string.Join(" | ", cat.Find("Marvel Rivals", null).Select(o => o.Service + " " + o.Url)));
        Ok(OnBoost("Grand Theft Auto V Enhanced", "steam") && OnBoost("Grand Theft Auto V Enhanced", "rockstar") && OnBoost("Hollow Knight", "xbox")
           && !OnBoost("Hollow Knight", "gog") && !OnBoost("Cyberpunk 2077", "gog"), "Boosteroid's own list: GTA V on Steam and Rockstar, Hollow Knight on Xbox, no GOG");
        Ok(cat.Find("Grand Theft Auto V Enhanced", null).Single(o => o.Service == "boosteroid").Url.StartsWith("https://cloud.boosteroid.com/application/")
           && cat.Find("Marvel Rivals", null).Single(o => o.Service == "gfn").Url.StartsWith("https://play.geforcenow.com/games?game-id="), "play links from the services' own lists");
        Ok(cat.Find("A game that does not exist 123", null).Count == 0, "no false match");
        Ok(!cat.Find("Fortnite", null).Any(o => o.Label == "Amazon Luna"), "stale Cloud Dosage Luna entry replaced by our Luna data");
        Ok(cat.Find("Avowed", null).Any(o => o.Service == "xbox" && o.Url.StartsWith("https://www.xbox.com/play/games/")), "Avowed on Xbox Cloud from our Game Pass data (Cloud Dosage lacks it)");

        var off = new CloudSettings { GamePassCountry = "GB", PsPlusCountry = "GB", LunaRegion = "GB", UpdateHours = 6, UseLuna = false,
                                      HiddenServices = new List<string> { "gfn", "xbox" } };
        var cat2 = new Sources(dir).Build(off);
        Ok(!cat2.Find("Cyberpunk 2077", "1091500").Any(o => o.Service == "gfn"), "hidden GeForce Now left out");
        Ok(!cat2.Find("Avowed", null).Any(o => o.Service == "xbox"), "hidden Xbox Cloud left out");
        Ok(!cat2.Find("Fortnite", null).Any(o => o.Service.StartsWith("luna")), "Luna off = no Luna from Cloud Dosage either");

        // Sora: its own lists only. Standard = catalogue in the library; Pro adds own-copy games tagged on the right store.
        var sora = cat.Offers.Where(o => o.Service == "sora").ToList();
        var pro = new CloudSettings { GamePassCountry = "GB", PsPlusCountry = "GB", LunaRegion = "GB", UpdateHours = 6, SoraPlan = "pro" };
        var catPro = new Sources(dir).Build(pro);
        var soraOwn = catPro.Offers.Where(o => o.Service == "sora" && o.Own).ToList();
        Console.WriteLine($"  Sora: Standard {sora.Count} catalogue games; Pro adds {soraOwn.Count} own-copy ({string.Join(", ", soraOwn.GroupBy(o => o.OnStores[0]).Select(g => g.Key + " " + g.Count()))})");
        Ok(sora.Count > 400 && sora.All(o => !o.Own && o.Url.StartsWith("https://www.sorastream.com/")), "Sora Standard: its catalogue from its own API, no own-copy games");
        Ok(!cat.Find("Hollow Knight", null).Any(o => o.Service == "sora") && !cat.Find("God of War", null).Any(o => o.Service == "sora"),
           "Sora Standard: Hollow Knight and God of War (Pro own-copy) not offered, though Cloud Dosage lists them for Sora");
        bool OnSora(string t, string store) => Row.Make("x", t, store, null, catPro.Find(t, null).Where(o => o.Own).ToList(), new HashSet<string> { store }).Offers.Any(o => o.Service == "sora");
        Ok(soraOwn.Count >= 20 && OnSora("Hollow Knight", "steam") && !OnSora("Hollow Knight", "gog") && !OnSora("Hollow Knight", "epic"), "Sora Pro: Hollow Knight streams from a Steam copy only");
        Ok(CloudAvailabilityPlugin.TagNames(soraOwn.Take(1).ToList(), DateTime.Today).Single() == "Sora Stream Pro", "Sora Pro own-copy tag: Sora Stream Pro");
        var proLib = CloudAvailabilityPlugin.CloudLibrary(catPro, pro);
        Ok(proLib.Count(kv => kv.Value.Any(o => o.Service == "sora")) == CloudAvailabilityPlugin.CloudLibrary(cat, s).Count(kv => kv.Value.Any(o => o.Service == "sora")),
           "Sora Pro: same library games as Standard (own-copy games are tags, not library entries)");
        Ok(cat.Offers.Where(o => o.Service == "blacknut").All(o => o.Label == "Blacknut (Standard)"), "Blacknut shown as Blacknut (Standard)");

        var src3 = new Sources(dir);
        var gb = src3.Availability(s, "GB"); var india = src3.Availability(s, "IN"); var pk = src3.Availability(s, "PK");
        Console.WriteLine($"  GB missing: {string.Join(", ", gb.Missing.Keys)} | IN missing: {string.Join(", ", india.Missing.Keys)} | PK missing: {string.Join(", ", pk.Missing.Keys)}");
        Ok(gb.Unknown.Count == 0 && !gb.Missing.ContainsKey("gamepass") && !gb.Missing.ContainsKey("xbox") && !gb.Missing.ContainsKey("luna") && gb.Missing.ContainsKey("jio"), "GB: Game Pass, Xbox Cloud, Luna yes; Jio no");
        Ok(!india.Missing.ContainsKey("jio") && india.Missing.ContainsKey("luna"), "IN: Jio yes, Luna no");
        Ok(!gb.Missing.ContainsKey("sora") && india.Missing.ContainsKey("sora") && src3.Availability(s, "IE").Missing.ContainsKey("sora")
           && !src3.Availability(s, "DE").Missing.ContainsKey("sora"), "Sora: GB and DE yes; Ireland and India no (Sora's own country list)");
        Ok(pk.Missing.ContainsKey("gamepass") && pk.Missing.ContainsKey("psplus") && !pk.Missing.ContainsKey("gfn"), "PK: no Game Pass or PS Plus; GeForce Now not blocked (no data)");
        Ok(gb.Countries.Distinct().Count() >= 80 && gb.Countries.Contains("SE") && !gb.Countries.Contains("CLAIMS") && !gb.Countries.Contains("PK"), "country list from our data: " + gb.Countries.Distinct().Count());
        Ok(gb.GamePassPlans.Contains("ultimate") && gb.PsPlusPlans.Contains("premium"), "GB plans known");

        var order = new CloudSettings { ServiceOrder = new List<string> { "boosteroid", "luna" } };
        var ranked = new[] { "gfn", "xbox", "luna", "boosteroid" }.OrderBy(order.Rank).ToList();
        Ok(ranked.SequenceEqual(new[] { "boosteroid", "luna", "xbox", "gfn" }), "user order first, then the default order");
    }
}
