using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace StageTourPresence
{
    /// <summary>
    /// The main loop, on its own thread: watch for the game, follow its log, and keep Discord in sync.
    /// </summary>
    public sealed class PresenceEngine : IDisposable
    {
        static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);
        static readonly TimeSpan ReconnectInterval = TimeSpan.FromSeconds(15);
        // Discord allows about 5 activity updates per 20 s; stay well under that.
        static readonly TimeSpan MinUpdateInterval = TimeSpan.FromSeconds(2);

        volatile SongDatabase _songs;
        readonly LogParser _parser = new LogParser();
        readonly Thread _thread;
        readonly ManualResetEvent _stop = new ManualResetEvent(false);

        volatile Settings _settings;
        DateTime _settingsStamp;
        LogTailer _tailer;
        DiscordIpcClient _discord;
        DateTime _nextConnectAttempt = DateTime.MinValue;
        DateTime _lastUpdate = DateTime.MinValue;
        volatile string _lastSentJson;

        bool _gameRunning;
        bool _logReady;
        DateTime? _sessionStartUtc;

        /// <summary>When true, nothing is shown on Discord (toggled from the tray menu).</summary>
        public volatile bool Paused;

        /// <summary>One-line, human-readable status for the tray menu and tooltip.</summary>
        public string Status { get; private set; } = "Starting…";

        public PresenceEngine(Settings settings, SongDatabase songs)
        {
            _settings = settings;
            _settingsStamp = Settings.ConfigLastWriteUtc();
            _songs = songs;
            _tailer = new LogTailer(settings.ResolvedPlayerLogPath);
            _thread = new Thread(Run) { IsBackground = true, Name = "presence-engine" };
        }

        public void Start() => _thread.Start();

        /// <summary>The settings currently in effect (reloaded when settings.ini changes).</summary>
        public Settings Settings => _settings;

        /// <summary>Use a new song list (e.g. after an update) from the next update on.</summary>
        public void ReplaceSongs(SongDatabase songs)
        {
            _songs = songs;
            _lastSentJson = null; // so a newly known artist shows up right away
        }

        void Run()
        {
            AppLog.Write("Watching " + _tailer.Path + " for process " + _settings.GameProcessName);
            while (!_stop.WaitOne(PollInterval))
            {
                try { Tick(); }
                catch (Exception e)
                {
                    Status = "Error: " + e.Message;
                    AppLog.Write("Unexpected error: " + e);
                }
            }
            StopShowing();
        }

        void Tick()
        {
            ReloadSettingsIfChanged();

            var gameStartUtc = FindGameStartUtc();
            if (gameStartUtc == null || Paused)
            {
                if (_gameRunning || _discord != null) StopShowing();
                _gameRunning = false;
                Status = Paused ? "Paused" : "Waiting for STAGE TOUR to start";
                return;
            }

            if (!_gameRunning)
            {
                AppLog.Write("Game detected (started " + gameStartUtc.Value.ToLocalTime() + ")");
                _gameRunning = true;
                _sessionStartUtc = gameStartUtc;
                _tailer.Reset();
                _parser.Reset();
                _logReady = false;
            }

            // Right after launch Player.log may still be the previous session's until Unity replaces it.
            if (!_logReady)
            {
                var path = _tailer.Path;
                if (!File.Exists(path) || File.GetLastWriteTimeUtc(path) < gameStartUtc.Value.AddSeconds(-5))
                {
                    Status = "Waiting for the game's log…";
                    return;
                }
                _logReady = true;
            }

            _tailer.ReadNewLines(line => _parser.Feed(line), () =>
            {
                AppLog.Write("Player.log was replaced; reading it from the start");
                _parser.Reset();
            });

            PushToDiscord();
        }

        void PushToDiscord()
        {
            if (string.IsNullOrWhiteSpace(_settings.DiscordAppId))
            {
                Status = "Set discord_app_id in settings.ini";
                return;
            }

            if (_discord == null || !_discord.IsConnected)
            {
                _lastSentJson = null;
                if (DateTime.UtcNow < _nextConnectAttempt)
                {
                    Status = "Discord: " + (_discord?.LastError ?? "not connected") + " (retrying)";
                    return;
                }
                _discord?.Dispose();
                _discord = new DiscordIpcClient(_settings.DiscordAppId.Trim());
                if (!_discord.Connect())
                {
                    _nextConnectAttempt = DateTime.UtcNow + ReconnectInterval;
                    Status = "Discord: " + _discord.LastError + " (retrying)";
                    return;
                }
            }

            var activity = PresenceBuilder.Build(_parser.State, _settings, _songs, _sessionStartUtc);
            var json = activity.ToJson();
            Status = Describe(activity);
            if (json == _lastSentJson || DateTime.UtcNow - _lastUpdate < MinUpdateInterval) return;

            if (_discord.SetActivity(activity))
            {
                _lastSentJson = json;
                _lastUpdate = DateTime.UtcNow;
                AppLog.Write("Presence: " + json);
            }
        }

        static string Describe(Activity a)
        {
            var text = "Showing: " + (a.Details ?? "Playing STAGE TOUR");
            if (a.State != null) text += " — " + a.State;
            return text;
        }

        void StopShowing()
        {
            if (_discord != null)
            {
                if (_discord.IsConnected) _discord.SetActivity(null);
                _discord.Dispose();
                _discord = null;
                AppLog.Write("Presence cleared");
            }
            _lastSentJson = null;
            _nextConnectAttempt = DateTime.MinValue;
        }

        DateTime? FindGameStartUtc()
        {
            var processes = Process.GetProcessesByName(_settings.GameProcessName);
            try
            {
                if (processes.Length == 0) return null;
                try { return processes[0].StartTime.ToUniversalTime(); }
                catch { return _sessionStartUtc ?? DateTime.UtcNow; } // access denied: fall back
            }
            finally
            {
                foreach (var p in processes) p.Dispose();
            }
        }

        void ReloadSettingsIfChanged()
        {
            var stamp = Settings.ConfigLastWriteUtc();
            if (stamp == _settingsStamp) return;
            _settingsStamp = stamp;

            var fresh = Settings.LoadOrCreate();
            AppLog.Write("Settings reloaded");
            if (fresh.DiscordAppId != _settings.DiscordAppId)
            {
                StopShowing(); // reconnect under the new application
            }
            if (fresh.ResolvedPlayerLogPath != _settings.ResolvedPlayerLogPath)
            {
                _tailer = new LogTailer(fresh.ResolvedPlayerLogPath);
                _parser.Reset();
                _logReady = false;
            }
            if (fresh.GameProcessName != _settings.GameProcessName) _gameRunning = false;
            _settings = fresh;
            _lastSentJson = null; // re-send with the new options
        }

        public void Dispose()
        {
            _stop.Set();
            if (_thread.IsAlive) _thread.Join(TimeSpan.FromSeconds(3));
        }
    }
}
