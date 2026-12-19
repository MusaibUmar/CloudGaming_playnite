using Playnite.SDK;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;

namespace CloudAvailability
{
    public class CloudSettings
    {
        // --- Where the user lives: one country for every service (setup and settings set all three) ---
        public string GamePassCountry { get; set; } = HomeCountry();
        public string PsPlusCountry { get; set; } = HomeCountry();
        public string LunaRegion { get; set; } = HomeCountry();

        // --- Services: which ones, in what order, and which may alert ---
        public List<string> HiddenServices { get; set; } = new List<string>();   // cloud services switched off
        public bool UseLuna { get; set; } = true;
        public List<string> ServiceOrder { get; set; }  // most important first; null = default order (a list default would be appended to on load)
        public List<string> MutedAlerts { get; set; } = new List<string>();
        public List<string> StatsHiddenLibraries { get; set; } = new List<string>();  // libraries unticked on the statistics screen

        // Cloud plans. PlayStation needs no choice: only Premium streams. Old saves may hold "any" or "pc_game_pass" here.
        public string GamePassPlan { get; set; } = "ultimate";  // essential | premium | ultimate: all three include Xbox Cloud Gaming
        public string LunaPlan { get; set; } = "premium";       // standard (with Prime) | premium (also has the Standard games); older saves: both | prime
        public string SoraPlan { get; set; } = "standard";      // standard (its catalogue) | pro (the catalogue + some games you own on Steam, Epic, Battle.net)
        public bool SoraPro => SoraPlan == "pro";
        public string XboxPlan() => GamePassPlan == "essential" || GamePassPlan == "premium" ? GamePassPlan : "ultimate";
        public bool LunaWants(string category) => category == "standard" || category == "premium" && LunaPlan != "standard" && LunaPlan != "prime";

        // --- Cloud Dosage index and IGDB details: our cloud gaming API ({CloudApiUrl}/index.json, /igdb.json); a local index file overrides it ---
        public string CloudIndexPath { get; set; } = "";
        public bool IncludeUnconfirmed { get; set; } = false;   // services Cloud Dosage lists without a link

        // --- What the plugin changes ---
        public bool AddTags { get; set; } = true;
        public string TagPrefix { get; set; } = "Play: ";
        public string ManagedTagPrefix { get; set; }            // the prefix our tags were made with (null = none yet): cleaned up when it changes
        public bool AddLinks { get; set; } = true;
        public bool SkipCatalogueGames { get; set; } = true;    // games added by our PS Plus / Game Pass / Luna plugins (this plugin's own always are)
        public List<string> UntaggedSources { get; set; } = new List<string>();  // Playnite libraries that get no tags or links

        // --- Alerts: quiet means no notifications at all, not even errors ---
        public bool Quiet { get; set; } = true;
        public bool NotifyArrivals { get; set; } = true;

        public bool ShowStatsPage { get; set; } = true;         // the "Cloud gaming statistics" sidebar page

        public bool SetupDone { get; set; } = false;            // first-start setup shown
        public bool CheckForUpdates { get; set; } = true;       // a GitHub release check once a day (quiet mode still shows nothing)

        // --- Updates ---
        public double UpdateHours { get; set; } = 24;
        public string SubsApiUrl { get; set; } = "https://brainlesswarrior.lunaplaynite.workers.dev";
        public string LunaApiUrl { get; set; } = "https://luna-api.lunaplaynite.workers.dev";
        public string CloudApiUrl { get; set; } = "https://cloudgaming.lunaplaynite.workers.dev";

        // Global filter for the cloud games library: genres or themes (IGDB's), comma-separated; "rpg" matches "Role-playing (RPG)".
        public string ExcludeGenres { get; set; } = "";
        public bool Excludes(IgdbGame d)
        {
            var terms = (ExcludeGenres ?? "").Split(',').Select(t => t.Trim()).Where(t => t.Length > 0).ToList();
            return d != null && terms.Count > 0 && (d.genres ?? new List<string>()).Concat(d.themes ?? new List<string>())
                .Any(g => terms.Any(t => g.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0));
        }


        public static string HomeCountry()
        {
            try { return new RegionInfo(CultureInfo.CurrentCulture.Name).TwoLetterISORegionName; } catch { return "US"; }
        }

