using System;
using System.IO;
using System.Text;

namespace StageTourPresence
{
    /// <summary>Tiny diagnostic log at %APPDATA%\StageTourPresence\app.log (kept under ~512 KB).</summary>
    public static class AppLog
    {
        static readonly object Gate = new object();
        public static bool Enabled = true;

        public static string FilePath => Path.Combine(Settings.ConfigDirectory, "app.log");

        public static void Write(string message)
        {
            if (!Enabled) return;
            lock (Gate)
            {
                try
                {
                    Directory.CreateDirectory(Settings.ConfigDirectory);
                    var info = new FileInfo(FilePath);
                    if (info.Exists && info.Length > 512 * 1024)
                    {
                        var old = FilePath + ".old";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(FilePath, old);
                    }
                    File.AppendAllText(FilePath,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine,
                        Encoding.UTF8);
                }
                catch
                {
                    // Logging must never take the app down.
                }
            }
        }
    }
}
