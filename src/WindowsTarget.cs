using System;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace DriversGet
{
    internal sealed class WindowsTarget
    {
        internal readonly int Build, ProductType;
        internal readonly string Architecture, Product;
        internal bool Server { get { return ProductType == 2 || ProductType == 3; } }
        internal bool ModernDesktop { get { return Architecture == "AMD64" && (Product == "Windows 10" || Product == "Windows 11"); } }
        internal static readonly WindowsTarget Current = Detect();

        internal WindowsTarget(int build, int type, string architecture)
        {
            Build = build;
            ProductType = type;
            Architecture = architecture;
            if (Server)
            {
                switch (build)
                {
                    case 7600: case 7601: Product = "Windows Server 2008 R2"; break;
                    case 9200: Product = "Windows Server 2012"; break;
                    case 9600: Product = "Windows Server 2012 R2"; break;
                    case 14393: Product = "Windows Server 2016"; break;
                    case 17763: Product = "Windows Server 2019"; break;
                    case 20348: Product = "Windows Server 2022"; break;
                    case 26100: Product = "Windows Server 2025"; break;
                }
            }
            else if (type == 1)
            {
                if (build == 7600 || build == 7601) Product = "Windows 7";
                else if (build == 9200) Product = "Windows 8";
                else if (build == 9600) Product = "Windows 8.1";
                else if (build >= 10240 && build <= 19045) Product = "Windows 10";
                else if (build >= 22000 && build < 30000) Product = "Windows 11";
            }
        }

        public override string ToString()
        {
            return (Product ?? "Unknown Windows edition") + " | build " + Build + " | " + Architecture +
                (ProductType == 2 ? " | domain controller" : "");
        }

        [DllImport("kernel32.dll")]
        private static extern void GetNativeSystemInfo(IntPtr data);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct OsVersion
        {
            public int Size, Major, Minor, Build, Platform;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Csd;
            public ushort ServicePackMajor, ServicePackMinor, SuiteMask;
            public byte ProductType, Reserved;
        }

        [DllImport("ntdll.dll")]
        private static extern int RtlGetVersion(ref OsVersion version);

        // RtlGetVersion avoids a WMI round trip (several hundred ms on first use).
        private static WindowsTarget Detect()
        {
            IntPtr data = Marshal.AllocHGlobal(64);
            try
            {
                GetNativeSystemInfo(data);
                int arch = Marshal.ReadInt16(data);
                string name = arch == 9 ? "AMD64" : arch == 0 ? "X86" : arch == 12 ? "ARM64" : "Unknown";
                var version = new OsVersion { Size = Marshal.SizeOf(typeof(OsVersion)) };
                if (RtlGetVersion(ref version) == 0)
                    return new WindowsTarget(version.Build, version.ProductType, name);
            }
            catch (Exception) { }
            finally { Marshal.FreeHGlobal(data); }
            return new WindowsTarget(0, 0, "Unknown");
        }

        internal bool CatalogMatches(string products)
        {
            if (Product == null || !Regex.IsMatch(products, @"\b" + Regex.Escape(Product) + @"(?![\d.]| R2)\b", RegexOptions.IgnoreCase)) return false;
            if (Product == "Windows 10" || Product == "Windows 11") return UpdateCatalog.Supports(products, Build);
            return true;
        }

        // Server packages from outside the Microsoft catalog need an explicit
        // server/DC target. Generic desktop INF sections are insufficient.
        internal bool ExplicitServerSection(string section)
        {
            if (!Server) return true;
            return Regex.IsMatch(section, @"\.NT(?:amd64|x86|arm64)?\.\d+\.\d+\." + ProductType + @"(?:\.|$)", RegexOptions.IgnoreCase);
        }
    }

    internal static class InfTarget
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Context { public IntPtr Inf, Current; public uint Section, Line; }
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SetupOpenInfFile(string path, string infClass, uint style, IntPtr errorLine);
        [DllImport("setupapi.dll")]
        private static extern void SetupCloseInfFile(IntPtr inf);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        private static extern bool SetupGetLineByIndex(IntPtr inf, string section, uint index, out Context context);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        private static extern bool SetupDiGetActualModelsSection(ref Context context, IntPtr platform, StringBuilder section,
            uint length, IntPtr required, IntPtr reserved);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        private static extern bool SetupGetStringField(ref Context context, uint index, StringBuilder value, uint length, IntPtr required);

        internal static bool Matches(string path, Hardware hardware, Version version, bool missingOnly,
            System.Collections.Generic.List<DeviceRecord> displays = null)
        {
            var target = WindowsTarget.Current;
            if (target.Product == null || target.Architecture == "Unknown") return false;
            IntPtr inf = SetupOpenInfFile(path, null, 2, IntPtr.Zero);
            if (inf == new IntPtr(-1)) return false;
            try
            {
                bool found = false;
                Context manufacturer, model;
                var section = new StringBuilder(512);
                var value = new StringBuilder(1024);
                for (uint i = 0; SetupGetLineByIndex(inf, "Manufacturer", i, out manufacturer); i++)
                {
                    if (!SetupDiGetActualModelsSection(ref manufacturer, IntPtr.Zero, section, 512, IntPtr.Zero, IntPtr.Zero)) continue;
                    string active = section.ToString();
                    for (uint j = 0; SetupGetLineByIndex(inf, active, j, out model); j++)
                    {
                        for (uint k = 2; SetupGetStringField(ref model, k, value, 1024, IntPtr.Zero); k++)
                        {
                            string id = value.ToString();
                            if (!hardware.Present(id)) continue;
                            if (!hardware.Suitable(id, version, missingOnly) ||
                                (missingOnly && !target.ExplicitServerSection(active))) return false;
                            if (displays == null || displays.Exists(d => Array.Exists(d.HardwareIds, x =>
                                string.Equals(x, id, StringComparison.OrdinalIgnoreCase)) || Array.Exists(d.CompatibleIds, x =>
                                string.Equals(x, id, StringComparison.OrdinalIgnoreCase)))) found = true;
                        }
                    }
                }
                return found;
            }
            finally { SetupCloseInfFile(inf); }
        }
    }
}
