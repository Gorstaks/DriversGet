using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace DriversGet
{
    // Hosts the animated Stage. Scanning starts as soon as the window is first shown.
    public class MainForm : Form
    {
        private readonly AppSettings _settings;
        private readonly Stage _stage;
        private bool _started;
        private readonly ContextMenuStrip _menu = new ContextMenuStrip();

        // When true, the form closes for real instead of hiding to tray.
        public bool AllowRealClose { get; set; }

        public event EventHandler SettingsChanged;

        public MainForm(AppSettings settings)
        {
            _settings = settings;
            Text = "DriversGet";
            AutoScaleMode = AutoScaleMode.None;
            float scale = Math.Max(1f, DeviceDpi / 96f);
            ClientSize = new Size((int)(1040 * scale), (int)(740 * scale));
            MinimumSize = new Size((int)(860 * scale), (int)(620 * scale));
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.FromHex("#0D1122");
            DoubleBuffered = true;
            _stage = new Stage(settings);
            _stage.ShowMenu = ShowMenu;
            BuildMenu();
            Controls.Add(_stage);
            Shown += delegate
            {
                if (_started) return;
                _started = true;
                _stage.StartScan();
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkTitle(Handle);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _menu.Dispose();
            base.Dispose(disposing);
        }

        // Built once and kept for the life of the window. Disposing a menu when it
        // closes breaks the click that closed it ("Cannot access a disposed object").
        private void BuildMenu()
        {
            Theme.StyleMenu(_menu);
            Add(_menu, "Gaming and repair...", delegate { using (var dialog = new RepairForm()) dialog.ShowDialog(this); });
            Add(_menu, "Settings...", ShowSettingsDialog);
            Add(_menu, "Open install log", OpenLog);
            _menu.Items.Add(new ToolStripSeparator());
            Add(_menu, "NVIDIA drivers (website)", delegate { OpenUrl(DriverSources.OfficialSite(Vendor.Nvidia)); });
            Add(_menu, "AMD drivers (website)", delegate { OpenUrl(DriverSources.OfficialSite(Vendor.Amd)); });
            Add(_menu, "Intel Download Center", delegate { OpenUrl(DriverSources.OfficialSite(Vendor.Intel)); });
        }

        // screen is the bottom-right corner of the menu button.
        private void ShowMenu(Point screen)
        {
            Size size = _menu.GetPreferredSize(Size.Empty);
            _menu.Show(new Point(Math.Max(0, screen.X - size.Width), screen.Y + 6));
        }

        private static void Add(ContextMenuStrip menu, string text, Action action)
        {
            menu.Items.Add(text, null, delegate { action(); });
        }
        private void ShowSettingsDialog()
        {
            using (SettingsForm dialog = new SettingsForm(_settings))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                _settings.Save();
                if (SettingsChanged != null) SettingsChanged(this, EventArgs.Empty);
            }
        }

        // Allows the tray context menu to open the settings dialog.
        public void OpenSettingsExternally()
        {
            ShowSettingsDialog();
        }

        private void OpenLog()
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DriversGet", "last-run.log");
            try
            {
                if (!File.Exists(path)) { Theme.Ask(this, "No install log yet.", "DriversGet", MessageBoxButtons.OK); return; }
                Process.Start("notepad.exe", "\"" + path + "\"");
            }
            catch (Exception ex) { Theme.Ask(this, ex.Message, "DriversGet", MessageBoxButtons.OK); }
        }

        private void OpenUrl(string url)
        {
            try { Process.Start(url); }
            catch (Exception ex) { Theme.Ask(this, "Could not open " + url + "\n\n" + ex.Message, "DriversGet", MessageBoxButtons.OK); }
        }

        // Called by the tray/periodic check to look up NVIDIA's latest driver.
        public void CheckNvidiaForUpdates(bool interactive, Action<DriverInfo> onResult)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                DriverInfo info = DriverSources.GetLatest(Vendor.Nvidia);
                if (IsDisposed || onResult == null) return;
                try { BeginInvoke(new Action(delegate { onResult(info); })); }
                catch (InvalidOperationException) { }
            });
        }
    }
}
