using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace StageTourPresence
{
    /// <summary>The notification-area icon and its menu. All real work happens in <see cref="PresenceEngine"/>.</summary>
    public sealed class TrayApp : ApplicationContext
    {
        readonly PresenceEngine _engine;
        readonly NotifyIcon _icon;
        readonly ToolStripMenuItem _status;
        readonly ToolStripMenuItem _enabled;
        readonly ToolStripMenuItem _autostart;
        readonly Timer _refresh;

        public TrayApp(PresenceEngine engine, bool firstRun)
        {
            _engine = engine;

            _status = new ToolStripMenuItem("Starting…") { Enabled = false };
            _enabled = new ToolStripMenuItem("Show on Discord", null, (s, e) => ToggleEnabled()) { Checked = true };
            _autostart = new ToolStripMenuItem("Start with Windows", null, (s, e) => ToggleAutostart());

            var menu = new ContextMenuStrip();
            menu.Items.Add(_status);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(_enabled);
            menu.Items.Add(_autostart);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Settings…", null, (s, e) => Open(Settings.ConfigPath));
            menu.Items.Add("Open app folder", null, (s, e) => Open(Settings.ConfigDirectory));
            menu.Items.Add("About / source code", null, (s, e) => Open(Program.ProjectUrl));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, (s, e) => ExitThread());
            menu.Opening += (s, e) =>
            {
                _status.Text = Truncate(_engine.Status, 80);
                _autostart.Checked = SafeAutostartEnabled();
            };

            _icon = new NotifyIcon
            {
                Icon = LoadIcon(),
                Text = "STAGE TOUR Discord Presence",
                ContextMenuStrip = menu,
                Visible = true,
            };

            // Keep the hover tooltip current (NotifyIcon text is limited to 63 characters).
            _refresh = new Timer { Interval = 2000 };
            _refresh.Tick += (s, e) => _icon.Text = Truncate("STAGE TOUR Presence\n" + _engine.Status, 63);
            _refresh.Start();

            if (firstRun)
            {
                _icon.ShowBalloonTip(5000, "STAGE TOUR Discord Presence",
                    "Running in the notification area. Your current song will show on Discord while you play.",
                    ToolTipIcon.Info);
            }
        }

        void ToggleEnabled()
        {
            _enabled.Checked = !_enabled.Checked;
            _engine.Paused = !_enabled.Checked;
        }

        void ToggleAutostart()
        {
            try { Autostart.Set(!SafeAutostartEnabled()); }
            catch (Exception e) { MessageBox.Show("Could not change the startup setting:\n" + e.Message, "STAGE TOUR Discord Presence"); }
        }

        static bool SafeAutostartEnabled()
        {
            try { return Autostart.IsEnabled; } catch { return false; }
        }

        static void Open(string target)
        {
            try
            {
                if (target == Settings.ConfigPath && !File.Exists(target)) Settings.LoadOrCreate();
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
            catch (Exception e)
            {
                MessageBox.Show("Could not open " + target + "\n" + e.Message, "STAGE TOUR Discord Presence");
            }
        }

        static Icon LoadIcon()
        {
            using (var stream = typeof(TrayApp).Assembly.GetManifestResourceStream("StageTourPresence.app.ico"))
                return stream != null ? new Icon(stream, SystemInformation.SmallIconSize) : SystemIcons.Application;
        }

        static string Truncate(string s, int max) => s.Length <= max ? s : s.Substring(0, max - 1) + "…";

        protected override void ExitThreadCore()
        {
            _refresh.Stop();
            _icon.Visible = false;
            _icon.Dispose();
            _engine.Dispose(); // clears the presence on Discord
            base.ExitThreadCore();
        }
    }
}
