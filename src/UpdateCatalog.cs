using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace DriversGet
{
    // Query each distinct hardware ID once per scan.
    internal static class UpdateCatalog
    {
        private const string Root = "https://www.catalog.update.microsoft.com/";

        internal sealed class Offer
        {
            internal string Id, Title;
            internal Version Version;
            internal bool DownloadOnly
            {
                get { return Regex.IsMatch(Title, @"storage|raid|scsiadapter|\bhdc\b|\bvmd\b", RegexOptions.IgnoreCase); }
            }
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

        // Reuse successful responses on an immediate rescan. Re-evaluate the installed
        // version every time, including after installing another package from the batch.
        private static readonly Dictionary<string, Tuple<DateTime, List<Offer>>> cache =
            new Dictionary<string, Tuple<DateTime, List<Offer>>>(StringComparer.OrdinalIgnoreCase);

        private static List<Offer> Lookup(string id, WindowsTarget target, CancellationToken token)
        {
            string key = target + "|" + id;
            Tuple<DateTime, List<Offer>> entry;
            lock (cache)
                if (cache.TryGetValue(key, out entry) && entry.Item1 > DateTime.UtcNow) return entry.Item2;
            if (token.WaitHandle.WaitOne(900)) token.ThrowIfCancellationRequested();
            string html;
            using (var client = new Client())
            {
                try { html = client.DownloadString(Root + "Search.aspx?q=" + Uri.EscapeDataString(id)); }
                catch (WebException ex)
                {
                    var response = ex.Response as HttpWebResponse;
                    if (response == null || (int)response.StatusCode != 429) throw;
                    response.Dispose();
                    throw new RateLimitException();
                }
            }
            var offers = Parse(html, target);
            lock (cache) cache[key] = Tuple.Create(DateTime.UtcNow.AddMinutes(15), offers);
            return offers;
        }

        internal static List<Offer> Parse(string html, WindowsTarget target)
        {
            if (html.IndexOf("Too many search requests", StringComparison.OrdinalIgnoreCase) >= 0)
                throw new RateLimitException();
            if (!html.Contains("goToDetails(\"") &&
                html.IndexOf("did not find any results", StringComparison.OrdinalIgnoreCase) < 0 &&
                html.IndexOf("did not return any results", StringComparison.OrdinalIgnoreCase) < 0 &&
                html.IndexOf("no results", StringComparison.OrdinalIgnoreCase) < 0)
                throw new InvalidDataException("Unrecognized catalog response");
            var offers = new List<Offer>();
            foreach (string row in Regex.Split(html, "</tr>", RegexOptions.IgnoreCase))
            {
                Match hit = Regex.Match(row, @"goToDetails\(""([a-f0-9-]{36})""\)[^>]*>([^<]+)</a>");
                if (!hit.Success) continue;
                string products = Cell(row, 2);
                string title = WebUtility.HtmlDecode(hit.Groups[2].Value.Trim());
                Version version;
                if (!target.CatalogMatches(products) || !Cell(row, 3).StartsWith("Drivers") ||
                    // Storage offers are download-only in the results list.
                    Regex.IsMatch(title, "firmware|bios|extension|preview|beta", RegexOptions.IgnoreCase)
                    || !Version.TryParse(Cell(row, 5), out version) || version.Revision < 0) continue;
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

        private sealed class RateLimitException : Exception { }

        internal sealed class Device
        {
            internal DeviceRecord Record;
            internal bool Priority;
            internal string Name;
            internal string[] Ids;
            internal List<Offer> Offers;
        }

        // Include inbox fallback drivers even though Device Manager reports no error.
        internal static List<Device> Candidates(Hardware hardware)
        {
            var list = new List<Device>();
            foreach (DeviceRecord record in hardware.Records)
            {
                var ids = record.HardwareIds.Where(id => !string.IsNullOrWhiteSpace(id)).ToList();
                // Include model-specific compatible IDs but avoid generic class matches.
                ids.AddRange(record.CompatibleIds.Where(id => hardware.Queries.Contains(id)));
                if (ids.Count != 0)
                    list.Add(new Device { Record = record, Priority = record.BasicDriver || record.Problem == 28, Name = string.IsNullOrEmpty(record.Name) ? record.InstanceId : record.Name,
                        Ids = ids.Distinct(StringComparer.OrdinalIgnoreCase).ToArray() });
            }
            return list;
        }

        // Fills Offers (newest first) for each device and returns the devices that have one.
        // Devices that share the same best package are listed once.
        internal static IEnumerable<Device> Find(Hardware hardware, Action<string> log, Action<string> progress, CancellationToken token)
        {
            var target = WindowsTarget.Current;
            if (target.Product == null || target.Architecture == "Unknown") yield break;
            var devices = Candidates(hardware).OrderByDescending(d => d.Priority).ToList();
            var found = new Dictionary<string, List<Offer>>(StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>();
            int count = 0;
            foreach (Device device in devices)
            {
                string status = "Checking Microsoft Update Catalog  " + (++count) + " / " + devices.Count;
                progress(status);
                foreach (string id in device.Ids)
                {
                    if (found.ContainsKey(id)) continue;
                    for (int attempt = 0; ; attempt++)
                    {
                        if (token.IsCancellationRequested) yield break;
                        try
                        {
                            found[id] = Lookup(id, target, token)
                                .Where(o => hardware.Suitable(id, o.Version, false)).ToList();
                            break;
                        }
                        catch (OperationCanceledException) { yield break; }
                        catch (RateLimitException)
                        {
                            if (attempt >= 2) throw new InvalidOperationException("Catalog rate limit. Scan incomplete.");
                            progress("Microsoft rate limit. Retrying in two minutes.");
                            if (token.WaitHandle.WaitOne(120000)) yield break;
                            progress(status);
                        }
                        catch (Exception ex)
                        {
                            if (attempt == 0 && ex is WebException) continue;
                            log("Update Catalog | " + id + " | " + ex.Message);
                            found[id] = new List<Offer>();
                            break;
                        }
                    }
                }
                bool realtek = device.Ids.Any(id => Regex.IsMatch(id, @"(?:VEN_10EC&DEV_|VID_0BDA&PID_)", RegexOptions.IgnoreCase));
                var offers = device.Ids.SelectMany(id => found[id])
                    .Where(o => !realtek || Regex.IsMatch(o.Title, @"\bRealtek\b", RegexOptions.IgnoreCase))
                    .GroupBy(o => o.Id).Select(g => g.First())
                    .OrderByDescending(o => o.Version).ToList();
                if (offers.Count == 0 || !seen.Add(offers[0].Id)) continue;
                device.Offers = offers;
                yield return device;
            }
        }

        internal static string Save(List<Offer> offers, string folder)
        {
            Directory.CreateDirectory(folder);
            foreach (Offer offer in offers)
            {
                string url = Url(offer.Id, WindowsTarget.Current.Architecture);
                if (url.Length == 0) continue;
                string path = Path.Combine(folder, offer.Id + ".cab");
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".part";
                try
                {
                    using (var client = new Client()) client.DownloadFile(url, temp);
                    if (File.Exists(path)) File.Replace(temp, path, null);
                    else File.Move(temp, path);
                    return path;
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            throw new InvalidOperationException("No compatible catalog download found.");
        }

        // Tries the newest offers until Windows accepts one. Returns true when a restart is needed.
        internal static bool Install(List<Offer> offers, Action<string> log, List<DeviceRecord> displays = null)
        {
            var target = WindowsTarget.Current;
            foreach (Offer offer in offers.Where(o => !o.DownloadOnly))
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
                    }, displays);
                    if (accepted && !restart) GpuDrivers.VerifyActive(displays, offer.Version, log);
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
