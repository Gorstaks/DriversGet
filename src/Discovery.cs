using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace DriversGet
{
    internal enum ItemState { Ready, Queued, Working, Done, Failed, Restart }

    // Thrown by an installer when the package applied cleanly but changed nothing.
    internal sealed class NothingToDo : Exception
    {
        internal NothingToDo(string message) : base(message) { }
    }

    // One row in the results list.
    internal sealed class DriverItem
    {
        internal string Key; // identifies the package; set once it installs so rescans hide it
        internal string Title = "", Detail = "", Source = "", Kind = "other", Current = "", Offered = "", Message = "";
        internal double SizeMb;
        internal bool Checked;
        internal ItemState State;
        internal Func<Action<string>, bool> Install; // returns true when Windows needs a restart

        // Animation state, owned by the list control.
        internal float Appear, CheckAnim, HoverAnim;
    }

    // Finds driver updates from manufacturer sources and, optionally, Windows
    // Update. Every source runs in parallel and reports rows as it finishes.
    internal sealed class ScanEngine
    {
        internal Action<DriverItem> OnItem = delegate { };
        internal Action<int> OnDevices = delegate { };
        internal Action<string, bool> OnPhase = delegate { };   // phase name, finished
        internal Action<string> OnLog = delegate { };
        internal volatile bool SkipWindowsUpdate;

        internal void Start(bool useWindowsUpdate)
        {
            Task.Run(() =>
            {
                try { Run(useWindowsUpdate); }
                catch (Exception ex) { OnLog("Scan stopped | " + ex.Message); }
                finally { OnPhase("done", true); }
            });
        }

        private void Safe(string label, Action work)
        {
            try { work(); }
            catch (Exception ex) { OnLog(label + " | " + ex.Message); }
        }

        private void Run(bool useWindowsUpdate)
        {
            DriverSources.EnsureTls();
            Hardware.Reset();
            OnLog(WindowsTarget.Current.ToString());

            // Windows Update is the slow source, so it starts first and is awaited last.
            Task<CatalogResult> update = null;
            if (useWindowsUpdate) update = Task.Run(() => WindowsDriverCatalog.SearchDrivers());

            OnPhase("hardware", false);
            var hardware = new Hardware();
            Safe("Hardware scan", () => hardware.Scan());
            foreach (DeviceRecord record in hardware.Records)
                if (!string.IsNullOrEmpty(record.Version)) _installed.Add(record.Version);
            OnDevices(hardware.Records.Count);
            OnPhase("hardware", true);

            OnPhase("vendors", false);
            var tasks = new List<Task>();
            tasks.Add(Task.Run(() => Safe("GPU lookup", () => Gpu(hardware))));
            if (hardware.IntelWifi) tasks.Add(Task.Run(() => Safe("Intel Wi-Fi", () => Intel("Wi-Fi", "Intel Wi-Fi driver", "wifi", true))));
            if (hardware.IntelLan) tasks.Add(Task.Run(() => Safe("Intel Ethernet", () => Intel("Ethernet", "Intel Ethernet driver pack", "ethernet", true))));
            if (hardware.IntelBluetooth) tasks.Add(Task.Run(() => Safe("Intel Bluetooth", () => Intel("Bluetooth", "Intel Bluetooth installer", "bluetooth", false))));
            if (UpdateCatalog.Candidates(hardware).Count != 0) tasks.Add(Task.Run(() => Safe("Update Catalog", () => Catalog(hardware))));
            tasks.Add(Task.Run(() => Safe("Dell", () => Dell())));
            tasks.Add(Task.Run(() => Safe("ASUS", () => Asus())));
            Task.WaitAll(tasks.ToArray());
            OnPhase("vendors", true);

            OnPhase("update", false);
            if (update != null)
            {
                CatalogResult result = null;
                Safe("Windows Update", () => { result = update.Result; });
                if (result != null && !SkipWindowsUpdate) Safe("Windows Update", () => Offers(result, hardware));
            }
            OnPhase("update", true);
        }

        private void Emit(DriverItem item)
        {
            if (item.Key != null && InstalledKeys.Has(item.Key)) { OnLog("Already installed | " + item.Title); return; }
            string version = AlreadyPresent(item);
            if (version != null) { OnLog("Already installed (" + version + " is on this PC) | " + item.Title); return; }
            OnItem(item);
        }

        private HashSet<string> _installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Package titles carry the driver version. If a present device already
        // runs exactly that version, the package was installed earlier.
        private string AlreadyPresent(DriverItem item)
        {
            foreach (Match m in Regex.Matches(item.Title + " " + item.Offered, @"(?<![\d.])\d+(?:\.\d+){2,3}(?![\d.])"))
                if (_installed.Contains(m.Value) || _installed.Contains(m.Value + ".0")) return m.Value;
            return null;
        }

        // ---- Windows Update ------------------------------------------------

        private void Offers(CatalogResult result, Hardware hardware)
        {
            if (!result.Success) { OnLog("Windows Update | " + result.Error); return; }
            if (result.Error != null) OnLog("Windows Update | " + result.Error);
            foreach (CatalogDriver d in result.Drivers)
            {
                hardware.Compare(d);
                if (d.SkipReason != null) { OnLog("Skipped | " + d.SkipReason + " | " + d.Title); continue; }
                CatalogDriver driver = d;
                OnItem(new DriverItem
                {
                    Title = Regex.Replace(d.Title, @"\s+\[installed:.*\]$", ""),
                    Detail = (d.DriverProvider + " " + d.DriverModel).Trim(),
                    Source = "Windows Update",
                    Kind = Classify(d.Title + " " + d.DriverModel),
                    Current = hardware.InstalledVersion(d.HardwareId),
                    Offered = d.DriverVersion,
                    SizeMb = d.SizeMb,
                    Checked = d.Recommended,
                    Install = log =>
                    {
                        bool restart;
                        string message = WindowsDriverCatalog.Apply(driver, true, out restart);
                        if (message != "Installed") throw new InvalidOperationException(message);
                        log("Installed");
                        return restart;
                    }
                });
            }
        }

        // ---- Manufacturers -------------------------------------------------

        private void Gpu(Hardware hardware)
        {
            if (!WindowsTarget.Current.ModernDesktop) return;
            string os = WindowsTarget.Current.Product;
            var seen = new HashSet<string>();
            foreach (DeviceRecord device in hardware.Records)
            {
                if (!string.Equals(device.Class, "Display", StringComparison.OrdinalIgnoreCase) ||
                    !device.InstanceId.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase)) continue;
                string adapter = device.Name;
                string page = DirectDrivers.RadeonPage(adapter);
                if (page != null && seen.Add(page))
                {
                    string url = DirectDrivers.RadeonLink(DriverSources.HttpGetString(page), os.Contains("Windows 11"));
                    if (url.Length != 0)
                        Emit(Package("AMD Radeon Software Adrenalin", adapter, "AMD", "display", url, device.Version, Number(url, @"edition-(\d+(?:\.\d+)+)")));
                }
                if (adapter.IndexOf("GeForce RTX", StringComparison.OrdinalIgnoreCase) >= 0 && seen.Add("NVIDIA"))
                {
                    DriverInfo info = DriverSources.GetLatest(Vendor.Nvidia);
                    if (info.HasDirectUrl)
                        Emit(Package("NVIDIA Game Ready driver", adapter, "NVIDIA", "display", info.DownloadUrl,
                            GeForceVersion(device.Version), info.Version));
                    else OnLog("NVIDIA | " + info.Note);
                }
            }
        }

        private void Intel(string type, string title, string kind, bool install)
        {
            string url = DirectDrivers.IntelPackage(type);
            if (url.Length == 0) { OnLog("Intel " + type + " | no matching direct link"); return; }
            DriverItem item = Package(title, "Intel Download Center", "Intel", kind, url, "", Number(url, @"(\d+(?:[._]\d+)+)").Replace('_', '.'));
            if (!install)
            {
                item.Detail = "Signed installer, saved for manual setup";
                item.Install = log =>
                {
                    string path = VerifiedDownloads.Fetch(url, "Intel Corporation");
                    log("Saved for manual setup | " + path);
                    return false;
                };
            }
            Emit(item);
        }

        private void Catalog(Hardware hardware)
        {
            foreach (UpdateCatalog.Device device in UpdateCatalog.Find(hardware, OnLog))
            {
                List<UpdateCatalog.Offer> offers = device.Offers;
                UpdateCatalog.Offer top = offers[0];
                string current = hardware.InstalledVersion(device.Ids[0]);
                Emit(new DriverItem
                {
                    Key = "msu|" + top.Id,
                    Title = current == "missing" ? device.Name : top.Title,
                    Detail = current == "missing" ? "No driver installed  |  " + top.Title : device.Ids[0],
                    Source = "Microsoft Update Catalog",
                    Kind = Classify(top.Title + " " + device.Name + " " + device.Ids[0].Replace("HDAUDIO", "audio")),
                    Current = current,
                    Offered = top.Version.ToString(),
                    Checked = true,
                    Install = log => Tracked(log, track => UpdateCatalog.Install(offers, track))
                });
            }
        }
        private void Dell()
        {
            if (!WindowsTarget.Current.ModernDesktop) return;
            foreach (var dir in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
            {
                string root = Environment.GetFolderPath(dir);
                if (string.IsNullOrEmpty(root)) continue;
                string exe = Path.Combine(root, @"Dell\CommandUpdate\dcu-cli.exe");
                if (!File.Exists(exe)) continue;
                Emit(new DriverItem
                {
                    Title = "Dell Command Update driver set",
                    Detail = "Applies every pending Dell driver update",
                    Source = "Dell",
                    Kind = "chipset",
                    Checked = true,
                    Install = log =>
                    {
                        int code = DriverPipeline.Execute(exe, "/applyUpdates -silent -updateType=driver -reboot=disable");
                        if (code != 0 && code != 1 && code != 3010) throw new InvalidOperationException("Dell Command Update exit " + code);
                        log("Dell Command Update exit " + code);
                        return code == 1 || code == 3010;
                    }
                });
                return;
            }
        }

        private void Asus()
        {
            if (WindowsTarget.Current.Product != "Windows 11" ||
                Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") != "AMD64") return;
            string model = AsusCatalog.Board();
            if (model.Length == 0) return;
            foreach (AsusCatalog.Package package in AsusCatalog.Find(model))
            {
                AsusCatalog.Package p = package;
                Emit(new DriverItem
                {
                    Key = "asus|" + p.sha256,
                    Title = p.Title,
                    Detail = "ASUS " + model,
                    Source = "ASUS",
                    Kind = Classify(p.Title),
                    Offered = p.ReleaseDate,
                    Checked = true,
                    Install = log => Tracked(log, track =>
                    {
                        string folder = Path.Combine(Path.GetTempPath(), "DriversGet-" + Guid.NewGuid().ToString("N"));
                        try
                        {
                            Directory.CreateDirectory(folder);
                            AsusCatalog.Fetch(p, folder);
                            return DriverPipeline.InstallFolder(folder, false, track);
                        }
                        finally { try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch (Exception) { } }
                    })
                });
            }
        }

        // ---- Helpers -------------------------------------------------------

        private static DriverItem Package(string title, string detail, string source, string kind, string url, string current, string offered)
        {
            return new DriverItem
            {
                Key = "url|" + url,
                Title = title, Detail = detail, Source = source, Kind = kind,
                Current = current ?? "", Offered = offered ?? "", Checked = true,
                Install = log => Tracked(log, track =>
                {
                    using (var packages = new Packages(track)) return packages.Official(url);
                })
            };
        }

        // PnPUtil success is only reported through the log, so watch for it.
        // No acceptance means nothing newer applied to this PC.
        private static bool Tracked(Action<string> log, Func<Action<string>, bool> work)
        {
            bool accepted = false;
            Action<string> track = message =>
            {
                if (message.IndexOf("Package accepted", StringComparison.OrdinalIgnoreCase) >= 0) accepted = true;
                log(message);
            };
            bool restart = work(track);
            if (!accepted && !restart) throw new NothingToDo("Already up to date for this PC");
            return restart;
        }

        private static string Number(string text, string pattern)
        {
            Match m = Regex.Match(text, pattern);
            return m.Success ? m.Groups[1].Value : "";
        }

        // Windows reports 32.0.15.6094 for NVIDIA 560.94.
        internal static string GeForceVersion(string windows)
        {
            Version v;
            if (!Version.TryParse(windows, out v) || v.Revision < 0 || v.Revision > 9999) return windows ?? "";
            int digits = (v.Build % 10) * 10000 + v.Revision;
            return (digits / 100) + "." + (digits % 100).ToString("00");
        }

        internal static string Classify(string text)
        {
            if (Regex.IsMatch(text, @"bluetooth", RegexOptions.IgnoreCase)) return "bluetooth";
            if (Regex.IsMatch(text, @"wi-?fi|wireless|wlan|802\.11", RegexOptions.IgnoreCase)) return "wifi";
            if (Regex.IsMatch(text, @"ethernet|\bLAN\b|network|gigabit|lan controller", RegexOptions.IgnoreCase)) return "ethernet";
            if (Regex.IsMatch(text, @"display|graphics|video|\bVGA\b|radeon|geforce|\bUHD\b|\bIris\b", RegexOptions.IgnoreCase)) return "display";
            if (Regex.IsMatch(text, @"audio|sound|realtek hd|speaker|codec", RegexOptions.IgnoreCase)) return "audio";
            if (Regex.IsMatch(text, @"chipset|system|firmware|management|thunderbolt|serial ?io|\bUSB\b|NPU|platform", RegexOptions.IgnoreCase)) return "chipset";
            return "other";
        }
    }

    // Manufacturer packages carry no per-device version, so remember what installed.
    internal static class InstalledKeys
    {
        private static readonly object Gate = new object();

        private static string FilePath()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DriversGet", "installed.txt");
        }

        internal static bool Has(string key)
        {
            try { lock (Gate) return File.Exists(FilePath()) && File.ReadAllLines(FilePath()).Contains(key); }
            catch (Exception) { return false; }
        }

        internal static void Add(string key)
        {
            if (key == null) return;
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath()));
                    File.AppendAllText(FilePath(), key + Environment.NewLine);
                }
            }
            catch (Exception) { }
        }
    }

    // Installs the checked rows one at a time.
    internal static class InstallRun
    {
        private static readonly object Gate = new object();

        internal static void Append(string message)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DriversGet");
                Directory.CreateDirectory(dir);
                lock (Gate)
                    File.AppendAllText(Path.Combine(dir, "last-run.log"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine);
            }
            catch (Exception) { }
        }

        // Returns true when Windows asked for a restart, which stops the run.
        internal static bool Run(IList<DriverItem> batch, Action changed)
        {
            bool owner;
            using (var guard = new System.Threading.Mutex(true, "DriversGet_AutomaticInstall", out owner))
            {
                if (!owner)
                {
                    foreach (DriverItem item in batch) { item.State = ItemState.Failed; item.Message = "Another install is running"; }
                    changed();
                    return false;
                }
                try { return RunExclusive(batch, changed); }
                finally { guard.ReleaseMutex(); }
            }
        }

        private static bool IsNetworkFailure(Exception ex)
        {
            for (; ex != null; ex = ex.InnerException)
                if (ex is WebException || ex is System.Net.Sockets.SocketException) return true;
            return false;
        }

        // Drivers can drop the connection for a few seconds. Wait and try again
        // instead of failing the row.
        private static bool WithRetry(DriverItem item, Action changed)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return item.Install(message => { item.Message = message; Append(item.Title + " | " + message); changed(); });
                }
                catch (Exception ex)
                {
                    if (attempt >= 4 || !IsNetworkFailure(ex)) throw;
                    item.Message = "Network is down. Retrying (" + attempt + "/3)...";
                    Append(item.Title + " | " + ex.Message + " | retry " + attempt);
                    changed();
                    Thread.Sleep(10000);
                }
            }
        }

        private static bool RunExclusive(IList<DriverItem> batch, Action changed)
        {
            Append("---- install run, " + batch.Count + " item(s)");
            // A network driver resets its adapter and cuts the connection, which broke
            // the downloads queued behind it. Run those last (OrderBy is stable).
            batch = batch.OrderBy(x => x.Kind == "ethernet" || x.Kind == "wifi" ? 1 : 0).ToList();
            for (int i = 0; i < batch.Count; i++)
            {
                DriverItem item = batch[i];
                item.State = ItemState.Working;
                item.Message = "Starting...";
                changed();
                Hardware.Reset();
                try
                {
                    bool restart = WithRetry(item, changed);
                    item.State = restart ? ItemState.Restart : ItemState.Done;
                    InstalledKeys.Add(item.Key);
                    if (item.Message == "Starting..." || item.Message.Length == 0) item.Message = "Installed";
                    if (restart)
                    {
                        item.Message = "Restart Windows to finish";
                        for (int j = i + 1; j < batch.Count; j++)
                        {
                            batch[j].State = ItemState.Ready;
                            batch[j].Message = "Skipped. Restart first, then scan again.";
                        }
                        changed();
                        return true;
                    }
                }
                catch (NothingToDo ex)
                {
                    item.State = ItemState.Done;
                    item.Message = ex.Message;
                    InstalledKeys.Add(item.Key);
                }
                catch (Exception ex)
                {
                    item.State = ItemState.Failed;
                    item.Message = ex.Message;
                    Append(item.Title + " | FAILED | " + ex.Message);
                }
                changed();
            }
            return false;
        }
    }
}
