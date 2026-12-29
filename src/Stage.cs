using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DriversGet
{
    // The whole main window is one custom-painted surface so every element
    // can animate. All coordinates are in 96 dpi "logical" units; OnPaint
    // applies the monitor Dpi.
    internal sealed class Stage : Control
    {
        private enum Mode { Scan, Results }

        private sealed class Btn
        {
            internal string Id;
            internal RectangleF Rect;
            internal Action Click;
            internal bool Enabled;
        }

        // ---- palette ------------------------------------------------------
        private static readonly Color BgTop = Theme.FromHex("#0D1122"), BgBottom = Theme.FromHex("#171C38");
        private static readonly Color CardColor = Theme.FromHex("#1B2142"), CardHot = Theme.FromHex("#252C54");
        private static readonly Color Edge = Theme.FromHex("#2C345F");
        private static readonly Color Ink = Color.White, Muted = Theme.FromHex("#A3ACD0"), Dim = Theme.FromHex("#6E769E");
        private static readonly Color Accent1 = Theme.FromHex("#6C7BFF"), Accent2 = Theme.FromHex("#2DD4F0");
        private static readonly Color Good = Theme.FromHex("#3DDC97"), Warn = Theme.FromHex("#FFB547"), Bad = Theme.FromHex("#FF6B6B");

        private const float HeaderH = 80, Pad = 36, RowH = 76, Gap = 10;

        private readonly AppSettings _settings;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly Timer _timer = new Timer { Interval = 16 };
        private readonly List<Btn> _btns = new List<Btn>();
        private readonly List<DriverItem> _items = new List<DriverItem>();
        private readonly Dictionary<string, float> _hover = new Dictionary<string, float>();
        private readonly Dictionary<string, Font> _fonts = new Dictionary<string, Font>();
        private readonly Dictionary<string, int> _phases = new Dictionary<string, int>();
        private readonly string _iconFont;

        private Mode _mode = Mode.Scan;
        private ScanEngine _engine;
        private string _catalogStatus = "";
        private double _last, _scanStart, _resultsStart;
        private float _sweep, _fade = 1, _countShown, _scroll, _scrollTarget, _progress, _cardScan;
        private int _devices, _blips;
        private float _devicesShown;
        private bool _vendorsDone, _scanDone, _installing, _installDone, _restart, _dragBar;
        private float _dragOffset;
        private List<DriverItem> _batch = new List<DriverItem>();
        private string _hot = "";
        private int _hotRow = -1;
        private float _mx, _my;
        private string _system = "";

        internal Action<Point> ShowMenu = delegate { };

        internal Stage(AppSettings settings)
        {
            _settings = settings;
            Dock = DockStyle.Fill;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            _iconFont = Theme.FontFamily != null && FontExists("Segoe MDL2 Assets") ? "Segoe MDL2 Assets" : null;
            _timer.Tick += delegate { Tick(); };
            _timer.Start();
            VisibleChanged += delegate { if (Visible) { _last = _clock.Elapsed.TotalSeconds; _timer.Start(); } else _timer.Stop(); };
        }

        private static bool FontExists(string name)
        {
            try { using (var f = new Font(name, 10f)) return string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase); }
            catch (Exception) { return false; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_engine != null) _engine.Cancel.Cancel();
                _timer.Dispose();
                foreach (Font f in _fonts.Values) f.Dispose();
                _fonts.Clear();
            }
            base.Dispose(disposing);
        }

        // Use the same transform for painting and hit testing on small desktops.
        internal static float LayoutScale(int width, int height, int dpi)
        {
            if (width <= 0 || height <= 0) return 1f;
            return Math.Min(Math.Max(1f, dpi / 96f), Math.Min(width / 860f, height / 580f));
        }

        private float Dpi { get { return LayoutScale(Width, Height, DeviceDpi); } }

        private Font F(float px, bool bold)
        {
            string key = px + (bold ? "b" : "r");
            Font f;
            if (!_fonts.TryGetValue(key, out f))
                _fonts[key] = f = new Font(Theme.FontFamily, px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            return f;
        }

        private Font Icons(float px)
        {
            string key = "i" + px;
            Font f;
            if (!_fonts.TryGetValue(key, out f))
                _fonts[key] = f = new Font(_iconFont ?? Theme.FontFamily, px, FontStyle.Regular, GraphicsUnit.Pixel);
            return f;
        }

        // ---- scanning -----------------------------------------------------

        internal void StartScan()
        {
            if (_installing) return;
            if (_engine != null) _engine.Cancel.Cancel();
            _catalogStatus = "";
            _items.Clear();
            _batch = new List<DriverItem>();
            _phases["hardware"] = 0; _phases["vendors"] = 0; _phases["update"] = 0;
            _mode = Mode.Scan;
            _vendorsDone = _scanDone = _installing = _installDone = _restart = false;
            _devices = _blips = 0;
            _devicesShown = _countShown = _scroll = _scrollTarget = _progress = 0;
            _scanStart = _clock.Elapsed.TotalSeconds;
            _system = WindowsTarget.Current.ToString();
            ScanEngine engine = _engine = new ScanEngine();
            engine.Progress = message => Post(engine, delegate { _catalogStatus = message; });
            engine.OnDevices = n => Post(engine, delegate { _devices = n; });
            engine.OnPhase = (name, finished) => Post(engine, delegate
            {
                if (name == "done") { _scanDone = true; return; }
                _phases[name] = finished ? 2 : 1;
                if (name == "vendors" && finished) _vendorsDone = true;
            });
            engine.OnItem = item => Post(engine, delegate { AddItem(item); });
            engine.OnLog = message => InstallRun.Append("scan | " + message);
            engine.Start(_settings.UseWindowsUpdate, _settings.UsePublicCatalog);
            Invalidate();
        }

        private void Post(ScanEngine source, Action action)
        {
            Post(delegate { if (source == _engine) action(); });
        }

        private void Post(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(action); } catch (InvalidOperationException) { }
        }

        private static int Rank(string kind)
        {
            switch (kind)
            {
                case "display": return 0;
                case "chipset": return 1;
                case "ethernet": return 2;
                case "wifi": return 3;
                case "bluetooth": return 4;
                case "audio": return 5;
                default: return 6;
            }
        }

        private void AddItem(DriverItem item)
        {
            foreach (DriverItem other in _items)
                if (other.Key == item.Key && other.Detail == item.Detail && other.Title == item.Title && other.Offered == item.Offered && other.Source == item.Source) return;
            item.CheckAnim = item.Checked ? 1 : 0;
            int index = 0;
            while (index < _items.Count && (Rank(_items[index].Kind) < Rank(item.Kind) ||
                (Rank(_items[index].Kind) == Rank(item.Kind) && string.Compare(_items[index].Title, item.Title, StringComparison.OrdinalIgnoreCase) <= 0)))
                index++;
            // Rows that arrive after the list is visible start immediately.
            item.Appear = _mode == Mode.Results ? 0.001f : -Math.Min(index, 14) * 0.12f;
            _items.Insert(index, item);
        }

        private void SwitchToResults()
        {
            _mode = Mode.Results;
            _fade = 0;
            _resultsStart = _clock.Elapsed.TotalSeconds;
            for (int i = 0; i < _items.Count; i++)
                _items[i].Appear = -Math.Min(i, 14) * 0.12f;
        }

        // ---- animation ----------------------------------------------------

        private static float Ease(float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return 1 - (1 - t) * (1 - t) * (1 - t);
        }

        private static float Toward(float value, float target, float rate)
        {
            float next = value + (target - value) * Math.Min(1, rate);
            return Math.Abs(next - target) < 0.002f ? target : next;
        }

        private void Tick()
        {
            double now = _clock.Elapsed.TotalSeconds;
            float dt = (float)Math.Min(0.05, now - _last);
            _last = now;
            bool animate = false;

            foreach (Btn b in _btns)
            {
                float h;
                _hover.TryGetValue(b.Id, out h);
                float target = b.Enabled && _hot == b.Id ? 1 : 0;
                if (h != target) { _hover[b.Id] = Toward(h, target, dt * 14); animate = true; }
            }

            if (_mode == Mode.Scan)
            {
                _sweep = (_sweep + dt * 150) % 360;
                float wanted = Math.Min(_devices, 90);
                if (_blips < wanted) _blips = Math.Min((int)wanted, _blips + Math.Max(1, (int)(dt * 240)));
                _devicesShown = Toward(_devicesShown, _devices, dt * 6);
                if (_vendorsDone && now - _scanStart > 1.6) SwitchToResults();
                animate = true;
            }
            else
            {
                _fade = Toward(_fade, 1, dt * 5);
                _countShown = Toward(_countShown, _items.Count, dt * 8);
                _cardScan = (_cardScan + dt * 0.9f) % 1;
                if (_fade < 1 || _countShown != _items.Count) animate = true;
                for (int i = 0; i < _items.Count; i++)
                {
                    DriverItem it = _items[i];
                    if (it.Appear < 1) { it.Appear += dt * 3.2f; animate = true; }
                    float ca = it.Checked ? 1 : 0;
                    if (it.CheckAnim != ca) { it.CheckAnim = Toward(it.CheckAnim, ca, dt * 16); animate = true; }
                    float ha = _hotRow == i ? 1 : 0;
                    if (it.HoverAnim != ha) { it.HoverAnim = Toward(it.HoverAnim, ha, dt * 14); animate = true; }
                    if (it.State == ItemState.Working) animate = true;
                }
                float max = MaxScroll();
                _scrollTarget = Math.Max(0, Math.Min(max, _scrollTarget));
                if (_scroll != _scrollTarget) { _scroll = Toward(_scroll, _scrollTarget, dt * 14); animate = true; }
                if (_installing || !_scanDone) animate = true;
                if (_installing || _installDone)
                {
                    float done = 0;
                    foreach (DriverItem it in _batch)
                        done += it.State == ItemState.Working ? 0.5f : (it.State == ItemState.Done || it.State == ItemState.Failed || it.State == ItemState.Restart) ? 1 : 0;
                    float want = _batch.Count == 0 ? 0 : done / _batch.Count;
                    if (_progress != want) { _progress = Toward(_progress, want, dt * 5); animate = true; }
                }
            }
            if (animate) Invalidate();
        }

        // ---- layout helpers -----------------------------------------------

        private float ListTop { get { return HeaderH + 150 + (_scanDone ? 0 : 34); } }

        private float ViewH { get { return Height / Dpi - ListTop - 16; } }

        private float MaxScroll()
        {
            return Math.Max(0, _items.Count * (RowH + Gap) - Gap - ViewH);
        }

        private int RowAt(float x, float y)
        {
            float W = Width / Dpi;
            if (_mode != Mode.Results || x < Pad || x > W - Pad || y < ListTop || y > ListTop + ViewH) return -1;
            float rel = y - ListTop + _scroll;
            int index = (int)(rel / (RowH + Gap));
            if (index < 0 || index >= _items.Count || rel - index * (RowH + Gap) > RowH) return -1;
            return index;
        }

        private RectangleF BarTrack(float W)
        {
            float view = ViewH, total = _items.Count * (RowH + Gap);
            if (total <= view) return RectangleF.Empty;
            float thumb = Math.Max(40, view * view / total);
            float y = ListTop + (view - thumb) * (_scroll / MaxScroll());
            return new RectangleF(W - 14, y, 6, thumb);
        }

        // ---- input --------------------------------------------------------

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _mx = e.X / Dpi; _my = e.Y / Dpi;
            if (_dragBar)
            {
                float track = ViewH - BarTrack(Width / Dpi).Height;
                if (track > 0) _scrollTarget = _scroll = Math.Max(0, Math.Min(MaxScroll(), (_my - ListTop - _dragOffset) / track * MaxScroll()));
                Invalidate();
                return;
            }
            string hot = "";
            foreach (Btn b in _btns)
                if (b.Enabled && b.Rect.Contains(_mx, _my)) { hot = b.Id; break; }
            int row = hot.Length == 0 ? RowAt(_mx, _my) : -1;
            if (hot != _hot || row != _hotRow)
            {
                _hot = hot; _hotRow = row;
                Cursor = hot.Length != 0 || (row >= 0 && !_installing) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hot = ""; _hotRow = -1; _mx = _my = -1;
            Cursor = Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            RectangleF bar = BarTrack(Width / Dpi);
            float x = e.X / Dpi, y = e.Y / Dpi;
            if (!bar.IsEmpty && x >= bar.X - 8 && y >= bar.Y && y <= bar.Bottom)
            {
                _dragBar = true;
                _dragOffset = y - bar.Y;
                Capture = true;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragBar) { _dragBar = false; Capture = false; return; }
            float x = e.X / Dpi, y = e.Y / Dpi;
            foreach (Btn b in _btns)
                if (b.Enabled && b.Rect.Contains(x, y)) { b.Click(); Invalidate(); return; }
            int row = RowAt(x, y);
            if (row >= 0 && !_installing && _items[row].State == ItemState.Ready)
            {
                _items[row].Checked = !_items[row].Checked;
                Invalidate();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            _scrollTarget = Math.Max(0, Math.Min(MaxScroll(), _scrollTarget - e.Delta / 120f * 110));
            Invalidate();
        }

        // ---- install ------------------------------------------------------

        private static bool IsAdmin()
        {
            using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }

        private IEnumerable<DriverItem> Selectable()
        {
            return _items.Where(i => i.State == ItemState.Ready || i.State == ItemState.Failed);
        }

        private bool _downloading;

        private void DownloadAll()
        {
            if (_installing) return;
            var items = Selectable().Where(i => i.Download != null).ToList();
            if (items.Count == 0) return;
            string folder = _settings.DownloadFolder;
            if (Theme.Ask(FindForm(), "Download " + items.Count + " packages without installing?\n\nCatalog packages go to " +
                folder + ". Vendor packages go there too. Windows Update uses its own cache. Dell Command Update runs separately.",
                "DriversGet", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            _downloading = _installing = true;
            _installDone = false;
            _batch = items;
            _progress = 0;
            foreach (var item in items) item.State = ItemState.Queued;
            Task.Run(() =>
            {
                foreach (var item in items)
                {
                    item.State = ItemState.Working;
                    item.Message = "Downloading...";
                    try
                    {
                        item.Message = "Saved | " + item.Download(folder);
                        item.State = ItemState.Done;
                    }
                    catch (Exception ex)
                    {
                        item.Message = "Download failed | " + ex.Message;
                        item.State = ItemState.Failed;
                    }
                    InstallRun.Append(item.Title + " | " + item.Message);
                    Post(delegate { Invalidate(); });
                }
                Post(delegate
                {
                    int saved = items.Count(i => i.State == ItemState.Done);
                    foreach (var item in items.Where(i => i.State == ItemState.Done)) item.State = ItemState.Ready;
                    _batch = new List<DriverItem>();
                    _downloading = _installing = false;
                    Invalidate();
                    Theme.Ask(FindForm(), saved + " downloaded, " + (items.Count - saved) +
                        " failed. No drivers were installed. See the log for details.", "DriversGet", MessageBoxButtons.OK);
                });
            });
        }

        private void BeginInstall()
        {
            List<DriverItem> batch = Selectable().Where(i => i.Checked).ToList();
            if (batch.Count == 0 || _installing) return;
            if (!IsAdmin())
            {
                Theme.Ask(FindForm(), "Installing drivers needs administrator rights. Start DriversGet with Run as administrator.",
                    "DriversGet", MessageBoxButtons.OK);
                return;
            }
            if (Theme.Ask(FindForm(), "Install " + batch.Count + " driver update" + (batch.Count == 1 ? "" : "s") +
                "?\n\nUnused OEM drivers replaced by newer versions will be removed. This can prevent rollback. Save your work first. Windows may ask for a restart.",
                "DriversGet", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            foreach (DriverItem item in batch) { item.State = ItemState.Queued; item.Message = "Waiting"; }
            _batch = batch;
            _installing = true; _installDone = false; _progress = 0;
            Task.Run(() =>
            {
                bool restart = false;
                try { restart = InstallRun.Run(batch, () => Post(delegate { Invalidate(); })); }
                catch (Exception ex) { InstallRun.Append("install | " + ex.Message); }
                Post(delegate
                {
                    _installing = false; _installDone = true;
                    _restart = restart || batch.Any(i => i.State == ItemState.Restart);
                    Invalidate();
                });
            });
        }

        private void ToggleAll()
        {
            var rows = Selectable().ToList();
            bool all = rows.All(i => i.Checked);
            foreach (DriverItem i in rows) i.Checked = !all;
        }

        private void Restart()
        {
            if (Theme.Ask(FindForm(), "Restart Windows now?", "DriversGet", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 5")
                { UseShellExecute = false, CreateNoWindow = true });
        }

        // ---- painting -----------------------------------------------------

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float s = Dpi;
            g.ScaleTransform(s, s);
            float W = Width / s, H = Height / s;
            _btns.Clear();
            Background(g, W, H);
            if (_mode == Mode.Scan) DrawScan(g, W, H);
            else DrawResults(g, W, H);
            DrawHeader(g, W);
            if (_mode == Mode.Results && _fade < 1)
                using (var veil = new SolidBrush(Color.FromArgb((int)(255 * (1 - Ease(_fade))), BgTop)))
                    g.FillRectangle(veil, 0, HeaderH, W, H);
        }

        private static Color A(Color c, float alpha)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, (int)(c.A * alpha))), c.R, c.G, c.B);
        }

        private static GraphicsPath Round(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void FillRound(Graphics g, Brush brush, RectangleF r, float radius)
        {
            using (GraphicsPath p = Round(r, radius)) g.FillPath(brush, p);
        }

        private static void DrawRound(Graphics g, Pen pen, RectangleF r, float radius)
        {
            using (GraphicsPath p = Round(r, radius)) g.DrawPath(pen, p);
        }

        private void Put(Graphics g, string text, Font font, Color color, RectangleF box, StringAlignment h, StringAlignment v)
        {
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat(StringFormatFlags.NoWrap) { Alignment = h, LineAlignment = v, Trimming = StringTrimming.EllipsisCharacter })
                g.DrawString(text, font, brush, box, format);
        }

        private void Background(Graphics g, float W, float H)
        {
            using (var brush = new LinearGradientBrush(new RectangleF(0, 0, W, H + 1), BgTop, BgBottom, 90f))
                g.FillRectangle(brush, 0, 0, W + 1, H + 1);
            double t = _clock.Elapsed.TotalSeconds;
            Orb(g, (float)(W * 0.85 + Math.Sin(t * 0.25) * 60), (float)(H * 0.15 + Math.Cos(t * 0.21) * 40), 360, Accent1, 0.20f);
            Orb(g, (float)(W * 0.10 + Math.Cos(t * 0.19) * 50), (float)(H * 0.95 + Math.Sin(t * 0.23) * 40), 420, Accent2, 0.12f);
        }

        private static void Orb(Graphics g, float x, float y, float r, Color color, float alpha)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(x - r, y - r, r * 2, r * 2);
                using (var brush = new PathGradientBrush(path))
                {
                    brush.CenterColor = A(color, alpha);
                    brush.SurroundColors = new[] { Color.FromArgb(0, color) };
                    g.FillPath(brush, path);
                }
            }
        }

        private string Glyph(string kind)
        {
            if (_iconFont == null)
            {
                switch (kind)
                {
                    case "display": return "GPU";
                    case "wifi": return "WiFi";
                    case "ethernet": return "LAN";
                    case "bluetooth": return "BT";
                    case "audio": return "Au";
                    default: return "HW";
                }
            }
            switch (kind)
            {
                case "display": return "\uE7F4";
                case "wifi": return "\uE701";
                case "ethernet": return "\uE839";
                case "bluetooth": return "\uE702";
                case "audio": return "\uE767";
                default: return "\uE772";
            }
        }

        private static Color KindColor(string kind)
        {
            switch (kind)
            {
                case "display": return Theme.FromHex("#8B7BFF");
                case "wifi": return Theme.FromHex("#2DD4F0");
                case "ethernet": return Theme.FromHex("#4DA3FF");
                case "bluetooth": return Theme.FromHex("#5B8CFF");
                case "audio": return Theme.FromHex("#FF8FB1");
                case "chipset": return Theme.FromHex("#FFB547");
                default: return Theme.FromHex("#7FE0B2");
            }
        }

        private void DrawHeader(Graphics g, float W)
        {
            var logo = new RectangleF(Pad, 20, 44, 44);
            using (var brush = new LinearGradientBrush(logo, Accent1, Accent2, 45f)) FillRound(g, brush, logo, 13);
            Put(g, _iconFont != null ? "\uE896" : "DG", _iconFont != null ? Icons(22) : F(16, true), Ink, logo, StringAlignment.Center, StringAlignment.Center);
            Put(g, "DriversGet", F(22, true), Ink, new RectangleF(Pad + 58, 17, 300, 30), StringAlignment.Near, StringAlignment.Center);
            string sub = _mode == Mode.Scan ? "Scanning..." : _system;
            Put(g, sub, F(12.5f, false), Muted, new RectangleF(Pad + 59, 45, 520, 20), StringAlignment.Near, StringAlignment.Center);

            float x = W - Pad - 44;
            Button(g, "menu", new RectangleF(x, 20, 44, 44), "", _iconFont != null ? "\uE700" : "=", false, true, delegate { ShowMenu(PointToScreen(new Point((int)((x + 44) * Dpi), (int)(64 * Dpi)))); });
            if (_mode == Mode.Results && !_installing)
                Button(g, "rescan", new RectangleF(x - 140, 20, 128, 44), "Rescan", _iconFont != null ? "\uE72C" : "", false, true, StartScan);
            if (_mode == Mode.Results && !_installing && !_restart && Selectable().Any(i => i.Download != null))
                Button(g, "download", new RectangleF(x - 308, 20, 156, 44), _scanDone ? "Download all" : "Download listed", "", false, true, DownloadAll);
        }

        // ---- buttons ------------------------------------------------------

        private void Button(Graphics g, string id, RectangleF r, string text, string glyph, bool primary, bool enabled, Action click)
        {
            _btns.Add(new Btn { Id = id, Rect = r, Click = click, Enabled = enabled });
            float h;
            _hover.TryGetValue(id, out h);
            float radius = Math.Min(r.Height / 2, 14);
            if (primary)
            {
                if (enabled)
                    for (int i = 4; i >= 1; i--)
                    {
                        var glow = RectangleF.Inflate(r, i * 3, i * 3);
                        using (var brush = new SolidBrush(A(Accent1, (0.05f + 0.05f * h) * (5 - i) / 4f)))
                            FillRound(g, brush, glow, radius + i * 3);
                    }
                using (var brush = new LinearGradientBrush(r, enabled ? Accent1 : Edge, enabled ? Accent2 : Edge, 0f))
                    FillRound(g, brush, r, radius);
                if (h > 0) using (var brush = new SolidBrush(A(Color.White, 0.16f * h))) FillRound(g, brush, r, radius);
            }
            else
            {
                using (var brush = new SolidBrush(h > 0 ? Color.FromArgb(
                    (int)(CardColor.R + (CardHot.R - CardColor.R) * h), (int)(CardColor.G + (CardHot.G - CardColor.G) * h),
                    (int)(CardColor.B + (CardHot.B - CardColor.B) * h)) : CardColor))
                    FillRound(g, brush, r, radius);
                using (var pen = new Pen(h > 0 ? A(Accent2, 0.6f * h + 0.2f) : Edge, 1.2f)) DrawRound(g, pen, r, radius);
            }
            DrawButtonLabel(g, r, text, glyph, Color.White, primary ? 15 : 13.5f);
        }

        private void DrawButtonLabel(Graphics g, RectangleF r, string text, string glyph, Color color, float size)
        {
            Font font = F(size, true);
            float tw = text.Length == 0 ? 0 : g.MeasureString(text, font).Width - 6;
            float iw = glyph.Length == 0 ? 0 : 22;
            float x = r.X + (r.Width - tw - iw) / 2;
            if (glyph.Length != 0)
            {
                Put(g, glyph, _iconFont != null ? Icons(size + 1) : font, color, new RectangleF(x, r.Y, 22, r.Height), StringAlignment.Near, StringAlignment.Center);
                x += iw;
            }
            if (text.Length != 0)
                Put(g, text, font, color, new RectangleF(x, r.Y, tw + 12, r.Height), StringAlignment.Near, StringAlignment.Center);
        }

        // ---- scan view ----------------------------------------------------

        private void DrawScan(Graphics g, float W, float H)
        {
            float area = H - HeaderH;
            float R = Math.Max(90, Math.Min(W * 0.22f, area * 0.24f));
            float cx = W / 2, cy = HeaderH + area * 0.34f;
            double t = _clock.Elapsed.TotalSeconds;

            for (int k = 1; k <= 4; k++)
                using (var pen = new Pen(A(Accent2, 0.10f + 0.04f * k), 1.2f))
                    g.DrawEllipse(pen, cx - R * k / 4, cy - R * k / 4, R * k / 2, R * k / 2);
            using (var pen = new Pen(A(Accent2, 0.10f), 1f))
            {
                g.DrawLine(pen, cx - R, cy, cx + R, cy);
                g.DrawLine(pen, cx, cy - R, cx, cy + R);
            }

            float pulse = (float)((t * 0.45) % 1);
            using (var pen = new Pen(A(Accent1, 0.5f * (1 - pulse)), 2f))
                g.DrawEllipse(pen, cx - R * 0.4f - R * 0.6f * pulse, cy - R * 0.4f - R * 0.6f * pulse, (R * 0.4f + R * 0.6f * pulse) * 2, (R * 0.4f + R * 0.6f * pulse) * 2);

            var disc = new RectangleF(cx - R, cy - R, R * 2, R * 2);
            for (int i = 0; i < 44; i++)
                using (var brush = new SolidBrush(A(Accent2, 0.30f * (1 - i / 44f) * (1 - i / 44f))))
                    g.FillPie(brush, disc.X, disc.Y, disc.Width, disc.Height, _sweep - (i + 1) * 2.2f, 2.4f);
            double rad = _sweep * Math.PI / 180;
            using (var pen = new Pen(A(Accent2, 0.9f), 2.2f))
                g.DrawLine(pen, cx, cy, cx + (float)Math.Cos(rad) * R, cy + (float)Math.Sin(rad) * R);

            for (int i = 0; i < _blips; i++)
            {
                var rnd = new Random(i * 7919 + 13);
                float angle = (float)(rnd.NextDouble() * 360), dist = R * (0.42f + 0.55f * (float)rnd.NextDouble());
                float behind = (_sweep - angle + 720) % 360;
                float glow = Math.Max(0, 1 - behind / 150f);
                float bx = cx + (float)Math.Cos(angle * Math.PI / 180) * dist, by = cy + (float)Math.Sin(angle * Math.PI / 180) * dist;
                using (var brush = new SolidBrush(A(Accent2, 0.12f + 0.40f * glow)))
                    g.FillEllipse(brush, bx - 7, by - 7, 14, 14);
                using (var brush = new SolidBrush(A(Color.White, 0.35f + 0.65f * glow)))
                    g.FillEllipse(brush, bx - 2.5f, by - 2.5f, 5, 5);
            }

            var core = new RectangleF(cx - R * 0.34f, cy - R * 0.34f, R * 0.68f, R * 0.68f);
            using (var brush = new LinearGradientBrush(core, Accent1, Accent2, 45f)) g.FillEllipse(brush, core);
            Put(g, ((int)Math.Round(_devicesShown)).ToString(), F(Math.Max(26, R * 0.26f), true), Ink,
                new RectangleF(core.X, core.Y + core.Height * 0.18f, core.Width, core.Height * 0.4f), StringAlignment.Center, StringAlignment.Center);
            Put(g, "devices", F(13, false), A(Color.White, 0.85f), new RectangleF(core.X, core.Y + core.Height * 0.56f, core.Width, 22), StringAlignment.Center, StringAlignment.Center);

            float ty = cy + R + 26;
            string dots = new string('.', 1 + (int)(t * 2.5) % 3);
            Put(g, "Scanning your PC" + dots, F(26, true), Ink, new RectangleF(0, ty, W, 36), StringAlignment.Center, StringAlignment.Center);
            Put(g, _items.Count == 0 ? "Looking for drivers that need an update" : _items.Count + " update" + (_items.Count == 1 ? "" : "s") + " found so far",
                F(14, false), Muted, new RectangleF(0, ty + 38, W, 22), StringAlignment.Center, StringAlignment.Center);

            string[,] steps = {
                { "hardware", "Reading hardware" },
                { "vendors", "Checking manufacturer sources" },
                { "update", _settings.UseWindowsUpdate ? "Checking Windows Update" : "Windows Update is off" } };
            float py = ty + 78, px = W / 2 - 170;
            for (int i = 0; i < 3; i++)
            {
                int state;
                _phases.TryGetValue(steps[i, 0], out state);
                if (i == 2 && !_settings.UseWindowsUpdate) state = 3;
                DrawStep(g, px, py + i * 32, steps[i, 1], state, t);
            }
        }

        private void DrawStep(Graphics g, float x, float y, string label, int state, double t)
        {
            var dot = new RectangleF(x, y + 3, 18, 18);
            if (state == 2)
            {
                using (var brush = new SolidBrush(A(Good, 0.2f))) g.FillEllipse(brush, dot);
                Check(g, dot, Good, 1f, 2f);
            }
            else if (state == 1)
            {
                using (var pen = new Pen(A(Accent2, 0.2f), 2.2f)) g.DrawEllipse(pen, dot.X + 1, dot.Y + 1, 16, 16);
                using (var pen = new Pen(Accent2, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(pen, dot.X + 1, dot.Y + 1, 16, 16, (float)(t * 360 * 1.4 % 360), 100);
            }
            else
            {
                using (var pen = new Pen(Edge, 2f)) g.DrawEllipse(pen, dot.X + 1, dot.Y + 1, 16, 16);
            }
            Put(g, label, F(14.5f, false), state == 1 ? Ink : state == 2 ? Muted : Dim, new RectangleF(x + 30, y, 320, 24), StringAlignment.Near, StringAlignment.Center);
        }

        private static void Check(Graphics g, RectangleF box, Color color, float amount, float width)
        {
            if (amount <= 0) return;
            float cx = box.X + box.Width / 2, cy = box.Y + box.Height / 2, u = box.Width / 22f;
            PointF a = new PointF(cx - 5 * u, cy + 0.5f * u), b = new PointF(cx - 1.5f * u, cy + 4 * u), c = new PointF(cx + 5.5f * u, cy - 4 * u);
            using (var pen = new Pen(A(color, 1f), width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                float first = Math.Min(1, amount * 2), second = Math.Max(0, amount * 2 - 1);
                g.DrawLine(pen, a, new PointF(a.X + (b.X - a.X) * first, a.Y + (b.Y - a.Y) * first));
                if (second > 0) g.DrawLine(pen, b, new PointF(b.X + (c.X - b.X) * second, b.Y + (c.Y - b.Y) * second));
            }
        }

        // ---- results view -------------------------------------------------

        private void DrawResults(Graphics g, float W, float H)
        {
            double t = _clock.Elapsed.TotalSeconds;
            var rows = Selectable().ToList();
            int selected = rows.Count(i => i.Checked);
            double mb = rows.Where(i => i.Checked).Sum(i => i.SizeMb);
            int ok = _batch.Count(i => i.State == ItemState.Done), bad = _batch.Count(i => i.State == ItemState.Failed);

            // summary
            float top = HeaderH + 14;
            string number = ((int)Math.Round(_countShown)).ToString();
            Put(g, number, F(56, true), Ink, new RectangleF(Pad, top, 120, 70), StringAlignment.Near, StringAlignment.Center);
            float nw = g.MeasureString(number, F(56, true)).Width - 8;
            string headline = _downloading ? "Downloading drivers" : _installing ? "Installing drivers" : _installDone ? "Install finished" :
                _items.Count == 1 ? "driver update available" : "driver updates available";
            if (_items.Count == 0 && _scanDone) headline = "No updates found";
            if (_scanDone && _engine.Partial && !_installing && !_installDone) headline = "Partial scan - check the log";
            Put(g, headline, F(22, true), Ink, new RectangleF(Pad + nw + 10, top + 6, 520, 30), StringAlignment.Near, StringAlignment.Center);
            string detail;
            if (_installing) detail = ok + bad + " of " + _batch.Count + " done";
            else if (_installDone) detail = (ok - _batch.Count(i => i.Unchanged)) + " completed, " + _batch.Count(i => i.Unchanged) + " unchanged" + (bad > 0 ? ", " + bad + " failed" : "") + (_restart ? ". Restart Windows." : ". Rescan for new devices.");
            else if (_items.Count == 0) detail = _scanDone ? "No newer drivers were found for this PC." : "Still checking...";
            else detail = selected + " of " + rows.Count + " selected" + (mb > 0.5 ? "  |  about " + (mb >= 1024 ? (mb / 1024).ToString("0.0") + " GB" : mb.ToString("0") + " MB") : "");
            Put(g, detail, F(14, false), _installDone && bad > 0 ? Warn : Muted, new RectangleF(Pad + nw + 10, top + 38, 560, 24), StringAlignment.Near, StringAlignment.Center);

            // actions
            float bw = 250, bx = W - Pad - bw;
            if (_restart && !_installing)
                Button(g, "restart", new RectangleF(bx, top + 10, bw, 50), "Restart now", _iconFont != null ? "\uE72C" : "", true, true, Restart);
            else if (_installing || selected > 0)
            {
                var r = new RectangleF(bx, top + 10, bw, 50);
                if (_installing) DrawInstallBar(g, r);
                else Button(g, "install", r, "Update selected (" + selected + ")", _iconFont != null ? "\uE896" : "", true, true, BeginInstall);
            }
            if (!_installing && rows.Count > 0)
            {
                bool all = rows.All(i => i.Checked);
                var r = new RectangleF(bx - 150, top + 22, 138, 26);
                _btns.Add(new Btn { Id = "all", Rect = r, Click = ToggleAll, Enabled = true });
                float h;
                _hover.TryGetValue("all", out h);
                DrawCheckbox(g, new RectangleF(r.X, r.Y + 2, 22, 22), all ? 1 : (rows.Any(i => i.Checked) ? 0.5f : 0), h);
                Put(g, "Select all", F(14, false), Muted, new RectangleF(r.X + 32, r.Y, 110, 26), StringAlignment.Near, StringAlignment.Center);
            }

            if (!_scanDone)
            {
                float by = HeaderH + 14 + 78;
                float width = W - Pad * 2;
                using (var brush = new SolidBrush(A(Edge, 0.7f))) FillRound(g, brush, new RectangleF(Pad, by, width, 4), 2);
                float seg = width * 0.28f, pos = (float)((t * 0.55) % 1) * (width + seg) - seg;
                var clip = new RectangleF(Pad, by, width, 4);
                g.SetClip(clip, CombineMode.Replace);
                using (var brush = new LinearGradientBrush(new RectangleF(Pad + pos, by, seg, 4), Accent1, Accent2, 0f))
                    FillRound(g, brush, new RectangleF(Pad + pos, by, seg, 4), 2);
                g.ResetClip();
                Put(g, _catalogStatus.Length > 0 ? _catalogStatus : "Still checking Windows Update...",
                    F(12.5f, false), Muted, new RectangleF(Pad, by + 8, 560, 20), StringAlignment.Near, StringAlignment.Center);
                if (_settings.UseWindowsUpdate && _phases.ContainsKey("update") && _phases["update"] == 1)
                    LinkButton(g, "skip", new RectangleF(W - Pad - 220, by + 6, 220, 22), "Skip Windows Update", delegate { _engine.SkipWindowsUpdate = true; _phases["update"] = 2; });
                else if (_catalogStatus.Length > 0)
                    LinkButton(g, "stopCatalog", new RectangleF(W - Pad - 220, by + 6, 220, 22), "Stop catalog search", delegate { _engine.Cancel.Cancel(); _engine.Partial = true; });
            }

            if (_items.Count == 0)
            {
                if (_scanDone) DrawAllGood(g, W, H, t);
                return;
            }

            // list
            float viewTop = ListTop, viewH = ViewH;
            g.SetClip(new RectangleF(0, viewTop, W, viewH), CombineMode.Replace);
            for (int i = 0; i < _items.Count; i++)
            {
                float y = viewTop + i * (RowH + Gap) - _scroll;
                if (y + RowH < viewTop || y > viewTop + viewH) continue;
                DriverItem item = _items[i];
                if (item.Appear <= 0) continue;
                DrawRow(g, item, new RectangleF(Pad, y, W - Pad * 2 - 6, RowH), t);
            }
            g.ResetClip();

            RectangleF bar = BarTrack(W);
            if (!bar.IsEmpty)
                using (var brush = new SolidBrush(A(Color.White, _dragBar ? 0.5f : 0.22f))) FillRound(g, brush, bar, 3);
        }

        private void DrawAllGood(Graphics g, float W, float H, double t)
        {
            float cx = W / 2, cy = ListTop + (H - ListTop) * 0.36f;
            float grow = Ease((float)((t - _resultsStart) / 0.8));
            var ring = new RectangleF(cx - 60, cy - 60, 120, 120);
            for (int i = 3; i >= 1; i--)
                using (var brush = new SolidBrush(A(Good, 0.05f * grow))) g.FillEllipse(brush, RectangleF.Inflate(ring, i * 14, i * 14));
            using (var brush = new SolidBrush(A(Good, 0.16f * grow))) g.FillEllipse(brush, ring);
            using (var pen = new Pen(A(Good, grow), 4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(pen, ring, -90, 360 * grow);
            Check(g, new RectangleF(cx - 36, cy - 36, 72, 72), Good, Ease((float)((t - _resultsStart - 0.3) / 0.6)), 6f);
            Put(g, "No matching updates found in the sources checked", F(20, true), Ink, new RectangleF(0, cy + 84, W, 32), StringAlignment.Center, StringAlignment.Center);
        }

        private void DrawInstallBar(Graphics g, RectangleF r)
        {
            using (var brush = new SolidBrush(CardColor)) FillRound(g, brush, r, 14);
            g.SetClip(new RectangleF(r.X, r.Y, r.Width * Math.Max(0.04f, _progress), r.Height), CombineMode.Replace);
            using (var brush = new LinearGradientBrush(r, Accent1, Accent2, 0f)) FillRound(g, brush, r, 14);
            g.ResetClip();
            using (var pen = new Pen(Edge, 1.2f)) DrawRound(g, pen, r, 14);
            int done = _batch.Count(i => i.State == ItemState.Done || i.State == ItemState.Failed || i.State == ItemState.Restart);
            Put(g, (_downloading ? "Downloading " : "Installing ") + Math.Min(done + 1, _batch.Count) + " of " + _batch.Count, F(15, true), Ink, r, StringAlignment.Center, StringAlignment.Center);
        }

        private void LinkButton(Graphics g, string id, RectangleF r, string text, Action click)
        {
            _btns.Add(new Btn { Id = id, Rect = r, Click = click, Enabled = true });
            float h;
            _hover.TryGetValue(id, out h);
            Put(g, text, F(13, true), h > 0.5f ? Accent2 : Accent1, r, StringAlignment.Far, StringAlignment.Center);
        }

        private void DrawCheckbox(Graphics g, RectangleF box, float state, float hover)
        {
            // state: 0 off, 1 on, 0.5 mixed
            float on = state > 0 ? 1 : 0;
            using (var brush = new SolidBrush(A(Color.White, 0.04f + 0.05f * hover))) FillRound(g, brush, box, 7);
            if (on > 0)
                using (var brush = new LinearGradientBrush(box, Accent1, Accent2, 45f)) FillRound(g, brush, box, 7);
            using (var pen = new Pen(on > 0 ? Color.Transparent : Color.FromArgb((int)(110 + 80 * hover), Dim), 1.6f)) DrawRound(g, pen, box, 7);
            if (state == 0.5f)
                using (var pen = new Pen(Color.White, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(pen, box.X + 6, box.Y + 11, box.Right - 6, box.Y + 11);
            else Check(g, box, Color.White, state, 2.6f);
        }

        private void DrawRow(Graphics g, DriverItem item, RectangleF r, double t)
        {
            float e = Ease(item.Appear);
            float slide = (1 - e) * 36;
            r = new RectangleF(r.X + slide, r.Y, r.Width, r.Height);
            float hot = item.HoverAnim;
            Color fill = Color.FromArgb(
                (int)(CardColor.R + (CardHot.R - CardColor.R) * hot), (int)(CardColor.G + (CardHot.G - CardColor.G) * hot),
                (int)(CardColor.B + (CardHot.B - CardColor.B) * hot));
            using (var brush = new SolidBrush(A(fill, e))) FillRound(g, brush, r, 16);
            using (var pen = new Pen(A(item.Checked && item.State == ItemState.Ready ? A(Accent1, 0.7f) : Edge, e), 1.2f)) DrawRound(g, pen, r, 16);

            bool locked = item.State != ItemState.Ready && item.State != ItemState.Failed;
            DrawCheckbox(g, new RectangleF(r.X + 20, r.Y + (RowH - 22) / 2, 22, 22),
                item.State == ItemState.Done ? 0 : item.CheckAnim, locked ? 0 : hot);

            Color kind = KindColor(item.Kind);
            var chip = new RectangleF(r.X + 60, r.Y + (RowH - 46) / 2, 46, 46);
            using (var brush = new LinearGradientBrush(chip, A(kind, 0.35f * e), A(kind, 0.12f * e), 60f)) FillRound(g, brush, chip, 14);
            Put(g, Glyph(item.Kind), _iconFont != null ? Icons(21) : F(11, true), A(kind, e), chip, StringAlignment.Center, StringAlignment.Center);

            float tx = r.X + 122, rightW = 230;
            float textW = r.Width - 122 - rightW - 16;
            Put(g, item.Title, F(15.5f, true), A(Ink, e), new RectangleF(tx, r.Y + 14, textW, 24), StringAlignment.Near, StringAlignment.Center);

            string line = item.Source + (item.Detail.Length == 0 ? "" : "  |  " + item.Detail);
            Color lineColor = Muted;
            if (item.State != ItemState.Ready)
            {
                line = item.Message;
                lineColor = item.State == ItemState.Failed ? Bad : item.State == ItemState.Done ? Good : item.State == ItemState.Restart ? Warn : Accent2;
            }
            else if (item.State == ItemState.Ready && item.Message.Length != 0) { line = item.Message; lineColor = Warn; }
            Put(g, line, F(12.5f, false), A(lineColor, e), new RectangleF(tx, r.Y + 40, textW, 22), StringAlignment.Near, StringAlignment.Center);

            // right side
            var rr = new RectangleF(r.Right - rightW - 18, r.Y, rightW, RowH);
            switch (item.State)
            {
                case ItemState.Working:
                    {
                        var spin = new RectangleF(rr.Right - 26, r.Y + RowH / 2 - 11, 22, 22);
                        using (var pen = new Pen(A(Accent2, 0.2f * e), 2.6f)) g.DrawEllipse(pen, spin);
                        using (var pen = new Pen(Accent2, 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                            g.DrawArc(pen, spin, (float)(t * 480 % 360), 110);
                        Put(g, _downloading ? "Downloading" : "Installing", F(13, true), A(Accent2, e), new RectangleF(rr.X, r.Y, rr.Width - 36, RowH), StringAlignment.Far, StringAlignment.Center);
                        break;
                    }
                case ItemState.Queued:
                    Put(g, "Queued", F(13, true), A(Dim, e), rr, StringAlignment.Far, StringAlignment.Center);
                    break;
                case ItemState.Done:
                    {
                        if (item.Unchanged)
                        {
                            Put(g, "Unchanged", F(13, true), A(Muted, e), rr, StringAlignment.Far, StringAlignment.Center);
                            break;
                        }
                        var ok = new RectangleF(rr.Right - 26, r.Y + RowH / 2 - 12, 24, 24);
                        using (var brush = new SolidBrush(A(Good, 0.2f))) g.FillEllipse(brush, ok);
                        Check(g, ok, Good, 1, 2.4f);
                        Put(g, "Done", F(13, true), A(Good, e), new RectangleF(rr.X, r.Y, rr.Width - 36, RowH), StringAlignment.Far, StringAlignment.Center);
                        break;
                    }
                case ItemState.Restart:
                    Put(g, "Restart needed", F(13, true), A(Warn, e), rr, StringAlignment.Far, StringAlignment.Center);
                    break;
                case ItemState.Failed:
                    Put(g, "Failed. Select to retry", F(13, true), A(Bad, e), rr, StringAlignment.Far, StringAlignment.Center);
                    break;
                default:
                    {
                        string version = item.Offered.Length == 0 ? "" :
                            (item.Current.Length != 0 && item.Current != "unknown" && item.Current != "missing" ? item.Current + "  >  " : "") + item.Offered;
                        Put(g, version, F(14, true), A(Ink, e), new RectangleF(rr.X, r.Y + 14, rr.Width, 24), StringAlignment.Far, StringAlignment.Center);
                        string size = item.SizeMb > 0.5 ? (item.SizeMb >= 1024 ? (item.SizeMb / 1024).ToString("0.0") + " GB" : item.SizeMb.ToString("0") + " MB") : "";
                        Put(g, size, F(12.5f, false), A(Dim, e), new RectangleF(rr.X, r.Y + 40, rr.Width, 22), StringAlignment.Far, StringAlignment.Center);
                        break;
                    }
            }
        }
    }
}
