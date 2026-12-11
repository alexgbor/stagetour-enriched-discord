using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace StageTourPresence
{
    /// <summary>
    /// Looks up a song's artist from its title. The game only reports the title to Steam, so the
    /// artist comes from a bundled copy of the setlist (Resources/songs.tsv) plus an optional
    /// user file (%APPDATA%\StageTourPresence\songs.tsv) for DLC that this release does not know yet.
    /// </summary>
    public sealed class SongDatabase
    {
        readonly Dictionary<string, string> _artistByTitle = new Dictionary<string, string>();

        public int Count => _artistByTitle.Count;

        /// <summary>Adds songs from TSV text: one "Artist&lt;TAB&gt;Title" per line; # starts a comment.</summary>
        public void AddTsv(string tsv)
        {
            foreach (var raw in tsv.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Trim().Length == 0 || line.TrimStart().StartsWith("#", StringComparison.Ordinal)) continue;
                var parts = line.Split('\t');
                if (parts.Length < 2) continue;
                var artist = parts[0].Trim();
                var key = Normalize(parts[1]);
                if (artist.Length > 0 && key.Length > 0) _artistByTitle[key] = artist; // later files override
            }
        }

        public string FindArtist(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return null;
            return _artistByTitle.TryGetValue(Normalize(title), out var artist) ? artist : null;
        }

        /// <summary>
        /// Lower-cases, strips accents and keeps only letters and digits, so "…Baby One More Time",
        /// "...Baby One More Time" and "Baby one more time" all match.
        /// </summary>
        public static string Normalize(string s)
        {
            var decomposed = s.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(decomposed.Length);
            foreach (char c in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        public static SongDatabase LoadDefault()
        {
            var db = new SongDatabase();
            using (var stream = typeof(SongDatabase).Assembly.GetManifestResourceStream("StageTourPresence.songs.tsv"))
            {
                if (stream != null)
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                        db.AddTsv(reader.ReadToEnd());
            }

            // Later sources override earlier ones: bundled list < latest list from GitHub < the user's own file.
            AddFile(db, Path.Combine(Settings.ConfigDirectory, "songs.remote.tsv"));
            AddFile(db, Path.Combine(Settings.ConfigDirectory, "songs.tsv"));
            return db;
        }

        static void AddFile(SongDatabase db, string path)
        {
            try
            {
                if (File.Exists(path)) db.AddTsv(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception e)
            {
                AppLog.Write("Could not read " + path + ": " + e.Message);
            }
        }
    }
}
