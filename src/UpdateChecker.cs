using Playnite.SDK;
using Playnite.SDK.Data;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace CloudAvailability
{
    // Plugins outside Playnite's add-on database don't get auto-updates, so this checks the
    // GitHub "latest release" once a day and shows a notification when a newer version exists.
    // It sends nothing about the user: a plain GET to the public GitHub API.
    public class UpdateChecker
    {
        private static readonly ILogger logger = LogManager.GetLogger();
        private const string LatestReleaseApi = "https://api.github.com/repos/MusaibUmar/CloudGaming_playnite/releases/latest";
        private const string ReleasesPage = "https://github.com/MusaibUmar/CloudGaming_playnite/releases/";
        private const string NotificationId = "CloudAvailability_update";
        private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

        private readonly IPlayniteAPI playnite;
        private readonly string stampFile;
        private readonly string pluginDir;

        public UpdateChecker(IPlayniteAPI playnite, string dataDir, string pluginDir)
        {
            this.playnite = playnite;
            this.pluginDir = pluginDir;
            stampFile = Path.Combine(dataDir, "update_check.txt");
        }

        private class Release
        {
            public string tag_name { get; set; }
            public string html_url { get; set; }
        }

        public void CheckInBackground()
        {
            Task.Run(() =>
            {
                try { Check(); }
                catch (Exception e) { logger.Warn(e, "Where to Play: update check failed"); } // never bother the user
            });
        }

        private void Check()
        {
            var installed = InstalledVersion(pluginDir);
            if (installed == null) return;

            // Skip if this same version already checked within the last day (a new install checks at once).
            if (File.Exists(stampFile) && DateTime.UtcNow - File.GetLastWriteTimeUtc(stampFile) < Interval
                && File.ReadAllText(stampFile).Trim() == installed.ToString()) return;

            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            string body;
            using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 1024 * 1024 })
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("CloudGamingPlaynite/" + installed);
                http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                var response = http.GetAsync(LatestReleaseApi).GetAwaiter().GetResult();
                response.EnsureSuccessStatusCode();
                body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            }

            Directory.CreateDirectory(Path.GetDirectoryName(stampFile));
            File.WriteAllText(stampFile, installed.ToString()); // checked: wait a day, even if nothing is newer

            var release = Serialization.FromJson<Release>(body);
            var latest = ParseVersion(release?.tag_name);
            if (latest == null || latest <= installed) return;

            // Only ever open this repository's releases page, whatever the API returned.
            var url = release.html_url != null && release.html_url.StartsWith(ReleasesPage, StringComparison.OrdinalIgnoreCase)
                && Uri.TryCreate(release.html_url, UriKind.Absolute, out var parsed) && parsed.Scheme == Uri.UriSchemeHttps
                ? parsed.AbsoluteUri : ReleasesPage + "latest";

            playnite.Notifications.Add(new NotificationMessage(NotificationId,
                $"Where to Play (Cloud Gaming) {latest} is available (you have {installed}). Click to download it, then drag the .pext onto Playnite.",
                NotificationType.Info, () => Process.Start(url)));
        }

        // The version Playnite installed, from this plugin's extension.yaml.
        public static Version InstalledVersion(string pluginDir)
        {
            var manifest = Path.Combine(pluginDir, "extension.yaml");
            if (!File.Exists(manifest)) return null;
            var line = File.ReadAllLines(manifest).FirstOrDefault(l => l.StartsWith("Version:", StringComparison.OrdinalIgnoreCase));
            return ParseVersion(line?.Substring("Version:".Length));
        }

        // "v1.3.1", "1.3" -> Version; anything else -> null.
        private static Version ParseVersion(string text)
        {
            text = (text ?? "").Trim().Trim('\'', '"').TrimStart('v', 'V');
            if (!Version.TryParse(text, out var v)) return null;
            // Treat 1.3 and 1.3.0 as equal (Version says 1.3 < 1.3.0).
            return new Version(v.Major, v.Minor, Math.Max(v.Build, 0));
        }
    }
}
