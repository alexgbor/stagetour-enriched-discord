# STAGE TOUR Discord Presence

Shows the song you're playing in **STAGE TOUR** on your Discord profile. Steam already shows it; Discord normally only shows the game's name.

```
Playing STAGE TOUR
Heartbreak Feels So Good
Fall Out Boy · Quickplay
03:12 elapsed                [ STAGE TOUR on Steam ]
```

It also shows *In the menus* and *Browsing the song library*, the game mode (Quickplay, Tour, Practice and its speed) and the time spent on the current song.

## How it works

It is a small companion app that runs in the Windows notification area. **It does not modify the game**: no injected code, no changed game files, nothing a game update can break.

STAGE TOUR writes every rich-presence update it sends to Steam into its own log file:

```
%USERPROFILE%\AppData\LocalLow\RedOctane Games\Stage Tour\Player.log
[SocialManager] SetPresence RP_PLAYING_SONG, tokenIds: ["Heartbreak Feels So Good"]
```

The app follows that file while the game is running and passes the information to the Discord desktop app through its local Rich Presence connection. The game reports only the song title, so the artist is looked up in a bundled copy of the setlist (all 95 launch songs).

Because the game is never touched, online play and leaderboards are unaffected.

## Install

1. Download `StageTourPresence.zip` from the [latest release](https://github.com/alexgbor/stagetour-enriched-discord/releases/latest).
2. Extract it to a folder where it can stay, for example `Documents\StageTourPresence`.
3. Double-click `StageTourPresence.exe`. You only do this once.

A ♫ icon appears in the notification area (next to the clock; it may be hidden behind the `^` arrow). From then on the app **starts by itself with Windows**, waits quietly and shows your song on Discord whenever STAGE TOUR is running. There is no window to keep open and no terminal.

> ⚠️ **Don't leave it in your Downloads folder.** Windows starts the app from wherever you extracted it. If that folder is moved or deleted, the app stops starting. If you move it, just double-click the exe in its new place once.

**Uninstall:** right-click the ♫ icon, untick *Start with Windows*, choose *Exit*, then delete the folder. Settings live in `%APPDATA%\StageTourPresence` if you want those gone too.

Requirements: Windows 10 or 11 (.NET Framework 4.8 is already included) and the **Discord desktop app** (the browser version has no Rich Presence).

> Windows SmartScreen may warn about an unknown publisher the first time, because the exe is not code-signed. Click *More info → Run anyway*, or build it yourself from source (see below).

## Tray menu

Right-click the ♫ icon:

| Item | What it does |
| --- | --- |
| *(status line)* | What is being shown right now, or why nothing is (game not running, Discord closed…) |
| Show on Discord | Turn the presence off and on without quitting |
| Start with Windows | On by default |
| Settings… | Opens `settings.ini` |
| Open app folder | Settings, the optional `songs.tsv`, and a diagnostic `app.log` |
| Exit | Quits and clears the presence |

## Settings

`%APPDATA%\StageTourPresence\settings.ini`. Changes apply a few seconds after you save.

| Key | Default | Meaning |
| --- | --- | --- |
| `show_artist` | `true` | Show the artist under the song title |
| `show_mode` | `true` | Show Quickplay / Tour / Practice (and the practice speed) |
| `show_elapsed_time` | `true` | Show how long you have been on the current song |
| `show_in_menus` | `true` | Show "In the menus" / "Browsing the song library" |
| `show_steam_button` | `true` | Show a "STAGE TOUR on Steam" button on your profile |
| `check_for_updates` | `true` | Fetch the latest song list and check for new versions once a day (see [Updates](#updates)) |
| `large_image` | `logo` | An art asset name from the Discord app, or any `https://` image |
| `discord_app_id` | *(built in)* | Use your own Discord application instead (see below) |
| `game_process_name` | `StageTour` | Only change this if the exe is renamed |
| `player_log_path` | *(auto)* | Only change this if the game's log is in a non-standard place |

### Songs the app does not know yet (DLC)

When the app doesn't know a song, it shows just the title. To add the artist, create `%APPDATA%\StageTourPresence\songs.tsv` with one line per song: the artist, a **Tab**, then the title as the game shows it.

```
Some Band	Some New Song
```

Better still, open a pull request that adds it to [`src/StageTourPresence/Resources/songs.tsv`](src/StageTourPresence/Resources/songs.tsv). Once it is merged, every running copy of the app picks it up within a day (see [Updates](#updates)).

### Using your own Discord application

Discord shows *Playing &lt;application name&gt;*, and the application comes from the [Discord Developer Portal](https://discord.com/developers/applications). The project's own application is built in, so this is optional. To use your own instead (for example, with different art):

1. **New Application**, name it `STAGE TOUR`.
2. Under *Rich Presence → Art Assets*, upload a square image (at least 512×512) named `logo`. Or name it something else and set `large_image` to that name.
3. Copy the **Application ID** into `discord_app_id` in `settings.ini`.

## Updates

Once a day, the app makes two small requests to this GitHub repository:

- **The song list.** It downloads the latest [`songs.tsv`](src/StageTourPresence/Resources/songs.tsv), so artists of new DLC songs appear without installing anything. This is plain text (artist and title), never code.
- **New versions.** It asks GitHub for the latest release. When there is a newer one, a notification appears (once per version), and the tray menu shows a *New version available* item that opens the download page. **Nothing is downloaded or installed automatically**; updating is still: download the zip, exit the app, replace the exe, start it again.

Nothing about you or your games is sent; these are ordinary anonymous downloads from GitHub. Set `check_for_updates = false` to turn both off.

## FAQ

**Discord shows STAGE TOUR twice.** Discord's own game detection may also be listing the game. In *Discord → User Settings → Registered Games / Activity Privacy*, remove STAGE TOUR from the detected games. This app's entry then carries the song.

**Nothing shows up.** Check the status line in the tray menu. Also check *Discord → User Settings → Activity Privacy → "Share your detected activities with others"* is on. `app.log` in the app folder records each step.

**Does it work with mods such as Stage Tour Enhanced, or with custom songs?** Yes. The app reads only the log, so it shows the custom song's title as the game reports it, and the artist when it is in `songs.tsv`.

**Steam Deck / Linux?** Not supported yet. The log is also written under Proton, so a port is possible; contributions are welcome.

## Building from source

Requires the [.NET SDK](https://dotnet.microsoft.com/download) 8 or later; it builds the .NET Framework 4.8 app too.

```sh
dotnet build src/StageTourPresence -c Release
dotnet test tests/StageTourPresence.Tests
```

The exe ends up in `src/StageTourPresence/bin/Release/net48/`. It uses the project's Discord application (`Settings.DefaultDiscordAppId`) unless `discord_app_id` is set.

### Layout

| File | Role |
| --- | --- |
| `LogParser.cs` | Turns `Player.log` lines into a `GameState`. All knowledge of the game's log format lives here. |
| `PresenceBuilder.cs` | Turns a `GameState` into what Discord shows |
| `SongDatabase.cs`, `Resources/songs.tsv` | Title → artist |
| `LogTailer.cs` | Follows the log and notices when the game starts a new one |
| `DiscordIpcClient.cs` | Minimal Discord RPC client over `\\.\pipe\discord-ipc-N`, with no dependencies |
| `UpdateChecker.cs` | The daily song-list download and new-version check |
| `PresenceEngine.cs` | The loop: detect the game, read the log, update Discord |
| `TrayApp.cs`, `Program.cs`, `Autostart.cs` | The tray icon, single-instance startup, and "Start with Windows" |

If a game update changes the log format, the fix belongs in `LogParser.cs`, with a test in `tests/`.

## Disclaimer

A fan-made project, not affiliated with or endorsed by RedOctane Games, Discord or Valve. STAGE TOUR is a trademark of its owners. Song and artist names belong to their respective owners.

MIT licensed. See [LICENSE](LICENSE).

