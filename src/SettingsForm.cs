using System;
using System.Drawing;
using System.Windows.Forms;

namespace DriversGet
{
    // Small modal settings dialog styled to match the dark theme.
    public class SettingsForm : Form
    {
        private readonly AppSettings _settings;
        private TextBox _folderBox;
        private NumericUpDown _interval;
        private CheckBox _checkStartup;
        private CheckBox _startMin;
        private CheckBox _useWu;
        private CheckBox _catalog;

        public SettingsForm(AppSettings settings)
        {
            _settings = settings;
            BuildUi();
        }

        private void BuildUi()
        {
            Theme.Apply(this);
            Text = "DriversGet - Settings";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(580, 404);

            Controls.Add(new Label { Text = "Settings", ForeColor = Theme.TextBright, Font = Theme.Font(16f, FontStyle.Bold), AutoSize = true, Location = new Point(22, 16) });

            Controls.Add(NewLabel("Download folder", 24, 66));
            _folderBox = new TextBox { Text = _settings.DownloadFolder, BorderStyle = BorderStyle.None, ForeColor = Theme.TextBright, Font = Theme.Font(10.5f) };
            var folder = new CardPanel(_folderBox) { Location = new Point(24, 90), Size = new Size(410, 40), Padding = new Padding(12, 10, 10, 6) };
            Controls.Add(folder);
            Button browse = Theme.MakeButton("Browse...", false);
            browse.Location = new Point(446, 91);
            browse.Size = new Size(110, 38);
            browse.Click += delegate
            {
                using (FolderBrowserDialog dlg = new FolderBrowserDialog())
                {
                    dlg.SelectedPath = _folderBox.Text;
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                        _folderBox.Text = dlg.SelectedPath;
                }
            };
            Controls.Add(browse);

            Controls.Add(NewLabel("Check interval (hours)", 24, 150));
            _interval = new NumericUpDown
            {
                Minimum = 1, Maximum = 24 * 14, BorderStyle = BorderStyle.None,
                Value = Math.Max(1, Math.Min(24 * 14, _settings.CheckIntervalHours)),
                BackColor = Theme.Card, ForeColor = Theme.TextBright, Font = Theme.Font(10.5f)
            };
            // The built-in spin arrows ignore colors. Wheel and arrow keys still work.
            if (_interval.Controls.Count > 0) _interval.Controls[0].Visible = false;
            Controls.Add(new CardPanel(_interval) { Location = new Point(220, 142), Size = new Size(110, 38), Padding = new Padding(12, 8, 6, 4) });

            _checkStartup = Theme.MakeCheck("Check for updates on startup", _settings.CheckOnStartup);
            _checkStartup.Location = new Point(24, 198);
            Controls.Add(_checkStartup);
            _startMin = Theme.MakeCheck("Start minimized to tray", _settings.StartMinimized);
            _startMin.Location = new Point(24, 230);
            Controls.Add(_startMin);
            _useWu = Theme.MakeCheck("Also check Windows Update (slower)", _settings.UseWindowsUpdate);
            _useWu.Location = new Point(24, 262);
            Controls.Add(_useWu);
            _catalog = Theme.MakeCheck("Search Microsoft Update Catalog (sends hardware IDs)", _settings.UsePublicCatalog);
            _catalog.Location = new Point(24, 294);
            Controls.Add(_catalog);

            Button ok = Theme.MakeButton("Save", true);
            ok.Location = new Point(326, 346);
            ok.Size = new Size(110, 40);
            ok.Click += delegate
            {
                _settings.DownloadFolder = _folderBox.Text.Trim();
                _settings.CheckIntervalHours = (int)_interval.Value;
                _settings.CheckOnStartup = _checkStartup.Checked;
                _settings.StartMinimized = _startMin.Checked;
                _settings.UseWindowsUpdate = _useWu.Checked;
                _settings.UsePublicCatalog = _catalog.Checked;
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(ok);

            Button cancel = Theme.MakeButton("Cancel", false);
            cancel.Location = new Point(446, 346);
            cancel.Size = new Size(110, 40);
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
        }

        private Label NewLabel(string text, int x, int y)
        {
            return new Label { Text = text, ForeColor = Theme.TextMuted, Font = Theme.Font(10f), AutoSize = true, Location = new Point(x, y) };
        }    }
}
