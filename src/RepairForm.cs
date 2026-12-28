using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Principal;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Security.AccessControl;
using System.Net;
using System.Security.Cryptography.X509Certificates;

using System.Threading.Tasks;
using System.Windows.Forms;

namespace DriversGet
{
    internal static class VerifiedDownloads
    {
        internal static void Check(string file, string publisher)
        {
            // The file path is data, never interpolated into a command.
            string shell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            var start = new ProcessStartInfo(shell, "-NoProfile -NonInteractive -Command \"if ((Get-AuthenticodeSignature -LiteralPath $env:DRIVERSGET_FILE).Status -ne 'Valid') {exit 1}\"")
                { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory };
            start.EnvironmentVariables["DRIVERSGET_FILE"] = file;
            using (var proc = Process.Start(start))
            {
                proc.WaitForExit();
                if (proc.ExitCode != 0) throw new InvalidDataException("Windows could not verify the package signature.");
            }
            using (var cert = new X509Certificate2(X509Certificate.CreateFromSignedFile(file)))
                if (!string.Equals(cert.GetNameInfo(X509NameType.SimpleName, false), publisher, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Unexpected publisher for " + Path.GetFileName(file));
        }

        internal static string Fetch(string url, string publisher, bool privateSetup = false)
        {
            Uri uri = new Uri(url);
            string name = Path.GetFileName(uri.AbsolutePath);
            if (uri.Scheme != "https" || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                !(uri.Host == "downloadmirror.intel.com" || uri.Host == "aka.ms" || uri.Host == "download.microsoft.com"))
                throw new InvalidDataException("Unexpected installer address");
            string folder = Path.Combine(privateSetup ? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) :
                AppSettings.DefaultDownloadFolder(), "DriversGet-" + Guid.NewGuid().ToString("N"));
            if (privateSetup)
            {
                var security = new DirectorySecurity();
                security.SetAccessRuleProtection(true, false);
                foreach (var sid in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid })
                    security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid, null), FileSystemRights.FullControl,
                        InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                Directory.CreateDirectory(folder, security);
            }
            else Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, name);
            DriverSources.EnsureTls();
            try
            {
                using (var client = new WebClient()) client.DownloadFile(uri, path);
                Check(path, publisher);
                return path;
            }
            catch
            {
                File.Delete(path);
                if (privateSetup) Directory.Delete(folder);
                throw;
            }
        }
    }

    internal sealed class RepairForm : Form
    {
        private readonly TextBox report = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            BackColor = Theme.Input, ForeColor = Theme.Text, Dock = DockStyle.Fill };
        private readonly FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 94 };
        private bool busy;
        private readonly CheckedListBox choices = new CheckedListBox { Dock = DockStyle.Top, Height = 145,
            IntegralHeight = false, CheckOnClick = true, HorizontalScrollbar = true, BackColor = Theme.Input, ForeColor = Theme.Text };
        private readonly bool admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        private readonly Button apply;

        internal RepairForm()
        {
            Text = "DriversGet | Gaming and repair";
            ClientSize = new Size(820, 600);
            MinimumSize = new Size(780, 460);
            StartPosition = FormStartPosition.CenterParent;
            Padding = new Padding(16);
            Font = Theme.Font(9.5f);
            BackColor = Theme.Background;
            ForeColor = Theme.Text;
            Controls.Add(report);
            Controls.Add(actions);
            Controls.Add(choices);
            Controls.Add(new Label { Text = "Dry run by default. Select repairs after reviewing the report. Legacy DLLs are optional.",
                Height = 32, Dock = DockStyle.Top });
            Add("Dry run", Scan);
            apply = Add(admin ? "Apply selected..." : "Review as admin...", Apply);
            choices.ItemCheck += delegate(object sender, ItemCheckEventArgs e)
            {
                apply.Enabled = !admin || choices.CheckedItems.Count + (e.NewValue == CheckState.Checked ? 1 : -1) > 0;
            };
            Add("Driver scan", () => { using (var dialog = new CatalogForm()) dialog.ShowDialog(this); });
            Add("More tools...", Tools);
            actions.Height = 48;
            FormClosing += (s,e) => { if (busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
            Shown += delegate { Scan(); };
        }

        private Button Add(string text, Action action)
        {
            var b = Theme.MakeButton(text, false);
            b.Width = 170;
            b.Click += delegate { try { action(); } catch (Exception ex) { report.AppendText(Environment.NewLine + ex.Message); } };
            actions.Controls.Add(b);
            return b;
        }

        private void Tools()
        {
            var menu = new ContextMenuStrip();
            if (WindowsTarget.Current.ModernDesktop || WindowsTarget.Current.Product == "Windows 10")
            {
                menu.Items.Add("Visual C++ x86 setup...", null, delegate { Setup(RuntimeRepair.Visual + "x86.exe"); });
                if (SystemInfo.Is64BitOs) menu.Items.Add("Visual C++ x64 setup...", null, delegate { Setup(RuntimeRepair.Visual + "x64.exe"); });
            }
            if (!WindowsTarget.Current.Server)
                menu.Items.Add("DirectX web setup...", null, delegate { Setup("https://download.microsoft.com/download/1/7/1/1718ccc4-6315-4d8e-9543-8e28a4e18c4c/dxwebsetup.exe"); });
            menu.Items.Add("Display settings", null, delegate { OpenTool(WindowsTarget.Current.ModernDesktop ? "ms-settings:display" : "desk.cpl"); });
            menu.Items.Add("Device Manager", null, delegate { OpenTool("devmgmt.msc"); });
            menu.Items.Add("Disk Cleanup", null, delegate { OpenTool("cleanmgr.exe"); });
            menu.Closed += delegate { menu.Dispose(); };
            menu.Show(Cursor.Position);
        }

        private void OpenTool(string name)
        {
            try { Process.Start(name.StartsWith("ms-settings:") ? name : Path.Combine(Environment.SystemDirectory, name)); }
            catch (Exception ex) { report.AppendText(Environment.NewLine + ex.Message); }
        }

        internal static string Inspect() { return RepairPlan.Scan().Preview(); }

        private void Busy(bool value)
        {
            busy = value;
            actions.Enabled = choices.Enabled = !value;
        }

        private async void Scan()
        {
            Busy(true);
            choices.Items.Clear();
            report.Text = "Checking runtime files, driver packages and monitor modes...";
            try
            {
                var plan = await Task.Run(() => RepairPlan.Scan());
                foreach (var item in plan.Items) choices.Items.Add(item, false);
                report.Text = plan.Preview();
                apply.Enabled = !admin && plan.Items.Count != 0;
            }
            catch (Exception ex) { report.Text = ex.Message; }
            finally { Busy(false); }
        }

        private async void Apply()
        {
            if (!admin)
            {
                Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--repair") { Verb = "runas", UseShellExecute = true });
                Close();
                return;
            }
            var selected = choices.CheckedItems.Cast<object>().ToList();
            if (selected.Count == 0) return;
            string summary = string.Join(Environment.NewLine, selected.Select(x => x.ToString()));
            if (MessageBox.Show(this, "Apply these changes now? Save your work first. Microsoft runtime packages will be downloaded for selected DLL repairs. Selected obsolete packages will be backed up and removed. Display changes require a second confirmation.\n\n" + summary,
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Busy(true);
            report.Text = "Applying selected repairs..." + Environment.NewLine;
            try
            {
                foreach (object item in selected)
                {
                    report.AppendText(item + Environment.NewLine);
                    bool restart = false;
                    try
                    {
                        var display = item as DisplayRepair;
                        string message = display != null ? display.Apply(this) : await Task.Run(() =>
                        {
                            var old = item as ObsoleteDriver;
                            if (old != null) return old.Remove();
                            var runtime = (RuntimeRepair)item;
                            var fresh = RuntimeRepair.Scan(new List<string>()).FirstOrDefault(r => r.Url == runtime.Url);
                            if (fresh == null || fresh.Arguments != runtime.Arguments || !fresh.Files.SequenceEqual(runtime.Files))
                                return "Runtime status changed. Run a fresh dry run.";
                            return fresh.Apply(out restart);
                        });
                        report.AppendText(message + Environment.NewLine);
                    }
                    catch (Exception ex) { report.AppendText("Repair stopped. " + ex.Message + Environment.NewLine); }
                    if (restart) break;
                }
                report.AppendText("Run another dry run to refresh the report.");
            }
            finally { choices.Items.Clear(); apply.Enabled = false; Busy(false); }
        }

        private async void Setup(string url)
        {
            if (MessageBox.Show(this, "Download, verify and open Microsoft setup for " + Path.GetFileName(url) + "?",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            busy = true;
            actions.Enabled = false;
            report.AppendText(Environment.NewLine + "Downloading and verifying...");
            try
            {
                string file = await Task.Run(() => VerifiedDownloads.Fetch(url, "Microsoft Corporation"));
                report.AppendText(Environment.NewLine + file + Environment.NewLine);
                Process.Start(new ProcessStartInfo(file) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(file) });
            }
            catch (Exception ex) { report.AppendText(Environment.NewLine + ex.Message); }
            finally { actions.Enabled = true; busy = false; }
        }
    }
}
