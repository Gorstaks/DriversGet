using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace DriversGet
{
    internal static class DriverPipeline
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Signer
        {
            public int Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Catalog;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Publisher;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Version;
        }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupVerifyInfFile(string path, IntPtr platform, ref Signer signer);

        internal static bool Signed(string path)
        {
            var signer = new Signer { Size = Marshal.SizeOf(typeof(Signer)) };
            return SetupVerifyInfFile(path, IntPtr.Zero, ref signer);
        }

        internal static Hardware Inventory()
        {
            var hardware = new Hardware();
            hardware.Scan();
            return hardware;
        }

        internal static Version MatchInf(string text, Hardware hardware, bool missingOnly)
        {
            const RegexOptions flags = RegexOptions.IgnoreCase | RegexOptions.Multiline;
            if (!Regex.IsMatch(text, @"^\s*Class\s*=\s*(Net|Media|System|Display|Bluetooth|USB|USBDevice|HIDClass|SoftwareComponent|ComputeAccelerator)\s*(;.*)?$", flags))
                return null;
            Version version;
            if (!Version.TryParse(Regex.Match(text, @"^\s*DriverVer\s*=[^,\r\n]+,\s*(\d+\.\d+\.\d+\.\d+)", flags).Groups[1].Value, out version))
                return null;
            bool found = false;
            foreach (Match m in Regex.Matches(text, @"^[^;\r\n=]+=\s*[^,;\r\n]+,\s*""?([a-z0-9_]+\\[^,;""\s]+)", flags))
            {
                string id = m.Groups[1].Value;
                if (!hardware.Present(id)) continue;
                // PnPUtil can bind a single INF to multiple present devices.
                if (!hardware.Suitable(id, version, missingOnly)) return null;
                found = true;
            }
            return found ? version : null;
        }

        internal static int Execute(string exe, string args)
        {
            using (var process = Process.Start(new ProcessStartInfo(exe, args) {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory }))
            {
                process.WaitForExit();
                return process.ExitCode;
            }
        }

        internal static bool InstallFolder(string folder, bool missingOnly, Action<string> log)
        {
            Hardware hardware = Inventory();
            var candidates = new Dictionary<string,Version>();
            foreach (string path in Directory.EnumerateFiles(folder, "*.inf", SearchOption.AllDirectories))
            {
                if (new FileInfo(path).Length > 16777216) continue;
                Version version = MatchInf(File.ReadAllText(path), hardware, missingOnly);
                if (version != null) candidates.Add(path, version);
            }
            if (candidates.Count == 0) log("No eligible INF match.");
            foreach (var item in candidates.OrderByDescending(x => x.Value))
            {
                string path = item.Key;
                if (MatchInf(File.ReadAllText(path), hardware, missingOnly) == null) continue;
                if (!InfTarget.Matches(path, hardware, item.Value, missingOnly))
                {
                    log("No eligible model section for this Windows installation | " + Path.GetFileName(path));
                    continue;
                }
                if (!Signed(path)) { log("Skipped unverified INF " + Path.GetFileName(path)); continue; }
                int code = Execute(Path.Combine(Environment.SystemDirectory, "pnputil.exe"),
                    WindowsTarget.Current.Build < 14393 ? "-i -a \"" + path + "\"" : "/add-driver \"" + path + "\" /install");
                log(Path.GetFileName(path) + " " + item.Value + " | " +
                    (code == 0 ? "Package accepted. Windows selects the active driver." : "PnPUtil exit " + code));
                if (code == 3010 || code == 1641) return true;
                hardware = Inventory();
            }
            return false;
        }

        private static bool Manufacturer(Action<string> log)
        {
            DriverSources.EnsureTls();
            if (!WindowsTarget.Current.ModernDesktop) return false;
            foreach (var dir in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
            {
                if (string.IsNullOrEmpty(Environment.GetFolderPath(dir))) continue;
                string dell = Path.Combine(Environment.GetFolderPath(dir), @"Dell\CommandUpdate\dcu-cli.exe");
                if (!File.Exists(dell)) continue;
                log("Dell Command Update | checking drivers");
                int code = Execute(dell, "/applyUpdates -silent -updateType=driver -reboot=disable");
                log("Dell Command Update exit " + code);
                return code == 1 || code == 3010;
            }
            string model = AsusCatalog.Board();
            if (WindowsTarget.Current.Product != "Windows 11" ||
                Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") != "AMD64" || model == "")
            {
                log("No supported manufacturer catalog for this system.");
                return false;
            }
            log("ASUS | " + model);
            var packages = AsusCatalog.Find(model);
            log(packages.Count + " ASUS package(s) to inspect.");
            foreach (var package in packages)
            {
                string folder = Path.Combine(Path.GetTempPath(), "DriversGet-" + Guid.NewGuid().ToString("N"));
                try
                {
                    log("Downloading " + package.Title);
                    Directory.CreateDirectory(folder);
                    AsusCatalog.Fetch(package, folder);
                    if (InstallFolder(folder, false, log)) return true;
                }
                catch (Exception ex) { log("Package skipped | " + ex.Message); }
                finally
                {
                    try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
                    catch (Exception ex) { log("Temporary cleanup failed | " + ex.Message); }
                }
            }
            return false;
        }

        internal static bool Run(bool snappy, string local, Action<string> log)
        {
            bool owner;
            using (var guard = new System.Threading.Mutex(true, "DriversGet_AutomaticInstall", out owner))
            {
                if (!owner) throw new InvalidOperationException("An automatic update is already running.");
                try { return RunExclusive(snappy, local, log); }
                finally { guard.ReleaseMutex(); }
            }
        }

        private static bool RunExclusive(bool snappy, string local, Action<string> log)
        {
            DriverSources.EnsureTls();
            Hardware.Reset();
            try
            {
                using (var packages = new Packages(log))
                    return RunStages(packages, snappy, local, log);
            }
            finally { Hardware.Reset(); }
        }

        private static bool RunStages(Packages packages, bool snappy, string local, Action<string> log)
        {
            log(WindowsTarget.Current.ToString());
            var before = Inventory();
            try { if (DirectDrivers.Run(packages, before, log)) return true; }
            catch (Exception ex) { log("Direct download failed | " + ex.Message); }
            Inventory().ProtectChanges(before);
            try { if (Manufacturer(log)) return true; }
            catch (Exception ex) { log("Manufacturer lookup failed | " + ex.Message); }
            Inventory().ProtectChanges(before);
            try { if (DeviceCatalog.Realtek(Inventory(), null, log)) return true; }
            catch (Exception ex) { log("Realtek lookup failed | " + ex.Message); }
            Inventory().ProtectChanges(before);
            try { if (DeviceCatalog.Update(log)) return true; }
            catch (Exception ex) { log("Hardware catalog check failed | " + ex.Message); }
            Inventory().ProtectChanges(before);
            log("Refreshing Windows Update offers...");
            var result = WindowsDriverCatalog.SearchDrivers();
            if (result.Error != null) log(result.Error);
            if (result.Success)
            {
                Hardware current = Inventory();
                foreach (var d in result.Drivers.Where(x => x.Recommended))
                {
                    current.Compare(d);
                    if (d.SkipReason != null) { log(d.SkipReason + " | " + d.Title); continue; }
                    bool restart;
                    log(WindowsDriverCatalog.Apply(d, true, out restart) + " | " + d.Title);
                    if (restart) return true;
                    current = Inventory();
                }
            }
            if (!snappy && local == null) return false;
            Hardware remaining = Inventory();
            remaining.ProtectChanges(before);
            if (remaining.MissingCount == 0 || WindowsTarget.Current.Product == null)
            {
                log("No eligible missing devices. Skipping third-party packs.");
                return false;
            }
            if (local != null) return InstallFolder(local, true, log);
            return packages.Snappy();
        }
    }
}
