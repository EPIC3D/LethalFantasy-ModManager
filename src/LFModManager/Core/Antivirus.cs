using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace LFModManager.Core
{
    public interface IVirusScanner
    {
        /// <summary>Text for the user; throws ManagerException if a file must not be installed.</summary>
        string Check(IDictionary<string, byte[]> files);
    }

    /// <summary>
    /// Hands files to the antivirus of this computer through AMSI, the scan interface built into Windows, while they are
    /// still in memory. Nothing is uploaded by the manager. An addition to the signature, never a replacement.
    /// </summary>
    public class WindowsAntivirus : IVirusScanner
    {
        [DllImport("amsi.dll", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int AmsiInitialize(string appName, out IntPtr context);
        [DllImport("amsi.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern void AmsiUninitialize(IntPtr context);
        [DllImport("amsi.dll", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int AmsiScanBuffer(IntPtr context, byte[] buffer, uint length, string contentName, IntPtr session, out int result);

        const string NotScanned = "Virus check: NOT done, no antivirus answered.";

        public string Check(IDictionary<string, byte[]> files)
        {
            var context = IntPtr.Zero;
            try
            {
                using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var providers = hklm.OpenSubKey(@"SOFTWARE\Microsoft\AMSI\Providers"))
                    if (providers == null || providers.SubKeyCount == 0) return NotScanned;
                if (AmsiInitialize("LFModManager", out context) != 0) return NotScanned;
                foreach (var f in files)
                {
                    if (f.Value.Length == 0) continue;
                    if (AmsiScanBuffer(context, f.Value, (uint)f.Value.Length, f.Key, IntPtr.Zero, out var result) != 0) return NotScanned;
                    if (result >= 0x4000) // 0x4000-0x4fff: blocked by the administrator, 0x8000 and up: malware
                        throw new ManagerException("Your antivirus reports a threat in " + f.Key + ". Nothing was installed. Please report this on the mod's GitHub page.");
                }
                return "Virus check: " + files.Count + (files.Count == 1 ? " file" : " files") + " passed to your antivirus, no threat reported.";
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException || ex is System.Security.SecurityException || ex is UnauthorizedAccessException) { return NotScanned; }
            finally { if (context != IntPtr.Zero) AmsiUninitialize(context); }
        }
    }
}