        public bool IsOn(string code) => code == "luna" ? UseLuna : !HiddenServices.Contains(code);
        public void SetOn(string code, bool on)
        {
            if (code == "luna") UseLuna = on;
            else { HiddenServices.Remove(code); if (!on) HiddenServices.Add(code); }
        }

        // Offers sort by the user's order. Unknown codes go last.
        public int Rank(string service)
        {
            var i = (ServiceOrder ?? new List<string>()).IndexOf(service);
            return i >= 0 ? i : 100 + Service.All.FindIndex(x => x.Code == service);
        }
        public bool Alerts(string service) => !(MutedAlerts ?? new List<string>()).Contains(service);
    }

    public class Service
    {
        public string Code, Name, Blurb;
        public bool Cloud;
        public bool Own;   // bring your own game: you must own a copy on a store it accepts
        // Codes are Cloud Dosage's for cloud services. Luna's catalogue comes from our own API.
        public static readonly List<Service> All = new List<Service>
        {
            new Service { Code = "xbox", Name = "Xbox Cloud Gaming", Cloud = true, Blurb = "cloud games of your plan; also your Xbox copies" },
            new Service { Code = "playstation", Name = "PlayStation Plus Premium", Cloud = true, Blurb = "the only PS Plus plan that streams; also PS5 games you own" },
            new Service { Code = "luna", Name = "Amazon Luna", Cloud = true, Blurb = "the games of your plan" },
            new Service { Code = "blacknut", Name = "Blacknut (Standard)", Cloud = true, Blurb = "its Standard plan; Pass add-ons (Ubisoft+, SNK, Focus) not covered" },
            new Service { Code = "antstream", Name = "Antstream Arcade", Cloud = true, Blurb = "retro catalogue, one subscription" },
            new Service { Code = "jio", Name = "JioGames Cloud", Cloud = true, Blurb = "its own catalogue, India" },
            new Service { Code = "sora", Name = "Sora Stream", Cloud = true, Blurb = "Europe; Pro also streams some of your Steam, Epic, Battle.net games" },
            new Service { Code = "gfn", Name = "GeForce Now", Cloud = true, Own = true, Blurb = "games you own on Steam, Epic, Ubisoft, EA, GOG, Xbox PC, Battle.net" },
            new Service { Code = "boosteroid", Name = "Boosteroid", Cloud = true, Own = true, Blurb = "games you own on Steam, Epic, Xbox PC, Battle.net, Rockstar" },
            new Service { Code = "nintendo", Name = "Nintendo Cloud", Cloud = true, Own = true, Blurb = "buy a game's cloud version on the eShop" },
        };
    }

    // One row of the service list: on/off, alerts, and whether it exists in the chosen country.
    public class ServiceChoice : ObservableObject
    {
        private readonly CloudSettingsViewModel vm;
        public Service Service { get; }
        public ServiceChoice(CloudSettingsViewModel vm, Service s) { this.vm = vm; Service = s; }
        public string Name => Service.Name;
        public string Kind => Service.Blurb;

        public bool On
        {
            get => vm.Settings.IsOn(Service.Code);
            set { vm.Settings.SetOn(Service.Code, value); OnPropertyChanged(); OnPropertyChanged(nameof(CanAlert)); }
        }
        public bool Alerts
        {
            get => vm.Settings.Alerts(Service.Code);
            set { vm.Settings.MutedAlerts.Remove(Service.Code); if (!value) vm.Settings.MutedAlerts.Add(Service.Code); OnPropertyChanged(); }
        }
        public bool CanAlert => On && !vm.Settings.Quiet;

        private string missing;  // null = available or unknown
        public bool Available => missing == null;
        public string Note => missing ?? "";
        public void SetMissing(string why)
        {
            missing = why;
            if (why != null && On) On = false;
            OnPropertyChanged(nameof(Available)); OnPropertyChanged(nameof(Note));
        }
        public void Refresh() { OnPropertyChanged(nameof(On)); OnPropertyChanged(nameof(Alerts)); OnPropertyChanged(nameof(CanAlert)); }
    }

    public class SourceChoice
    {
        private readonly CloudSettings s;
        public string Name { get; }
        public SourceChoice(CloudSettings s, string name) { this.s = s; Name = name; }
        public bool Tagged
        {
            get => !s.UntaggedSources.Contains(Name);
            set { s.UntaggedSources.Remove(Name); if (!value) s.UntaggedSources.Add(Name); }
        }
    }

