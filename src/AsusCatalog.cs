using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Management;
using System.Net;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace DriversGet
{
    internal static class AsusCatalog
    {
        public class Package
        {
            public string Title { get; set; }
            public string ReleaseDate { get; set; }
            public string sha256 { get; set; }
            public Dictionary<string,string> DownloadUrl { get; set; }
        }
        public class Group
        {
            public string Name { get; set; }
            public Package[] Files { get; set; }
        }
        public class Catalog
        {
            public string Model { get; set; }
            public Group[] Obj { get; set; }
        }
        public class Response { public Catalog Result { get; set; } }

        internal static string Board()
        {
            // Same data as Win32_BaseBoard, read from the registry without starting WMI.
            using (var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS"))
            {
                if (key == null) return "";
                string maker = Convert.ToString(key.GetValue("BaseBoardManufacturer"));
                if (maker.StartsWith("ASUSTeK", StringComparison.OrdinalIgnoreCase))
                    return Convert.ToString(key.GetValue("BaseBoardProduct"));
            }
            return "";
        }

        private static string Slug(string name)
        {
            return Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        }

        // ASUS lists a whole board's options. Never compare a package version
        // against an unrelated device that happens to use the same number.
        internal static List<DeviceRecord> Targets(string title, List<DeviceRecord> devices)
        {
            string text = title.ToLowerInvariant();
            if (ScanEngine.Classify(title) == "display")
            {
                string vendor = text.Contains("intel") ? "8086" : text.Contains("nvidia") ? "10DE" :
                    text.Contains("amd") || text.Contains("radeon") ? "1002" : null;
                return devices.Where(d => Gpu.Detect(d) != null &&
                    (vendor == null || Gpu.Detect(d).VendorId == vendor)).ToList();
            }
            string pattern = null;
            if (text.Contains("gaussian")) pattern = @"\bGNA\b|Gaussian";
            else if (text.Contains("npu")) pattern = @"AI Boost|\bNPU\b";
            else if (text.Contains("platform monitoring")) pattern = "Platform Monitoring";
            else if (text.Contains("innovation platform")) pattern = "Innovation Platform Framework";
            else if (text.Contains("management engine")) pattern = "Management Engine Interface";
            else if (text.Contains("hid event")) pattern = "HID Event Filter";
            else if (text.Contains("serial io")) pattern = "Serial IO";
            else if (text.Contains("chipset") && text.Contains("intel")) pattern = @"LPC Controller|eSPI Controller";
            else if (text.Contains("ucm")) pattern = "Realtek.*Ucm";
            else if (text.Contains("8125")) pattern = @"PCI\\VEN_10EC&DEV_8125";
            else if (text.Contains("realtek") && text.Contains("audio")) pattern = @"(?:HD|INTELC)AUDIO\\.*VEN_10EC";
            else if (text.Contains("mediatek") && text.Contains("bluetooth")) pattern = "MediaTek.*Bluetooth|Bluetooth.*MediaTek";
            else if (text.Contains("mediatek") && Regex.IsMatch(text, @"wi-?fi|wlan")) pattern = @"PCI\\VEN_14C3";
            if (pattern == null) return null;
            var matches = devices.Where(d => Regex.IsMatch(d.Name + " " + d.InstanceId, pattern, RegexOptions.IgnoreCase)).ToList();
            // A missing driver can still have a generic name. Inspect its INF.
            return matches.Count == 0 ? null : matches;
        }

        internal static bool Current(string title, List<DeviceRecord> devices)
        {
            Version offer;
            if (!Version.TryParse(Regex.Match(title, @"\d+\.\d+\.\d+\.\d+").Value, out offer)) return false;
            return devices.Count != 0 && devices.All(d =>
            {
                Version current;
                return !d.BasicDriver && d.Problem == 0 && Version.TryParse(d.Version, out current) && current >= offer;
            });
        }

        internal static List<Package> Find(string model)
        {
            var packages = new List<Package>();
            string slug = Slug(model);
            string family = new[] { "prime", "tuf-gaming", "proart" }.FirstOrDefault(f => slug.StartsWith(f + "-"));
            if (family == null) return packages;
            DriverSources.EnsureTls();
            using (var client = new WebClient())
            {
                client.Encoding = System.Text.Encoding.UTF8;
                string page = client.DownloadString("https://www.asus.com/motherboards-components/motherboards/"
                    + family + "/" + slug + "/helpdesk_download?model2Name=" + slug.ToUpperInvariant());
                string api = Regex.Match(page, @"https://www\.asus\.com/support/webapi/ProductV2/GetPDDrivers\?website=global&model="
                    + Regex.Escape(slug) + @"&pdhashedid=[a-z0-9]+&pdid=\d+&cpu=&osid=52&siteID=www&sitelang=").Value;
                if (api.Length == 0) throw new InvalidDataException("ASUS Windows 11 catalog unavailable");
                var catalog = new JavaScriptSerializer().Deserialize<Response>(client.DownloadString(api)).Result;
                if (catalog == null || Slug(catalog.Model) != slug) throw new InvalidDataException("ASUS model mismatch");
                var seen = new HashSet<string>();
                foreach (Group group in catalog.Obj)
                {
                    if (!Regex.IsMatch(group.Name, "^(LAN|Wireless|Chipset|Audio|VGA Drivers|USB|Bluetooth|Thunderbolt)$")) continue;
                    foreach (Package p in group.Files.OrderByDescending(x => x.ReleaseDate, StringComparer.Ordinal))
                    {
                        if (Regex.IsMatch(p.Title, "beta|firmware|bios|raid", RegexOptions.IgnoreCase)) continue;
                        string key = group.Name;
                        if (key == "Chipset")
                        {
                            string part = Regex.Match(p.Title, "NPU|platform monitoring|management engine|innovation platform|HID event|serial ?IO|chipset|Gaussian", RegexOptions.IgnoreCase).Value;
                            if (part == "") continue;
                            key += part.Replace(" ", "").ToLowerInvariant();
                        }
                        if (!seen.Add(key)) continue;
                        if (!Regex.IsMatch(p.sha256 ?? "", "^[a-fA-F0-9]{64}$") || p.DownloadUrl == null ||
                            !p.DownloadUrl.ContainsKey("Global") || !Regex.IsMatch(p.DownloadUrl["Global"] ?? "",
                            @"^/pub/ASUS/mb/[\w./()+ -]+\.zip$", RegexOptions.IgnoreCase)) continue;
                        packages.Add(p);
                    }
                }
            }
            return packages;
        }

        internal static void Fetch(Package p, string root)
        {
            string zip = Save(p, root);
            ZipFile.ExtractToDirectory(zip, Path.Combine(root, "drivers"));
        }

        internal static string Save(Package p, string root)
        {
            Directory.CreateDirectory(root);
            string zip = Path.Combine(root, p.sha256 + ".zip");
            string temp = zip + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                using (var client = new WebClient())
                    client.DownloadFile("https://dlcdnets.asus.com" + p.DownloadUrl["Global"], temp);
                Packages.Verify(temp, p.sha256.ToUpperInvariant());
                if (File.Exists(zip)) File.Replace(temp, zip, null);
                else File.Move(temp, zip);
                return zip;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
