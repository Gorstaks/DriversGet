using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DriversGet
{
    // Palette and controls shared by every window, matching the main screen.
    public static class Theme
    {
        public static readonly Color Background = FromHex("#11162C");
        public static readonly Color Sidebar = FromHex("#0D1122");
        public static readonly Color Panel = FromHex("#1B2142");
        public static readonly Color Card = FromHex("#1B2142");
        public static readonly Color CardHot = FromHex("#252C54");
        public static readonly Color CardBorder = FromHex("#2C345F");
        public static readonly Color Input = FromHex("#161B36");
        public static readonly Color ChromeBg = FromHex("#1B2142");
        public static readonly Color ChromeHover = FromHex("#252C54");
        public static readonly Color ChromePressed = FromHex("#2C345F");

        public static readonly Color Text = FromHex("#E9ECFA");
        public static readonly Color TextBright = Color.White;
        public static readonly Color TextMuted = FromHex("#A3ACD0");
        public static readonly Color TextDim = FromHex("#6E769E");

        public static readonly Color Accent = FromHex("#6C7BFF");
        public static readonly Color Accent2 = FromHex("#2DD4F0");
        public static readonly Color Green = FromHex("#3DDC97");
        public static readonly Color Warn = FromHex("#FFB547");
        public static readonly Color Danger = FromHex("#FF6B6B");

        public static readonly string FontFamily = PickFont();

        public static Font Font(float size)
        {
            return new Font(FontFamily, size, FontStyle.Regular, GraphicsUnit.Point);
        }

        public static Font Font(float size, FontStyle style)
        {
            return new Font(FontFamily, size, style, GraphicsUnit.Point);
        }

        private static string PickFont()
        {
            foreach (string candidate in new string[] { "Segoe UI Variable Display", "Segoe UI Variable", "Segoe UI" })
                if (FontInstalled(candidate)) return candidate;
            return "Segoe UI";
        }

        private static bool FontInstalled(string name)
        {
            try { using (Font f = new Font(name, 10f)) return string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        public static Color FromHex(string hex)
        {
            hex = hex.TrimStart('#');
            if (hex.Length != 6) return Color.Gray;
            return Color.FromArgb(Convert.ToInt32(hex.Substring(0, 2), 16), Convert.ToInt32(hex.Substring(2, 2), 16), Convert.ToInt32(hex.Substring(4, 2), 16));
        }

        internal static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        internal static GraphicsPath Round(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 1) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        internal static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }

        // ---- windows -----------------------------------------------------

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr window, string app, string idList);

        internal static void DarkTitle(IntPtr handle)
        {
            try
            {
                int on = 1;
                // 20 on Windows 10 2004+ and 11, 19 on earlier Windows 10 builds.
                if (DwmSetWindowAttribute(handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(handle, 19, ref on, 4);
            }
            catch (Exception) { }
        }

        // Dark scrollbars on standard controls (Windows 10 1809 and newer).
        internal static void DarkScroll(Control control)
        {
            EventHandler apply = delegate { try { SetWindowTheme(control.Handle, "DarkMode_Explorer", null); } catch (Exception) { } };
            if (control.IsHandleCreated) apply(control, EventArgs.Empty);
            control.HandleCreated += apply;
        }

        internal static void Apply(Form form)
        {
            form.AutoScaleDimensions = new SizeF(96f, 96f);
            form.AutoScaleMode = AutoScaleMode.Dpi;
            form.BackColor = Background;
            form.ForeColor = Text;
            form.Font = Font(10f);
            form.HandleCreated += delegate { DarkTitle(form.Handle); };
        }

        // ---- buttons, checkboxes, fields ---------------------------------

        public static Button MakeButton(string text, bool accent)
        {
            return new GlowButton { Text = text, Primary = accent, Height = 38 };
        }

        public static void StyleTextBox(TextBox t)
        {
            t.BackColor = Input;
            t.ForeColor = TextBright;
            t.BorderStyle = BorderStyle.FixedSingle;
            t.Font = Font(10f);
        }

        internal static CheckBox MakeCheck(string text, bool value)
        {
            return new GlowCheck { Text = text, Checked = value, AutoSize = false, Height = 28, Width = 420 };
        }

        // ---- menus --------------------------------------------------------

        internal static void StyleMenu(ToolStrip menu)
        {
            menu.Renderer = new MenuRenderer();
            menu.BackColor = Panel;
            menu.ForeColor = Text;
            menu.Font = Font(10f);
            menu.Padding = new Padding(6);
            var drop = menu as ToolStripDropDownMenu;
            if (drop != null) drop.ShowImageMargin = false;
            foreach (ToolStripItem item in menu.Items) StyleItem(item);
            menu.ItemAdded += delegate(object s, ToolStripItemEventArgs e) { StyleItem(e.Item); };
        }

        private static void StyleItem(ToolStripItem item)
        {
            item.ForeColor = Text;
            if (!(item is ToolStripSeparator)) { item.Padding = new Padding(8, 7, 18, 7); item.Margin = new Padding(0, 1, 0, 1); }
        }

        private sealed class MenuRenderer : ToolStripRenderer
        {
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                using (var brush = new SolidBrush(Panel)) e.Graphics.FillRectangle(brush, e.AffectedBounds);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                using (var pen = new Pen(CardBorder)) e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected || !e.Item.Enabled) return;
                Smooth(e.Graphics);
                var r = new RectangleF(2, 0, e.Item.Width - 4, e.Item.Height - 1);
                using (GraphicsPath p = Round(r, 8))
                using (var brush = new LinearGradientBrush(r, Color.FromArgb(70, Accent), Color.FromArgb(28, Accent2), 0f))
                    e.Graphics.FillPath(brush, p);
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = !e.Item.Enabled ? TextDim : e.Item.Selected ? TextBright : Text;
                base.OnRenderItemText(e);
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                int y = e.Item.Height / 2;
                using (var pen = new Pen(CardBorder)) e.Graphics.DrawLine(pen, 10, y, e.Item.Width - 10, y);
            }
        }

        // ---- themed message box ------------------------------------------

        internal static DialogResult Ask(IWin32Window owner, string message, string title, MessageBoxButtons buttons)
        {
            using (var dialog = new Form())
            {
                Apply(dialog);
                dialog.Text = title;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MaximizeBox = dialog.MinimizeBox = false;
                dialog.ShowInTaskbar = false;
                dialog.StartPosition = owner == null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
                dialog.Padding = new Padding(24, 22, 24, 18);
                dialog.ClientSize = new Size(500, 10);

                var text = new Label { Text = message, AutoSize = true, MaximumSize = new Size(452, 0), ForeColor = Text, Font = Font(10.5f), Dock = DockStyle.Top };
                var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 46, Padding = new Padding(0, 6, 0, 0) };
                bool yesNo = buttons == MessageBoxButtons.YesNo;
                Button main = MakeButton(yesNo ? "Yes" : "OK", true);
                main.Width = 110;
                main.DialogResult = yesNo ? DialogResult.Yes : DialogResult.OK;
                bar.Controls.Add(main);
                dialog.AcceptButton = main;
                if (yesNo)
                {
                    Button no = MakeButton("No", false);
                    no.Width = 110;
                    no.DialogResult = DialogResult.No;
                    no.Margin = new Padding(0, 3, 10, 3);
                    bar.Controls.Add(no);
                    dialog.CancelButton = no;
                    // Risky questions default to No, like the system dialogs they replace.
                    dialog.Shown += delegate { no.Focus(); };
                }
                else dialog.CancelButton = main;
                dialog.Controls.Add(bar);
                dialog.Controls.Add(text);
                dialog.Load += delegate
                {
                    dialog.ClientSize = new Size(dialog.ClientSize.Width, text.Height + bar.Height + dialog.Padding.Vertical + 18);
                };
                return dialog.ShowDialog(owner);
            }
        }
    }

    // Rounded button: gradient when primary, card colored otherwise, with an animated hover.
    internal sealed class GlowButton : Button
    {
        private readonly Timer _timer = new Timer { Interval = 15 };
        private float _hover;
        private bool _over, _down;

        internal bool Primary { get; set; }

        internal GlowButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            Font = Theme.Font(10f, FontStyle.Bold);
            ForeColor = Color.White;
            BackColor = Color.Transparent;
            UseVisualStyleBackColor = false;
            Margin = new Padding(0, 3, 10, 3);
            _timer.Tick += delegate
            {
                float target = _over && Enabled ? 1 : 0;
                _hover += (target - _hover) * 0.25f;
                if (Math.Abs(_hover - target) < 0.02f) { _hover = target; _timer.Stop(); }
                Invalidate();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _over = true; _timer.Start(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _over = false; _down = false; _timer.Start(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _down = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _down = false; Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color parent = Parent != null ? Parent.BackColor : Theme.Background;
            g.Clear(parent);
            Theme.Smooth(g);
            float inset = _down ? 1.5f : 0.5f;
            var r = new RectangleF(inset, inset, Width - 1 - inset * 2, Height - 1 - inset * 2);
            float radius = Math.Min(12, r.Height / 2);
            using (GraphicsPath path = Theme.Round(r, radius))
            {
                if (Primary && Enabled)
                {
                    using (var brush = new LinearGradientBrush(r, Theme.Accent, Theme.Accent2, 0f)) g.FillPath(brush, path);
                    if (_hover > 0) using (var brush = new SolidBrush(Color.FromArgb((int)(40 * _hover), Color.White))) g.FillPath(brush, path);
                }
                else
                {
                    using (var brush = new SolidBrush(Enabled ? Theme.Mix(Theme.Card, Theme.CardHot, _hover) : Theme.Input)) g.FillPath(brush, path);
                    using (var pen = new Pen(Enabled ? Theme.Mix(Theme.CardBorder, Theme.Accent2, _hover * 0.8f) : Theme.CardBorder, 1.2f)) g.DrawPath(pen, path);
                }
                if (Focused && ShowFocusCues)
                    using (var pen = new Pen(Color.FromArgb(150, Theme.Accent2), 1.5f)) g.DrawPath(pen, path);
            }
            TextRenderer.DrawText(g, Text, Font, Rectangle.Round(r), Enabled ? Color.White : Theme.TextDim,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
    }

    // Checkbox drawn like the rows on the main screen.
    internal sealed class GlowCheck : CheckBox
    {
        private bool _over;

        internal GlowCheck()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            ForeColor = Theme.Text;
            Font = Theme.Font(10f);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _over = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _over = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Background);
            Theme.Smooth(g);
            CheckMark.Draw(g, new RectangleF(1, (Height - 20) / 2f, 20, 20), Checked, _over);
            var text = new Rectangle(30, 0, Width - 30, Height);
            TextRenderer.DrawText(g, Text, Font, text, Enabled ? ForeColor : Theme.TextDim,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
    }

    internal static class CheckMark
    {
        internal static void Draw(Graphics g, RectangleF box, bool on, bool hover)
        {
            using (GraphicsPath path = Theme.Round(box, 6))
            {
                if (on)
                    using (var brush = new LinearGradientBrush(box, Theme.Accent, Theme.Accent2, 45f)) g.FillPath(brush, path);
                else
                {
                    using (var brush = new SolidBrush(Color.FromArgb(hover ? 22 : 10, Color.White))) g.FillPath(brush, path);
                    using (var pen = new Pen(hover ? Theme.Accent2 : Theme.TextDim, 1.5f)) g.DrawPath(pen, path);
                }
            }
            if (!on) return;
            float u = box.Width / 20f;
            using (var pen = new Pen(Color.White, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(box.X + 5 * u, box.Y + 10.5f * u), new PointF(box.X + 8.4f * u, box.Y + 13.8f * u), new PointF(box.X + 15 * u, box.Y + 6.6f * u) });
        }
    }

    // Rounded card that hosts a borderless standard control.
    internal sealed class CardPanel : Panel
    {
        internal CardPanel(Control content)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Background;
            Padding = new Padding(12, 10, 6, 10);
            content.Dock = DockStyle.Fill;
            content.BackColor = Theme.Card;
            Controls.Add(content);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Background);
            Theme.Smooth(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath p = Theme.Round(r, 14))
            {
                using (var brush = new SolidBrush(Theme.Card)) g.FillPath(brush, p);
                using (var pen = new Pen(Theme.CardBorder, 1.2f)) g.DrawPath(pen, p);
            }
        }
    }

    // Owner-drawn checkbox list with the main-screen look.
    internal sealed class CheckList : ListBox
    {
        private readonly HashSet<object> _checked = new HashSet<object>();
        private int _hot = -1;

        internal event EventHandler CheckChanged;

        internal CheckList()
        {
            DrawMode = DrawMode.OwnerDrawFixed;
            ItemHeight = 34;
            BorderStyle = BorderStyle.None;
            BackColor = Theme.Card;
            ForeColor = Theme.Text;
            Font = Theme.Font(10f);
            IntegralHeight = false;
            SelectionMode = SelectionMode.One;
            Theme.DarkScroll(this);
        }

        internal List<object> CheckedItems
        {
            get
            {
                var list = new List<object>();
                foreach (object item in Items) if (_checked.Contains(item)) list.Add(item);
                return list;
            }
        }

        internal void Clear()
        {
            Items.Clear();
            _checked.Clear();
            Raise();
        }

        private void Raise()
        {
            if (CheckChanged != null) CheckChanged(this, EventArgs.Empty);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hot = IndexFromPoint(e.Location);
            if (hot != _hot) { _hot = hot; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hot = -1;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int index = IndexFromPoint(e.Location);
            if (index < 0 || !Enabled) return;
            Toggle(index);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space && SelectedIndex >= 0) { Toggle(SelectedIndex); e.Handled = true; }
        }

        private void Toggle(int index)
        {
            object item = Items[index];
            if (!_checked.Remove(item)) _checked.Add(item);
            Invalidate(GetItemRectangle(index));
            Raise();
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            Graphics g = e.Graphics;
            using (var brush = new SolidBrush(Theme.Card)) g.FillRectangle(brush, e.Bounds);
            if (e.Index < 0 || e.Index >= Items.Count) return;
            Theme.Smooth(g);
            bool hot = e.Index == _hot;
            if (hot)
                using (GraphicsPath p = Theme.Round(new RectangleF(e.Bounds.X + 1, e.Bounds.Y + 2, e.Bounds.Width - 3, e.Bounds.Height - 4), 8))
                using (var brush = new SolidBrush(Theme.CardHot)) g.FillPath(brush, p);
            object item = Items[e.Index];
            CheckMark.Draw(g, new RectangleF(e.Bounds.X + 8, e.Bounds.Y + (e.Bounds.Height - 20) / 2f, 20, 20), _checked.Contains(item), hot);
            var text = new Rectangle(e.Bounds.X + 38, e.Bounds.Y, e.Bounds.Width - 44, e.Bounds.Height);
            TextRenderer.DrawText(g, Convert.ToString(item), Font, text, Enabled ? Theme.Text : Theme.TextDim,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
    }
}