    public class CloudSettingsViewModel : ObservableObject, ISettings
    {
        private readonly CloudAvailabilityPlugin plugin;
        private readonly string dataDir;
        private CloudSettings clone;
        private CloudSettings settings;
        private Availability avail;

        public CloudSettings Settings
        {
            get => settings;
            set
            {
                settings = value;
                Choices = new ObservableCollection<ServiceChoice>(Service.All.OrderBy(x => value.Rank(x.Code)).Select(x => new ServiceChoice(this, x)));
                OnPropertyChanged(); OnPropertyChanged(nameof(Choices)); OnPropertyChanged(nameof(Country)); OnPropertyChanged(nameof(Quiet));
                ApplyAvailability();
            }
        }

        public CloudSettingsViewModel(CloudAvailabilityPlugin plugin, string dataDir = null)
        {
            this.plugin = plugin;
            this.dataDir = dataDir;
            Settings = plugin?.LoadPluginSettings<CloudSettings>() ?? new CloudSettings();
        }

        // ---------- Services ----------

        public ObservableCollection<ServiceChoice> Choices { get; private set; }

        // Playnite libraries (sources) the user can keep untagged.
        public Func<List<string>> SourceNames = () => new List<string>();
        public List<SourceChoice> SourceChoices => SourceNames().Select(n => new SourceChoice(Settings, n)).ToList();

        public void Move(ServiceChoice item, int to)
        {
            var from = Choices.IndexOf(item);
            if (from < 0 || to < 0 || to >= Choices.Count || from == to) return;
            Choices.Move(from, to);
            OnPropertyChanged(nameof(Choices));
            Settings.ServiceOrder = Choices.Select(c => c.Service.Code).ToList();
        }

        public bool Quiet
        {
            get => Settings.Quiet;
            set { Settings.Quiet = value; OnPropertyChanged(); foreach (var c in Choices) c.Refresh(); }
        }

        // ---------- Country, and what is sold there ----------

        private static readonly Dictionary<string, string> CultureNames = CultureInfo.GetCultures(CultureTypes.SpecificCultures)
            .Select(c => { try { return new RegionInfo(c.Name); } catch { return null; } })
            .Where(r => r != null).GroupBy(r => r.TwoLetterISORegionName).ToDictionary(g => g.Key, g => g.First().EnglishName);
        // Only countries our data covers (Game Pass, PS Plus or Luna). Baked in from 17 Dec 2026; replaced by the live list
        // once the availability check has run.
        public const string KnownCountries = "AE,AL,AR,AT,AU,BA,BE,BG,BH,BO,BR,CA,CH,CL,CO,CR,CY,CZ,DE,DK,DZ,EC,EE,EG,ES,FI,FR,GB,GE,GR,GT,HK,HN,HR,HU,ID,IE,IL,IN,IS,IT,JP,KR,KW,LB,LI,LT,LU,LV,LY,MA,MD,ME,MK,MT,MX,MY,NI,NL,NO,NZ,OM,PA,PE,PH,PL,PT,PY,QA,RO,RS,SA,SE,SG,SI,SK,SV,TH,TN,TR,TW,UA,US,UY,VN,ZA";
        public static List<KeyValuePair<string, string>> Countries = Named(KnownCountries.Split(','));
        public List<KeyValuePair<string, string>> CountryList => Countries;

        public static List<KeyValuePair<string, string>> Named(IEnumerable<string> codes) => codes
            .Where(c => Regex.IsMatch(c ?? "", "^[A-Z]{2}$")).Distinct()
            .Select(c => new KeyValuePair<string, string>(c, CultureNames.TryGetValue(c, out var n) ? n : c))
            .OrderBy(kv => kv.Value, StringComparer.CurrentCultureIgnoreCase).ToList();

        public string Country
        {
            get => Settings.GamePassCountry;
            set
            {
                if (value == null || value == Settings.GamePassCountry) return;
                Settings.GamePassCountry = Settings.PsPlusCountry = Settings.LunaRegion = value;
                OnPropertyChanged();
                RefreshAvailability();
            }
        }

        private string checking;
        public string AvailabilityNote => checking ?? "";

