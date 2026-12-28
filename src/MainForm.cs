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

        // When true, the form closes for real instead of hiding to tray.
        public bool AllowRealClose { get; set; }

        public event EventHandler SettingsChanged;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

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
            try
            {
                int on = 1;
                // 20 on Windows 10 2004+ and 11, 19 on earlier Windows 10 builds.
                if (DwmSetWindowAttribute(Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(Handle, 19, ref on, 4);
            }
            catch (Exception) { }
        }

        private void ShowMenu(Point screen)
        {
            var menu = new ContextMenuStrip { ShowImageMargin = false, BackColor = Theme.FromHex("#1B2142"), ForeColor = Color.White, Font = Theme.Font(10f) };
            Add(menu, "Gaming and repair...", delegate { using (var dialog = new RepairForm()) dialog.ShowDialog(this); });
            Add(menu, "Settings...", ShowSettingsDialog);
            Add(menu, "Open install log", OpenLog);
            menu.Items.Add(new ToolStripSeparator());
            Add(menu, "NVIDIA drivers (website)", delegate { OpenUrl(DriverSources.OfficialSite(Vendor.Nvidia)); });
            Add(menu, "AMD drivers (website)", delegate { OpenUrl(DriverSources.OfficialSite(Vendor.Amd)); });
            Add(menu, "Intel Download Center", delegate { OpenUrl(DriverSources.OfficialSite(Vendor.Intel)); });
            menu.Closed += delegate { BeginInvoke(new Action(menu.Dispose)); };
            menu.Show(new Point(Math.Max(0, screen.X - 200), screen.Y));
        }

        private static void Add(ContextMenuStrip menu, string text, Action action)
        {
            var item = new ToolStripMenuItem(text) { ForeColor = Color.White, Padding = new Padding(6, 6, 6, 6) };
            item.Click += delegate { action(); };
            menu.Items.Add(item);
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
                if (!File.Exists(path)) { MessageBox.Show(this, "No install log yet.", "DriversGet"); return; }
                Process.Start("notepad.exe", "\"" + path + "\"");
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "DriversGet"); }
        }

        private void OpenUrl(string url)
        {
            try { Process.Start(url); }
            catch (Exception ex) { MessageBox.Show(this, "Could not open " + url + "\n\n" + ex.Message, "DriversGet"); }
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
