using System;
using System.IO;
using System.Linq;
using StageTourPresence;
using Xunit;

public class LogParserTests
{
    static readonly DateTime T0 = new DateTime(2026, 12, 11, 20, 0, 0, DateTimeKind.Utc);

    sealed class FakeClock
    {
        public DateTime Now = T0;
        public DateTime Get() => Now;
    }

    [Fact]
    public void Real_session_ends_playing_the_last_song()
    {
        var parser = new LogParser(new FakeClock().Get);
        foreach (var line in File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "session.log")))
            parser.Feed(line);

        Assert.Equal(GameScreen.PlayingSong, parser.State.Screen);
        Assert.Equal("ballad of a homeschooled girl", parser.State.SongTitle);
        Assert.Equal("oliviarodrigo_balladofahomeschooledgirl", parser.State.SongId);
        Assert.Equal("Quickplay", parser.State.GameplayType);
    }

    [Fact]
    public void Menus_and_library_are_recognised()
    {
        var parser = new LogParser();
        parser.Feed("[SocialManager] SetPresence RP_MENUS");
        Assert.Equal(GameScreen.Menus, parser.State.Screen);
        parser.Feed("[SocialManager] SetPresence RP_SONG_LIBRARY");
        Assert.Equal(GameScreen.SongLibrary, parser.State.Screen);
    }

    [Fact]
    public void Song_title_is_json_unescaped()
    {
        var parser = new LogParser();
        parser.Feed("[SocialManager] SetPresence RP_PLAYING_SONG, tokenIds: [\"For a Pessimist, I\\u0027m Pretty Optimistic\"]");
        Assert.Equal("For a Pessimist, I'm Pretty Optimistic", parser.State.SongTitle);
    }

    [Fact]
    public void Timer_starts_at_song_id_and_restarts_reset_it()
    {
        var clock = new FakeClock();
        var parser = new LogParser(clock.Get);
        parser.Feed("[RebirthClient.Gameplay.GameplayManager] Gameplay Type: Quickplay");
        parser.Feed("[RebirthClient.Gameplay.GameplayManager] Song ID: ghost_squarehammer");
        clock.Now = T0.AddSeconds(3); // presence is published a few seconds later
        parser.Feed("[SocialManager] SetPresence RP_PLAYING_SONG, tokenIds: [\"Square Hammer\"]");
        Assert.Equal(T0, parser.State.SongStartedUtc);

        // "Restart song" logs a new Song ID but does not re-send the presence.
        clock.Now = T0.AddMinutes(2);
        parser.Feed("[RebirthClient.Gameplay.GameplayManager] Song ID: ghost_squarehammer");
        Assert.Equal(GameScreen.PlayingSong, parser.State.Screen);
        Assert.Equal("Square Hammer", parser.State.SongTitle);
        Assert.Equal(T0.AddMinutes(2), parser.State.SongStartedUtc);
    }

    [Fact]
    public void Leaving_a_song_forgets_it()
    {
        var parser = new LogParser();
        parser.Feed("[RebirthClient.Gameplay.GameplayManager] Song ID: ghost_squarehammer");
        parser.Feed("[SocialManager] SetPresence RP_PLAYING_SONG, tokenIds: [\"Square Hammer\"]");
        parser.Feed("[SocialManager] SetPresence RP_SONG_LIBRARY");
        Assert.Null(parser.State.SongTitle);
        Assert.Null(parser.State.SongStartedUtc);
    }

    [Fact]
    public void Unknown_presence_keys_do_not_break_anything()
    {
        var parser = new LogParser();
        parser.Feed("[SocialManager] SetPresence RP_SOMETHING_NEW, tokenIds: [\"x\", 3]");
        Assert.Equal(GameScreen.Other, parser.State.Screen);
        Assert.Equal("RP_SOMETHING_NEW", parser.State.PresenceKey);
    }

    [Fact]
    public void Speed_is_read_and_reset_by_next_gameplay()
    {
        var parser = new LogParser();
        parser.Feed("[RebirthClient.Gameplay.GameplayManager] Gameplay Type: Practice");
        parser.Feed("[RebirthClient.Gameplay.GameplayManager] Speed Percentage: 75%");
        Assert.Equal(75, parser.State.SpeedPercent);
        parser.Feed("[RebirthClient.Gameplay.GameplayManager] Gameplay Type: Quickplay");
        Assert.Equal(100, parser.State.SpeedPercent);
    }

    [Fact]
    public void Noise_is_ignored()
    {
        var parser = new LogParser();
        Assert.False(parser.Feed("Unloading 7 Unused Serialized files (Serialized files now loaded: 2)"));
        Assert.False(parser.Feed(""));
        Assert.Equal(GameScreen.Unknown, parser.State.Screen);
    }
}

