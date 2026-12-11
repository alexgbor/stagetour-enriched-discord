using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;

namespace StageTourPresence
{
    /// <summary>
    /// Once a day, two small checks against this project's GitHub repository:
    ///
    /// 1. Downloads the latest song list (just artist and title text, never code) so artists of
    ///    new DLC songs show up without installing a new version.
    /// 2. Looks up the latest release, so the tray can say when a new version exists.
    ///    Nothing is downloaded or installed automatically: the user decides.
    ///
    /// Both can be turned off with check_for_updates = false.
    /// </summary>
    public sealed class UpdateChecker : IDisposable
    {
        public const string Repo = "alexgbor/stagetour-enriched-discord";
        const string SongsUrl = "https://raw.githubusercontent.com/" + Repo + "/main/src/StageTourPresence/Resources/songs.tsv";
        const string LatestReleaseUrl = "https://api.github.com/repos/" + Repo + "/releases/latest";
        const int MaxSongListBytes = 512 * 1024;

        static readonly TimeSpan FirstCheckDelay = TimeSpan.FromSeconds(20);
        static readonly TimeSpan CheckInterval = TimeSpan.FromHours(24);

        readonly Func<bool> _enabled;
        readonly Action<SongDatabase> _onSongsUpdated;
        readonly Thread _thread;
        readonly ManualResetEvent _stop = new ManualResetEvent(false);

        public UpdateChecker(Func<bool> enabled, Action<SongDatabase> onSongsUpdated)
        {
            _enabled = enabled;
            _onSongsUpdated = onSongsUpdated;
            _thread = new Thread(Run) { IsBackground = true, Name = "update-checker" };
        }

        /// <summary>Set when a newer release exists; read by the tray icon.</summary>
        public ReleaseInfo AvailableUpdate { get; private set; }

        public static string RemoteSongsCachePath => Path.Combine(Settings.ConfigDirectory, "songs.remote.tsv");

        public static Version CurrentVersion => typeof(UpdateChecker).Assembly.GetName().Version;

        public void Start() => _thread.Start();

        void Run()
        {
            if (_stop.WaitOne(FirstCheckDelay)) return;
            do
            {
                if (_enabled())
                {
                    TryUpdateSongs();
                    TryCheckRelease();
                }
            } while (!_stop.WaitOne(CheckInterval));
        }

        void TryUpdateSongs()
        {
            try
            {
                var text = Download(SongsUrl, "text/plain");
                if (!LooksLikeSongList(text))
                {
                    AppLog.Write("Ignored downloaded song list: it does not look valid");
                    return;
                }
                var path = RemoteSongsCachePath;
                if (File.Exists(path) && File.ReadAllText(path, Encoding.UTF8) == text) return;

                Directory.CreateDirectory(Settings.ConfigDirectory);
                File.WriteAllText(path, text, new UTF8Encoding(false));
                var db = SongDatabase.LoadDefault();
                AppLog.Write("Song list updated (" + db.Count + " songs known)");
                _onSongsUpdated(db);
            }
            catch (Exception e)
            {
                AppLog.Write("Could not update the song list: " + e.Message);
            }
        }

        void TryCheckRelease()
        {
            try
            {
                var release = ReleaseInfo.Parse(Download(LatestReleaseUrl, "application/vnd.github+json"));
                if (release != null && release.IsNewerThan(CurrentVersion))
                {
                    if (AvailableUpdate == null) AppLog.Write("New version available: " + release.Tag);
                    AvailableUpdate = release;
                }
            }
            catch (Exception e)
            {
                AppLog.Write("Could not check for a new version: " + e.Message);
            }
        }

        /// <summary>A downloaded song list must parse to a sensible number of songs before it replaces the cache.</summary>
        public static bool LooksLikeSongList(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > MaxSongListBytes) return false;
            // An HTML error or captive-portal page, not our TSV.
            if (text.TrimStart().StartsWith("<", StringComparison.Ordinal) ||
                text.IndexOf("<html", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            var db = new SongDatabase();
            db.AddTsv(text);
            return db.Count >= 50;
        }

#pragma warning disable SYSLIB0014 // HttpWebRequest: the app targets .NET Framework 4.8
        static string Download(string url, string accept)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "StageTourPresence/" + CurrentVersion.ToString(3);
            request.Accept = accept;
            request.Timeout = 15000;
            request.ReadWriteTimeout = 15000;
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var stream = response.GetResponseStream())
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                var buffer = new char[MaxSongListBytes + 1];
                int total = 0, n;
                while (total < buffer.Length && (n = reader.Read(buffer, total, buffer.Length - total)) > 0) total += n;
                return new string(buffer, 0, total);
            }
        }
#pragma warning restore SYSLIB0014

        public void Dispose()
        {
            _stop.Set();
        }
    }

    /// <summary>The bits of a GitHub release this app cares about.</summary>
    public sealed class ReleaseInfo
    {
        public string Tag;
        public Version Version;
        public string Url;

        public static ReleaseInfo Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var tag = Json.FindStringField(json, "tag_name");
            if (tag == null) return null;
            // Only ever link to this repository's own release page.
            string url = null;
            foreach (var candidate in Json.FindStringFields(json, "html_url"))
            {
                if (candidate.StartsWith("https://github.com/" + UpdateChecker.Repo + "/releases/", StringComparison.OrdinalIgnoreCase))
                {
                    url = candidate;
                    break;
                }
            }
            if (url == null) return null;
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var version)) return null;
            return new ReleaseInfo { Tag = tag, Version = version, Url = url };
        }

        public bool IsNewerThan(Version current) => Normalize(Version) > Normalize(current);

        /// <summary>Treats 1.1 and 1.1.0.0 as equal (System.Version does not).</summary>
        static Version Normalize(Version v) =>
            new Version(v.Major, Math.Max(v.Minor, 0), Math.Max(v.Build, 0), Math.Max(v.Revision, 0));
    }
}
