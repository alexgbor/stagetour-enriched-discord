using System;
using Microsoft.Win32;

namespace StageTourPresence
{
    /// <summary>"Start with Windows", via the per-user Run key (no admin rights needed).</summary>
    public static class Autostart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "StageTourPresence";

        static string Command => "\"" + System.Windows.Forms.Application.ExecutablePath + "\" --minimized";

        public static bool IsEnabled
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                    return key?.GetValue(ValueName) is string v && v.Length > 0;
            }
        }

        public static void Set(bool enabled)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (enabled) key.SetValue(ValueName, Command);
                else key.DeleteValue(ValueName, false);
            }
        }

        /// <summary>If enabled, make the entry point at this exe (it may have been moved since).</summary>
        public static void RefreshPath()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (key?.GetValue(ValueName) is string v && v.Length > 0 && v != Command)
                        key.SetValue(ValueName, Command);
                }
            }
            catch (Exception e)
            {
                AppLog.Write("Could not update autostart entry: " + e.Message);
            }
        }
    }
}