public class SongDatabaseTests
{
    static SongDatabase Bundled()
    {
        var db = new SongDatabase();
        db.AddTsv(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "songs.tsv")));
        return db;
    }

    [Fact]
    public void Bundled_setlist_has_all_95_launch_songs() => Assert.Equal(95, Bundled().Count);

    [Theory]
    [InlineData("Heartbreak Feels So Good", "Fall Out Boy")]
    [InlineData("ballad of a homeschooled girl", "Olivia Rodrigo")]
    [InlineData("For a Pessimist, I'm Pretty Optimistic", "Paramore")]
    [InlineData("...Baby One More Time", "Tenacious D")]
    [InlineData("…Baby One More Time", "Tenacious D")]
    [InlineData("No Lock, No Prayer", "Snarls")]
    [InlineData("Kickstart My Heart", "Mötley Crüe")]
    [InlineData("RATATATA", "BABYMETAL & Electric Callboy")]
    [InlineData("Lux Æterna", "Metallica")]
    [InlineData("Smokin’", "Boston")]
    public void Finds_artist_from_the_title_the_game_reports(string title, string artist)
        => Assert.Equal(artist, Bundled().FindArtist(title));

    [Fact]
    public void Every_song_seen_in_real_logs_has_an_artist()
    {
        var db = Bundled();
        string[] seen =
        {
            "Dani California", "Square Hammer", "No Lock, No Prayer", "Island in the Sun",
            "For a Pessimist, I'm Pretty Optimistic", "...Baby One More Time", "ballad of a homeschooled girl",
            "Sharp Dressed Man", "RATATATA", "Photograph", "Kiss Me", "Kickstart My Heart", "Heartbreak Feels So Good",
        };
        Assert.All(seen, t => Assert.NotNull(db.FindArtist(t)));
    }

    [Fact]
    public void Unknown_song_has_no_artist_and_user_file_can_add_it()
    {
        var db = Bundled();
        Assert.Null(db.FindArtist("Some DLC Song"));
        db.AddTsv("# my additions\nSome Band\tSome DLC Song\n");
        Assert.Equal("Some Band", db.FindArtist("some dlc song!"));
    }
}

public class PresenceBuilderTests
{
    static readonly DateTime Start = new DateTime(2026, 12, 11, 20, 0, 0, DateTimeKind.Utc);

    static SongDatabase Songs()
    {
        var db = new SongDatabase();
        db.AddTsv("Fall Out Boy\tHeartbreak Feels So Good\n");
        return db;
    }

    static GameState Playing(string type = "Quickplay", int speed = 100) => new GameState
    {
        Screen = GameScreen.PlayingSong,
        SongTitle = "Heartbreak Feels So Good",
        GameplayType = type,
        SpeedPercent = speed,
        SongStartedUtc = Start,
    };

    [Fact]
    public void Playing_song_shows_title_artist_and_mode()
    {
        var a = PresenceBuilder.Build(Playing(), new Settings(), Songs(), null);
        Assert.Equal("Heartbreak Feels So Good", a.Details);
        Assert.Equal("Fall Out Boy · Quickplay", a.State);
        Assert.Equal(Start, a.StartUtc);
        Assert.Equal(PresenceBuilder.SteamStoreUrl, a.ButtonUrl);
    }

