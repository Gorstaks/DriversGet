using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace DriversGet
{
    internal sealed class DisplayRepair
    {
        // Win32 DISPLAYCONFIG_PATH_INFO and DEVMODEW use fixed-width fields.
        private const int PathSize = 72, ModeSize = 64, DevSize = 220;
        [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] byte[] pathData,
            ref uint modes, [Out] byte[] modeData, IntPtr topology);
        [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo([In,Out] byte[] request);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettings(string name, int index, [In,Out] byte[] mode);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int ChangeDisplaySettingsEx(string name, byte[] mode,
            IntPtr window, uint flags, IntPtr data);

        internal string Name, Target;
        internal byte[] Old, Next;
        private static int Read(byte[] data, int offset) { return BitConverter.ToInt32(data, offset); }
        private static void Put(byte[] data, int offset, int n) { BitConverter.GetBytes(n).CopyTo(data, offset); }
        private static byte[] Mode(string name, int index)
        {
            var data = new byte[DevSize];
            Put(data, 68, DevSize);
            return EnumDisplaySettings(name, index, data) ? data : null;
        }
        private static byte[] Info(byte[] paths, int offset, int type, int size)
        {
            var data = new byte[size];
            Put(data, 0, type);
            Put(data, 4, size);
            Array.Copy(paths, offset, data, 8, 12);
            return DisplayConfigGetDeviceInfo(data) == 0 ? data : null;
        }
        private static string Size(byte[] mode)
        {
            return Read(mode, 172) + " x " + Read(mode, 176) + " at " + Read(mode, 184) + " Hz";
        }
        public override string ToString() { return Name + "   " + Size(Old) + " -> " + Size(Next); }

        internal static byte[] Choose(byte[] current, int width, int height, int rotation, IEnumerable<byte[]> supported)
        {
            if (rotation < 1 || rotation > 4 || width <= 0 || height <= 0) return null;
            if (rotation == 2 || rotation == 4) { int swap = width; width = height; height = swap; }
            if (Read(current, 172) == width && Read(current, 176) == height) return null;
            var best = supported.Where(m => Read(m, 172) == width && Read(m, 176) == height &&
                Read(m, 168) == Read(current, 168) && (Read(m, 180) & 2) == 0 && Read(m, 184) > 1)
                .OrderBy(m => Math.Abs(Read(m, 184) - Read(current, 184))).FirstOrDefault();
            if (best == null) return null;
            var next = (byte[])current.Clone();
            Put(next, 72, 0x00580000); // DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY
            Put(next, 172, width); Put(next, 176, height); Put(next, 184, Read(best, 184));
            return next;
        }
        private static IEnumerable<byte[]> Modes(string name)
        {
            for (int i = 0; i < 8192; ++i)
            {
                var mode = Mode(name, i);
                if (mode == null) yield break;
                yield return mode;
            }
        }

        internal static List<DisplayRepair> Scan(List<string> notes)
        {
            var result = new List<DisplayRepair>();
            if (SystemInformation.TerminalServerSession || WindowsTarget.Current.Server)
            { notes.Add("Display changes skipped for remote sessions and servers."); return result; }
            uint pc, mc;
            if (GetDisplayConfigBufferSizes(2, out pc, out mc) != 0 || pc == 0)
                throw new InvalidOperationException("No active display paths available.");
            var paths = new byte[pc * PathSize];
            if (QueryDisplayConfig(2, ref pc, paths, ref mc, new byte[mc * ModeSize], IntPtr.Zero) != 0)
                throw new InvalidOperationException("Could not read the active display configuration.");
            var sources = new HashSet<string>();
            for (int i = 0; i < pc; ++i)
                if (!sources.Add(BitConverter.ToString(paths, i * PathSize, 12)))
                { notes.Add("Mirrored monitors detected. Use Display settings."); return result; }
            for (int i = 0; i < pc; ++i)
            {
                int offset = i * PathSize;
                var source = Info(paths, offset, 1, 84);
                var preferred = Info(paths, offset + 20, 3, 80);
                if (source == null || preferred == null) { notes.Add("Monitor did not report a preferred mode."); continue; }
                string name = Encoding.Unicode.GetString(source, 20, 64).TrimEnd('\0');
                byte[] current = Mode(name, -1);
                if (current == null) { notes.Add(name + " unavailable."); continue; }
                int w = Read(preferred, 20), h = Read(preferred, 24), rotation = Read(paths, offset + 36);
                var next = Choose(current, w, h, rotation, Modes(name));
                if (next == null)
                {
                    bool rotated = rotation == 2 || rotation == 4;
                    bool preferredNow = Read(current, 172) == (rotated ? h : w) && Read(current, 176) == (rotated ? w : h);
                    notes.Add(name + "   " + Size(current) + (preferredNow ? "   Already at preferred resolution." : "   No compatible preferred mode."));
                    continue;
                }
                result.Add(new DisplayRepair { Name = name, Old = current, Next = next,
                    Target = BitConverter.ToString(paths, offset + 20, 12) });
            }
            return result;
        }

        internal string Apply(IWin32Window owner)
        {
            if (!Scan(new List<string>()).Any(d => d.Target == Target && d.ToString() == ToString()))
                return "Display configuration changed. Scan again.";
            if (ChangeDisplaySettingsEx(Name, Next, IntPtr.Zero, 2, IntPtr.Zero) != 0)
                return "Windows rejected the display mode.";
            if (ChangeDisplaySettingsEx(Name, Next, IntPtr.Zero, 0, IntPtr.Zero) != 0)
                return "Windows could not preview this resolution.";
            bool saved = false;
            try
            {
                using (var dialog = new Form { Text = "Keep this resolution?", Width = 440, Height = 190,
                    StartPosition = FormStartPosition.CenterScreen, ControlBox = false, TopMost = true })
                using (var timer = new Timer { Interval = 1000 })
                {
                    int seconds = 15;
                    Theme.Apply(dialog);
                    dialog.Padding = new Padding(16);
                    var undo = Theme.MakeButton("Restore in 15 seconds", false);
                    undo.Dock = DockStyle.Top; undo.Height = 42; undo.DialogResult = DialogResult.Cancel;
                    var keep = Theme.MakeButton("Keep " + Size(Next), true);
                    keep.Dock = DockStyle.Bottom; keep.Height = 42; keep.DialogResult = DialogResult.OK;
                    dialog.Controls.Add(undo); dialog.Controls.Add(keep);
                    dialog.CancelButton = undo;
                    timer.Tick += delegate { undo.Text = "Restore in " + --seconds + " seconds"; if (seconds <= 0) dialog.DialogResult = DialogResult.Cancel; };
                    timer.Start();
                    if (dialog.ShowDialog(owner) == DialogResult.OK)
                        saved = ChangeDisplaySettingsEx(Name, Next, IntPtr.Zero, 1, IntPtr.Zero) == 0;
                }
            }
            finally
            {
                if (!saved && ChangeDisplaySettingsEx(Name, Old, IntPtr.Zero, 0, IntPtr.Zero) != 0)
                    throw new InvalidOperationException("Restore failed. Open Display settings to restore the previous mode.");
            }
            return saved ? "Saved " + Size(Next) : "Restored " + Size(Old);
        }
    }
}
