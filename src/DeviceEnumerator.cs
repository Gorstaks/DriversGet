using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace DriversGet
{
    internal sealed class DeviceRecord
    {
        internal string InstanceId, Name, Class, Provider, Version, InfName;

        internal bool BasicDriver
        {
            get
            {
                return string.Equals(Provider, "Microsoft", StringComparison.OrdinalIgnoreCase) &&
                    ((Class == "Display" && (InfName == "display.inf" || InfName == "basicdisplay.inf")) ||
                     (Class == "MEDIA" && InfName == "hdaudio.inf") ||
                     (Class == "Bluetooth" && InfName == "bth.inf" && InstanceId != null &&
                        InstanceId.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase)));
            }
        }
        internal string[] HardwareIds = new string[0], CompatibleIds = new string[0];
        internal int Problem;
    }

    // Enumerates present PnP devices straight from SetupAPI. A single pass
    // takes tens of milliseconds, while the WMI Win32_PnPSignedDriver and
    // Win32_PnPEntity queries it replaces take several seconds.
    internal static class DeviceEnumerator
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct DevInfoData
        {
            public uint Size;
            public Guid ClassGuid;
            public uint DevInst;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropKey
        {
            public Guid Id;
            public uint Pid;
            public PropKey(string id, uint pid) { Id = new Guid(id); Pid = pid; }
        }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevsW(IntPtr classGuid, string enumerator, IntPtr parent, uint flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref DevInfoData data);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInstanceIdW(IntPtr set, ref DevInfoData data, StringBuilder id, uint size, out uint required);
        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiGetDevicePropertyW(IntPtr set, ref DevInfoData data, ref PropKey key,
            out uint type, byte[] buffer, uint size, out uint required, uint flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        private const string DeviceKey = "a45c254e-df1c-4efd-8020-67d146a850e0";
        private const string DriverKey = "a8b865dd-2e3d-4094-ad97-e593a70c75d6";
        private static readonly PropKey HardwareIds = new PropKey(DeviceKey, 3);
        private static readonly PropKey CompatibleIds = new PropKey(DeviceKey, 4);
        private static readonly PropKey Description = new PropKey(DeviceKey, 2);
        private static readonly PropKey ClassName = new PropKey(DeviceKey, 9);
        private static readonly PropKey FriendlyName = new PropKey(DeviceKey, 14);
        private static readonly PropKey DriverInfPath = new PropKey(DriverKey, 5);
        private static readonly PropKey DriverVersion = new PropKey(DriverKey, 3);
        private static readonly PropKey DriverProvider = new PropKey(DriverKey, 9);
        private static readonly PropKey ProblemCode = new PropKey("4340a6c5-93fa-4706-972c-7b648008a5a7", 3);

        private static byte[] Read(IntPtr set, ref DevInfoData data, PropKey key, out uint type)
        {
            var buffer = new byte[2048];
            uint required;
            if (!SetupDiGetDevicePropertyW(set, ref data, ref key, out type, buffer, (uint)buffer.Length, out required, 0))
            {
                if (required == 0 || required > 65536) return null;
                buffer = new byte[required];
                if (!SetupDiGetDevicePropertyW(set, ref data, ref key, out type, buffer, (uint)buffer.Length, out required, 0))
                    return null;
            }
            if (required < buffer.Length) Array.Resize(ref buffer, (int)required);
            return buffer;
        }

        private static string[] Strings(byte[] raw)
        {
            if (raw == null) return new string[0];
            string text = Encoding.Unicode.GetString(raw);
            var list = new List<string>();
            foreach (string part in text.Split('\0'))
                if (part.Length != 0) list.Add(part);
            return list.ToArray();
        }

        private static string First(byte[] raw)
        {
            string[] values = Strings(raw);
            return values.Length == 0 ? "" : values[0];
        }

        // DIGCF_PRESENT | DIGCF_ALLCLASSES
        internal static List<DeviceRecord> Present() { return Enumerate(false); }

        internal static List<DeviceRecord> Enumerate(bool includeDisconnected)
        {
            var result = new List<DeviceRecord>();
            IntPtr set = SetupDiGetClassDevsW(IntPtr.Zero, null, IntPtr.Zero, includeDisconnected ? 4u : 6u);
            if (set == new IntPtr(-1)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                var data = new DevInfoData { Size = (uint)Marshal.SizeOf(typeof(DevInfoData)) };
                var id = new StringBuilder(512);
                uint type;
                for (uint i = 0; SetupDiEnumDeviceInfo(set, i, ref data); i++)
                {
                    uint required;
                    id.Length = 0;
                    if (!SetupDiGetDeviceInstanceIdW(set, ref data, id, (uint)id.Capacity, out required))
                    {
                        if (includeDisconnected) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                        continue;
                    }
                    var record = new DeviceRecord { InstanceId = id.ToString() };
                    record.HardwareIds = Strings(Read(set, ref data, HardwareIds, out type));
                    record.CompatibleIds = Strings(Read(set, ref data, CompatibleIds, out type));
                    record.Name = First(Read(set, ref data, FriendlyName, out type));
                    if (record.Name.Length == 0) record.Name = First(Read(set, ref data, Description, out type));
                    record.Class = First(Read(set, ref data, ClassName, out type));
                    record.InfName = First(Read(set, ref data, DriverInfPath, out type)).ToLowerInvariant();
                    record.Provider = First(Read(set, ref data, DriverProvider, out type));
                    string version = First(Read(set, ref data, DriverVersion, out type));
                    record.Version = version.Length == 0 ? null : version;
                    byte[] problem = Read(set, ref data, ProblemCode, out type);
                    record.Problem = problem != null && problem.Length >= 4 ? BitConverter.ToInt32(problem, 0) : 0;
                    result.Add(record);
                }
                int error = Marshal.GetLastWin32Error();
                if (includeDisconnected && error != 259) throw new System.ComponentModel.Win32Exception(error);
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return result;
        }
    }
}