    [Fact]
    public void Tour_and_practice_speed_labels()
    {
        Assert.Equal("Tour", PresenceBuilder.ModeLabel(Playing("Campaign")));
        Assert.Equal("Practice · 75% speed", PresenceBuilder.ModeLabel(Playing("Practice", 75)));
        Assert.Equal("Some Mode", PresenceBuilder.ModeLabel(Playing("SomeMode")));
    }

    [Fact]
    public void Options_hide_parts()
    {
        var s = Settings.Parse("show_artist = false\nshow_mode=no\nshow_elapsed_time=0\nshow_steam_button=off");
        var a = PresenceBuilder.Build(Playing(), s, Songs(), null);
        Assert.Equal("Heartbreak Feels So Good", a.Details);
        Assert.Null(a.State);
        Assert.Null(a.StartUtc);
        Assert.Null(a.ButtonUrl);
    }

    [Fact]
    public void Menus_use_session_time_and_can_be_hidden()
    {
        var menus = new GameState { Screen = GameScreen.Menus };
        var a = PresenceBuilder.Build(menus, new Settings(), Songs(), Start);
        Assert.Equal("In the menus", a.Details);
        Assert.Equal(Start, a.StartUtc);

        var hidden = PresenceBuilder.Build(menus, Settings.Parse("show_in_menus=false"), Songs(), Start);
        Assert.Null(hidden.Details);
    }

    [Fact]
    public void Json_payload_is_well_formed()
    {
        var json = PresenceBuilder.Build(Playing(), new Settings(), Songs(), null).ToJson();
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal("Heartbreak Feels So Good", root.GetProperty("details").GetString());
        Assert.Equal(new DateTimeOffset(Start).ToUnixTimeMilliseconds(), root.GetProperty("timestamps").GetProperty("start").GetInt64());
        Assert.Equal("STAGE TOUR on Steam", root.GetProperty("buttons")[0].GetProperty("label").GetString());
        Assert.Equal("logo", root.GetProperty("assets").GetProperty("large_image").GetString());
    }

    [Fact]
    public void Very_long_and_very_short_titles_fit_discord_limits()
    {
        var state = Playing();
        state.SongTitle = new string('a', 300);
        Assert.Equal(128, PresenceBuilder.Build(state, new Settings(), Songs(), null).Details.Length);
        state.SongTitle = "X";
        Assert.True(PresenceBuilder.Build(state, new Settings(), Songs(), null).Details.Length >= 2);
    }
}

public class SettingsTests
{
    [Fact]
    public void Round_trips_and_ignores_junk()
    {
        var s = new Settings { DiscordAppId = "123", ShowArtist = false, PlayerLogPath = @"D:\x\Player.log" };
        var back = Settings.Parse(s.Serialize() + "\nnot a setting\nunknown_key = 1\n");
        Assert.Equal("123", back.DiscordAppId);
        Assert.False(back.ShowArtist);
        Assert.True(back.ShowMode);
        Assert.Equal(@"D:\x\Player.log", back.ResolvedPlayerLogPath);
    }

    [Fact]
    public void Old_default_steam_image_written_by_v1_0_means_the_new_default()
    {
        var old = "large_image = https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/4452700/7074777401ca32c928e7702567ee08c282ff7393/header.jpg";
        Assert.Equal("logo", Settings.Parse(old).LargeImage);
        Assert.Equal("https://example.com/mine.png", Settings.Parse("large_image = https://example.com/mine.png").LargeImage);
    }

    [Fact]
    public void Empty_app_id_keeps_the_built_in_one()
        => Assert.Equal(Settings.DefaultDiscordAppId, Settings.Parse("discord_app_id =\n").DiscordAppId);
}

