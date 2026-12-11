using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace StageTourPresence
{
    /// <summary>
    /// User settings, stored as a simple "key = value" file in %APPDATA%\StageTourPresence\settings.ini.
    /// Unknown keys are ignored and missing keys keep their defaults, so old files keep working.
    /// </summary>
    public sealed class Settings
    {
        /// <summary>
        /// Application ID of the Discord application named "STAGE TOUR" that this project publishes presence under.
        /// Users can point it at their own application in settings.ini.
        /// </summary>
        public const string DefaultDiscordAppId = "1580917801378390068";

        /// <summary>Art asset uploaded to the project's Discord application (hosted by Discord itself).</summary>
        public const string DefaultLargeImage = "logo";

        /// <summary>
        /// Earlier defaults. Version 1.0/1.1 wrote this Steam URL into settings.ini on first run, so a
        /// settings file holding it exactly means "the default", not a choice the user made.
        /// </summary>
        static readonly string[] LegacyDefaultLargeImages =
        {
            "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/4452700/7074777401ca32c928e7702567ee08c282ff7393/header.jpg",
        };

        public string DiscordAppId = DefaultDiscordAppId;
        public bool ShowArtist = true;
        public bool ShowMode = true;
        public bool ShowElapsedTime = true;
        public bool ShowInMenus = true;
        public bool ShowSteamButton = true;
        public bool CheckForUpdates = true;
        public string LargeImage = DefaultLargeImage;
        public string GameProcessName = "StageTour";
        /// <summary>Empty means the default Unity location (%USERPROFILE%\AppData\LocalLow\RedOctane Games\Stage Tour\Player.log).</summary>
        public string PlayerLogPath = "";

        public static string ConfigDirectory =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StageTourPresence");

        public static string ConfigPath => Path.Combine(ConfigDirectory, "settings.ini");

        public string ResolvedPlayerLogPath =>
            string.IsNullOrWhiteSpace(PlayerLogPath)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "AppData", "LocalLow", "RedOctane Games", "Stage Tour", "Player.log")
                : Environment.ExpandEnvironmentVariables(PlayerLogPath.Trim().Trim('"'));

        public static Settings Parse(string text)
        {
            var s = new Settings();
            foreach (var rawLine in text.Split('\n'))
            {
                var line = rawLine.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';' || line[0] == '[') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                var key = line.Substring(0, eq).Trim().ToLowerInvariant();
                var value = line.Substring(eq + 1).Trim();
                switch (key)
                {
                    case "discord_app_id": if (value.Length > 0) s.DiscordAppId = value; break;
                    case "show_artist": s.ShowArtist = ParseBool(value, s.ShowArtist); break;
                    case "show_mode": s.ShowMode = ParseBool(value, s.ShowMode); break;
                    case "show_elapsed_time": s.ShowElapsedTime = ParseBool(value, s.ShowElapsedTime); break;
                    case "show_in_menus": s.ShowInMenus = ParseBool(value, s.ShowInMenus); break;
                    case "show_steam_button": s.ShowSteamButton = ParseBool(value, s.ShowSteamButton); break;
                    case "check_for_updates": s.CheckForUpdates = ParseBool(value, s.CheckForUpdates); break;
                    case "large_image":
                        s.LargeImage = Array.IndexOf(LegacyDefaultLargeImages, value) >= 0 ? DefaultLargeImage : value;
                        break;
                    case "game_process_name": if (value.Length > 0) s.GameProcessName = value; break;
                    case "player_log_path": s.PlayerLogPath = value; break;
                }
            }
            return s;
        }

        static bool ParseBool(string value, bool fallback)
        {
            switch (value.ToLowerInvariant())
            {
                case "1": case "true": case "yes": case "on": return true;
                case "0": case "false": case "no": case "off": return false;
                default: return fallback;
            }
        }

        public string Serialize()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# STAGE TOUR Discord Presence settings");
            sb.AppendLine("# Changes are picked up automatically a few seconds after saving.");
            sb.AppendLine();
            sb.AppendLine("# Discord application to publish the presence under (its name is what Discord shows as \"Playing ...\").");
            sb.AppendLine("# Leave empty to use the built-in one.");
            sb.AppendLine("discord_app_id = " + (DiscordAppId == DefaultDiscordAppId ? "" : DiscordAppId));
            sb.AppendLine();
            sb.AppendLine("# What to show while playing a song.");
            sb.AppendLine("show_artist = " + B(ShowArtist));
            sb.AppendLine("show_mode = " + B(ShowMode));
            sb.AppendLine("show_elapsed_time = " + B(ShowElapsedTime));
            sb.AppendLine("show_steam_button = " + B(ShowSteamButton));
            sb.AppendLine();
            sb.AppendLine("# Show \"In the menus\" / \"Browsing the song library\" when not playing a song.");
            sb.AppendLine("show_in_menus = " + B(ShowInMenus));
            sb.AppendLine();
            sb.AppendLine("# Big picture: an https:// image URL, or the name of an art asset uploaded to the Discord application.");
            sb.AppendLine("large_image = " + LargeImage);
            sb.AppendLine();
            sb.AppendLine("# Once a day, download the latest song list and check whether a new version exists (nothing is installed automatically).");
            sb.AppendLine("check_for_updates = " + B(CheckForUpdates));
            sb.AppendLine();
            sb.AppendLine("# Advanced: only change these if the game is installed in an unusual way.");
            sb.AppendLine("game_process_name = " + GameProcessName);
            sb.AppendLine("player_log_path = " + PlayerLogPath);
            return sb.ToString();
        }

        static string B(bool b) => b ? "true" : "false";

        /// <summary>Loads settings, creating the file with defaults on first run.</summary>
        public static Settings LoadOrCreate()
        {
            try
            {
                if (File.Exists(ConfigPath))
                    return Parse(File.ReadAllText(ConfigPath, Encoding.UTF8));
                var s = new Settings();
                Directory.CreateDirectory(ConfigDirectory);
                File.WriteAllText(ConfigPath, s.Serialize(), new UTF8Encoding(false));
                return s;
            }
            catch (Exception e)
            {
                AppLog.Write("Could not read settings, using defaults: " + e.Message);
                return new Settings();
            }
        }

        public static DateTime ConfigLastWriteUtc()
        {
            try { return File.Exists(ConfigPath) ? File.GetLastWriteTimeUtc(ConfigPath) : DateTime.MinValue; }
            catch { return DateTime.MinValue; }
        }
    }
}
