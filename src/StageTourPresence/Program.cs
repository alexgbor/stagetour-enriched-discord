using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace StageTourPresence
{
    public static class Program
    {
        public const string ProjectUrl = "https://github.com/alexgbor/stagetour-enriched-discord";

        [STAThread]
        public static int Main(string[] args)
        {
            // Only one copy at a time: two would fight over the Discord presence.
            using (var mutex = new Mutex(true, @"Local\StageTourPresence", out bool isFirstInstance))
            {
                if (!isFirstInstance) return 0;

                bool firstRun = !File.Exists(Settings.ConfigPath);
                var settings = Settings.LoadOrCreate();
                var songs = SongDatabase.LoadDefault();
                AppLog.Write("Starting " + Application.ProductVersion + " (" + songs.Count + " songs known)");
                Autostart.RefreshPath();

                if (firstRun)
                {
                    // Sensible default: start with Windows so it "just works" next time the game is played.
                    try { Autostart.Set(true); } catch (Exception e) { AppLog.Write("Autostart: " + e.Message); }
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                using (var engine = new PresenceEngine(settings, songs))
                using (var updates = new UpdateChecker(() => engine.Settings.CheckForUpdates, engine.ReplaceSongs))
                {
                    engine.Start();
                    updates.Start();
                    Application.Run(new TrayApp(engine, updates, firstRun));
                }
                AppLog.Write("Exited");
                return 0;
            }
        }
    }
}
