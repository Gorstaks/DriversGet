using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace DriversGet
{
    internal sealed class Hardware
    {
        internal readonly List<string> Lines = new List<string>();
        private readonly Dictionary<string,List<string>> versions =
            new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);

        internal readonly HashSet<string> Queries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        internal void Add(string id, string version)
        {
            if (!versions.ContainsKey(id)) versions[id] = new List<string>();
            versions[id].Add(version);
        }

        internal IEnumerable<string[]> RealtekDevices()
        {
            foreach (var device in deviceIds.Values)
            {
                var ids = new List<string>();
                foreach (string id in device)
                    if (Queries.Contains(id) && Regex.IsMatch(id, @"(?:VEN_10EC&DEV_|VID_0BDA&PID_)", RegexOptions.IgnoreCase))
                        ids.Add(id);
                if (ids.Count != 0) yield return ids.ToArray();
            }
        }

        internal IEnumerable<string> MissingIds()
        {
            foreach (var item in versions)
                if (Suitable(item.Key, null, true)) yield return item.Key;
        }

        internal int MissingCount { get; private set; }
        internal bool IntelWifi, IntelLan, IntelBluetooth;
        internal readonly Dictionary<string,string> Devices = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string,string[]> deviceIds = new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
        [ThreadStatic] private static HashSet<string> changed;
        private static HashSet<string> Updated
        {
            get { return changed ?? (changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)); }
        }

        internal static void Reset() { Updated.Clear(); }

        internal void ProtectChanges(Hardware before)
        {
            foreach (var device in Devices)
            {
                string prior;
                if (before.Devices.TryGetValue(device.Key, out prior) && prior != device.Value)
                    foreach (string id in deviceIds[device.Key]) Updated.Add(id);
            }
        }

        internal bool Present(string id) { return versions.ContainsKey(id); }

        internal string InstalledVersion(string id)
        {
            List<string> values;
            return id != null && versions.TryGetValue(id, out values) ? string.Join(", ", values.Distinct().ToArray()) : "";
        }

        // Windows build numbers on inbox fallback drivers are unrelated to OEM versions.
        private static bool Basic(string value) { return value.StartsWith("Windows basic "); }

        internal bool Suitable(string id, Version next, bool missingOnly)
        {
            List<string> values;
            if (Updated.Contains(id) || !versions.TryGetValue(id, out values)) return false;
            foreach (string value in values)
            {
                Version current;
                if (Basic(value) && !missingOnly && next != null && next.Revision >= 0) continue;
                if (value != "missing" && (missingOnly || !Version.TryParse(value, out current)
                    || current.Revision < 0 || next <= current)) return false;
            }
            return true;
        }

        internal void Compare(CatalogDriver d)
        {
            if (d.SkipReason != null) return;
            if (Updated.Contains(d.HardwareId)) { d.SkipReason = "Already updated"; return; }
            List<string> installed;
            if (string.IsNullOrEmpty(d.HardwareId) || !versions.TryGetValue(d.HardwareId, out installed))
            {
                d.SkipReason = "No exact hardware ID";
                return;
            }
            string offer = d.DriverVersion;
            if (string.IsNullOrEmpty(offer))
                offer = Regex.Match(d.Title, @"(?: - |\()(\d+\.\d+\.\d+\.\d+)\)?$").Groups[1].Value;
            Version next, current;
            foreach (string value in installed)
            {
                if (value == "missing") continue;
                if (Basic(value) && Version.TryParse(offer, out next) && next.Revision >= 0) continue;
                if (!Version.TryParse(offer, out next) || !Version.TryParse(value, out current)
                    || next.Revision < 0 || current.Revision < 0)
                    d.SkipReason = "Version unknown";
                else if (next <= current) d.SkipReason = "Same or older";
            }
            d.Title += "  [installed: " + string.Join(", ", installed) + "]";
        }

        internal readonly List<DeviceRecord> Records = new List<DeviceRecord>();

        internal void Scan()
        {
            foreach (DeviceRecord row in DeviceEnumerator.Present())
            {
                Records.Add(row);
                int error = row.Problem;
                string version = row.Version;
                if (string.IsNullOrEmpty(version)) version = error == 28 ? "missing" : "unknown";
                if (row.BasicDriver) version = "Windows basic " + version;
                string[] ids = row.HardwareIds;
                string key = row.InstanceId;
                string name = row.Name;
                if (error == 28 && version == "missing") MissingCount++;
                Devices[key] = version;
                var allIds = new List<string>(ids);
                allIds.AddRange(row.CompatibleIds);
                deviceIds[key] = allIds.ToArray();
                if (key.StartsWith(@"PCI\VEN_8086", StringComparison.OrdinalIgnoreCase))
                {
                    IntelWifi |= allIds.Exists(x => x.Contains("CC_0280")) || Regex.IsMatch(name, "Wireless|Wi-Fi", RegexOptions.IgnoreCase);
                    IntelLan |= allIds.Exists(x => x.Contains("CC_0200"));
                }
                IntelBluetooth |= key.StartsWith(@"USB\VID_8087", StringComparison.OrdinalIgnoreCase) && name.IndexOf("Bluetooth", StringComparison.OrdinalIgnoreCase) >= 0;
                foreach (string id in ids)
                {
                    Add(id, version);
                    if (Regex.IsMatch(id, @"^(PCI|HDAUDIO|USB)\\(FUNC_\w+&)?(VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4}|VID_[0-9A-F]{4}&PID_[0-9A-F]{4})(&SUBSYS_\w+|&MI_\w+)?$", RegexOptions.IgnoreCase)
                        || (error == 28 && Regex.IsMatch(id, @"^ACPI\\[A-Z0-9]{7,8}$", RegexOptions.IgnoreCase)))
                        Queries.Add(id);
                }
                foreach (string id in row.CompatibleIds)
                    if (Regex.IsMatch(id, @"(VEN_\w{4}&DEV_|VID_\w{4}&PID_)", RegexOptions.IgnoreCase))
                    {
                        Add(id, version);
                        if (Regex.IsMatch(id, @"^PCI\\VEN_\w{4}&DEV_\w{4}(&REV_\w{2})?$", RegexOptions.IgnoreCase))
                            Queries.Add(id);
                    }
                Lines.Add((error == 0 ? "" : "! Code " + error + "  ") + (string.IsNullOrEmpty(name) ? key : name)
                    + "  |  " + version + "  |  " + string.Join(", ", ids));
            }
            Lines.Sort(StringComparer.OrdinalIgnoreCase);
        }    }
}
