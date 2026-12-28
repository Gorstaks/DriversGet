using System;
using System.Diagnostics;
using System.Drawing;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DriversGet
{
    public class CatalogForm : Form
    {
        private readonly CheckedListBox updates = new CheckedListBox {
            Dock = DockStyle.Fill, CheckOnClick = true, HorizontalScrollbar = true,
            BackColor = Theme.Card, ForeColor = Theme.Text, IntegralHeight = false };
        private readonly TextBox inventory = Report();
        private readonly TextBox history = Report();
        private readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill };
        private readonly Label status = new Label { Dock = DockStyle.Bottom, Height = 48 };
        private readonly ComboBox snappy = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
        private readonly Button auto = Theme.MakeButton("Auto update...", true);
        private readonly Button scan = Theme.MakeButton("Scan again", false);
        private readonly Button download = Theme.MakeButton("Download selected row", false);
        private readonly Button install = Theme.MakeButton("Install checked", true);
        private readonly bool admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        private CatalogResult result;
        private bool applying;

        private static TextBox Report()
        {
            return new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill,
                ScrollBars = ScrollBars.Both, WordWrap = false, BackColor = Theme.Card, ForeColor = Theme.Text };
        }

        public CatalogForm()
        {
            Text = "DriversGet | All devices" + (admin ? " (Administrator)" : "");
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(920, 540);
            MinimumSize = new Size(800, 420);
            BackColor = Theme.Background;
            ForeColor = Theme.Text;
            Font = Theme.Font(9.5f);
            Padding = new Padding(14);
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48 };
            foreach (Button b in new[] { auto, scan, download, install })
            {
                b.Width = 176;
                bar.Controls.Add(b);
            }
            if (!admin) install.Text = "Rescan as admin...";
            tabs.TabPages.Add("Windows Update");
            tabs.TabPages.Add("Hardware and IDs");
            tabs.TabPages.Add("Activity");
            tabs.TabPages[0].Controls.Add(updates);
            tabs.TabPages[1].Controls.Add(inventory);
            tabs.TabPages[2].Controls.Add(history);
            Controls.Add(tabs);
            Controls.Add(status);
            Controls.Add(bar);
            snappy.Items.AddRange(new object[] {
                "Official sources only",
                "Last resort for missing drivers: download selected Snappy packs via BitTorrent",
                "Last resort for missing drivers: use an extracted local driver folder" });
            snappy.SelectedIndex = 0;
            Controls.Add(snappy);
            Controls.Add(new Label { Text = "Auto update checks manufacturers first, then Microsoft. Choose a fallback below. Checkboxes apply only to Install checked.",
                Height = 34, Dock = DockStyle.Top });
            updates.ItemCheck += delegate(object sender, ItemCheckEventArgs e) {
                if (result.Drivers[e.Index].SkipReason != null) e.NewValue = CheckState.Unchecked;
            };
            auto.Click += delegate { AutoUpdate(); };
            scan.Click += delegate { Search(); };
            download.Click += delegate { RunBatch(false); };
            install.Click += delegate { RunBatch(true); };
            FormClosing += delegate(object sender, FormClosingEventArgs e) {
                if (applying && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            };
            Shown += delegate { Search(); };
        }

        private void Busy(string message)
        {
            status.Text = message;
            snappy.Enabled = auto.Enabled = install.Enabled = download.Enabled = scan.Enabled = updates.Enabled = false;
        }

        private async void Search()
        {
            Busy("Reading connected hardware and checking Windows Update...");
            updates.Items.Clear();
            tabs.SelectedIndex = 0;
            var hardware = new Hardware();
            try { await Task.Run(() => hardware.Scan()); }
            catch (Exception ex) {
                hardware = new Hardware();
                hardware.Lines.Add("Hardware scan failed: " + ex.Message);
            }
            if (IsDisposed) return;
            hardware.Lines.Insert(0, WindowsTarget.Current.ToString());
            inventory.Lines = hardware.Lines.ToArray();
            result = await Task.Run(() => WindowsDriverCatalog.SearchDrivers());
            if (IsDisposed) return;
            snappy.Enabled = auto.Enabled = scan.Enabled = updates.Enabled = true;
            if (!result.Success) { status.Text = result.Error; return; }
            bool eligible = false;
            foreach (CatalogDriver d in result.Drivers)
            {
                hardware.Compare(d);
                eligible |= d.SkipReason == null;
                updates.Items.Add("[" + (d.SkipReason ?? (d.Recommended ? "Recommended" : "Optional"))
                    + "] " + d.DisplayLine, d.Recommended && d.SkipReason == null);
            }
            install.Enabled = eligible;
            download.Enabled = updates.Items.Count > 0;
            status.Text = (result.Error == null ? "" : result.Error + " ") + result.Drivers.Count + " offer(s), " + updates.CheckedItems.Count +
                " checked. Code 28 in Hardware indicates a missing driver. Use its ID to check OEM support.";
        }

        private async void AutoUpdate()
        {
            if (!admin)
            {
                try { Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--drivers")
                    { Verb = "runas", UseShellExecute = true }); Close(); }
                catch (Exception ex) { status.Text = ex.Message; }
                return;
            }
            bool useSnappy = snappy.SelectedIndex == 1;
            string local = null;
            if (snappy.SelectedIndex == 2)
            {
                using (var dialog = new FolderBrowserDialog { Description = "Select trusted unpacked driver packs" })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    local = dialog.SelectedPath;
                }
            }
            var choice = MessageBox.Show(this,
                "Automatically download and silently install matching drivers across all devices? This ignores the manual checkboxes.\n\n" +
                "Checks send model information to supported manufacturers and hardware IDs to Microsoft. Downloads can take several GB. Save work first. Devices may disconnect.\n\n" +
                (useSnappy ? "If drivers are still missing, Snappy will download selected packs via BitTorrent. Peers can see your IP address and data may be uploaded." : local == null ? "Official sources only." : "Missing drivers only from " + local),
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (choice != DialogResult.Yes) return;

            applying = true;
            Busy("Checking drivers. See Activity for progress...");
            tabs.SelectedIndex = 2;
            try
            {
                Action<string> log = message => BeginInvoke(new Action(delegate {
                    history.AppendText(message + Environment.NewLine);
                }));
                bool restart = await Task.Run(() => DriverPipeline.Run(useSnappy, local, log));
                status.Text = restart ? "Restart Windows manually before continuing."
                    : "Checks finished. Review Activity for skipped packages and failures, then scan again.";
            }
            catch (Exception ex) { status.Text = "Stopped | " + ex.Message; }
            finally
            {
                applying = false;
                scan.Enabled = true;
                updates.Items.Clear();
            }
        }

        private async void RunBatch(bool apply)
        {
            if (apply && !admin)
            {
                try { Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--drivers")
                    { Verb = "runas", UseShellExecute = true }); Close(); }
                catch (Exception ex) { status.Text = ex.Message; }
                return;
            }
            var batch = new System.Collections.Generic.List<CatalogDriver>();
            if (apply)
                foreach (int i in updates.CheckedIndices) batch.Add(result.Drivers[i]);
            else if (updates.SelectedIndex >= 0) batch.Add(result.Drivers[updates.SelectedIndex]);
            if (batch.Count == 0) { status.Text = "Select a driver first."; return; }
            if (apply && MessageBox.Show(this, "Download and silently install " + batch.Count +
                " checked update(s)? Save work first. Devices may disconnect and a restart may be needed.",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            applying = true;
            tabs.SelectedIndex = 2;
            bool restart = false;
            int done = 0;
            foreach (CatalogDriver d in batch)
            {
                Busy((++done) + " / " + batch.Count + "   " + d.Title);
                string message = await Task.Run(() => WindowsDriverCatalog.Apply(d, apply, out restart));
                history.AppendText(message + "  |  " + d.Title + Environment.NewLine);
                if (restart) break;
            }
            applying = false;
            snappy.Enabled = auto.Enabled = scan.Enabled = true;
            updates.Enabled = download.Enabled = !apply;
            install.Enabled = !apply && result.Drivers.Exists(d => d.SkipReason == null);
            status.Text = restart ? "Restart Windows manually, then scan again. Remaining updates were skipped."
                : "Review activity for results. Scan again to refresh available updates.";
        }
    }
}
