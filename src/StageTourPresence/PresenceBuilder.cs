using System;
using System.Collections.Generic;
using System.Text;

namespace StageTourPresence
{
    /// <summary>A Discord Rich Presence activity, ready to be serialized for SET_ACTIVITY.</summary>
    public sealed class Activity
    {
        public string Details;
        public string State;
        public DateTime? StartUtc;
        public string LargeImage;
        public string LargeText;
        public string ButtonLabel;
        public string ButtonUrl;

        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public string ToJson()
        {
            var parts = new List<string>();
            if (Details != null) parts.Add("\"details\":" + Json.Quote(Details));
            if (State != null) parts.Add("\"state\":" + Json.Quote(State));
            if (StartUtc.HasValue)
            {
                long ms = (long)(StartUtc.Value - Epoch).TotalMilliseconds;
                parts.Add("\"timestamps\":{\"start\":" + ms + "}");
            }
            if (!string.IsNullOrEmpty(LargeImage))
            {
                var assets = "\"large_image\":" + Json.Quote(LargeImage);
                if (LargeText != null) assets += ",\"large_text\":" + Json.Quote(LargeText);
                parts.Add("\"assets\":{" + assets + "}");
            }
            if (ButtonLabel != null && ButtonUrl != null)
                parts.Add("\"buttons\":[{\"label\":" + Json.Quote(ButtonLabel) + ",\"url\":" + Json.Quote(ButtonUrl) + "}]");
            parts.Add("\"instance\":false");
            return "{" + string.Join(",", parts) + "}";
        }
    }

    /// <summary>Decides what Discord should show for a given game state.</summary>
    public static class PresenceBuilder
    {
        public const string SteamStoreUrl = "https://store.steampowered.com/app/4452700/";

        public static Activity Build(GameState state, Settings settings, SongDatabase songs, DateTime? sessionStartUtc)
        {
            var a = new Activity
            {
                LargeImage = settings.LargeImage,
                LargeText = "STAGE TOUR",
            };
            if (settings.ShowSteamButton)
            {
                a.ButtonLabel = "STAGE TOUR on Steam";
                a.ButtonUrl = SteamStoreUrl;
            }

            switch (state.Screen)
            {
                case GameScreen.PlayingSong:
                    a.Details = Fit(state.SongTitle) ?? "Playing a song";
                    a.State = Fit(Join(
                        settings.ShowArtist ? songs.FindArtist(state.SongTitle) : null,
                        settings.ShowMode ? ModeLabel(state) : null));
                    if (settings.ShowElapsedTime) a.StartUtc = state.SongStartedUtc;
                    break;

                case GameScreen.Menus:
                case GameScreen.SongLibrary:
                    if (settings.ShowInMenus)
                        a.Details = state.Screen == GameScreen.Menus ? "In the menus" : "Browsing the song library";
                    if (settings.ShowElapsedTime) a.StartUtc = sessionStartUtc;
                    break;

                default:
                    if (settings.ShowElapsedTime) a.StartUtc = sessionStartUtc;
                    break;
            }
            return a;
        }

        /// <summary>"Quickplay", "Tour", "Practice · 75% speed", ...</summary>
        public static string ModeLabel(GameState state)
        {
            string mode;
            switch (state.GameplayType)
            {
                case null: case "": mode = null; break;
                case "Campaign": mode = "Tour"; break;
                case "Quickplay": case "QuickPlay": mode = "Quickplay"; break;
                default: mode = SplitCamelCase(state.GameplayType); break;
            }
            var speed = state.SpeedPercent != 100 && state.SpeedPercent > 0 ? state.SpeedPercent + "% speed" : null;
            return Join(mode, speed);
        }

        static string Join(params string[] parts)
        {
            var kept = new List<string>();
            foreach (var p in parts) if (!string.IsNullOrWhiteSpace(p)) kept.Add(p.Trim());
            return kept.Count == 0 ? null : string.Join(" · ", kept);
        }

        static string SplitCamelCase(string s)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (i > 0 && char.IsUpper(s[i]) && char.IsLower(s[i - 1])) sb.Append(' ');
                sb.Append(s[i]);
            }
            return sb.ToString();
        }

        /// <summary>Discord rejects details/state shorter than 2 or longer than 128 characters.</summary>
        static string Fit(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = s.Trim();
            if (s.Length > 128) s = s.Substring(0, 127) + "…";
            if (s.Length < 2) s += " ​"; // pad very short titles instead of losing them
            return s;
        }
    }
}
