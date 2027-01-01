using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace LFModManager.Core
{
    public enum Trust { Signed, Modified, Unsigned }

    public class InstalledMod
    {
        public ModInfo Mod;              // null = not one of ours
        public string Name;
        /// <summary>The BepInEx ID of a mod that is not ours; null = the file is no BepInEx plugin (a library, a patcher).</summary>
        public string Guid;
        /// <summary>The name the mod has in the log of BepInEx.</summary>
        public string LogName;
        public Version Version;
        public Trust Trust;
        public string Problem;
        public bool Disabled;
        /// <summary>The version was read from the mod's present ID, not from the ID of an old edition.</summary>
        public bool MainId;
        /// <summary>A folder that is a link to another place. BepInEx follows it, the manager does not look inside.</summary>
        public bool Linked;
        /// <summary>Only for unsigned mods of the catalog.</summary>
        public Origin Origin;
        public string Release;
        /// <summary>Signed too, but the signed package itself is not here: proven by the signed list beside the dll, or by a checksum in this program.</summary>
        public bool ByHand;
        /// <summary>Tested with these versions of the game; empty = not known.</summary>
        public List<Version> GameVersions = new List<Version>();
        public SortedDictionary<string, string> Files = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase); // path -> SHA-256
        public string TrustText => Trust == Trust.Signed ? (Mod?.BuiltInPath != null ? "Part of this Mod Manager, unchanged" : ByHand ? "Original and unchanged, copied in by hand" : "Signed and unchanged") : Trust == Trust.Modified ? "CHANGED after install: " + Problem
            : Linked ? "A LINK to another folder – not checked"
            : Mod == null ? "NOT signed – unknown origin" + (Problem == null ? "" : ", " + Problem)
            : Mod.BuiltInPath != null && Origin == Origin.Official ? "Original, from RealityCheck " + Release
            : Mod.BuiltInPath != null ? "DIFFERENT from the file in this Mod Manager"
            : Origin == Origin.Official ? "Not signed, but identical to the official release " + Release
            : Origin == Origin.Differs ? "NOT signed, and DIFFERENT from the official release " + Release
            : "NOT signed – this version is not known";
        /// <summary>Uses the ID of one of our mods without being it: the manager does not start the game with it.</summary>
        public bool Blocked => Mod != null && !Proven && !Disabled;
        public string BlockReason => TrustText + ". It uses the ID of our mod " + Name + ". A modified version needs its own name and ID."
            + (Trust == Trust.Unsigned && Origin == Origin.Unknown && Mod.BuiltInPath == null ? " If you copied the original in by hand, copy the file that ends with “.dll.signed” too, or install it with the Mod Manager." : "");
        /// <summary>The files are proven: by the signature, or by the checksums of an official release.</summary>
        public bool Proven => Trust == Trust.Signed || Trust == Trust.Unsigned && Origin == Origin.Official;
    }

    public class ScanResult
    {
        public Version GameVersion;
        /// <summary>Set when the game has the number of this release but is another build, such as a test version; GameVersion is null then.</summary>
        public Version OtherBuildOf;
        /// <summary>Why the folder could not be checked at all, or null.</summary>
        public string Problem;
        public Version BepInEx;
        public bool BepInExPresent;
        /// <summary>Signed = the original files of an official version; Modified = changed; Unsigned = a version this program has no checksums for.</summary>
        public Trust BepInExTrust;
        public string BepInExProblem;
        /// <summary>Its loader is original and knows the switch that leaves the mods out for one start (Doorstop 4, since 5.4.23).</summary>
        public bool CleanPossible => BepInExPresent && BepInExOff == null && BepInExTrust == Trust.Signed && BepInEx >= new Version(5, 4, 23);
        /// <summary>Why BepInEx does not start with the game although its files are there, or null.</summary>
        public string BepInExOff;
        public string BepInExText => !BepInExPresent ? "not installed" : (BepInEx == null ? "installed (unknown version)" : "installed, version " + BepInEx)
            + (BepInExTrust == Trust.Signed ? ", original and unchanged" : BepInExTrust == Trust.Modified ? ", CHANGED: " + BepInExProblem : ", cannot be checked (only " + Catalog.BepInExVersion + " is known)");
        public List<InstalledMod> Installed = new List<InstalledMod>();
        public List<InstalledMod> Blocked => Installed.Where(i => i.Blocked).ToList();
        public bool MayStart => Problem == null && Blocked.Count == 0 && !(BepInExPresent && BepInExTrust == Trust.Modified);
        public InstalledMod Of(ModInfo m) => Installed.FirstOrDefault(i => i.Mod == m);
    }

    /// <summary>
    /// Finds what is really installed. "Signed" is not remembered but proven each time: the kept signed package is
    /// checked again and every installed file is compared with it.
    /// </summary>
    public class Scanner
    {
        public const string Off = ".disabled";
        readonly Game game;
        readonly SignatureChecker checker;
        readonly KnownReleases known;
        public Scanner(Game game, SignatureChecker checker, KnownReleases known = null) { this.game = game; this.checker = checker; this.known = known ?? KnownReleases.BuiltIn; }

        public static string PackagePath(ModInfo m) => Game.DataName + "/packages/" + m.Id + ".zip";

        /// <summary>The kept package if its signature is valid, else null.</summary>
        public Package Kept(ModInfo m)
        {
            var zip = game.Resolve(PackagePath(m));
            if (!File.Exists(zip) || !File.Exists(zip + ".sig")) return null;
            try
            {
                var data = File.ReadAllBytes(zip);
                return checker.IsValid(data, File.ReadAllBytes(zip + ".sig")) ? Package.Read(data, m) : null;
            }
            catch (Exception ex) when (ex is ManagerException || ex is IOException || ex is UnauthorizedAccessException) { return null; }
        }

        /// <summary>Null = another program has it locked, or there is no permission. Never equal to any checksum.</summary>
        static byte[] ReadOrNull(string file)
        {
            try { using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) return Util.ReadAll(f, 1024 * 1024 * 1024); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ManagerException) { return null; }
        }
        const string Unreadable = "cannot be read";
        static string Hash(byte[] data) => data == null ? Unreadable : Util.Sha256(data);

        static bool IsDll(string f) => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".dll" + Off, StringComparison.OrdinalIgnoreCase);

        public ScanResult Scan()
        {
            var result = new ScanResult { GameVersion = GameSupport.Installed(game, out var otherBuildOf), OtherBuildOf = otherBuildOf };
            var core = game.Resolve("BepInEx/core/BepInEx.dll");
            var ini = game.Resolve("doorstop_config.ini");
            // the loader alone counts too if it is set to start something else than BepInEx
            result.BepInExPresent = File.Exists(game.Resolve("winhttp.dll")) && (File.Exists(core) || File.Exists(ini) && (!(ReadOrNull(ini) is byte[] start) || StartsAnother(start)));
            if (result.BepInExPresent)
            {
                if (File.Exists(core)) result.BepInEx = Util.ParseVersion(FileVersionInfo.GetVersionInfo(core).FileVersion);
                JudgeBepInEx(result);
                if (!File.Exists(ini)) result.BepInExOff = "doorstop_config.ini is missing";
                else if (ReadOrNull(ini) is byte[] data) result.BepInExOff = WhyOff(data);
            }

            var links = new List<string>();
            var dlls = game.Files("BepInEx/plugins", links).Concat(game.Files("BepInEx/patchers", links)).Where(IsDll)
                .ToDictionary(f => game.Relative(f), f =>
                {
                    var data = ReadOrNull(f); // one at a time: together they can be hundreds of megabytes
                    return new { Hash = Hash(data), Plugins = data == null ? new List<PluginId>() : Package.Plugins(data) };
                }, StringComparer.OrdinalIgnoreCase);
            var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var tested = Compatibility.Load(game);
            var plugins = dlls.ToDictionary(d => d.Key, d => d.Value.Plugins, StringComparer.OrdinalIgnoreCase);

            foreach (var mod in Catalog.Mods)
            {
                var own = plugins.Where(p => p.Value.Any(x => mod.Owns(x.Guid))).Select(p => p.Key).ToList();
                var pack = Kept(mod);
                if (own.Count == 0 && pack == null) continue;
                if (own.Count == 0 && !pack.Files.Keys.Any(k => dlls.ContainsKey(k) || dlls.ContainsKey(k + Off))) continue; // removed by hand
                var folders = own.Select(TopFolder).Where(f => f != null).ToList();
                var item = new InstalledMod { Mod = mod, Name = mod.Name };
                // the copy that BepInEx loads decides, not one that is turned off beside it
                var main = own.OrderBy(IsOff).SelectMany(o => plugins[o].Where(x => mod.Owns(x.Guid)).Select(x => new { x.Guid, x.Name, x.Version, Off = IsOff(o) })).ToList();
                var best = main.Where(x => x.Guid == mod.Guids[0]).OrderBy(x => x.Off).ThenByDescending(x => x.Version).FirstOrDefault();
                item.MainId = best != null;
                item.Version = (best ?? main.FirstOrDefault())?.Version;
                item.LogName = (best ?? main.FirstOrDefault())?.Name;
                // some players put several mods into one folder: there, only files known by name belong to this mod
                bool Shared(string folder) => plugins.Any(p => TopFolder(p.Key) == folder && p.Value.Any(x => !mod.Owns(x.Guid)));
                var shared = folders.Where(Shared).ToList();
                bool Mine(string path) => folders.Contains(TopFolder(path)) && (!shared.Contains(TopFolder(path)) || known.HasFile(mod.Id, path));
                foreach (var d in dlls.Where(d => own.Contains(d.Key) || pack != null && pack.Files.ContainsKey(Enabled(d.Key)) || Mine(d.Key) && !plugins[d.Key].Any(x => !mod.Owns(x.Guid))))
                    if (claimed.Add(d.Key)) item.Files[d.Key] = d.Value.Hash;
                if (mod.BuiltInPath != null) item.Trust = item.Files.Count > 0 && item.Files.Values.All(h => h == Util.Sha256(mod.BuiltInFile)) ? Trust.Signed : Trust.Unsigned;
                else Judge(item, pack);
                if (item.Trust != Trust.Signed && mod.BuiltInPath == null) FindOrigin(item, Mine, pack, o => plugins.TryGetValue(o, out var x) ? x.FirstOrDefault(i => mod.Owns(i.Guid))?.Version : null);
                else if (item.Trust == Trust.Unsigned && mod.AlsoIn != null) 
                {
                    // each copy for itself: an old one may lie in another folder beside the new one, and BepInEx loads only the newest
                    var others = item.Files.Where(f => f.Value != Util.Sha256(mod.BuiltInFile)).ToList();
                    if (others.Count > 0 && others.All(f => known.Find(mod.AlsoIn, null, new Dictionary<string, string> { [f.Key] = f.Value }, out item.Release) == Origin.Official)) item.Origin = Origin.Official;
                }
                var loaded = item.Files.Keys.Where(IsDll).Concat(own).ToList();
                item.Disabled = loaded.Count > 0 && loaded.All(IsOff); // a patcher that is still on counts too
                if (item.Proven) item.GameVersions = mod.BuiltInPath != null ? item.Trust == Trust.Signed ? GameSupport.Parse(mod.BuiltInGame) : known.GameVersions(mod.AlsoIn, item.Release) : item.ByHand && item.Release == null ? ListedGameVersions(item) : item.Trust == Trust.Signed && !item.ByHand ? pack.GameVersions : known.GameVersions(mod.Id, item.Release);
                if (item.Proven) item.GameVersions = tested.With(mod.Id, item.Version, item.GameVersions);
                result.Installed.Add(item);
            }
            foreach (var d in dlls.Where(d => !claimed.Contains(d.Key)))
            {
                var p = plugins[d.Key].FirstOrDefault();
                result.Installed.Add(new InstalledMod { Name = Util.Clean(p?.Name) ?? Path.GetFileName(Enabled(d.Key)), Guid = Util.Clean(p?.Guid), Version = p?.Version, Trust = Trust.Unsigned,
                    Problem = d.Value.Hash == Unreadable ? Unreadable : null, Disabled = IsOff(d.Key), Files = { [d.Key] = d.Value.Hash } });
            }
            foreach (var l in links.Select(game.Relative)) result.Installed.Add(new InstalledMod { Name = Path.GetFileName(l), Trust = Trust.Unsigned, Linked = true, Files = { [l] = "" } });
            return result;
        }

        /// <summary>The valid signed lists beside these dlls: path -> list.</summary>
        Dictionary<string, SignedList> Lists(ModInfo mod, IEnumerable<string> dlls) => dlls.Where(IsDll).Select(d => Enabled(d) + SignedList.Ending).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(p => File.Exists(game.Resolve(p))).ToDictionary(p => p, p => SignedList.Read(ReadOrNull(game.Resolve(p)), mod, checker)).Where(l => l.Value != null).ToDictionary(l => l.Key, l => l.Value);

        /// <summary>From the game-versions.txt beside the list, if it is the one in the list.</summary>
        List<Version> ListedGameVersions(InstalledMod item)
        {
            foreach (var l in Lists(item.Mod, item.Files.Keys))
            {
                var path = l.Key.Substring(0, l.Key.LastIndexOf('/') + 1) + GameSupport.FileName;
                var data = File.Exists(game.Resolve(path)) ? ReadOrNull(game.Resolve(path)) : null;
                if (data != null && l.Value.Has(path, Util.Sha256(data))) return GameSupport.Of(new Dictionary<string, byte[]> { [path] = data });
            }
            return known.GameVersions(item.Mod.Id, item.Version); // copied without that text
        }

        /// <summary>
        /// A dll had another name in older releases, so copying a new one over it by hand leaves the old one there. BepInEx loads only the newest
        /// with the same ID. The files without such older copies; one is left out only if it is itself an unchanged official release.
        /// </summary>
        Dictionary<string, string> WithoutOlder(ModInfo mod, Dictionary<string, string> programs, Func<string, Version> version)
        {
            var versions = programs.Keys.Select(p => new { Path = p, Version = version(p) }).Where(p => p.Version != null).ToList();
            var older = versions.Where(p => p.Version < versions.Max(v => v.Version) && known.Find(mod.Id, null, new Dictionary<string, string> { [p.Path] = programs[p.Path] }, out _) == Origin.Official).Select(p => p.Path).ToList();
            return programs.Where(p => !older.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value);
        }

        /// <summary>Without a signed package that fits: is it an original that was copied in by hand?</summary>
        void FindOrigin(InstalledMod item, Func<string, bool> mine, Package pack, Func<string, Version> version)
        {
            var bundles = item.Files.Keys.Select(f => Path.GetDirectoryName(game.Resolve(f))).Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(d => !d.Equals(game.Resolve("BepInEx/plugins"), StringComparison.OrdinalIgnoreCase)).SelectMany(d => Directory.GetFiles(d, "*.bundle")).Select(game.Relative).Where(mine).ToList();
            var programs = item.Files.Where(f => IsDll(f.Key)).ToDictionary(f => f.Key, f => f.Value);
            foreach (var b in bundles) programs[b] = Hash(ReadOrNull(game.Resolve(b)));
            var lists = Lists(item.Mod, programs.Keys);
            string list = null, release = null; var origin = Origin.Unknown;
            foreach (var files in new[] { programs, WithoutOlder(item.Mod, programs, version) })
            {
                list = lists.FirstOrDefault(l => l.Value.HasAll(files)).Key;
                origin = list != null ? Origin.Official : known.Find(item.Mod.Id, item.Version, files, out release);
                if (origin == Origin.Official) break;
            }
            if (origin != Origin.Official && lists.Count > 0) { origin = Origin.Differs; release = Util.Show(item.Version); }
            // a package is kept: only another version, copied over it by hand, is no change of that package
            if (item.Trust == Trust.Modified && (origin != Origin.Official || item.Version == pack.Version)) return;
            foreach (var p in programs) item.Files[p.Key] = p.Value;
            if (list != null) item.Files[list] = Hash(ReadOrNull(game.Resolve(list)));
            item.Origin = origin; item.Release = release; item.Problem = null;
            item.ByHand = origin == Origin.Official && (list != null || known.Signed(item.Mod.Id, release));
            item.Trust = item.ByHand ? Trust.Signed : Trust.Unsigned;
        }

        /// <summary>Doorstop 3 (BepInEx up to 5.4.22) writes targetAssembly, Doorstop 4 target_assembly.</summary>
        static bool Key(string key, string name) => key.Replace("_", "").Equals(name, StringComparison.OrdinalIgnoreCase);

        /// <summary>Does this doorstop_config.ini start something else than BepInEx with the game?</summary>
        static bool StartsAnother(byte[] file)
        {
            string ini;
            using (var r = new StreamReader(new MemoryStream(file))) ini = r.ReadToEnd();
            if (ini.Contains("\0")) return true; // Windows could read it in another encoding than this program
            foreach (var l in ini.Split('\n', '\r').Select(l => l.Trim()).Where(l => l.Contains("=")))
            {
                var key = l.Substring(0, l.IndexOf('=')).Trim();
                var value = l.Substring(l.IndexOf('=') + 1).Trim().Replace('/', '\\');
                if (Key(key, "targetassembly") && !value.Equals(@"BepInEx\core\BepInEx.Preloader.dll", StringComparison.OrdinalIgnoreCase)) return true;
                if (Key(key, "dllsearchpathoverride") && value != "") return true; // other copies of the system libraries
            }
            return false;
        }

        /// <summary>Doorstop (winhttp.dll) reads this file and then starts BepInEx, or not.</summary>
        static string WhyOff(byte[] file)
        {
            string ini;
            using (var r = new StreamReader(new MemoryStream(file))) ini = r.ReadToEnd();
            var values = ini.Split('\n', '\r').Select(l => l.Trim()).Where(l => l.Contains("=")).Select(l => new[] { l.Substring(0, l.IndexOf('=')).Trim(), l.Substring(l.IndexOf('=') + 1).Trim() }).ToList();
            if (values.Any(v => Key(v[0], "enabled") && v[1].Equals("false", StringComparison.OrdinalIgnoreCase))) return "doorstop_config.ini says enabled = false";
            return values.Any(v => Key(v[0], "targetassembly") && v[1] != "") ? null : "doorstop_config.ini does not say what to start";
        }

        static readonly string[] BepInExTexts = { "doorstop_config.ini", ".doorstop_version", "changelog.txt" };
        static bool In(string path, string folder) => path.StartsWith(folder, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// May the manager put these files back? Only what is proven: signed, or an official release by checksum. Null = yes, else the reason.
        /// </summary>
        public string WhyNotRestore(string subject, ChangeSet set)
        {
            const string no = "The earlier files are not proven to be original, so the Mod Manager does not put them back.";
            var files = set.Written;
            // backup.json is only a text file: it must not lead to files that have nothing to do with this change
            const string strange = "The restore point names files that do not belong to it, so the Mod Manager does not use it.";
            var paths = files.Keys.Concat(set.Removed).ToList();
            if (subject == "BepInEx")
                return !paths.All(p => Catalog.BepInExFiles.ContainsKey(p) || BepInExTexts.Contains(p, StringComparer.OrdinalIgnoreCase) || In(p, "BepInEx/core/")) || files.Keys.Any(Package.IsProgram) ? strange : files.All(f => Catalog.BepInExFiles.TryGetValue(f.Key, out var sha) ? sha == Util.Sha256(f.Value)
                    : f.Key.Equals("doorstop_config.ini", StringComparison.OrdinalIgnoreCase) ? !StartsAnother(f.Value)
                    : !f.Key.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) ? null : no;
            if (subject.StartsWith(ConfigFile.UndoPrefix)) return paths.All(ConfigFile.IsPath) ? null : strange; // settings are no programs
            var mod = Catalog.Mods.FirstOrDefault(m => m.Id == subject);
            if (mod == null) return no;
            if (mod.BuiltInPath != null)
                return !paths.All(p => In(p, "BepInEx/plugins/") && Enabled(p).Split('/').Last().Equals(mod.BuiltInPath.Split('/').Last(), StringComparison.OrdinalIgnoreCase)) ? strange
                    : files.All(f => Util.Sha256(f.Value) == Util.Sha256(mod.BuiltInFile)
                        || mod.AlsoIn != null && known.Find(mod.AlsoIn, null, new Dictionary<string, string> { [f.Key] = Util.Sha256(f.Value) }, out _) == Origin.Official) ? null : no;
            var zipPath = PackagePath(mod);
            if (!paths.All(p => In(p, "BepInEx/plugins/") || In(p, "BepInEx/patchers/") || In(p, Game.DataName + "/extras/" + mod.Id + "/") || p.Equals(zipPath, StringComparison.OrdinalIgnoreCase) || p.Equals(zipPath + ".sig", StringComparison.OrdinalIgnoreCase))
                || files.Keys.Any(p => Package.IsProgram(Enabled(p)))) return strange;
            var placed = files.Where(f => !f.Key.StartsWith(Game.DataName + "/packages/", StringComparison.OrdinalIgnoreCase)).ToList();
            if (placed.Count == 0 && !files.ContainsKey(zipPath)) return null; // only removes files
            Package pack = null;
            if (files.TryGetValue(zipPath, out var zip))
            {
                try { if (files.TryGetValue(zipPath + ".sig", out var sig) && checker.IsValid(zip, sig)) pack = Package.Read(zip, mod); } catch (ManagerException) { }
                if (pack == null) return no;
            }
            else if (!set.Removes(zipPath)) pack = Kept(mod);
            if (pack != null && placed.All(f => pack.Files.TryGetValue(Enabled(f.Key), out var c) && Util.Sha256(c) == Util.Sha256(f.Value))) return null;
            if (files.ContainsKey(zipPath)) return no;
            var programs = placed.Where(f => IsDll(f.Key) || f.Key.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase)).ToDictionary(f => f.Key, f => Util.Sha256(f.Value));
            var lists = Lists(mod, programs.Keys).Values.Concat(placed.Where(f => f.Key.EndsWith(SignedList.Ending, StringComparison.OrdinalIgnoreCase)).Select(f => SignedList.Read(f.Value, mod, checker)));
            bool Original(Dictionary<string, string> p) => p.Count > 0 && (known.Find(mod.Id, null, p, out _) == Origin.Official || lists.Any(l => l != null && l.HasAll(p)));
            return Original(programs) || Original(WithoutOlder(mod, programs, p => IsDll(p) ? Package.Plugins(files[p]).FirstOrDefault(i => mod.Owns(i.Guid))?.Version : null)) ? null : no;
        }

        void JudgeBepInEx(ScanResult result)
        {
            var problems = new List<string>();
            var present = Catalog.BepInExFiles.Keys.Where(f => File.Exists(game.Resolve(f))).ToDictionary(f => f, f => Hash(ReadOrNull(game.Resolve(f))), StringComparer.OrdinalIgnoreCase);
            int Same(Dictionary<string, string> v) => v.Count(f => present.TryGetValue(f.Key, out var h) && h == f.Value);
            // compared with the official version it is closest to
            var files = new[] { Catalog.BepInExFiles }.Concat(Catalog.OlderBepInEx.Values).OrderByDescending(Same).First();
            foreach (var f in files)
                if (!present.TryGetValue(f.Key, out var h)) problems.Add(f.Key + " is missing");
                else if (h != f.Value) problems.Add(f.Key + " differs from the original");
            // another version: nothing to compare with. The version number alone is not trusted: it is easy to fake
            if (present.ContainsKey("BepInEx/core/BepInEx.dll") && result.BepInEx != new Version(Catalog.BepInExVersion) && Same(files) < files.Count / 2) { result.BepInExTrust = Trust.Unsigned; return; }
            var version = result.BepInEx == null ? null : result.BepInEx.ToString();
            if (problems.Count > 0 && version != null && version != Catalog.BepInExVersion && !Catalog.OlderBepInEx.Keys.Any(k => version == k || version == k + ".0"))
                problems.Insert(0, "version " + version + " is not known to this Mod Manager, or its files were changed");
            foreach (var extra in game.Files("BepInEx/core").Select(game.Relative).Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && !files.ContainsKey(f)))
                problems.Add(extra + " does not belong to BepInEx");
            // this setting decides which dll is started with the game
            var config = game.Resolve("doorstop_config.ini");
            if (File.Exists(config) && (!(ReadOrNull(config) is byte[] ini) || StartsAnother(ini))) problems.Add("doorstop_config.ini starts another file");
            result.BepInExTrust = problems.Count == 0 ? Trust.Signed : Trust.Modified;
            result.BepInExProblem = string.Join("; ", problems);
        }

        static bool IsOff(string path) => path.EndsWith(Off, StringComparison.OrdinalIgnoreCase);
        static string Enabled(string path) => path.EndsWith(Off, StringComparison.OrdinalIgnoreCase) ? path.Substring(0, path.Length - Off.Length) : path;

        /// <summary>"VirtualReality" for BepInEx/plugins/VirtualReality/x/y.dll (same name under patchers); null for a loose file.</summary>
        static string TopFolder(string relative)
        {
            var p = relative.Split('/');
            return p.Length > 3 ? p[2].ToLowerInvariant() : null;
        }

        void Judge(InstalledMod item, Package pack)
        {
            if (pack == null) { item.Trust = Trust.Unsigned; return; }
            var problems = new List<string>();
            foreach (var f in pack.Files)
            {
                var path = f.Key;
                var full = game.Resolve(path);
                if (!File.Exists(full) && File.Exists(game.Resolve(path + Off))) { path += Off; full = game.Resolve(path); }
                if (!File.Exists(full)) { problems.Add(path + " is missing"); continue; }
                var hash = Hash(ReadOrNull(full));
                item.Files[path] = hash;
                if (hash != Util.Sha256(f.Value)) problems.Add(path + (hash == Unreadable ? " " + Unreadable : " differs from the signed package"));
            }
            foreach (var extra in item.Files.Keys.Where(k => IsDll(k) && !pack.Files.ContainsKey(Enabled(k)))) problems.Add(extra + " is not part of the signed package");
            item.Trust = problems.Count == 0 ? Trust.Signed : Trust.Modified;
            item.Problem = string.Join("; ", problems);
        }
    }
}
