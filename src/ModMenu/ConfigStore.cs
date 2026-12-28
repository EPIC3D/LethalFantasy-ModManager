using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;

namespace LFModMenu
{
    /// <summary>BepInEx/config/modmenu.cfg. BepInEx itself would name the file after the GUID, as it was up to 0.3.0.</summary>
    internal static class ConfigStore
    {
        public const string FileName = "modmenu.cfg";

        /// <summary>Opens the file; a file under the old name is renamed first, so nobody loses settings.</summary>
        public static ConfigFile Open(string folder, string guid, BepInPlugin owner, Action<string> info, Action<string> warn)
        {
            string file = Path.Combine(folder, FileName), old = Path.Combine(folder, guid + ".cfg");
            try
            {
                if (!File.Exists(file) && File.Exists(old))
                {
                    File.Move(old, file);
                    info("Settings moved from " + guid + ".cfg to " + FileName);
                }
            }
            catch (Exception e) { warn("Old settings not taken over: " + e.Message); }
            return new ConfigFile(file, true, owner);
        }
    }
}
