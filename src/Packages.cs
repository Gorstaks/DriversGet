using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;

namespace DriversGet
{
    // One workspace per automatic run. Only pinned tools are executed.
    internal sealed class Packages : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "DriversGet-" + Guid.NewGuid().ToString("N"));
        private readonly Action<string> log;
        private string extractor;

        internal Packages(Action<string> report)
        {
            log = report;
            Directory.CreateDirectory(root);
        }

        public void Dispose()
        {
            Cleanup(root);
        }

        // A driver helper may still hold an extracted DLL after PnPUtil exits.
        // Cleanup must not replace the install result or prevent activation checks.
        private void Cleanup(string path)
        {
            bool final = path == root;
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    if (Directory.Exists(path)) Directory.Delete(path, true);
                    else if (File.Exists(path)) File.Delete(path);
                    return;
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                    if (!final) return; // Dispose retries the entire workspace.
                    if (attempt == 3)
                    {
                        log("Temporary cleanup warning | " + root + " | " + ex.Message);
                        return;
                    }
                    System.Threading.Thread.Sleep(250 * (attempt + 1));
                }
            }
        }

        internal static void Verify(string path, string expected)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "") != expected)
                    throw new InvalidDataException("Unexpected SHA-256 for " + Path.GetFileName(path));
        }

        private string Tool(string url, string name, string hash)
        {
            string path = Path.Combine(root, name);
            using (var client = new WebClient()) client.DownloadFile(url, path);
            Verify(path, hash);
            return path;
        }

        private static void RunTool(string path, string args, string directory)
        {
            using (var p = Process.Start(new ProcessStartInfo(path, args) {
                WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true }))
            {
                if (!p.WaitForExit(3600000))
                {
                    p.Kill();
                    p.WaitForExit();
                    throw new TimeoutException("Timed out waiting for " + Path.GetFileName(path));
                }
                if (p.ExitCode != 0) throw new IOException(Path.GetFileName(path) + " exit " + p.ExitCode);
            }
        }

        private void EnsureExtractor()
        {
            if (extractor == null)
                extractor = Tool("https://github.com/ip7z/7zip/releases/download/26.04/7zr.exe", "7zr.exe",
                    "256FECA8E274E5DA655E2A284FABAFD9F554365EB164862089DACD4E8276D282");
        }

        private bool Expand(string source, bool missingOnly, List<DeviceRecord> displays = null)
        {
            EnsureExtractor();
            string output = Path.Combine(root, Guid.NewGuid().ToString("N"));
            try
            {
                RunTool(extractor, "x -y -t7z -o\"" + output + "\" \"" + source + "\"", root);
                return DriverPipeline.InstallFolder(output, missingOnly, log, displays);
            }
            finally { Cleanup(output); }
        }

        private static void FetchOfficial(Uri uri, string file)
        {
            if (uri.Scheme != "https" || !(uri.Host == "drivers.amd.com" ||
                uri.Host.EndsWith(".nvidia.com", StringComparison.OrdinalIgnoreCase) || uri.Host == "downloadmirror.intel.com"))
                throw new InvalidDataException("Unexpected driver origin");
            using (var client = new WebClient())
            {
                if (uri.Host == "drivers.amd.com") client.Headers[HttpRequestHeader.Referer] = "https://www.amd.com/";
                client.DownloadFile(uri, file);
            }
        }

        internal static string SaveOfficial(string url, string folder)
        {
            var uri = new Uri(url);
            string name = Path.GetFileName(uri.AbsolutePath);
            if (!Regex.IsMatch(name, @"^[\w.()+ -]+\.(zip|exe)$", RegexOptions.IgnoreCase))
                throw new InvalidDataException("Unexpected driver filename");
            string dir = Path.Combine(folder, "DriversGet-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, name);
            try
            {
                FetchOfficial(uri, path);
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    VerifiedDownloads.Check(path, uri.Host == "drivers.amd.com" ? "Advanced Micro Devices, Inc." :
                        uri.Host == "downloadmirror.intel.com" ? "Intel Corporation" : "NVIDIA Corporation");
                return path;
            }
            catch { File.Delete(path); throw; }
        }

        internal bool Official(string url, List<DeviceRecord> displays = null)
        {
            Uri uri = new Uri(url);
            log("Downloading " + uri.Segments[uri.Segments.Length - 1]);
            string file = Path.Combine(root, displays == null ? "vendor.package" : "graphics.exe");
            string output = Path.Combine(root, "unzipped");
            try
            {
                FetchOfficial(uri, file);
                if (displays != null)
                    VerifiedDownloads.Check(file, uri.Host == "drivers.amd.com" ? "Advanced Micro Devices, Inc." :
                        uri.Host == "downloadmirror.intel.com" ? "Intel Corporation" : "NVIDIA Corporation");
                if (!uri.AbsolutePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return Expand(file, false, displays);
                ZipFile.ExtractToDirectory(file, output);
                return DriverPipeline.InstallFolder(output, false, log, displays);
            }
            finally
            {
                Cleanup(file);
                Cleanup(output);
            }
        }

        private const string Torrent = "SDIO_Update.torrent";

        internal static Dictionary<string,int> Entries(string listing, bool indexes)
        {
            var result = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            string pattern = indexes ? @"indexes/SDIO/(DP_[a-z0-9_.-]+)\.bin" : @"drivers/(DP_[a-z0-9_.-]+)\.7z";
            foreach (Match m in Regex.Matches(listing.Replace('\\','/'),
                @"(?im)^\s*(\d+)\|\./SDIO_Update/" + pattern + @"\s*$"))
                result[m.Groups[2].Value] = int.Parse(m.Groups[1].Value);
            if (result.Count == 0) throw new InvalidDataException("Unrecognized Snappy file list");
            return result;
        }

        private string PrepareTorrent(out string aria)
        {
            bool x64 = Environment.Is64BitOperatingSystem;
            string name = "aria2-1.37.0-win-" + (x64 ? "64" : "32") + "bit-build1";
            string zip = Tool("https://github.com/aria2/aria2/releases/download/release-1.37.0/" + name + ".zip",
                "aria.zip", x64 ? "67D015301EEF0B612191212D564C5BB0A14B5B9C4796B76454276A4D28D9B288"
                : "35F6514CC5DD7E98A87B3C4C2D25A0754B9B063DBE59BC0F22D483464F61E5B6");
            ZipFile.ExtractToDirectory(zip, root);
            aria = Path.Combine(root, name, "aria2c.exe");
            using (var client = new WebClient())
                client.DownloadFile("https://www.snappy-driver-installer.org/downloads/" + Torrent, Path.Combine(root, Torrent));
            using (var p = Process.Start(new ProcessStartInfo(aria, "--no-conf --show-files=true " + Torrent) {
                WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
            {
                string listing = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0) throw new InvalidDataException("Snappy metadata unreadable");
                return listing;
            }
        }

        private void DownloadSelection(string aria, IEnumerable<int> ids)
        {
            string files = string.Join(",", ids);
            if (files.Length == 0) throw new InvalidOperationException("Empty torrent selection");
            RunTool(aria, "--no-conf --seed-time=0 --bt-stop-timeout=180 --file-allocation=none --enable-dht=false " +
                "--enable-dht6=false --max-upload-limit=1K --select-file=" + files + " " + Torrent, root);
        }

        private bool IndexMatches(string path, string[] ids)
        {
            byte[] data = File.ReadAllBytes(path);
            if (data.Length < 22 || Encoding.ASCII.GetString(data, 0, 3) != "SDW" || data[8] != 93 ||
                BitConverter.ToUInt64(data, 13) > 268435456) throw new InvalidDataException("Unsupported Snappy index");
            string compressed = Path.Combine(root, "match.lzma");
            using (var stream = File.Create(compressed)) stream.Write(data, 8, data.Length - 8);
            RunTool(extractor, "x -y -tlzma match.lzma", root);
            string raw = Encoding.ASCII.GetString(File.ReadAllBytes(Path.Combine(root, "match")));
            return ids.Any(id => raw.IndexOf(id + "\0", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        // Acquisition is intentionally separate from installation so a download-only
        // integration test can exercise the same code without calling PnPUtil.
        internal List<string> Acquire(string[] ids, string testIndex)
        {
            var files = new List<string>();
            if (ids.Length == 0) return files;
            EnsureExtractor();
            string aria;
            string list = PrepareTorrent(out aria);
            var indexes = Entries(list, true);
            var packs = Entries(list, false);
            var names = indexes.Keys.Where(k => packs.ContainsKey(k) && (testIndex == null ||
                k.StartsWith(testIndex, StringComparison.OrdinalIgnoreCase))).ToList();
            log("Fetching " + names.Count + " Snappy indexes...");
            DownloadSelection(aria, names.Select(k => indexes[k]));
            var selected = new List<string>();
            foreach (var name in names)
            {
                string path = Path.Combine(root, "SDIO_Update", "indexes", "SDIO", name + ".bin");
                try { if (IndexMatches(path, ids)) selected.Add(name); }
                catch (Exception ex) { log("Index skipped | " + name + " | " + ex.Message); }
            }
            log("Snappy matched " + selected.Count + " pack(s).");
            if (selected.Count == 0) return files;
            DownloadSelection(aria, selected.Select(k => packs[k]));
            foreach (string name in selected)
            {
                string file = Path.Combine(root, "SDIO_Update", "drivers", name + ".7z");
                RunTool(extractor, "t -t7z \"" + file + "\"", root);
                files.Add(file);
            }
            return files;
        }

        internal bool Snappy()
        {
            if (WindowsTarget.Current.Architecture == "ARM64") { log("No native Snappy client available for ARM64."); return false; }
            foreach (string pack in Acquire(DriverPipeline.Inventory().MissingIds().ToArray(), null))
            {
                if (DriverPipeline.Inventory().MissingCount == 0) break;
                log("Checking " + Path.GetFileName(pack));
                try { if (Expand(pack, true)) return true; }
                catch (Exception ex) { log("Snappy pack skipped | " + ex.Message); }
            }
            return false;
        }
    }
}
