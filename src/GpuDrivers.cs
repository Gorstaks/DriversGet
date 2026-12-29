using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace DriversGet
{
    internal sealed class Gpu
    {
        internal DeviceRecord Device;
        internal string VendorId, DeviceId, Subsystem;
        internal string Id { get { return VendorId + ":" + DeviceId; } }

        internal static Gpu Detect(DeviceRecord row)
        {
            var ids = row.HardwareIds.Concat(row.CompatibleIds).Concat(new[] { row.InstanceId ?? "" }).ToArray();
            // Code 28 adapters may not have a setup class yet. PCI base class 03
            // also covers 3D controllers on switchable-graphics notebooks.
            if (!string.Equals(row.Class, "Display", StringComparison.OrdinalIgnoreCase) &&
                !ids.Any(s => Regex.IsMatch(s, @"^PCI\\(?:.*&)?CC_03[0-9A-F]{2,4}$", RegexOptions.IgnoreCase))) return null;
            foreach (string id in ids.OrderByDescending(x => x.IndexOf("&SUBSYS_", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                var m = Regex.Match(id.ToUpperInvariant(), @"^PCI\\VEN_([0-9A-F]{4})&DEV_([0-9A-F]{4})(?:&SUBSYS_([0-9A-F]{8}))?(?=&|\\|$)");
                if (m.Success) return new Gpu { Device = row, VendorId = m.Groups[1].Value,
                    DeviceId = m.Groups[2].Value, Subsystem = m.Groups[3].Value };
            }
            return null;
        }
    }

    internal sealed class GpuPackage
    {
        internal string Source, Title, Url, Version, Current, Detail;
        internal readonly List<DeviceRecord> Targets = new List<DeviceRecord>();
    }

    internal static class GpuDrivers
    {
        // Intel display PCI IDs grouped by Windows download family. Keep the
        // lists explicit: adjacent device numbers can be unrelated products.
        private const string Arc = "5690 5691 5692 5693 5694 5695 5696 5697 56A0 56A1 56A2 56A3 56A4 56A5 56A6 56B0 56B1 56B2 56B3 56BA 56BB 56BC 56BD 56BE 56BF 6420 64A0 64B0 7D40 7D41 7D45 7D51 7D55 7D60 7D67 7DD1 7DD5 B080 B081 B082 B083 B084 B085 B086 B087 B08F B090 B0A0 B0A1 B0B0 E202 E209 E20B E20C E20D E210 E211 E212 E216 E220 E221 E222 E223";
        private const string Xe = "4541 4551 4555 4557 4570 4571 4626 4628 462A 4680 4682 4688 468A 468B 4690 4692 4693 46A0 46A1 46A2 46A3 46A6 46A8 46AA 46B0 46B1 46B2 46B3 46C0 46C1 46C2 46C3 46D0 46D1 46D2 46D3 46D4 4905 4906 4907 4908 4909 4C80 4C8A 4C8B 4C8C 4C90 4C9A 4E51 4E55 4E57 4E61 4E71 9A40 9A49 9A59 9A60 9A68 9A70 9A78 9AC0 9AC9 9AD9 9AF8 A720 A721 A780 A781 A782 A783 A788 A789 A78A A78B A7A0 A7A1 A7A8 A7A9 A7AA A7AB A7AC A7AD";
        private const string Legacy = "0A84 1A84 1A85 3184 3185 3E90 3E91 3E92 3E93 3E94 3E96 3E98 3E99 3E9A 3E9B 3E9C 3EA0 3EA1 3EA2 3EA3 3EA4 3EA5 3EA6 3EA7 3EA8 3EA9 5902 5906 5908 590A 590B 590E 5912 5913 5915 5916 5917 591A 591B 591C 591D 591E 5921 5923 5926 5927 593B 5A84 5A85 87C0 87CA 8A50 8A51 8A52 8A53 8A54 8A56 8A57 8A58 8A59 8A5A 8A5B 8A5C 8A5D 8A70 8A71 9B21 9B41 9BA2 9BA4 9BA5 9BA8 9BAA 9BAC 9BC2 9BC4 9BC5 9BC6 9BC8 9BCA 9BCC 9BE6 9BF6";

        internal static string IntelPage(string id)
        {
            if (Arc.Split(' ').Contains(id)) return "785597/intel-arc-graphics-windows.html";
            if (Xe.Split(' ').Contains(id)) return "864990/intel-11th-14th-gen-processor-graphics-windows.html";
            if (Legacy.Split(' ').Contains(id)) return "776137/intel-7th-10th-gen-processor-graphics-windows.html";
            return null;
        }

        internal static string AmdPage(string id, string name)
        {
            string exact = DirectDrivers.RadeonPage(name ?? "");
            if (exact != null) return exact;
            // Product pages below are sources for shared driver branches, not
            // assertions that a PCI ID identifies one retail model.
            const string root = "https://www.amd.com/en/support/downloads/drivers.html/";
            switch (id)
            {
                case "7448": return DirectDrivers.RadeonPage("Radeon PRO W7900");
                case "745E": case "7449": return DirectDrivers.RadeonPage("Radeon PRO W7800");
                case "7470": return DirectDrivers.RadeonPage("Radeon PRO W7700");
                case "73E3": return DirectDrivers.RadeonPage("Radeon PRO W6600");
                case "7550": case "7590": return DirectDrivers.RadeonPage("Radeon RX 9070 XT");
                case "73F0": case "7483": return DirectDrivers.RadeonPage("Radeon RX 7600M XT");
                case "744C": case "747E": case "7480": case "749F":
                    return DirectDrivers.RadeonPage("Radeon RX 7900 XT");
                case "731F": case "7340": case "7360": case "73A5": case "73AF":
                case "73BF": case "73DF": case "73EF": case "73FF": case "743F": case "7424":
                    return DirectDrivers.RadeonPage("Radeon RX 6600");
                case "13C0": case "150E": case "1586": case "15BF": case "15C8":
                case "164D": case "164E": case "164F": case "1681": case "1900":
                case "1901": case "1506":
                    return root + "processors/ryzen/ryzen-7000-series/amd-ryzen-7-7840u.html";
                case "15D8": case "15DD": case "15E7": case "1636": case "1638": case "164C":
                    return root + "processors/ryzen/ryzen-5000-series/amd-ryzen-5-5600g.html";
                case "67DF": case "67EF": case "67FF": case "699F": case "687F":
                    return root + "graphics/radeon-600-500-400/radeon-rx-500-series/radeon-rx-580.html";
                default: return null;
            }
        }

        internal static string NvidiaModel(string html, string device, string subsystem)
        {
            string key = subsystem.Length == 8 ? "_" + subsystem.Substring(4) + "_" + subsystem.Substring(0, 4) : "";
            foreach (string suffix in new[] { key, "" }.Distinct())
            {
                var hits = Regex.Matches(html, "<tr id=\"devid" + Regex.Escape(device + suffix) +
                    "\"[^>]*>\\s*<td>([^<]+)</td>", RegexOptions.IgnoreCase);
                if (hits.Count == 1) return System.Net.WebUtility.HtmlDecode(hits[0].Groups[1].Value.Trim());
                if (hits.Count > 1) return null;
            }
            return null;
        }

        internal static List<GpuPackage> Collect(IEnumerable<DeviceRecord> devices, Func<Gpu, GpuPackage> resolve, Action<string> log)
        {
            var results = new List<GpuPackage>();
            foreach (DeviceRecord device in devices)
            {
                Gpu gpu = Gpu.Detect(device);
                if (gpu == null) continue;
                try
                {
                    var item = resolve(gpu);
                    if (item == null) { log("GPU " + gpu.Id + " | No newer direct match."); continue; }
                    var existing = results.FirstOrDefault(x => x.Url == item.Url);
                    if (existing == null) { item.Targets.Add(device); results.Add(item); }
                    else
                    {
                        existing.Targets.Add(device);
                        existing.Detail += ", " + item.Detail;
                        if (existing.Current != item.Current) existing.Current = "Multiple";
                    }
                }
                catch (Exception ex) { log("GPU " + gpu.Id + " | " + ex.Message); }
            }
            return results;
        }

        internal static bool Active(DeviceRecord before, DeviceRecord after, Version minimum)
        {
            Version prior, current;
            return after != null && string.Equals(before.InstanceId, after.InstanceId, StringComparison.OrdinalIgnoreCase)
                && after.Problem == 0 && !after.BasicDriver && !string.IsNullOrEmpty(after.Provider)
                && !after.Provider.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase)
                && string.Equals(after.Class, "Display", StringComparison.OrdinalIgnoreCase)
                && Version.TryParse(after.Version, out current) && current.Revision >= 0
                && (minimum == null || current >= minimum)
                && (before.BasicDriver || before.Problem == 28 ||
                    (Version.TryParse(before.Version, out prior) && current > prior));
        }

        private static string ActiveKey(DeviceRecord device, string url)
        {
            return "active-gpu|" + device.InstanceId + "|" + device.Version + "|" + url;
        }

        internal static void VerifyActive(List<DeviceRecord> targets, Version minimum, Action<string> log, string url = null)
        {
            if (targets == null || targets.Count == 0) return;
            string pending = "";
            for (int attempt = 0; attempt < 6; attempt++)
            {
                if (attempt != 0) System.Threading.Thread.Sleep(1000);
                var now = DeviceEnumerator.Present();
                pending = "";
                foreach (var target in targets)
                {
                    var active = now.FirstOrDefault(d => string.Equals(d.InstanceId, target.InstanceId, StringComparison.OrdinalIgnoreCase));
                    if (!Active(target, active, minimum))
                    {
                        pending = active == null ? target.InstanceId + " unavailable" :
                            active.Name + " | " + active.InfName + " " + active.Version + " | problem " + active.Problem;
                        break;
                    }
                }
                if (pending == "")
                {
                    foreach (var d in now.Where(d => targets.Any(t => t.InstanceId == d.InstanceId)))
                    {
                        log("Active display driver | " + d.Name + " | " + d.InfName + " " + d.Version);
                        if (url != null) InstalledKeys.Add(ActiveKey(d, url));
                    }
                    return;
                }
            }
            throw new InvalidOperationException("Display update not active. " + pending + ". Restart and rescan.");
        }

        internal static List<GpuPackage> Find(Hardware hardware, Action<string> log, bool nvidiaOnly = false)
        {
            if (!WindowsTarget.Current.ModernDesktop) return new List<GpuPackage>();
            var pages = new Dictionary<string, string>();
            Func<string, string> read = page =>
            {
                if (!pages.ContainsKey(page)) pages[page] = page.StartsWith("https://", StringComparison.Ordinal) ?
                    DriverSources.HttpGetString(page) : DirectDrivers.IntelPage(page);
                return pages[page];
            };
            return Collect(hardware.Records, gpu =>
            {
                var device = gpu.Device;
                string current = device.Version ?? "missing";
                bool fallback = device.BasicDriver || device.Problem == 28;
                string name = device.Name ?? "";
                string source, title, version, url;
                if (gpu.VendorId == "10DE")
                {
                    const string root = "https://download.nvidia.com/XFree86/Linux-x86_64/";
                    // This PCI table supplies model names only. Query Windows packages separately.
                    try
                    {
                        string release = Regex.Match(read(root + "latest.txt"), @"^\d+\.\d+(?:\.\d+)?\b").Value;
                        if (release != "") name = NvidiaModel(read(root + release + "/README/supportedchips.html"),
                            gpu.DeviceId, gpu.Subsystem) ?? name;
                    }
                    catch (Exception ex) { log("NVIDIA PCI table | " + ex.Message); }
                    var info = DriverSources.NvidiaFor(name, WindowsTarget.Current.Product);
                    if (!info.HasDirectUrl) { log(info.Note); return null; }
                    if (!fallback && !DriverSources.IsNewerGeForce(current, info.Version)) return null;
                    url = info.DownloadUrl;
                    version = info.Version;
                    source = "NVIDIA";
                    title = "NVIDIA graphics driver";
                    if (!fallback) current = ScanEngine.GeForceVersion(current);
                }
                else if (nvidiaOnly) return null;
                else if (gpu.VendorId == "1002")
                {
                    string page = AmdPage(gpu.DeviceId, name);
                    if (page == null) return null;
                    url = DirectDrivers.RadeonLink(read(page), WindowsTarget.Current.Product == "Windows 11");
                    if (url == "") return null;
                    source = "AMD";
                    title = url.Contains("/prographics/") ? "AMD Radeon PRO Edition" : "AMD Radeon Software Adrenalin";
                    version = Regex.Match(url, @"edition-([\dq.]+)", RegexOptions.IgnoreCase).Groups[1].Value;
                }
                else if (gpu.VendorId == "8086")
                {
                    string page = IntelPage(gpu.DeviceId);
                    if (page == null) return null;
                    string html = read(page);
                    url = DirectDrivers.IntelLink(html, @"^gfx_win_[\d.]+\.exe$");
                    if (url == "") return null;
                    string tail = Regex.Match(url, @"gfx_win_([\d.]+)\.exe", RegexOptions.IgnoreCase).Groups[1].Value;
                    version = Regex.Match(html, @"\b\d+\.\d+\." + Regex.Escape(tail) + @"\b").Value;
                    Version installed, offered;
                    if (!fallback && Version.TryParse(current, out installed) &&
                        Version.TryParse(version, out offered) && installed >= offered) return null;
                    if (version == "") version = tail;
                    source = "Intel";
                    title = "Intel graphics driver";
                }
                else return null;
                if (!fallback && device.Problem == 0 && InstalledKeys.Has(ActiveKey(device, url))) return null;
                return new GpuPackage { Source = source, Title = title, Version = version, Url = url,
                    Current = current, Detail = name + " [" + gpu.Id + "]" };
            }, log);
        }
    }
}
