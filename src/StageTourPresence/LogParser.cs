using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace StageTourPresence
{
    /// <summary>
    /// Turns lines of the game's Player.log into a <see cref="GameState"/>.
    ///
    /// The lines this relies on look like this (STAGE TOUR 1.0, December 2026):
    /// <code>
    /// [RebirthClient.Gameplay.GameplayManager] Gameplay Type: Quickplay
    /// [RebirthClient.Gameplay.GameplayManager] Speed Percentage: 100%
    /// [RebirthClient.Gameplay.GameplayManager] Song ID: falloutboy_heartbreakfeelssogood
    /// [SocialManager] SetPresence RP_PLAYING_SONG, tokenIds: ["Heartbreak Feels So Good"]
    /// [SocialManager] SetPresence RP_SONG_LIBRARY
    /// [SocialManager] SetPresence RP_MENUS
    /// </code>
    /// The SetPresence lines are the same data the game hands to Steam rich presence.
    /// </summary>
    public sealed class LogParser
    {
        static readonly Regex SetPresence = new Regex(
            @"\[SocialManager\] SetPresence (?<key>[A-Za-z0-9_]+)(?:, tokenIds: (?<tokens>\[.*\]))?",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        static readonly Regex GameplayType = new Regex(
            @"GameplayManager\] Gameplay Type: (?<v>\S+)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        static readonly Regex Speed = new Regex(
            @"GameplayManager\] Speed Percentage: (?<v>\d+)\s*%", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        static readonly Regex SongId = new Regex(
            @"GameplayManager\] Song ID: (?<v>\S+)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        readonly Func<DateTime> _utcNow;

        public GameState State { get; private set; } = new GameState();

        public LogParser(Func<DateTime> utcNow = null)
        {
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        public void Reset() => State = new GameState();

        /// <summary>Applies one log line. Returns true if the state changed.</summary>
        public bool Feed(string line)
        {
            if (string.IsNullOrEmpty(line) || line.IndexOf("Manager]", StringComparison.Ordinal) < 0)
                return false; // cheap filter: the log is very noisy

            Match m;
            if ((m = SetPresence.Match(line)).Success)
            {
                ApplyPresence(m.Groups["key"].Value, m.Groups["tokens"].Success ? m.Groups["tokens"].Value : null);
                return true;
            }
            if ((m = GameplayType.Match(line)).Success)
            {
                State.GameplayType = m.Groups["v"].Value;
                State.SpeedPercent = 100; // the speed line follows; reset in case it is missing
                return true;
            }
            if ((m = Speed.Match(line)).Success)
            {
                State.SpeedPercent = int.Parse(m.Groups["v"].Value, CultureInfo.InvariantCulture);
                return true;
            }
            if ((m = SongId.Match(line)).Success)
            {
                // Logged every time a song is (re)started, including restarts that do not re-send the presence.
                State.SongId = m.Groups["v"].Value;
                State.SongStartedUtc = _utcNow();
                return true;
            }
            return false;
        }

        void ApplyPresence(string key, string tokensJson)
        {
            State.PresenceKey = key;
            var tokens = tokensJson != null ? Json.ParseStringArray(tokensJson) : new List<string>();

            switch (key)
            {
                case "RP_MENUS":
                    State.Screen = GameScreen.Menus;
                    break;
                case "RP_SONG_LIBRARY":
                    State.Screen = GameScreen.SongLibrary;
                    break;
                case "RP_PLAYING_SONG":
                    State.Screen = GameScreen.PlayingSong;
                    State.SongTitle = tokens.Count > 0 ? tokens[0] : null;
                    if (State.SongStartedUtc == null) State.SongStartedUtc = _utcNow();
                    return;
                default:
                    State.Screen = GameScreen.Other;
                    break;
            }

            // Left the song: forget its details so a later song never shows stale data.
            State.SongTitle = null;
            State.SongId = null;
            State.SongStartedUtc = null;
        }
    }
}
