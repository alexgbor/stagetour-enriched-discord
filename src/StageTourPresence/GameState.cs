using System;

namespace StageTourPresence
{
    public enum GameScreen
    {
        /// <summary>Game is starting up; no presence has been reported yet.</summary>
        Unknown,
        Menus,
        SongLibrary,
        PlayingSong,
        /// <summary>A presence key this app does not know yet (e.g. added in a game update).</summary>
        Other,
    }

    /// <summary>What the game is doing right now, as reconstructed from Player.log.</summary>
    public sealed class GameState
    {
        public GameScreen Screen = GameScreen.Unknown;

        /// <summary>The raw presence key, e.g. RP_PLAYING_SONG.</summary>
        public string PresenceKey;

        /// <summary>Song title exactly as the game sends it to Steam.</summary>
        public string SongTitle;

        /// <summary>Internal song id, e.g. falloutboy_heartbreakfeelssogood.</summary>
        public string SongId;

        /// <summary>Quickplay, Practice, Campaign, ...</summary>
        public string GameplayType;

        public int SpeedPercent = 100;

        /// <summary>When the current song (or its latest restart) began.</summary>
        public DateTime? SongStartedUtc;

        public GameState Clone() => (GameState)MemberwiseClone();
    }
}