        public void RefreshAvailability()
        {
            if (dataDir == null) return;  // tests
            var cc = Country;
            checking = "Checking what's available in " + CountryName(cc) + "…";
            OnPropertyChanged(nameof(AvailabilityNote));
            Task.Run(() => new Sources(dataDir).Availability(Settings, cc)).ContinueWith(t =>
            {
                if (cc != Country) return;  // the user picked another country meanwhile
                avail = t.Status == TaskStatus.RanToCompletion ? t.Result : null;
                if (avail?.Countries?.Count > 0) { Countries = Named(avail.Countries); OnPropertyChanged(nameof(CountryList)); OnPropertyChanged(nameof(Country)); }
                checking = avail == null || avail.Unknown.Count > 0 ? "Couldn't check: " + (avail == null ? "no connection" : string.Join(", ", avail.Unknown)) + ". Those stay selectable." : null;
                ApplyAvailability();
                OnPropertyChanged(nameof(AvailabilityNote));
            }, System.Threading.SynchronizationContext.Current != null ? TaskScheduler.FromCurrentSynchronizationContext() : TaskScheduler.Default);
        }

        public void ApplyAvailability(Availability a = null)
        {
            if (a != null) avail = a;
            foreach (var c in Choices) c.SetMissing(avail != null && avail.Missing.TryGetValue(c.Service.Code, out var why) ? why : null);
            Settings.GamePassPlan = Settings.XboxPlan();  // old saves: "any" / "pc_game_pass"
            Settings.LunaPlan = Settings.LunaPlan == "standard" || Settings.LunaPlan == "prime" ? "standard" : "premium";
            Settings.SoraPlan = Settings.SoraPro ? "pro" : "standard";
            if (XboxPlans.Count > 0 && !XboxPlans.Any(kv => kv.Key == Settings.GamePassPlan)) Settings.GamePassPlan = XboxPlans.Last().Key;
            OnPropertyChanged(nameof(XboxPlans));
            OnPropertyChanged(nameof(Settings));  // plan combo selections
        }

        public static string CountryName(string cc) => Countries.FirstOrDefault(kv => kv.Key == cc).Value ?? cc;

        // ---------- Cloud plans (Game Pass: only those sold in the country, once known) ----------

        private static KeyValuePair<string, string> P(string k, string v) => new KeyValuePair<string, string>(k, v);
        public List<KeyValuePair<string, string>> XboxPlans => new[] { P("essential", "Game Pass Essential"), P("premium", "Game Pass Premium"), P("ultimate", "Game Pass Ultimate") }
            .Where(kv => avail?.GamePassPlans == null || avail.GamePassPlans.Count == 0 || avail.GamePassPlans.Contains(kv.Key)).ToList();
        public static List<KeyValuePair<string, string>> LunaPlans => new List<KeyValuePair<string, string>>
            { P("standard", "Luna Standard"), P("premium", "Luna Premium") };
        public static List<KeyValuePair<string, string>> SoraPlans => new List<KeyValuePair<string, string>>
            { P("standard", "Sora Standard"), P("pro", "Sora Pro") };

        // ---------- ISettings ----------

        public void BeginEdit()
        {
            clone = Playnite.SDK.Data.Serialization.GetClone(Settings);
            RefreshAvailability();
        }
        public void CancelEdit() => Settings = clone;
        public void EndEdit()
        {
            plugin.SavePluginSettings(Settings);
            plugin.UpdateInBackground(force: true);
        }

        public bool VerifySettings(out List<string> errors)
        {
            errors = new List<string>();
            if (!Countries.Any(kv => kv.Key == Country)) errors.Add("Pick your country.");
            if (!string.IsNullOrWhiteSpace(Settings.CloudIndexPath) && !File.Exists(Settings.CloudIndexPath))
                errors.Add("Cloud index file not found. Clear the path to use the online copy.");
            var prefix = (Settings.TagPrefix ?? "").Trim();
            if (prefix.Length > 0 && prefix.Length < 3) errors.Add("Tag prefix: use at least 3 characters (every tag starting with it is managed by this add-on).");
            if (Settings.UpdateHours < 1 || Settings.UpdateHours > 168) errors.Add("Update interval must be 1–168 hours.");
            foreach (var u in new[] { Settings.SubsApiUrl, Settings.LunaApiUrl, Settings.CloudApiUrl })
                if (!(u ?? "").StartsWith("https://")) errors.Add("API URLs must start with https://");
            return errors.Count == 0;
        }
    }
}
