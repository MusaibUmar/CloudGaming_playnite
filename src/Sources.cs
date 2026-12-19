using Playnite.SDK;
using Playnite.SDK.Data;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace CloudAvailability
{
    // JSON shapes (snake_case as served).
    public class CloudIndex
    {
        public string generated_at { get; set; }
        public string source { get; set; }
        public Dictionary<string, string> services { get; set; }
        public List<CloudGame> games { get; set; }
    }
    public class CloudGame
    {
        public string title { get; set; }
        public string slug { get; set; }
        public string steam { get; set; }
        public string igdb { get; set; }
        public Dictionary<string, string> on { get; set; }  // service -> play link (null = unconfirmed)
    }
    // /igdb.json from our cloud gaming API: IGDB details keyed by IGDB id (built daily on our server; the key never ships).
    public class IgdbFile
    {
        public Dictionary<string, IgdbGame> games { get; set; }
        public Dictionary<string, string> titles { get; set; }  // Xbox / PS Plus / Luna store title -> IGDB id, for games Cloud Dosage lacks
    }
    // /igdb.changes.json: the last days of changes to igdb.json, each step from one version (its SHA-256, our ETag) to the next.
    public class IgdbChanges { public string latest { get; set; } public List<IgdbStep> steps { get; set; } }
    public class IgdbStep
    {
        public string from { get; set; }
        public string to { get; set; }
        public Dictionary<string, IgdbGame> games { get; set; }
        public Dictionary<string, string> titles { get; set; }
        public List<string> del_games { get; set; }
        public List<string> del_titles { get; set; }
    }
    public class IgdbGame
    {
        public string name { get; set; }
        public List<string> genres { get; set; }
        public List<string> themes { get; set; }
        public List<string> modes { get; set; }
        public string summary { get; set; }
        public string cover { get; set; }
        public string released { get; set; }   // yyyy-MM-dd
        public List<string> developers { get; set; }
        public List<string> publishers { get; set; }
    }
    public class SubsFile
    {
        public string scraped_at { get; set; }
        public List<SubsGame> games { get; set; }
        public List<Upcoming> announced_upcoming { get; set; }  // from the official blogs, not in the store lists yet
    }
    public class Upcoming { public string title { get; set; } public string date { get; set; } public string list { get; set; } public string source { get; set; } }
    public class SubsGame
    {
        public string id { get; set; }
        public string title { get; set; }
        public string url { get; set; }
        public List<string> tiers { get; set; }
        public List<string> lists { get; set; }
        public List<string> platforms { get; set; }   // Game Pass: console | pc | cloud
        public bool streaming { get; set; }           // PS Plus: streams on PS Plus Premium
        public bool coming { get; set; }
        public string arriving_on { get; set; }
        public bool leaving { get; set; }
        public string last_day { get; set; }
        public string claim_last_day { get; set; }
    }
    public class GfnReply { public GfnData data { get; set; } }
    public class GfnData { public GfnApps apps { get; set; } }
    public class GfnApps { public GfnPage pageInfo { get; set; } public List<GfnApp> items { get; set; } }
    public class GfnPage { public string endCursor { get; set; } public bool hasNextPage { get; set; } }
    public class GfnApp { public string id { get; set; } public string title { get; set; } public List<GfnVariant> variants { get; set; } }
    public class BoostReply { public List<BoostApp> data { get; set; } public BoostMeta meta { get; set; } }
    public class BoostMeta { public int last_page { get; set; } }
    public class BoostApp { public long id { get; set; } public string name { get; set; } public List<int> platform { get; set; } }
    public class GfnVariant { public string appStore { get; set; } }
    public class SoraFile { public string generated_at { get; set; } public List<SoraGame> games { get; set; } }
    public class SoraGame
    {
        public string title { get; set; }
        public string url { get; set; }
        public string store { get; set; }      // null = Sora's own catalogue (Standard and Pro); steam | epic | battlenet = Pro, with your copy there
        public bool maintenance { get; set; }
    }
    public class LunaFile { public string last_updated { get; set; } public List<LunaGame> games { get; set; } }
    public class LunaGame
    {
        public string name { get; set; }
        public string url { get; set; }
        public string category { get; set; }   // standard | premium | claims
    }

    // Downloads with a small on-disk cache (fresh for `hours`; ETag revalidation after that; stale copy if offline).
    // What a country has, from our own APIs. Missing: service code -> why it can't be picked. Unknown: checks that failed.
    public class Availability
    {
        public Dictionary<string, string> Missing = new Dictionary<string, string>();
        public List<string> Unknown = new List<string>();
        public List<string> GamePassPlans, PsPlusPlans;  // null = unknown
        public bool PsDeluxe;                            // PS Plus top tier is Deluxe (no cloud streaming) there
        public List<string> Countries = new List<string>();  // every country our data covers (empty if a check failed)
    }
    public class ApiIndex { public Dictionary<string, ApiMarket> markets { get; set; } }
    public class ApiMarket { public List<string> plans { get; set; } }
    public class LunaHealth { public Dictionary<string, object> regions { get; set; } }

    // A check of ours failed (too few games, a broken answer): its message is already plain words.
    public class DataProblem : Exception { public DataProblem(string message) : base(message) { } }

    public class Http
    {
        private static readonly ILogger logger = LogManager.GetLogger();
        private readonly string dir;
        public Http(string dir) { this.dir = dir; }

        public static void Save(string file, string body)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file + ".tmp", body);
            if (File.Exists(file)) File.Delete(file);
            File.Move(file + ".tmp", file);
        }

        public string Get(string url, string cacheName, double hours, string postJson = null)
        {
            var file = Path.Combine(dir, cacheName);
            if (File.Exists(file) && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < TimeSpan.FromHours(hours))
                return File.ReadAllText(file);
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate };
                using (var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(40), MaxResponseContentBufferSize = 64 * 1024 * 1024 })  // largest today: igdb.json, ~8 MB
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("CloudAvailabilityPlaynite/0.1");
                    var req = new HttpRequestMessage(postJson == null ? HttpMethod.Get : HttpMethod.Post, url);
                    if (postJson != null) req.Content = new StringContent(postJson, System.Text.Encoding.UTF8, "application/json");
                    var etagFile = file + ".etag";
                    if (File.Exists(file) && File.Exists(etagFile)) req.Headers.TryAddWithoutValidation("If-None-Match", File.ReadAllText(etagFile));
                    var resp = http.SendAsync(req).GetAwaiter().GetResult();
                    if (resp.StatusCode == HttpStatusCode.NotModified && File.Exists(file))
                    {
                        File.SetLastWriteTimeUtc(file, DateTime.UtcNow);
                        return File.ReadAllText(file);
                    }
                    resp.EnsureSuccessStatusCode();
                    var body = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    var start = body.TrimStart();
                    if (!(start.StartsWith("{") || start.StartsWith("["))) throw new DataProblem("it sent a web page instead of data (a login or error page?)");
                    Save(file, body);
                    if (resp.Headers.ETag != null) File.WriteAllText(etagFile, resp.Headers.ETag.ToString());
                    return body;
                }
            }
            catch (Exception e)
            {
                logger.Warn(e, "Download failed: " + url);
                if (File.Exists(file)) return File.ReadAllText(file);  // offline: last good copy
                throw;
            }
        }
    }

    // Fills one Catalog from every source the settings turn on. Each source fails on its own (logged, listed in Errors).
    public class Sources
    {
        private static readonly ILogger logger = LogManager.GetLogger();
        private readonly Http http;
        private readonly string dir;
        public readonly List<string> Errors = new List<string>();
        public string CloudSource;   // shown in the report: where the cloud data came from and when

        public Sources(string dataDir) { dir = dataDir; http = new Http(dataDir); }

        // Playnite's serializer only works inside Playnite; tests/Check.cs swaps in Newtonsoft directly.
        public static Func<string, Type, object> JsonOverride;
        public static Func<object, string> ToJsonOverride;
        private static T Json<T>(string text) where T : class =>
            JsonOverride != null ? (T)JsonOverride(text, typeof(T)) : Serialization.FromJson<T>(text);

        public Catalog Build(CloudSettings s)
        {
            var cat = new Catalog();
            Try("Cloud services", () => AddCloud(cat, s));
            if (!s.HiddenServices.Contains("gfn")) Try("GeForce Now", () => AddGfn(cat, s));
            if (!s.HiddenServices.Contains("boosteroid")) Try("Boosteroid", () => AddBoosteroid(cat, s));
            if (s.IsOn("xbox")) Try("Xbox Cloud Gaming", () => AddXbox(cat, s));
            if (s.IsOn("playstation")) Try("PlayStation Plus Premium", () => AddPlayStation(cat, s));
            if (s.UseLuna) Try("Luna", () => AddLuna(cat, s));
            if (s.IsOn("sora")) Try("Sora Stream", () => AddSora(cat, s));
            // Details only fill in the library games: a failure here is logged, not an error that holds the library back.
            try
            {
                var f = Igdb(s);
                cat.Details = f?.games ?? cat.Details;
                foreach (var kv in f?.titles ?? new Dictionary<string, string>()) cat.SetIgdb(kv.Key, kv.Value);  // after Cloud Dosage's ids, which win
            }
            catch (Exception e) { logger.Warn(e, "IGDB details not loaded"); }
            return cat;
        }

        // igdb.json is ~8 MB but changes by a few dozen games a day. When /igdb.changes.json reaches back to our copy,
        // we patch it; the whole file downloads only when our copy is missing or older than the changes go back (14 days).
        public IgdbFile Igdb(CloudSettings s)
        {
            var api = s.CloudApiUrl.TrimEnd('/');
            var file = Path.Combine(dir, "igdb.json");
            try
            {
                var have = File.Exists(file) && File.Exists(file + ".etag") ? File.ReadAllText(file + ".etag").Trim().Replace("W/", "").Trim('"') : null;
                var ch = have == null ? null : Json<IgdbChanges>(http.Get(api + "/igdb.changes.json", "igdb.changes.json", s.UpdateHours));
                var steps = ch?.steps ?? new List<IgdbStep>();
                var i = steps.FindIndex(x => x.from == have);
                if (have != null && have == ch?.latest) File.SetLastWriteTimeUtc(file, DateTime.UtcNow);  // ours is the latest: nothing to ask for
                else if (i >= 0 && steps.Last().to == ch.latest && steps.Skip(i + 1).Select((x, k) => x.from == steps[i + k].to).All(ok => ok))
                {
                    var f = Json<IgdbFile>(File.ReadAllText(file));
                    f.games = f.games ?? new Dictionary<string, IgdbGame>();
                    f.titles = f.titles ?? new Dictionary<string, string>();
                    foreach (var x in steps.Skip(i))
                    {
                        foreach (var kv in x.games ?? new Dictionary<string, IgdbGame>()) f.games[kv.Key] = kv.Value;
                        foreach (var k in x.del_games ?? new List<string>()) f.games.Remove(k);
                        foreach (var kv in x.titles ?? new Dictionary<string, string>()) f.titles[kv.Key] = kv.Value;
                        foreach (var k in x.del_titles ?? new List<string>()) f.titles.Remove(k);
                    }
                    Http.Save(file, ToJsonOverride != null ? ToJsonOverride(f) : Serialization.ToJson(f));
                    File.WriteAllText(file + ".etag", "\"" + ch.latest + "\"");
                    return f;
                }
            }
            catch (Exception e) { logger.Warn(e, "IGDB changes not applied; the whole file downloads if it changed"); }
            return Json<IgdbFile>(http.Get(api + "/igdb.json", "igdb.json", s.UpdateHours));
        }

        // Sora Stream's own list, support.sorastream.com "In which countries is Sora Stream available?" (checked 19 Dec 2026).
        private static readonly HashSet<string> SoraCountries = new HashSet<string>(
            "AL,AT,BE,BG,HR,CZ,DK,EE,FI,FR,DE,GI,GR,IS,IT,LV,LI,LT,LU,MD,NL,NO,PL,PT,RO,SM,RS,SK,SI,ES,SE,CH,GB".Split(','));

        // Only what our data proves: services that publish no country list stay selectable.
        public Availability Availability(CloudSettings s, string cc)
        {
            var a = new Availability();
            var where = CloudSettingsViewModel.CountryName(cc);
            if (cc != "IN") a.Missing["jio"] = "India only";
            if (!SoraCountries.Contains(cc)) a.Missing["sora"] = "Not in " + where;
            try
            {
                var idx = Json<Dictionary<string, ApiIndex>>(http.Get(s.SubsApiUrl.TrimEnd('/') + "/index.json", "index.json", 24));
                ApiMarket gp = null, ps = null;
                idx?["gamepass"]?.markets?.TryGetValue(cc, out gp);
                idx?["psplus"]?.markets?.TryGetValue(cc, out ps);
                a.Countries.AddRange((idx?["gamepass"]?.markets?.Keys ?? Enumerable.Empty<string>()).Concat(idx?["psplus"]?.markets?.Keys ?? Enumerable.Empty<string>()));
                if (gp == null) { a.Missing["gamepass"] = a.Missing["xbox"] = "Not sold in " + where; a.GamePassPlans = new List<string>(); }
                else
                {
                    a.GamePassPlans = gp.plans ?? new List<string>();
                    var f = Json<SubsFile>(http.Get($"{s.SubsApiUrl.TrimEnd('/')}/gamepass/{cc}.json", $"gamepass_{cc}.json", s.UpdateHours));
                    if (!(f?.games ?? new List<SubsGame>()).Any(g => (g.platforms ?? new List<string>()).Contains("cloud"))) a.Missing["xbox"] = "No cloud gaming in " + where;
                }
                if (ps == null) { a.Missing["psplus"] = a.Missing["playstation"] = "Not sold in " + where; a.PsPlusPlans = new List<string>(); }
                else
                {
                    a.PsDeluxe = (ps.plans ?? new List<string>()).Contains("deluxe");
                    a.PsPlusPlans = (ps.plans ?? new List<string>()).Select(p => p == "deluxe" ? "premium" : p).Distinct().ToList();
                    var f = Json<SubsFile>(http.Get($"{s.SubsApiUrl.TrimEnd('/')}/psplus/{cc}.json", $"psplus_{cc}.json", s.UpdateHours));
                    if (!(f?.games ?? new List<SubsGame>()).Any(g => g.streaming)) a.Missing["playstation"] = "No cloud streaming in " + where;
                }
            }
            catch (Exception e) { logger.Warn(e, "availability: subscriptions"); a.Unknown.Add("Game Pass, PS Plus"); }
            try
            {
                var h = Json<LunaHealth>(http.Get(s.LunaApiUrl.TrimEnd('/') + "/health", "luna_health.json", 24));
                if (h?.regions != null && !h.regions.ContainsKey(cc.ToUpperInvariant())) a.Missing["luna"] = "Not in " + where;
                if (a.Countries.Count > 0) a.Countries.AddRange((h?.regions?.Keys ?? Enumerable.Empty<string>()).Where(k => k != "CLAIMS"));
            }
            catch (Exception e) { logger.Warn(e, "availability: luna"); a.Unknown.Add("Luna"); }
            return a;
        }

        private void Try(string what, Action a)
        {
            try { a(); }
            catch (Exception e) { logger.Error(e, what + " failed"); Errors.Add(what + ": " + Friendly(e)); }
        }

        // Why something failed, in words a user can act on; the full error stays in Playnite's log.
        public static string Friendly(Exception e)
        {
            while ((e is AggregateException || e is System.Reflection.TargetInvocationException) && e.InnerException != null) e = e.InnerException;
            if (e is DataProblem) return e.Message;
            if (e is System.Threading.Tasks.TaskCanceledException || e is TimeoutException) return "it didn't answer in time";
            if (e is HttpRequestException)
            {
                var m = Regex.Match(e.Message, @"\b([45]\d\d)\b");
                if (!m.Success) return "couldn't connect (offline, or blocked by a firewall?)";
                var code = int.Parse(m.Groups[1].Value);
                return code == 429 ? "too many requests for now (429)" : code >= 500 ? $"its server had a problem ({code})"
                    : code == 404 ? "the address wasn't found (404)" : $"it refused the request ({code})";
            }
            if (e is WebException || e is System.Net.Sockets.SocketException) return "couldn't connect (offline, or blocked by a firewall?)";
            if (e.GetType().Name.Contains("Json")) return "it sent data we couldn't read";
            if (e is IOException || e is UnauthorizedAccessException) return "couldn't read or save its file in the add-on's data folder";
            return e.Message;  // unexpected: the real message helps when you report it
        }

        // Our Worker's daily copy of Cloud Dosage (the key stays on GitHub, never in the plugin); a local file overrides it.
        private void AddCloud(Catalog cat, CloudSettings s)
        {
            var local = !string.IsNullOrWhiteSpace(s.CloudIndexPath);
            if (local && !File.Exists(s.CloudIndexPath)) throw new DataProblem("cloud index not found at " + s.CloudIndexPath);
            var idx = Json<CloudIndex>(local ? File.ReadAllText(s.CloudIndexPath)
                : http.Get(s.CloudApiUrl.TrimEnd('/') + "/index.json", "cloud_index.json", s.UpdateHours));
            if ((idx?.games?.Count ?? 0) < 1000) throw new DataProblem("cloud index: only " + (idx?.games?.Count ?? 0) + " games");  // ~11,800 in Dec 2026
            CloudSource = "index made " + (idx.generated_at?.Length >= 10 ? idx.generated_at.Substring(0, 10) : "?");
            var names = idx.services ?? new Dictionary<string, string>();
            foreach (var g in idx.games ?? new List<CloudGame>())
            {
                if (g.igdb != null) cat.SetIgdb(g.title, g.igdb);
                foreach (var kv in g.on ?? new Dictionary<string, string>())
                {
                    // Luna and Sora come from their own data, never Cloud Dosage's: its Sora list mixes catalogue and own-copy games.
                    if (s.HiddenServices.Contains(kv.Key) || kv.Key == "luna" || kv.Key == "sora") continue;
                    var confirmed = !string.IsNullOrEmpty(kv.Value);
                    if (!confirmed && !s.IncludeUnconfirmed) continue;
                    cat.Add(g.title, g.steam, new Offer
                    {
                        Service = kv.Key,  // stream-your-own keeps Cloud Dosage's name ("Xbox Cloud"), apart from the subscription tag ("Xbox Cloud Gaming")
                        Label = (Stores.Byo(kv.Key) ? null : Service.All.FirstOrDefault(x => x.Code == kv.Key)?.Name) ?? (names.TryGetValue(kv.Key, out var n) ? n : kv.Key),
                        Url = confirmed ? kv.Value : null, Cloud = true, Confirmed = confirmed,
                        // Xbox / PlayStation entries left after our catalogue data replaced theirs are "stream a game you own"
                        Own = Stores.Byo(kv.Key),
                    });
                }
            }
        }

        // NVIDIA's live games list (the one nvidia.com/geforce-now/games uses): every game with the stores GeForce Now streams it
        // from and its play-link id. It replaces Cloud Dosage's GeForce Now entries; if it can't load, those stay but no copy counts.
        // Their old static list (static.nvidiagrid.net) stopped at ~1,550 games and missed e.g. Marvel Rivals: don't go back to it.
        private const string GfnApi = "https://api-prod.nvidia.com/services/gfngames/v1/gameList";
        private static readonly Dictionary<string, string> GfnStores = new Dictionary<string, string>
        { ["STEAM"] = "steam", ["EPIC"] = "epic", ["XBOX"] = "xbox", ["UPLAY"] = "ubisoft", ["BATTLENET"] = "battlenet", ["EA_APP"] = "ea", ["GOG"] = "gog" };

        // The cache name carries the query's version: change "v2" whenever the query asks for other fields.
        private void AddGfn(Catalog cat, CloudSettings s)
        {
            var found = new List<KeyValuePair<string, Offer>>();
            var after = "";
            for (var page = 0; ; page++)
            {
                if (page == 40) throw new DataProblem("NVIDIA's games list: too many pages");  // 9 of 750 in Dec 2026
                var q = "{ apps(country:\"US\" language:\"en_US\" after:\"" + after + "\") { pageInfo { endCursor hasNextPage } items { id title variants { appStore } } } }";
                var apps = Json<GfnReply>(http.Get(GfnApi, "gfn_v2_" + page + ".json", s.UpdateHours, q))?.data?.apps
                           ?? throw new DataProblem("NVIDIA's games list answered without games");
                foreach (var g in apps.items ?? new List<GfnApp>())
                {
                    var stores = (g.variants ?? new List<GfnVariant>()).Select(v => GfnStores.TryGetValue(v.appStore ?? "", out var k) ? k : null)
                                 .Where(k => k != null).Distinct().ToArray();
                    if (stores.Length == 0) continue;  // NVIDIA bundles and the like: nothing you'd own
                    found.Add(new KeyValuePair<string, Offer>(g.title, new Offer
                    {
                        Service = "gfn", Label = "GeForce Now", Cloud = true, Own = true, OnStores = stores,
                        Url = Regex.IsMatch(g.id ?? "", "^[0-9a-fA-F-]{36}$") ? "https://play.geforcenow.com/games?game-id=" + g.id : null,
                    }));
                }
                if (apps.pageInfo?.hasNextPage != true) break;
                after = apps.pageInfo.endCursor ?? "";
                if (!Regex.IsMatch(after, "^[A-Za-z0-9+/=]{1,64}$")) throw new DataProblem("NVIDIA's games list: unexpected page cursor");  // it goes into the query
            }
            if (found.Count < 1000) throw new DataProblem("NVIDIA's games list: only " + found.Count + " games");  // a broken answer must not wipe GeForce Now
            cat.ReplaceService("gfn", found);
        }

        // Boosteroid's public games API: one entry per game and store ("Hollow Knight (Steam)", "Hollow Knight (Xbox)").
        // Platform ids from /applications/platforms; Wargaming (13) and launcher games like Roblox (16) need no store copy we can see.
        private const string BoostApi = "https://cloud.boosteroid.com/api/v1/public/applications?page=";
        private static readonly Dictionary<int, string> BoostStores = new Dictionary<int, string>
        { [6] = "steam", [8] = "epic", [18] = "xbox", [7] = "battlenet", [15] = "rockstar", [10] = "ea", [12] = "ubisoft" };

        private void AddBoosteroid(Catalog cat, CloudSettings s)
        {
            var found = new List<KeyValuePair<string, Offer>>();
            for (int page = 1, last = 1; page <= last; page++)
            {
                var r = Json<BoostReply>(http.Get(BoostApi + page, "boosteroid_" + page + ".json", s.UpdateHours))
                        ?? throw new DataProblem("Boosteroid's games list answered without games");
                last = Math.Min(r.meta?.last_page ?? 1, 100);  // 23 pages of 100 in Dec 2026
                foreach (var g in r.data ?? new List<BoostApp>())
                {
                    var stores = (g.platform ?? new List<int>()).Select(p => BoostStores.TryGetValue(p, out var k) ? k : null).Where(k => k != null).ToArray();
                    if (stores.Length == 0) continue;
                    found.Add(new KeyValuePair<string, Offer>(g.name, new Offer
                    {
                        Service = "boosteroid", Label = "Boosteroid", Cloud = true, Own = true, OnStores = stores,
                        Url = "https://cloud.boosteroid.com/application/" + g.id,
                    }));
                }
            }
            if (found.Count < 500) throw new DataProblem("Boosteroid's games list: only " + found.Count + " games");
            cat.ReplaceService("boosteroid", found);
        }

        // Cloud games only, as library entries (see SyncLibrary). Our data's coming lists carry no cloud flag,
        // so a coming game may never stream: it leaves the library on arrival if it doesn't.
        private const string Soon = "soon";  // ArrivesOn when no date is announced
        private void AddXbox(Catalog cat, CloudSettings s)
        {
            var cc = Code(s.GamePassCountry);
            var plan = s.XboxPlan();
            var f = Json<SubsFile>(http.Get($"{s.SubsApiUrl.TrimEnd('/')}/gamepass/{cc}.json", $"gamepass_{cc}.json", s.UpdateHours));
            if ((f?.games?.Count ?? 0) == 0) throw new DataProblem("Game Pass list for " + cc + " is empty");
            Offer New(string url) => new Offer { Service = "xbox", Label = "Xbox Cloud Gaming", Url = url, Cloud = true };
            foreach (var g in f?.games ?? new List<SubsGame>())
            {
                if (g.coming) { var o = New(g.url); o.ArrivesOn = g.arriving_on ?? Soon; cat.Add(g.title, null, o); continue; }
                // Per country and current; Cloud Dosage missed ~26% in Dec 2026. Its own Xbox entries stay as "stream a game you own".
                if (!(g.tiers ?? new List<string>()).Contains(plan) || !(g.platforms ?? new List<string>()).Contains("cloud") || !Regex.IsMatch(g.id ?? "", "^[0-9A-Z]{12}$")) continue;
                var x = New("https://www.xbox.com/play/games/" + g.id);
                x.LastDay = g.leaving ? g.last_day : null;
                cat.Add(g.title, null, x);
            }
            foreach (var u in f?.announced_upcoming ?? new List<Upcoming>())
            { var o = New(u.source); o.ArrivesOn = u.date ?? Soon; cat.Add(u.title, null, o); }
        }

        // PS Plus Premium is the only plan that streams (Deluxe countries have none: Availability greys it out).
        private void AddPlayStation(Catalog cat, CloudSettings s)
        {
            var cc = Code(s.PsPlusCountry);
            var f = Json<SubsFile>(http.Get($"{s.SubsApiUrl.TrimEnd('/')}/psplus/{cc}.json", $"psplus_{cc}.json", s.UpdateHours));
            if ((f?.games?.Count ?? 0) == 0) throw new DataProblem("PS Plus list for " + cc + " is empty");  // a whole empty list is broken; zero streaming games can be real
            Offer New(string url) => new Offer { Service = "playstation", Label = "PlayStation Plus Premium", Url = url, Cloud = true };
            foreach (var g in (f?.games ?? new List<SubsGame>()).Where(g => g.streaming))
            { var o = New(g.url); o.LastDay = g.leaving ? g.last_day : null; cat.Add(g.title, null, o); }
            foreach (var u in (f?.announced_upcoming ?? new List<Upcoming>()).Where(u => u.list != "monthly"))  // monthly games are Essential downloads
            { var o = New(u.source); o.ArrivesOn = u.date ?? Soon; cat.Add(u.title, null, o); }
        }

        // Prime and Luna Premium streams. Free claims are store keys, not streaming: our Luna plugin has them.
        private void AddLuna(Catalog cat, CloudSettings s)
        {
            var cc = Code(s.LunaRegion);
            var f = Json<LunaFile>(http.Get($"{s.LunaApiUrl.TrimEnd('/')}/games?region={cc}", $"luna_{cc}.json", s.UpdateHours));
            if ((f?.games?.Count ?? 0) == 0) throw new DataProblem("Luna list for " + cc + " is empty");
            foreach (var g in (f?.games ?? new List<LunaGame>()).Where(g => s.LunaWants(g.category)))
                cat.Add(g.name, null, new Offer { Service = "luna", Label = g.category == "premium" ? "Luna Premium" : "Luna Standard", Url = g.url, Cloud = true });
        }

        // Sora Stream's own lists (our API copies their open API daily). Catalogue games are in both plans and go in the library;
        // Pro's own-copy games only tag a copy you own on the store Sora gives for it, like GeForce Now. No Cloud Dosage data here.
        private void AddSora(Catalog cat, CloudSettings s)
        {
            var f = Json<SoraFile>(http.Get(s.CloudApiUrl.TrimEnd('/') + "/sora.json", "sora.json", s.UpdateHours));
            var games = (f?.games ?? new List<SoraGame>()).Where(g => !string.IsNullOrWhiteSpace(g.title) && (g.url ?? "").StartsWith("https://www.sorastream.com/")).ToList();
            if (games.Count(g => g.store == null) < 100) throw new DataProblem("Sora Stream's list: only " + games.Count + " games");  // a broken file must not empty Sora
            foreach (var g in games)
            {
                if (g.store == null)
                    cat.Add(g.title, null, new Offer { Service = "sora", Label = "Sora Stream", Url = g.url, Cloud = true });
                else if (s.SoraPro && Stores.Names.ContainsKey(g.store))
                    cat.Add(g.title, null, new Offer { Service = "sora", Label = "Sora Stream Pro", Url = g.url, Cloud = true, Own = true, OnStores = new[] { g.store } });
            }
        }

        // Only two-letter codes reach a URL or file name.
        private static string Code(string cc) => Regex.IsMatch(cc ?? "", "^[A-Za-z]{2}$") ? cc.ToUpperInvariant() : "US";
        private static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
