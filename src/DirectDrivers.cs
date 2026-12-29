using System;
using System.Collections.Generic;
using System.Net;
using System.IO;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace DriversGet
{
    internal static class DirectDrivers
    {
        internal static string RadeonPage(string adapter)
        {
            var pro = Regex.Match(adapter, @"^(?:AMD )?Radeon(?:\(TM\))? PRO W([67])(\d{3}M?)$", RegexOptions.IgnoreCase);
            if (pro.Success) return "https://www.amd.com/en/support/downloads/drivers.html/graphics/radeon-pro/radeon-pro-w"
                + pro.Groups[1].Value + "000-series/amd-radeon-pro-w" + pro.Groups[1].Value + pro.Groups[2].Value.ToLowerInvariant() + ".html";
            var match = Regex.Match(adapter, @"^(?:AMD )?Radeon(?:\(TM\))? RX ([5679])(\d{3}[MS]?)(?: (XT|XTX|GRE))?(?: Graphics)?$", RegexOptions.IgnoreCase);
            if (!match.Success) return null;
            string generation = match.Groups[1].Value;
            string suffix = match.Groups[3].Success ? "-" + match.Groups[3].Value.ToLowerInvariant() : "";
            return "https://www.amd.com/en/support/downloads/drivers.html/graphics/radeon-rx/radeon-rx-"
                + generation + "000-series/amd-radeon-rx-" + generation + match.Groups[2].Value.ToLowerInvariant() + suffix + ".html";
        }

        internal static string RadeonLink(string html, bool eleven)
        {
            var section = Regex.Match(html, @"Windows " + (eleven ? "11" : "10") +
                @" - 64-Bit Edition(?<body>.*?)(?=Windows \d+ - |Linux|$)", RegexOptions.Singleline);
            return Regex.Match(section.Groups["body"].Value,
                @"https://drivers\.amd\.com/drivers/(?:whql-amd-software-adrenalin|prographics/amd-software-pro)-edition-[\w.-]+\.exe\b",
                RegexOptions.IgnoreCase).Value;
        }

        internal static string IntelPage(string page)
        {
            if (!Regex.IsMatch(page, @"^\d+/[a-z0-9-]+\.html$")) throw new ArgumentException("Invalid Intel product page");
            string url = "https://www.intel.com/content/www/us/en/download/" + page;
            string curl = Path.Combine(Environment.SystemDirectory, "curl.exe");
            if (File.Exists(curl))
            {
                using (var proc = Process.Start(new ProcessStartInfo(curl,
                    "--disable --fail --silent --location --proto =https --max-time 40 " + url) {
                    CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true,
                    WorkingDirectory = Environment.SystemDirectory }))
                {
                    string body = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit();
                    if (proc.ExitCode == 0 && body.Contains("downloadmirror.intel.com/")) return body;
                }
            }
            return DriverSources.HttpGetString(url);
        }

        internal static string IntelPackage(string type)
        {
            switch (type)
            {
                case "Wi-Fi": return IntelLink(IntelPage("18231/intel-proset-wireless-software-and-wi-fi-drivers-for-it-administrators.html"), @"^WiFi-.*Driver64.*Win1.*\.zip$");
                case "Ethernet": return IntelLink(IntelPage("15084/intel-ethernet-adapter-complete-driver-pack.html"), @"^(Complete.*Driver.*Pack|Release_[\d_]+)\.zip$");
                case "Bluetooth": return IntelLink(IntelPage("18649/intel-wireless-bluetooth-drivers-for-windows-10-and-windows-11.html"), @"^BT-.*64.*Win1.*\.exe$");
                default: throw new ArgumentException("Unknown Intel package");
            }
        }

        internal static string IntelLink(string html, string kind)
        {
            foreach (Match m in Regex.Matches(WebUtility.HtmlDecode(html.Replace("\\/", "/")),
                @"https://downloadmirror\.intel\.com/\d+/[\w.%+-]+\.(zip|exe)\b", RegexOptions.IgnoreCase))
            {
                string name = Uri.UnescapeDataString(new Uri(m.Value).Segments[2]);
                if (Regex.IsMatch(name, "beta|32-bit|arm64", RegexOptions.IgnoreCase)) continue;
                if (Regex.IsMatch(name, kind, RegexOptions.IgnoreCase)) return m.Value;
            }
            return "";
        }

        private static bool TrySource(Packages packages, string label, Func<string> lookup, Action<string> log, List<DeviceRecord> displays = null)
        {
            log("Checking " + label);
            try
            {
                string url = lookup();
                if (string.IsNullOrEmpty(url)) { log(label + " | no matching direct link"); return false; }
                bool restart = packages.Official(url, displays);
                if (!restart) GpuDrivers.VerifyActive(displays, null, log, url);
                return restart;
            }
            catch (Exception ex) { log(label + " | " + ex.Message); return false; }
        }

        internal static void DownloadOnly(string destination, Action<string> log)
        {
            if (string.IsNullOrWhiteSpace(destination)) throw new ArgumentException("Choose a download folder.");
            DriverSources.EnsureTls();
            var hardware = DriverPipeline.Inventory();
            if (WindowsTarget.Current.ModernDesktop)
            {
                foreach (var gpu in GpuDrivers.Find(hardware, log))
                {
                    try { log("Saved graphics package | " + Packages.SaveOfficial(gpu.Url, destination)); }
                    catch (Exception ex) { log(gpu.Detail + " | " + ex.Message); }
                }
                foreach (string type in new[] { "Wi-Fi", "Ethernet", "Bluetooth" })
                {
                    if ((type == "Wi-Fi" && !hardware.IntelWifi) || (type == "Ethernet" && !hardware.IntelLan) ||
                        (type == "Bluetooth" && !hardware.IntelBluetooth)) continue;
                    try
                    {
                        log("Intel | checking " + type);
                        string url = IntelPackage(type);
                        if (url.Length == 0) throw new InvalidDataException("No matching Intel link");
                        string file = Path.Combine(destination, Path.GetFileName(new Uri(url).AbsolutePath));
                        string temporary = file + "." + Guid.NewGuid().ToString("N") + ".part";
                        try
                        {
                            using (var client = new WebClient()) client.DownloadFile(url, temporary);
                            if (type == "Bluetooth")
                            {
                                string exe = temporary + ".exe";
                                File.Move(temporary, exe);
                                temporary = exe;
                                VerifiedDownloads.Check(exe, "Intel Corporation");
                            }
                            else
                            {
                                using (var stream = File.OpenRead(temporary))
                                    if (stream.ReadByte() != 80 || stream.ReadByte() != 75)
                                        throw new InvalidDataException("Intel did not return a ZIP");
                            }
                            File.Move(temporary, file);
                            log("Saved Intel distribution package | " + file);
                        }
                        finally { File.Delete(temporary); }
                    }
                    catch (Exception ex) { log("Intel " + type + " | " + ex.Message); }
                }
            }
            log("Download check finished. Nothing installed.");
        }

        internal static bool Run(Packages packages, Hardware hardware, Action<string> log)
        {
            if (!WindowsTarget.Current.ModernDesktop) return false;
            string os = WindowsTarget.Current.Product;
            if (!Regex.IsMatch(os, @"Windows (10|11)\b") ||
                Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") != "AMD64") return false;
            foreach (var gpu in GpuDrivers.Find(hardware, log))
                if (TrySource(packages, gpu.Detail, () => gpu.Url, log, gpu.Targets)) return true;
            if (hardware.IntelWifi && TrySource(packages, "Intel Wi-Fi", () => IntelPackage("Wi-Fi"), log)) return true;
            if (hardware.IntelLan && TrySource(packages, "Intel Ethernet", () => IntelPackage("Ethernet"), log)) return true;
            if (hardware.IntelBluetooth)
            {
                try
                {
                    string url = IntelPackage("Bluetooth");
                    if (url.Length == 0) throw new InvalidDataException("Missing Intel Bluetooth link");
                    string path = VerifiedDownloads.Fetch(url, "Intel Corporation");
                    log("Intel Bluetooth installer saved for manual setup | " + path);
                }
                catch (Exception ex) { log("Intel Bluetooth | " + ex.Message); }
            }
            return false;
        }
    }
}
