using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CloudAvailability
{
    // One place a game can be played: a cloud service, or a subscription in the user's country and plan.
    public class Offer
    {
        public string Service;     // gfn, xbox, playstation, luna, ... (Cloud Dosage codes)
        public string Title;       // the title the source gave (set by Catalog.Add)
        public string Label;       // what the user reads: "GeForce Now", "Game Pass", "PS Plus Extra", ...
        public string Url;         // play or store link; null when the source has none
        public string LastDay;     // yyyy-MM-dd: last day on the service (leaving) or to claim; null = no end known
        public string ArrivesOn;   // yyyy-MM-dd: announced, not there yet
        public bool Cloud;         // a streaming service (vs a subscription catalogue)
        public bool Confirmed = true; // Cloud Dosage: false when it gave no link (often out of date)
        public bool Own;           // streams a copy you own (GeForce Now, Boosteroid, Xbox/PS/Nintendo "stream your own"), not a catalogue
        public string[] OnStores;  // GeForce Now / Boosteroid: the stores the service's own list gives for this game; null = not in it

        public string Key => Service + (Own ? "" : "+sub") + (ArrivesOn != null ? "@soon" : "");  // Xbox / PlayStation: in a subscription and stream-your-own are two offers
    }

    // Normalised titles, so "DOOM Eternal - Standard Edition (PC)" and "DOOM Eternal" match.
    public static class Titles
    {
        private static readonly Regex Brackets = new Regex(@"[\(\[][^\)\]]*[\)\]]", RegexOptions.Compiled);
        private static readonly Regex Suffix = new Regex(
            @"(\s*[-:–—]\s*|\s+)(standard|digital|deluxe|gold|ultimate|complete|definitive|premium|special|launch|anniversary|game of the year|goty|enhanced|director'?s cut)( edition)?$" +
            @"|(\s*[-:–—]\s*|\s+)(for windows( 10)?|windows( 10)? edition|windows version|pc edition|ps4 (&|and) ps5|ps4|ps5|xbox series x\|?s|xbox one|cross-gen bundle|cross-gen edition)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static string Norm(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return "";
            var t = title.Replace('’', '\'').Replace("™", "").Replace("®", "").Replace("©", "").Trim();
            t = Brackets.Replace(t, " ").Trim();
            for (var i = 0; i < 3; i++)  // "X - Deluxe Edition PS4 & PS5": strip a few suffixes in turn
            {
                var s = Suffix.Replace(t, "").Trim();
                if (s == t || s.Length == 0) break;
                t = s;
            }
            var sb = new StringBuilder();
            foreach (var c in t.Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
                else if (c == '&') sb.Append("and");
            }
            return sb.ToString();
        }
    }

    // Every offer we know, findable by Steam app id (exact) or by normalised title.
    public class Catalog
    {
        private readonly Dictionary<string, List<Offer>> bySteam = new Dictionary<string, List<Offer>>();
        private readonly Dictionary<string, List<Offer>> byTitle = new Dictionary<string, List<Offer>>();
        private readonly Dictionary<string, HashSet<string>> steamIds = new Dictionary<string, HashSet<string>>();  // title -> Steam ids seen

        public void Add(string title, string steamId, Offer offer)
        {
            offer.Title = offer.Title ?? title;
            var n = Titles.Norm(title);
            if (n.Length > 0) Put(byTitle, n, offer);
            if (!string.IsNullOrEmpty(steamId))
            {
                Put(bySteam, steamId, offer);
                if (n.Length > 0) { if (!steamIds.TryGetValue(n, out var ids)) steamIds[n] = ids = new HashSet<string>(); ids.Add(steamId); }
            }
        }

        // Like Add, but replaces a cloud offer for the same service already there (our per-country data beats Cloud Dosage's).
        private static void Put(Dictionary<string, List<Offer>> d, string k, Offer o)
        {
            if (!d.TryGetValue(k, out var l)) d[k] = l = new List<Offer>();
            if (!l.Any(x => x.Key == o.Key)) l.Add(o);  // one offer per service (editions collapse onto one title)
        }

        // A Steam id match wins per service; the title fills in services the id lookup didn't have.
        public List<Offer> Find(string title, string steamId)
        {
            var found = new List<Offer>();
            if (!string.IsNullOrEmpty(steamId) && bySteam.TryGetValue(steamId, out var s)) found.AddRange(s);
            var n = Titles.Norm(title);
            if (n.Length > 0 && byTitle.TryGetValue(n, out var t))
                foreach (var o in t)
                    if (!found.Any(f => f.Key == o.Key)) found.Add(o);
            return found;
        }

        // The service's own list replaces every offer it had from elsewhere (Cloud Dosage): its games, its stores, its links.
        // Entries whose titles normalise alike (one per store: "X (Steam)", "X (Xbox)") merge into one offer with every store.
        // Steam ids other sources gave a title keep pointing at it, so Steam copies still match by id.
        public void ReplaceService(string service, IEnumerable<KeyValuePair<string, Offer>> official)
        {
            foreach (var l in byTitle.Values.Concat(bySteam.Values)) l.RemoveAll(o => o.Service == service);
            foreach (var g in official.Where(kv => Titles.Norm(kv.Key).Length > 0).GroupBy(kv => Titles.Norm(kv.Key)))
            {
                var o = g.First().Value;
                o.OnStores = g.SelectMany(kv => kv.Value.OnStores ?? new string[0]).Distinct().ToArray();
                Put(byTitle, g.Key, o);
                if (steamIds.TryGetValue(g.Key, out var ids)) foreach (var id in ids) Put(bySteam, id, o);
            }
        }

        public int Count => byTitle.Count;

        // IGDB details for a title, through Cloud Dosage's IGDB ids (Xbox, PlayStation and Luna games match by title).
        private readonly Dictionary<string, string> igdbIds = new Dictionary<string, string>();
        public Dictionary<string, IgdbGame> Details = new Dictionary<string, IgdbGame>();
        public void SetIgdb(string title, string id) { var n = Titles.Norm(title); if (n.Length > 0 && !igdbIds.ContainsKey(n)) igdbIds[n] = id; }
        public IgdbGame DetailsFor(string title) => igdbIds.TryGetValue(Titles.Norm(title), out var id) && Details.TryGetValue(id, out var d) ? d : null;
        public IEnumerable<Offer> Offers => byTitle.Values.SelectMany(l => l).Distinct();
    }

    // Which store a library copy is from, and which stores each bring-your-own-game service accepts.
    public static class Stores
    {
        public static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        {
            ["steam"] = "Steam", ["epic"] = "Epic", ["ubisoft"] = "Ubisoft", ["ea"] = "EA", ["gog"] = "GOG", ["xbox"] = "Xbox",
            ["battlenet"] = "Battle.net", ["playstation"] = "PlayStation", ["nintendo"] = "Nintendo", ["rockstar"] = "Rockstar",
        };

        // Services that stream a copy you own, as opposed to their own catalogue.
        public static bool Byo(string service) =>
            service == "gfn" || service == "boosteroid" || service == "xbox" || service == "playstation" || service == "nintendo";

        // The stores a copy of THIS game must come from to stream on this offer's service; empty = no proof any copy streams.
        // Only what a source proves counts, so a game can be missed but never wrongly counted:
        //  GeForce Now: NVIDIA's live games list, per game and store (Steam, Epic, Xbox PC, Ubisoft, Battle.net, EA, GOG).
        //  Sora Stream Pro: its own API's "external games", one store each (Steam, Epic, Battle.net); catalogue games need no copy.
        //  Boosteroid: its public games API, per game and store (Steam, Epic, Xbox PC, Battle.net, Rockstar, EA, Ubisoft; no GOG).
        //  Xbox / PlayStation / Nintendo cloud: a copy from that console's own store only (Xbox app PC copies are Microsoft Store too).
        // Holds for catalogue offers as well (Game Pass's Xbox Cloud games still need an Xbox copy to count as "with your copy").
        public static string[] CopyStores(Offer o) =>
            o.Service == "gfn" || o.Service == "boosteroid" || o.Service == "sora" && o.Own ? o.OnStores ?? new string[0]
            : o.Service == "xbox" ? new[] { "xbox", "xboxconsole" } : o.Service == "playstation" ? new[] { "playstation" }
            : o.Service == "nintendo" ? new[] { "nintendo" } : new string[0];

        // What you'd need to buy to stream it, for the report.
        public static string Needs(string service) =>
            service == "gfn" ? "copy on a store GeForce Now lists for it" : service == "boosteroid" ? "copy on a store Boosteroid lists for it" : service == "sora" ? "copy on the store Sora lists + Sora Pro" : service == "xbox" ? "Xbox copy + Game Pass Ultimate"
            : service == "playstation" ? "PS5 copy + PS Plus Premium" : service == "nintendo" ? "its cloud version" : "a copy";

        // Playnite's Xbox library imports console games only when "Import console games" is on, with GameId "CONSOLE_...";
        // everything else it imports is PC.
        public static string Of(string source, string gameId)
        {
            var store = Of(source);
            return store == "xbox" && (gameId ?? "").StartsWith("CONSOLE_") ? "xboxconsole" : store;
        }

        // Playnite library source name -> store key ("Steam", "Epic", "EA app", "Ubisoft Connect", "PlayStation", ...).
        public static string Of(string source)
        {
            var s = (source ?? "").Trim().ToLowerInvariant();
            if (s.Contains("steam")) return "steam";
            if (s.Contains("epic")) return "epic";
            if (s.Contains("gog")) return "gog";
            if (s.Contains("ubisoft") || s.Contains("uplay")) return "ubisoft";
            if (s == "ea" || s.StartsWith("ea ") || s.Contains("origin")) return "ea";
            if (s.Contains("xbox") || s.Contains("microsoft")) return "xbox";
            if (s.Contains("battle.net") || s.Contains("blizzard")) return "battlenet";
            if (s.Contains("rockstar")) return "rockstar";
            if (s.Contains("playstation") || s == "psn") return "playstation";
            if (s.Contains("nintendo") || s.Contains("switch")) return "nintendo";
            return null;
        }
    }

    // What changed for one tracked game since the last run, for notifications.
    public static class Alerts
    {
        // New: offer keys present now but not last time (never on the first run, which only records a baseline).
        public static List<Offer> Arrived(List<Offer> now, ICollection<string> before, bool firstRun) =>
            firstRun || before == null ? new List<Offer>() : now.Where(o => !before.Contains(o.Key)).ToList();
    }
}
