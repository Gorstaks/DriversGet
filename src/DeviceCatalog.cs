using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace DriversGet
{
    // Query the public catalog separately from the local Windows Update agent.
    internal static class DeviceCatalog
    {
        private const string Root = "https://www.catalog.update.microsoft.com/";
        internal sealed class Offer
        {
            internal string Id, Title;
            internal Version Version;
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
            using (var client = new WebClient())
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
                    Regex.IsMatch(title, "firmware|bios|extension|storage|raid|preview|beta", RegexOptions.IgnoreCase)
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
            using (var client = new WebClient())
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
            using (var client = new WebClient()) client.DownloadFile(url, cab);
            if (DriverPipeline.Execute(Path.Combine(Environment.SystemDirectory, "expand.exe"),
                "-F:* \"" + cab + "\" \"" + folder + "\"") != 0)
                throw new InvalidDataException("CAB extraction failed");
        }

        internal static bool Realtek(Hardware hardware, string destination, Action<string> log)
        {
            var target = WindowsTarget.Current;
            if (target.Product == null || target.Architecture == "Unknown") return false;
            var downloaded = new HashSet<string>();
            foreach (var ids in hardware.RealtekDevices())
            {
                var offers = new List<Offer>();
                log("Realtek | checking Microsoft catalog for " + ids[0]);
                foreach (var id in ids)
                {
                    try { offers.AddRange(Search(id, target, hardware)); }
                    catch (Exception ex) { log("Search failed | " + ex.Message); }
                }
                bool matched = false;
                foreach (var offer in offers.Where(x => Regex.IsMatch(x.Title, @"\bRealtek\b", RegexOptions.IgnoreCase))
                    .OrderByDescending(x => x.Version))
                {
                    string folder = Path.Combine(Path.GetTempPath(), "DriversGet-" + Guid.NewGuid().ToString("N"));
                    try
                    {
                        string url = Url(offer.Id, target.Architecture);
                        if (url.Length == 0 || !downloaded.Add(url)) continue;
                        log("Checking " + offer.Title);
                        FetchCab(url, folder);
                        foreach (var inf in Directory.EnumerateFiles(folder, "*.inf", SearchOption.AllDirectories))
                        {
                            string text = File.ReadAllText(inf);
                            Version version = DriverPipeline.MatchInf(text, hardware, false);
                            if (version == null || !ids.Any(id => text.IndexOf(id, StringComparison.OrdinalIgnoreCase) >= 0)
                                || !InfTarget.Matches(inf, hardware, version, false) || !DriverPipeline.Signed(inf)) continue;
                            matched = true;
                            if (destination == null)
                            {
                                if (DriverPipeline.InstallFolder(folder, false, log)) return true;
                                hardware = DriverPipeline.Inventory();
                            }
                            else
                            {
                                Directory.CreateDirectory(destination);
                                string file = Path.Combine(destination, "Realtek-" + version + "-" + offer.Id + ".cab");
                                if (File.Exists(file)) { log("Already exists | " + file); break; }
                                File.Copy(Path.Combine(folder, "package.cab"), file);
                                log("Verified driver " + version + " saved to " + file);
                            }
                            break;
                        }
                        if (matched) break;
                    }
                    catch (Exception ex) { log("Realtek package skipped | " + ex.Message); }
                    finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
                }
                if (!matched) log("No verified newer Realtek package found for " + ids[0]);
            }
            return false;
        }

        internal static bool Update(Action<string> log)
        {
            var target = WindowsTarget.Current;
            if (target.Product == null || target.Architecture == "Unknown") return false;
            var hardware = DriverPipeline.Inventory();
            var tried = new HashSet<string>();
            int failures = 0;
            foreach (string id in hardware.Queries.OrderByDescending(x => x.Length))
            {
                log("Microsoft Update Catalog | " + id);
                string folder = Path.Combine(Path.GetTempPath(), "DriversGet-" + Guid.NewGuid().ToString("N"));
                try
                {
                    foreach (var offer in Search(id, target, hardware))
                    {
                        if (!tried.Add(offer.Id)) continue;
                        string url = Url(offer.Id, target.Architecture);
                        if (url == "") continue;
                        log("Downloading " + offer.Title);
                        FetchCab(url, folder);
                        if (DriverPipeline.InstallFolder(folder, false, log)) return true;
                        hardware = DriverPipeline.Inventory();
                        break;
                    }
                    failures = 0;
                }
                catch (Exception ex)
                {
                    log("Catalog lookup failed | " + ex.Message);
                    if (++failures >= 3) break;
                }
                finally
                {
                    try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
                    catch (Exception ex) { log(ex.Message); }
                }
            }
            return false;
        }
    }
}
