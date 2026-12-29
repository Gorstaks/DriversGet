using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace DriversGet
{
    internal sealed class ObsoleteDriver
    {
        internal string Published, Family, Original, Digest;
        internal Version Version;
        internal DateTime Date;
        internal bool Bound, Active;
        internal string Replacement;
        public override string ToString()
        {
            return Published + " (" + Original + " " + Version + ")   active " + Replacement;
        }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        private static extern bool SetupGetInfDriverStoreLocation(string name, IntPtr platform, string locale,
            StringBuilder output, int capacity, IntPtr required);

        private static string Hash(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream));
        }

        internal static List<ObsoleteDriver> SelectOld(IEnumerable<ObsoleteDriver> packages)
        {
            var result = new List<ObsoleteDriver>();
            foreach (var group in packages.GroupBy(x => x.Family, StringComparer.OrdinalIgnoreCase))
            {
                var current = group.Where(x => x.Active).OrderBy(x => x.Version).FirstOrDefault();
                if (current == null) continue;
                var older = group.Where(x => !x.Active && !x.Bound && x.Version < current.Version &&
                    x.Date < current.Date).OrderByDescending(x => x.Version).ToList();
                // Reserve the most recent unused version for rollback, including ties.
                foreach (var old in older.Skip(1))
                {
                    if (old.Version >= older[0].Version || old.Date >= older[0].Date) continue;
                    old.Replacement = current.Published + " " + current.Version;
                    result.Add(old);
                }
            }
            return result;
        }

        private static ObsoleteDriver Read(string file)
        {
            string published = Path.GetFileName(file);
            if (!Regex.IsMatch(published, @"^oem\d+\.inf$", RegexOptions.IgnoreCase)) return null;
            string text = File.ReadAllText(file);
            const RegexOptions options = RegexOptions.Multiline | RegexOptions.IgnoreCase;
            string cls = Regex.Match(text, @"^\s*Class\s*=\s*(Media|Net|Bluetooth|Camera|Image|Printer)\s*(?:;.*)?$", options).Groups[1].Value;
            if (cls.Length == 0 || Regex.IsMatch(text, @"^\s*StartType\s*=\s*(?:0x)?0*[01]\s*(?:;.*)?$", options)) return null;
            Match info = Regex.Match(text, @"^\s*DriverVer\s*=\s*([\d/]+)\s*,\s*(\d+\.\d+\.\d+\.\d+)", options);
            Version version;
            DateTime date;
            if (!Version.TryParse(info.Groups[2].Value, out version) ||
                !DateTime.TryParseExact(info.Groups[1].Value, "M/d/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)) return null;
            string provider = Regex.Match(text, @"^\s*Provider\s*=\s*([^;\r\n]+)", options).Groups[1].Value.Trim().Trim('"');
            if (provider.StartsWith("%") && provider.EndsWith("%"))
                provider = Regex.Match(text, @"^\s*" + Regex.Escape(provider.Trim('%')) + @"\s*=\s*""([^""]+)""", options).Groups[1].Value;
            if (provider.Length == 0 || provider.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0) return null;
            var ids = Regex.Matches(text, @"^[^;\r\n=]+=[^,;\r\n]+,\s*""?([a-z0-9_]+\\[^,;""\s]+)", options)
                .Cast<Match>().Select(m => m.Groups[1].Value.ToUpperInvariant()).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray();
            if (ids.Length == 0) return null;
            var location = new StringBuilder(1024);
            if (!SetupGetInfDriverStoreLocation(file, IntPtr.Zero, null, location, location.Capacity, IntPtr.Zero)) return null;
            string original = Path.GetFileName(location.ToString());
            if (!File.Exists(location.ToString()) || string.IsNullOrEmpty(original)) return null;
            return new ObsoleteDriver { Published = published, Original = original, Version = version, Date = date,
                Digest = Hash(file), Family = original + "|" + cls + "|" + provider + "|" + string.Join(",", ids) };
        }

        internal static List<ObsoleteDriver> Scan()
        {
            var target = WindowsTarget.Current;
            if (target.Server || target.Build < 14393 || target.Product == null)
                throw new NotSupportedException("Cleanup requires Windows 10 version 1607 or newer desktop Windows.");
            var bound = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var active = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var query = new ManagementObjectSearcher("SELECT DeviceID FROM Win32_PnPEntity WHERE Present=True AND ConfigManagerErrorCode=0"))
            foreach (ManagementObject row in query.Get()) present.Add(Convert.ToString(row["DeviceID"]));
            using (var query = new ManagementObjectSearcher("SELECT DeviceID, InfName, IsSigned FROM Win32_PnPSignedDriver"))
            foreach (ManagementObject row in query.Get())
            {
                string name = Convert.ToString(row["InfName"]);
                bound.Add(name);
                if (Convert.ToBoolean(row["IsSigned"]) && present.Contains(Convert.ToString(row["DeviceID"]))) active.Add(name);
            }
            // Class registrations also cover devices that are currently unplugged.
            using (var classes = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class"))
            {
                if (classes == null) throw new InvalidOperationException("Device bindings unavailable.");
                foreach (string key in classes.GetSubKeyNames().Where(x => x.StartsWith("{")))
                using (var group = classes.OpenSubKey(key))
                {
                    if (group == null) throw new InvalidOperationException("Device classes changed.");
                    foreach (string slot in group.GetSubKeyNames().Where(x => Regex.IsMatch(x, @"^\d{4}$")))
                    using (var item = group.OpenSubKey(slot))
                    {
                        if (item == null) throw new InvalidOperationException("Device bindings changed.");
                        bound.Add(Path.GetFileName(Convert.ToString(item.GetValue("InfPath"))));
                    }
                }
            }
            var packages = new List<ObsoleteDriver>();
            foreach (string file in Directory.GetFiles(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF"), "oem*.inf"))
            {
                var p = Read(file);
                if (p == null) continue;
                p.Bound = bound.Contains(p.Published);
                p.Active = active.Contains(p.Published);
                packages.Add(p);
            }
            return SelectOld(packages);
        }

        internal string Remove()
        {
            return ExportAndRemove(Published, Digest, Original, () =>
                Scan().Any(p => p.Published == Published && p.Digest == Digest && p.Replacement == Replacement));
        }

        internal static string RemoveReplaced(string published, Func<bool> stillUnused)
        {
            if (!Regex.IsMatch(published, @"^oem[0-9]+\.inf$", RegexOptions.IgnoreCase))
                throw new InvalidDataException("Expected an OEM driver package.");
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", published);
            string digest = Hash(path);
            return ExportAndRemove(published, digest, null, () => stillUnused() && Hash(path) == digest);
        }

        private static string ExportAndRemove(string Published, string Digest, string Original, Func<bool> recheck)
        {
            string tool = Path.Combine(Environment.SystemDirectory, "pnputil.exe");
            string backup = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DriversGet", "DriverBackups", Published + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(backup);
            if (DriverPipeline.Execute(tool, "/export-driver " + Published + " \"" + backup + "\"") != 0 ||
                !Directory.EnumerateFiles(backup, "*.inf", SearchOption.AllDirectories)
                    .Any(f => (Original == null || Path.GetFileName(f).Equals(Original, StringComparison.OrdinalIgnoreCase)) && Hash(f) == Digest))
                throw new IOException("Backup verification failed. Package retained.");
            if (!recheck())
                return "Skipped because device bindings changed. Backup " + backup;
            int code = DriverPipeline.Execute(tool, "/delete-driver " + Published);
            if (code == 0 && File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", Published)))
                return "Windows still reports " + Published + ". Scan again. Backup " + backup;
            return (code == 0 ? "Removed " : "Removal exit " + code + " for ") + Published + ". Backup " + backup;
        }
    }
}