public class LogTailerTests
{
    [Fact]
    public void Reads_appended_lines_only_once_and_handles_partial_lines()
    {
        var path = Path.GetTempFileName();
        try
        {
            var tailer = new LogTailer(path);
            var lines = new System.Collections.Generic.List<string>();

            File.WriteAllText(path, "one\r\ntwo\nthr");
            tailer.ReadNewLines(lines.Add);
            Assert.Equal(new[] { "one", "two" }, lines);

            File.AppendAllText(path, "ee\nfour é\n");
            tailer.ReadNewLines(lines.Add);
            Assert.Equal(new[] { "one", "two", "three", "four é" }, lines);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Starts_over_when_the_file_is_replaced_by_a_shorter_one()
    {
        var path = Path.GetTempFileName();
        try
        {
            var tailer = new LogTailer(path);
            var lines = new System.Collections.Generic.List<string>();
            bool restarted = false;

            File.WriteAllText(path, "a long previous session line\n");
            tailer.ReadNewLines(lines.Add, () => restarted = true);
            File.WriteAllText(path, "new\n");
            tailer.ReadNewLines(lines.Add, () => restarted = true);

            Assert.True(restarted);
            Assert.Equal("new", lines.Last());
        }
        finally { File.Delete(path); }
    }
}

public class UpdateTests
{
    // Trimmed from a real GitHub "latest release" response: the author's html_url comes first on purpose.
    const string ReleaseJson = @"{
      ""author"": { ""login"": ""alexgbor"", ""html_url"": ""https://github.com/alexgbor"" },
      ""html_url"": ""https://github.com/alexgbor/stagetour-enriched-discord/releases/tag/v1.2.0"",
      ""tag_name"": ""v1.2.0"",
      ""assets"": [ { ""browser_download_url"": ""https://github.com/x.zip"" } ]
    }";

    [Fact]
    public void Reads_tag_and_release_page_from_github_reply()
    {
        var r = ReleaseInfo.Parse(ReleaseJson);
        Assert.Equal("v1.2.0", r.Tag);
        Assert.Equal("https://github.com/alexgbor/stagetour-enriched-discord/releases/tag/v1.2.0", r.Url);
    }

    [Theory]
    [InlineData("1.2.0", "1.1.0.0", true)]
    [InlineData("1.1", "1.1.0.0", false)]
    [InlineData("1.1.0", "1.1.0.0", false)]
    [InlineData("1.0.9", "1.1.0.0", false)]
    [InlineData("2.0.0", "1.9.9.0", true)]
    public void Compares_versions(string latest, string current, bool newer)
        => Assert.Equal(newer, new ReleaseInfo { Version = Version.Parse(latest) }.IsNewerThan(Version.Parse(current)));

    [Fact]
    public void Ignores_links_outside_this_repository_and_bad_tags()
    {
        Assert.Null(ReleaseInfo.Parse(@"{""tag_name"":""v9.0.0"",""html_url"":""https://evil.example/releases/v9""}"));
        Assert.Null(ReleaseInfo.Parse(@"{""tag_name"":""latest"",""html_url"":""https://github.com/alexgbor/stagetour-enriched-discord/releases/tag/latest""}"));
        Assert.Null(ReleaseInfo.Parse(@"{""message"":""Not Found""}"));
        Assert.Null(ReleaseInfo.Parse(""));
    }

    [Fact]
    public void Accepts_the_real_song_list_and_rejects_junk()
    {
        Assert.True(UpdateChecker.LooksLikeSongList(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "songs.tsv"))));
        Assert.False(UpdateChecker.LooksLikeSongList("<!DOCTYPE html><html>404</html>"));
        Assert.False(UpdateChecker.LooksLikeSongList("Band\tSong\n"));
        Assert.False(UpdateChecker.LooksLikeSongList(""));
    }

    [Fact]
    public void Finds_all_fields_with_a_name()
        => Assert.Equal(new[] { "a", "b" }, Json.FindStringFields(@"{""k"":""a"",""x"":{""k"":""b"",""k2"":""c""}}", "k").ToArray());
}
