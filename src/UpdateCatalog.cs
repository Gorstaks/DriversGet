using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace DriversGet
{
    // Microsoft Update Catalog lookups for two groups of devices:
    // - Realtek devices. Realtek's own site needs an agreement or a captcha, but Realtek
    //   and the board makers publish the same signed packages here, matched by each
    //   board's hardware IDs, so this works for any manufacturer.
    // - Devices with no driver at all (code 28), such as Intel Dynamic Tuning components.
    // Only those IDs are queried, in parallel, so the lookup takes seconds.
    internal static class UpdateCatalog
    {
        private const string Root = "https://www.catalog.update.microsoft.com/";

        internal sealed class Offer
        {
            internal string Id, Title;
            internal Version Version;
        }

        private sealed class Client : WebClient
        {
            protected override WebRequest GetWebRequest(Uri address)
            {
                WebRequest request = base.GetWebRequest(address);
                if (request != null) request.Timeout = 25000;
                return request;
            }
        }

        internal static bool Supports(string products, int build)
        {
            if (build < 10240 || !products.Contains(build >= 22000 ? "Windows 11" : "Windows 10")) return false;
            var minimum = new Dictionary<string,int> { {"1507",10240}, {"1511",10586}, {"1607",14393}, {"1703",15063}, {"1709",16299}, {"1803",17134}, {"1809",17763}, {"1903",18362}, {"1909",18363}, {"2004",19041}, {"20H2",19042}, {"21H1",19043},
                {"21H2",build >= 22000 ? 22000 : 19044}, {"22H2",build >= 22000 ? 22621 : 19045},
                {"23H2",22631}, {"24H2",26100}, {"25H2",26200}, {"26H1",28000} };
            if (build < 19041 && products.Contains("Vibranium")) return false;
            foreach (Match m in Regex.Matches(products, @"version\s+(\d{2}H\d|\d{4})", RegexOptions.IgnoreCase))
            {
                int required;
                if (!minimum.TryGetValue(m.Groups[1].Value.ToUpperInvariant(), out required) || build < required) return false;
            }
            return true;
        }

        internal static List<Offer> Search(string id, WindowsTarget target, Hardware hardware)
        {
            string html;
            using (var client = new Client())
                html = client.DownloadString(Root + "Search.aspx?q=" + Uri.EscapeDataString(id));
            var offers = new List<Offer>();
            foreach (string row in Regex.Split(html, "</tr>", RegexOptions.IgnoreCase))
            {
                Match hit = Regex.Match(row, @"goToDetails\(""([a-f0-9-]{36})""\)[^>]*>([^<]+)</a>");
                if (!hit.Success) continue;
                string products = Cell(row, 2);
                string title = WebUtility.HtmlDecode(hit.Groups[2].Value.Trim());
                Version version;
                if (!target.CatalogMatches(products) || !Cell(row, 3).StartsWith("Drivers") ||
                    // Storage drivers are never installed automatically: a bad one can stop Windows from booting.
                    Regex.IsMatch(title, "firmware|bios|extension|storage|raid|scsiadapter|\\bhdc\\b|preview|beta", RegexOptions.IgnoreCase)
                    || !Version.TryParse(Cell(row, 5), out version) || version.Revision < 0
                    || !hardware.Suitable(id, version, false)) continue;
                offers.Add(new Offer { Id = hit.Groups[1].Value, Title = title, Version = version });
            }
            return offers.OrderByDescending(x => x.Version).ToList();
        }

        private static string Cell(string row, int column)
        {
            return Regex.Match(row, "_C" + column + "_R[0-9]+\"[^>]*>([^<]+)").Groups[1].Value.Trim();
        }

        internal static string Url(string id, string architecture)
        {
            using (var client = new Client())
            {
                string detail = client.DownloadString(Root + "ScopedViewInline.aspx?updateid=" + id);
                if (!Regex.IsMatch(detail, @"labelArchitecture_Separator[^>]*>Architecture:</span>\s*(?:<[^>]+>\s*)*" + architecture + @"\b"))
                    return "";
                var form = new NameValueCollection();
                form.Add("updateIDs", "[{\"size\":0,\"languages\":\"\",\"uidInfo\":\"" + id + "\",\"updateID\":\"" + id + "\"}]");
                string response = Encoding.UTF8.GetString(client.UploadValues(Root + "DownloadDialog.aspx", form));
                return Regex.Match(response, @"https://catalog\.s\.download\.windowsupdate\.com/[\w./-]+\.cab\b").Value;
            }
        }

        private static void FetchCab(string url, string folder)
        {
            Directory.CreateDirectory(folder);
            string cab = Path.Combine(folder, "package.cab");
            using (var client = new Client()) client.DownloadFile(url, cab);
            if (DriverPipeline.Execute(Path.Combine(Environment.SystemDirectory, "expand.exe"),
                "-F:* \"" + cab + "\" \"" + folder + "\"") != 0)
                throw new InvalidDataException("CAB extraction failed");
        }

        internal sealed class Device
        {
            internal string Name;
            internal string[] Ids;
            internal List<Offer> Offers;
        }

        // Realtek devices plus devices that have no driver, each with the IDs worth querying.
        internal static List<Device> Candidates(Hardware hardware)
        {
            var list = new List<Device>();
            foreach (DeviceRecord record in hardware.Records)
            {
                var ids = new List<string>();
                if (record.Problem == 28)
                {
                    ids.AddRange(record.HardwareIds.Take(2));
                    // Board-specific IDs often have no listing; the plain vendor/device ID usually does.
                    ids.AddRange(record.CompatibleIds.Where(id => Regex.IsMatch(id, @"^PCI\\VEN_\w{4}&DEV_\w{4}(&REV_\w{2})?$", RegexOptions.IgnoreCase)).Take(2));
                }
                foreach (string id in record.HardwareIds)
                    if (hardware.Queries.Contains(id) && Regex.IsMatch(id, @"(?:VEN_10EC&DEV_|VID_0BDA&PID_)", RegexOptions.IgnoreCase))
                        ids.Add(id);
                if (ids.Count != 0)
                    list.Add(new Device { Name = string.IsNullOrEmpty(record.Name) ? record.InstanceId : record.Name,
                        Ids = ids.Distinct(StringComparer.OrdinalIgnoreCase).ToArray() });
            }
            return list;
        }

        // Fills Offers (newest first) for each device and returns the devices that have one.
        // Devices that share the same best package are listed once.
        internal static List<Device> Find(Hardware hardware, Action<string> log)
        {
            var result = new List<Device>();
            var target = WindowsTarget.Current;
            if (target.Product == null || target.Architecture == "Unknown") return result;
            // .NET Framework allows only 2 connections per host by default.
            if (ServicePointManager.DefaultConnectionLimit < 8) ServicePointManager.DefaultConnectionLimit = 8;
            var devices = Candidates(hardware);
            var ids = devices.SelectMany(d => d.Ids).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var found = new Dictionary<string, List<Offer>>(StringComparer.OrdinalIgnoreCase);
            Parallel.ForEach(ids, new ParallelOptions { MaxDegreeOfParallelism = 6 }, id =>
            {
                List<Offer> offers;
                try { offers = Search(id, target, hardware); }
                catch (Exception ex) { log("Update Catalog | " + id + " | " + ex.Message); offers = new List<Offer>(); }
                lock (found) found[id] = offers;
            });
            var seen = new HashSet<string>();
            foreach (Device device in devices)
            {
                bool realtek = device.Ids.Any(id => Regex.IsMatch(id, @"(?:VEN_10EC&DEV_|VID_0BDA&PID_)", RegexOptions.IgnoreCase));
                var offers = device.Ids.SelectMany(id => found.ContainsKey(id) ? found[id] : new List<Offer>())
                    .Where(o => !realtek || Regex.IsMatch(o.Title, @"\bRealtek\b", RegexOptions.IgnoreCase))
                    .GroupBy(o => o.Id).Select(g => g.First())
                    .OrderByDescending(o => o.Version).ToList();
                if (offers.Count == 0 || !seen.Add(offers[0].Id)) continue;
                device.Offers = offers;
                result.Add(device);
            }
            return result;
        }

        // Tries the newest offers until Windows accepts one. Returns true when a restart is needed.
        internal static bool Install(List<Offer> offers, Action<string> log)
        {
            var target = WindowsTarget.Current;
            foreach (Offer offer in offers.Take(3))
            {
                string folder = Path.Combine(Path.GetTempPath(), "DriversGet-" + Guid.NewGuid().ToString("N"));
                try
                {
                    string url = Url(offer.Id, target.Architecture);
                    if (url.Length == 0) { log("No " + target.Architecture + " download | " + offer.Title); continue; }
                    log("Downloading " + offer.Title);
                    FetchCab(url, folder);
                    bool accepted = false;
                    bool restart = DriverPipeline.InstallFolder(folder, false, message =>
                    {
                        if (message.IndexOf("Package accepted", StringComparison.OrdinalIgnoreCase) >= 0) accepted = true;
                        log(message);
                    });
                    if (restart || accepted) return restart;
                }
                finally
                {
                    try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
                    catch (Exception) { }
                }
            }
            return false;
        }
    }
}
