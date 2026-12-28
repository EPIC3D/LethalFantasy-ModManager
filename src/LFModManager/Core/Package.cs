using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;

namespace LFModManager.Core
{
    public class PluginId { public string Guid, Name; public Version Version; }

    /// <summary>Contents of a release zip, checked and mapped to places in the game folder. Nothing is executed.</summary>
    public class Package
    {
        public ModInfo Mod;
        public Version Version;
        public List<Version> GameVersions = new List<Version>();
        public Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

        const long MaxTotal = 512L * 1024 * 1024;
        static readonly string[] Documents = { ".md", ".txt", ".example", ".simdef", ".siprofile", "" };
        static readonly string[] Forbidden = { ".exe", ".bat", ".cmd", ".ps1", ".vbs", ".js", ".lnk", ".url", ".msi", ".scr", ".com", ".reg", ".hta" };

        public static Dictionary<string, byte[]> Unzip(byte[] zip)
        {
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            try
            {
                using (var z = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
                    foreach (var e in z.Entries)
                    {
                        var name = e.FullName.Replace('\\', '/');
                        if (name.EndsWith("/")) continue;
                        if (files.ContainsKey(name) || files.Count >= 5000) throw new ManagerException("The package is malformed – refused.");
                        using (var s = e.Open()) files[name] = Util.ReadAll(s, MaxTotal - total);
                        total += files[name].Length;
                    }
            }
            catch (InvalidDataException ex) { throw new ManagerException("The package is not a readable zip file.", ex); }
            return files;
        }

        /// <summary>Reads a mod package; <paramref name="expected"/> null = find out which mod it is.</summary>
        public static Package Read(byte[] zip, ModInfo expected = null)
        {
            var raw = Unzip(zip);
            // a plugin that also comes inside this program (Mod Menu) is a mod of its own: two mods must not own the same file
            foreach (var f in raw.Where(f => f.Key.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                var ids = Plugins(f.Value);
                if (ids.Count > 0 && ids.All(p => Catalog.ByGuid(p.Guid)?.BuiltInPath != null)) raw.Remove(f.Key);
            }
            var plugins = raw.Where(f => f.Key.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).SelectMany(f => Plugins(f.Value)).ToList();
            var mod = expected ?? Catalog.Mods.FirstOrDefault(m => m.BuiltInPath == null && plugins.Any(p => p.Guid == m.Guids[0]));
            if (mod == null) throw new ManagerException("This package is not one of the mods this manager knows.");
            // the version and identity come from inside the signed zip, never from the release name
            var main = plugins.FirstOrDefault(p => p.Guid == mod.Guids[0]);
            if (main?.Version == null || plugins.Any(p => !mod.Guids.Contains(p.Guid)))
                throw new ManagerException("The package does not contain " + mod.Name + " (or contains something else) – refused.");
            var pack = new Package { Mod = mod, Version = main.Version, GameVersions = GameSupport.Of(raw) };
            foreach (var f in raw) pack.Files.Add(Target(mod, f.Key), f.Value);
            return pack;
        }

        static string Target(ModInfo mod, string name)
        {
            var ext = Path.GetExtension(name).ToLowerInvariant();
            if (IsProgram(name)) throw new ManagerException("The package contains a program or script (" + name + ") – refused.");
            if (mod.FileMap.TryGetValue(name, out var mapped)) return mapped;
            if (ext == SignedList.Ending && mod.FileMap.TryGetValue(name.Substring(0, name.Length - ext.Length), out mapped)) return mapped + SignedList.Ending;
            if (name.StartsWith("BepInEx/plugins/", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("BepInEx/patchers/", StringComparison.OrdinalIgnoreCase)) return name;
            if (!name.Contains("/") && (Documents.Contains(ext) || name.EndsWith(".cfg.example", StringComparison.OrdinalIgnoreCase)))
                return Game.DataName + "/extras/" + mod.Id + "/" + name;
            throw new ManagerException("The package wants to write to a place that is not allowed (" + name + ") – refused.");
        }

        /// <summary>
        /// BepInEx plugins declared in a dll, read as data (the dll is not loaded). If a part cannot be read, a dll that contains
        /// the ID of one of our mods counts as that mod with an unknown version: it must not hide by being damaged.
        /// </summary>
        public static List<PluginId> Plugins(byte[] dll)
        {
            var found = new List<PluginId>();
            int damaged;
            try
            {
                found.AddRange(DllReader.StringAttributes(dll, "BepInEx", "BepInPlugin", 3, out damaged)
                    .Select(a => new PluginId { Guid = a[0], Name = a[1], Version = Util.ParseVersion(a[2]) }));
            }
            catch (Exception) { damaged = 1; }
            if (damaged > 0)
                foreach (var id in Catalog.Mods.SelectMany(m => m.Guids.Concat(m.OldGuids)).Where(id => found.All(p => p.Guid != id) && Contains(dll, id)).ToList()) found.Add(new PluginId { Guid = id });
            return found;
        }

        static bool Contains(byte[] data, string ascii)
        {
            for (int i = Array.IndexOf(data, (byte)ascii[0]); i >= 0 && i + ascii.Length <= data.Length; i = Array.IndexOf(data, (byte)ascii[0], i + 1))
            {
                int n = 1;
                while (n < ascii.Length && data[i + n] == ascii[n]) n++;
                if (n == ascii.Length) return true;
            }
            return false;
        }

        public static bool IsProgram(string name) => Forbidden.Contains(Path.GetExtension(name).ToLowerInvariant());

        public const string ManagerExe = Game.DataName + "/LFModManager.exe";

        /// <summary>Reads a release of the manager itself.</summary>
        public static Package ReadManager(byte[] zip)
        {
            var pack = new Package();
            foreach (var f in Unzip(zip))
            {
                var isExe = f.Key.Equals(ManagerExe, StringComparison.OrdinalIgnoreCase);
                var isDoc = f.Key.StartsWith(Game.DataName + "/", StringComparison.OrdinalIgnoreCase) && f.Key.Count(c => c == '/') == 1
                            && new[] { ".md", ".txt", "" }.Contains(Path.GetExtension(f.Key).ToLowerInvariant());
                if (!isExe && !isDoc) throw new ManagerException("Unexpected file in the manager package: " + f.Key);
                pack.Files.Add(f.Key, f.Value);
            }
            if (!pack.Files.TryGetValue(ManagerExe, out var exe)) throw new ManagerException("This is not a Mod Manager package.");
            try
            {
                // reflection-only: the name is read, no code can run (and the signature was checked before)
                var name = Assembly.ReflectionOnlyLoad(exe).GetName();
                if (name.Name != "LFModManager") throw new ManagerException("This is not a Mod Manager package.");
                pack.Version = name.Version;
            }
            catch (BadImageFormatException ex) { throw new ManagerException("The program in the package is damaged.", ex); }
            return pack;
        }
    }
}
