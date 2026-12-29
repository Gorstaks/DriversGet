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
        private readonly System.Windows.Forms.Timer _refit = new System.Windows.Forms.Timer { Interval = 200 };
        private Size _preferredClient = new Size(1040, 740);
        private FormWindowState _lastState;
        private Size _resizeStart;
        private readonly ContextMenuStrip _menu = new ContextMenuStrip();

        // When true, the form closes for real instead of hiding to tray.
        public bool AllowRealClose { get; set; }

        public event EventHandler SettingsChanged;

        public MainForm(AppSettings settings)
        {
            _settings = settings;
            Text = "DriversGet";
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = _preferredClient;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.FromHex("#0D1122");
            DoubleBuffered = true;
            _stage = new Stage(settings);
            _stage.ShowMenu = ShowMenu;
            BuildMenu();
            Controls.Add(_stage);
            _refit.Tick += delegate { _refit.Stop(); FitWindow(false); };
            DpiChanged += delegate { ScheduleFit(); };
            VisibleChanged += delegate { if (Visible && _started) ScheduleFit(); };
            Resize += delegate
            {
                if (_lastState == WindowState) return;
                _lastState = WindowState;
                if (WindowState == FormWindowState.Normal) ScheduleFit();
            };
            ResizeBegin += delegate { _resizeStart = ClientSize; };
            ResizeEnd += delegate
            {
                if (WindowState != FormWindowState.Normal || ClientSize == _resizeStart || _refit.Enabled) return;
                _preferredClient = new Size(Math.Max(860, (int)Math.Round(ClientSize.Width * 96d / DeviceDpi)),
                    Math.Max(580, (int)Math.Round(ClientSize.Height * 96d / DeviceDpi)));
            };
            Shown += delegate
            {
                if (_started) return;
                _started = true;
                FitWindow(true);
                _stage.StartScan();
            };
        }

        // Keep the user's logical size separate from temporary low-resolution
        // bounds while a graphics driver resets the desktop.
        internal static Rectangle FitBounds(Rectangle work, Point origin, Size logical, Size frame, int dpi)
        {
            double scale = Math.Max(96, dpi) / 96d;
            int width = Math.Min(work.Width, (int)Math.Round(logical.Width * scale) + frame.Width);
            int height = Math.Min(work.Height, (int)Math.Round(logical.Height * scale) + frame.Height);
            return new Rectangle(Math.Max(work.Left, Math.Min(origin.X, work.Right - width)),
                Math.Max(work.Top, Math.Min(origin.Y, work.Bottom - height)), width, height);
        }

        private void FitWindow(bool center)
        {
            if (!Visible || WindowState != FormWindowState.Normal || IsDisposed) return;
            Rectangle work = Screen.FromHandle(Handle).WorkingArea;
            if (work.Width <= 0 || work.Height <= 0) return;
            Size frame = Size - ClientSize;
            Rectangle desired = FitBounds(work, Location, _preferredClient, frame, DeviceDpi);
            if (center) desired.Location = new Point(work.Left + (work.Width - desired.Width) / 2,
                work.Top + (work.Height - desired.Height) / 2);
            MinimumSize = FitBounds(work, Location, new Size(860, 580), frame, DeviceDpi).Size;
            Bounds = desired;
            _stage.Invalidate();
        }

        private void ScheduleFit()
        {
            if (!_started || Disposing || IsDisposed) return;
            _refit.Stop();
            _refit.Start();
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            // WM_DISPLAYCHANGE and SPI_SETWORKAREA (taskbar changes).
            if (m.Msg == 0x007E || (m.Msg == 0x001A && m.WParam.ToInt64() == 47)) ScheduleFit();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkTitle(Handle);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _refit.Dispose(); _menu.Dispose(); }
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
            Rectangle work = Screen.FromPoint(screen).WorkingArea;
            _menu.Show(new Point(Math.Max(work.Left, Math.Min(screen.X, work.Right) - size.Width),
                Math.Max(work.Top, Math.Min(screen.Y + 6, work.Bottom - size.Height))));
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
