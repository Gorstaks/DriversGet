using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace DriversGet
{
    internal sealed class RuntimeRepair
    {
        internal const string DirectX = "https://download.microsoft.com/download/8/4/a/84a35bf1-dafe-4ae8-82af-ad2ae20b6b14/directx_Jun2010_redist.exe";
        internal const string Visual = "https://aka.ms/vs/17/release/vc_redist.";
        internal string Name, Url, Arguments;
        internal readonly List<string> Files = new List<string>();
        public override string ToString()
        {
            return Name + "   " + Files.Count + " missing or invalid file(s)";
        }

        // Never load a suspect DLL into the updater. Read the PE header instead.
        internal static bool ValidImage(string file, int machine)
        {
            if (!File.Exists(file)) return false;
            using (var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new BinaryReader(stream))
            {
                if (stream.Length < 64 || reader.ReadUInt16() != 0x5a4d) return false;
                stream.Position = 60;
                int offset = reader.ReadInt32();
                if (offset < 64 || offset > stream.Length - 26) return false;
                stream.Position = offset;
                if (reader.ReadUInt32() != 0x4550 || reader.ReadUInt16() != machine) return false;
                int sections = reader.ReadUInt16();
                stream.Position = offset + 20;
                int header = reader.ReadUInt16();
                if ((reader.ReadUInt16() & 0x2000) == 0 || reader.ReadUInt16() != (machine == 0x8664 ? 0x20b : 0x10b))
                    return false;
                long table = offset + 24L + header;
                if (header < 96 || sections < 1 || table + sections * 40L > stream.Length) return false;
                for (int i = 0; i < sections; i++)
                {
                    stream.Position = table + 40L * i + 16;
                    if ((long)reader.ReadUInt32() + reader.ReadUInt32() > stream.Length) return false;
                }
                return true;
            }
        }

        internal static IEnumerable<string> LegacyFiles()
        {
            for (int i = 24; i <= 43; i++) yield return "d3dx9_" + i + ".dll";
            for (int i = 33; i <= 43; i++) yield return "d3dx10_" + i + ".dll";
            for (int i = 42; i <= 43; i++) yield return "d3dx11_" + i + ".dll";
            foreach (string file in new[] { "xinput1_3.dll", "xaudio2_7.dll", "x3daudio1_7.dll",
                "xapofx1_5.dll", "d3dcompiler_43.dll", "xactengine3_7.dll" }) yield return file;
        }

        private static bool Installed(string arch)
        {
            using (var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,
                arch == "x64" ? RegistryView.Registry64 : RegistryView.Registry32))
            using (var key = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\" + arch))
                return key != null && Convert.ToInt32(key.GetValue("Installed")) == 1;
        }

        internal static List<RuntimeRepair> Scan(List<string> notes)
        {
            var results = new List<RuntimeRepair>();
            var target = WindowsTarget.Current;
            if (target.Product == null || (target.Architecture != "AMD64" && target.Architecture != "X86"))
            {
                notes.Add("Automatic runtime repair unavailable for this OS or architecture.");
                return results;
            }
            var dx = new RuntimeRepair { Name = "Legacy DirectX (June 2010)", Url = DirectX, Arguments = "/silent" };
            foreach (string arch in target.Architecture == "AMD64" ? new[] { "x64", "x86" } : new[] { "x86" })
            {
                int machine = arch == "x64" ? 0x8664 : 0x14c;
                string dir = arch == "x86" && target.Architecture == "AMD64"
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "SysWOW64") : Environment.SystemDirectory;
                if (!Directory.Exists(dir)) { notes.Add(dir + " unavailable."); continue; }
                var vc = new RuntimeRepair { Name = "Visual C++ v14 " + arch, Url = Visual + arch + ".exe",
                    Arguments = (Installed(arch) ? "/repair" : "/install") + " /quiet /norestart" };
                foreach (string dll in new[] { "vcruntime140.dll", "msvcp140.dll", "msvcp140_1.dll", "msvcp140_2.dll", "concrt140.dll" })
                    if (!ValidImage(Path.Combine(dir, dll), machine)) vc.Files.Add(Path.Combine(dir, dll));
                if (arch == "x64" && !ValidImage(Path.Combine(dir, "vcruntime140_1.dll"), machine))
                    vc.Files.Add(Path.Combine(dir, "vcruntime140_1.dll"));
                if (vc.Files.Count != 0)
                {
                    if (target.Build >= 10240 && (!target.Server || target.Build >= 14393)) results.Add(vc);
                    else notes.Add(vc + ". This release of Visual C++ is not offered on this OS.");
                }
                if (!target.Server)
                    foreach (string dll in LegacyFiles())
                        if (!ValidImage(Path.Combine(dir, dll), machine)) dx.Files.Add(Path.Combine(dir, dll));
                if (!ValidImage(Path.Combine(dir, "OpenCL.dll"), machine))
                    notes.Add(arch + " OpenCL loader unavailable. Use the GPU vendor runtime.");
                else notes.Add(arch + " OpenCL loader present. GPU implementation not tested.");
            }
            if (dx.Files.Count != 0) results.Add(dx);
            return results;
        }

        internal string Apply(out bool restart)
        {
            restart = false;
            string file = VerifiedDownloads.Fetch(Url, "Microsoft Corporation", true);
            string folder = Path.GetDirectoryName(file);
            try { return RunSetup(file, folder, out restart); }
            finally
            {
                try { Directory.Delete(folder, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private string RunSetup(string file, string folder, out bool restart)
        {
            restart = false;
            if (Url == DirectX)
            {
                string extracted = Path.Combine(folder, "DirectX");
                Directory.CreateDirectory(extracted);
                int unpack = DriverPipeline.Execute(file, "/Q /T:\"" + extracted + "\"");
                if (unpack != 0) return "Extraction failed with exit " + unpack;
                file = Path.Combine(extracted, "DXSETUP.exe");
                VerifiedDownloads.Check(file, "Microsoft Corporation");
            }
            using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file, Arguments) {
                WorkingDirectory = Path.GetDirectoryName(file), UseShellExecute = false, CreateNoWindow = true }))
            {
                p.WaitForExit();
                restart = p.ExitCode == 3010 || p.ExitCode == 1641;
                if (restart) return "Restart requested. Restart manually, then scan again.";
                if (p.ExitCode != 0) return "Setup failed with exit " + p.ExitCode;
            }
            var remaining = Scan(new List<string>()).FirstOrDefault(r => r.Url == Url);
            return remaining == null ? "Verified runtime files after setup." : "Setup completed. Still detected " + remaining;
        }
    }

    internal sealed class RepairPlan
    {
        internal readonly List<object> Items = new List<object>();
        internal readonly List<string> Notes = new List<string>();

        internal static RepairPlan Scan()
        {
            var plan = new RepairPlan();
            plan.Notes.Add("Graphics adapters | " + string.Join(", ", SystemInfo.VideoControllers()));
            try { plan.Items.AddRange(RuntimeRepair.Scan(plan.Notes)); }
            catch (Exception ex) { plan.Notes.Add("Runtime check unavailable. " + ex.Message); }
            try
            {
                var old = ObsoleteDriver.Scan();
                if (old.Count == 0) plan.Notes.Add("No obsolete packages qualify for removal.");
                plan.Items.AddRange(old);
            }
            catch (Exception ex) { plan.Notes.Add("Driver review unavailable. " + ex.Message); }
            try { plan.Items.AddRange(DisplayRepair.Scan(plan.Notes)); }
            catch (Exception ex) { plan.Notes.Add("Display check unavailable. " + ex.Message); }
            return plan;
        }

        internal static string Describe(object item)
        {
            var runtime = item as RuntimeRepair;
            var old = item as ObsoleteDriver;
            if (runtime != null) return "Download and verify Microsoft package " + runtime.Url +
                Environment.NewLine + (runtime.Url == RuntimeRepair.DirectX ? "Extract, verify and run DXSETUP.exe " : "Run setup ") + runtime.Arguments +
                Environment.NewLine + string.Join(", ", runtime.Files.Select(f => Path.GetFileName(Path.GetDirectoryName(f)) + "\\" + Path.GetFileName(f)));
            if (old != null) return "Export and verify " + old.Published + " before deleting without force. Keep the newest unused rollback version.";
            return "Preview the preferred resolution. Revert after 15 seconds unless confirmed.";
        }

        internal string Preview()
        {
            var report = new StringBuilder("DRY RUN | " + WindowsTarget.Current + Environment.NewLine);
            foreach (string note in Notes) report.AppendLine(note);
            foreach (var item in Items) report.AppendLine().AppendLine(item.ToString()).AppendLine(Describe(item));
            return report.ToString();
        }
    }
}
