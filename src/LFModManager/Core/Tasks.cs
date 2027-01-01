using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LFModManager.Core
{
    public class StepInfo
    {
        public string Task, Title, What, Why;
        public int Number, Of;
        public List<string> Details = new List<string>();
        /// <summary>For reading before the answer; not logged. Null = none.</summary>
        public string Notes, ChangesUrl, ReadmeUrl;
    }

    /// <summary>Shows a step to the user. Nothing happens before the answer is yes.</summary>
    public interface IConsent { Task<bool> Ask(StepInfo step); }

    /// <summary>Shows what a running step is doing. Total 0 = not known how much.</summary>
    public interface IProgressView
    {
        void Show(string text, long done, long total, bool mayStop);
        /// <summary>The user wants to stop the download. Only downloads look at it: writing files is never cut off.</summary>
        CancellationToken Stop { get; }
    }

    /// <summary>Everything that changes files. Each step is described, accepted by the user, done, and logged.</summary>
    public class Tasks
    {
        readonly Game game;
        readonly SignatureChecker checker;
        readonly IDownloader web;
        readonly IConsent consent;
        readonly IProgressView view; // null = nobody watches
        readonly ActivityLog log;
        readonly IVirusScanner antivirus;
        readonly KnownReleases known;
        string virusText;
        readonly Func<bool> gameRunning;

        public Tasks(Game game, SignatureChecker checker, IDownloader web, IConsent consent, Func<bool> gameRunning = null, IVirusScanner scanner = null, KnownReleases known = null)
        {
            this.known = known ?? KnownReleases.BuiltIn;
            this.game = game; this.checker = checker; this.web = web; this.consent = consent; view = consent as IProgressView;
            this.gameRunning = gameRunning ?? Game.IsRunning;
            antivirus = scanner ?? new WindowsAntivirus();
            log = new ActivityLog(game);
        }

        async Task<bool> Step(StepInfo s, Func<Task> action)
        {
            if (!await consent.Ask(s).ConfigureAwait(false))
            {
                log.Add(s.Task, s.Title, "declined", "You declined this step. It was not carried out.");
                return false;
            }
            log.Add(s.Task, s.Title, "accepted", s.What, s.Details);
            try { await Task.Run(action).ConfigureAwait(false); }
            catch (OperationCanceledException)
            {
                log.Add(s.Task, s.Title, "stopped", "You stopped the download. Nothing was written to the game.");
                return false;
            }
            catch (Exception ex)
            {
                log.Add(s.Task, s.Title, "failed", ex.Message);
                if (ex is ManagerException) throw;
                throw new ManagerException("The step failed: " + ex.Message, ex);
            }
            log.Add(s.Task, s.Title, "done", "Finished.");
            return true;
        }

        void Verify(byte[] zip, byte[] sig)
        {
            Now("Checking the signature…");
            checker.Require(zip, sig);
            CheckVirus(zip);
        }

        void CheckVirus(byte[] zip)
        {
            Now("Virus check…");
            virusText = antivirus.Check(Package.Unzip(zip));
        }

        void Now(string text, long done = 0, long total = 0) => view?.Show(text, done, total, false);

        Task<byte[]> Download(string url, long limit)
        {
            view?.Show("Connecting to GitHub…", 0, 0, true);
            return web.Get(url, limit, (done, total) => view?.Show("Downloading… " + Size(done) + (total > 0 ? " / " + Size(total.Value) : ""), done, total ?? 0, true), view?.Stop ?? default);
        }

        internal static string Size(long bytes) => bytes < 1024 * 1024 ? Math.Max(1, bytes / 1024) + " KB" : (bytes / 1048576.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB";

        void Write(ChangeSet set) => set.Apply((n, of) => Now("Writing files… " + n + " / " + of, n, of));

        void RequireGameClosed()
        {
            if (gameRunning()) throw new ManagerException("LethalFantasy is running. Close the game first.");
        }

        /// <summary>The two steps every change ends with: restore point, then the file changes.</summary>
        async Task<bool> Change(string task, string subject, ChangeSet set, string checkedText, string title, string what, int first, int of, List<string> more = null)
        {
            if (set.Empty) throw new ManagerException("There is nothing to change.");
            var now = NewScanner().Scan();
            var proven = subject == "BepInEx" ? !now.BepInExPresent || now.BepInExTrust == Trust.Signed && now.BepInEx == new Version(Catalog.BepInExVersion) : now.Installed.Where(i => i.Mod?.Id == subject).All(i => i.Proven);
            if (!await Step(new StepInfo { Task = task, Number = first, Of = of, Title = "Save a restore point", Details = set.DescribeBackup(),
                What = checkedText + @"Copies the files that will change to ModManager\backup in the game folder.",
                Why = (proven ? "If something goes wrong or you change your mind, Undo brings back exactly this state."
                    : "ATTENTION: the present files are not proven to be original, so Undo will NOT put them back later. The copies stay in the backup folder.") + " Your mod files are not changed yet." },
                () => { Now("Saving a restore point…"); set.SaveRestorePoint(subject, task); return Task.CompletedTask; }).ConfigureAwait(false)) return false;
            return await Step(new StepInfo { Task = task, Number = first + 1, Of = of, Title = title, Details = (more ?? new List<string>()).Concat(set.Describe()).ToList(), What = what,
                Why = "This is the complete list of file changes, all inside the game folder. If one fails, all are undone." },
                () => { RequireGameClosed(); Write(set); return Task.CompletedTask; }).ConfigureAwait(false);
        }

        public async Task<bool> InstallBepInEx()
        {
            RequireGameClosed();
            const string task = "Install BepInEx " + Catalog.BepInExVersion;
            byte[] zip = null;
            if (!await Step(new StepInfo { Task = task, Number = 1, Of = 3, Title = "Download BepInEx",
                What = "Downloads BepInEx " + Catalog.BepInExVersion + " (x64) from its official GitHub page into memory. Nothing is written to the game yet.",
                Why = "BepInEx loads the mods; without it no mod works. The download must match the checksum built into this program, or it is refused.",
                Details = { "FROM     " + Catalog.BepInExUrl, "SHA-256  " + Catalog.BepInExSha256 } },
                async () =>
                {
                    zip = await Download(Catalog.BepInExUrl, 50 * 1024 * 1024).ConfigureAwait(false) ?? throw new ManagerException("BepInEx was not found on GitHub.");
                    Now("Checking the checksum…");
                    if (Util.Sha256(zip) != Catalog.BepInExSha256) throw new ManagerException("The BepInEx download does not match the expected checksum. Nothing was installed.");
                    CheckVirus(zip);
                }).ConfigureAwait(false)) return false;
            var set = new ChangeSet(game);
            foreach (var f in Package.Unzip(zip)) set.Write(f.Key, f.Value);
            foreach (var extra in game.Files("BepInEx/core").Select(game.Relative).Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).ToList()) set.Remove(extra);
            return await Change(task, "BepInEx", set, "The checksum of the download is correct.\n" + virusText + "\n", "Install BepInEx",
                "Writes the BepInEx files into the game folder. winhttp.dll starts BepInEx together with the game. No game file is replaced. In BepInEx\\core, dll files that do not belong to this version are removed; mods and settings stay.", 2, 3).ConfigureAwait(false);
        }

        public async Task<bool> InstallMod(ModInfo mod, Release release)
        {
            RequireGameClosed();
            if (!release.HasSignature) throw new ManagerException("The latest release of " + mod.Name + " is not signed. Only signed packages can be installed.");
            var task = "Install " + mod.Name + " " + Util.Show(release.Version);
            byte[] zip = null, sig = null;
            if (!await Step(DownloadStep(task, release), async () => { zip = await Fetch(release).ConfigureAwait(false); sig = await FetchSignature(release).ConfigureAwait(false); Verify(zip, sig); }).ConfigureAwait(false)) return false;
            var pack = Package.Read(zip, mod);
            RequireVersion(pack, release);
            return await PutMod(task, pack, zip, sig, 2, 3).ConfigureAwait(false);
        }

        /// <summary>The signature covers the package, not the name of the release: an old package must not pass for a new one.</summary>
        static void RequireVersion(Package pack, Release release)
        {
            if (release.Version != null && pack.Version != release.Version)
                throw new ManagerException("The release is called " + release.Tag + ", but the package in it is version " + Util.Show(pack.Version) + " – refused.");
        }

        /// <summary>The optional plugin that comes inside this program.</summary>
        public async Task<bool> InstallBuiltIn(ModInfo mod)
        {
            RequireGameClosed();
            var scan = NewScanner().Scan();
            if (!scan.BepInExPresent) throw new ManagerException("Install BepInEx first.");
            var file = new Dictionary<string, byte[]> { [mod.BuiltInPath] = mod.BuiltInFile };
            virusText = await Task.Run(() => antivirus.Check(file)).ConfigureAwait(false);
            var set = new ChangeSet(game);
            set.Write(mod.BuiltInPath, mod.BuiltInFile);
            RemoveOld(set, mod, scan.Of(mod), null);
            return await Change("Install " + mod.Name, mod.Id, set, "The plugin comes inside this Mod Manager; nothing is downloaded.\n" + virusText + "\n", "Install " + mod.Name,
                mod.BuiltInText, 1, 2).ConfigureAwait(false);
        }

        /// <summary>Install from a zip on this computer; its .sig file must lie next to it.</summary>
        public async Task<bool> InstallFile(string zipPath)
        {
            RequireGameClosed();
            if (!File.Exists(zipPath + ".sig")) throw new ManagerException("No signature file (" + Path.GetFileName(zipPath) + ".sig) next to the package. Only signed packages can be installed.");
            byte[] zip = null, sig = null;
            var task = "Install from file " + Path.GetFileName(zipPath);
            if (!await Step(new StepInfo { Task = task, Number = 1, Of = 3, Title = "Check the package", What = "Reads the package and checks its signature. Nothing is written to the game yet.",
                Why = "Only a package signed by the maintainer and unchanged since then is accepted. Then your antivirus checks the files.", Details = { "READ     " + zipPath, "READ     " + zipPath + ".sig" } },
                () => { zip = File.ReadAllBytes(zipPath); sig = File.ReadAllBytes(zipPath + ".sig"); Verify(zip, sig); return Task.CompletedTask; }).ConfigureAwait(false)) return false;
            return await PutMod(task, Package.Read(zip), zip, sig, 2, 3).ConfigureAwait(false);
        }

        StepInfo DownloadStep(string task, Release r) => new StepInfo { Task = task, Number = 1, Of = 3, Title = "Download and check the package",
            What = "Downloads the package (" + Size(r.Size) + ") and its signature from GitHub into memory. Nothing is written to the game yet.",
            Why = "The signature proves that the package comes from the maintainer and was not changed. Then your antivirus checks the files. If either check fails, the installation stops here.",
            Details = { "FROM     " + r.ZipUrl, "FROM     " + r.SigUrl },
            Notes = "WHAT IS NEW IN " + r.Tag + "  (text from GitHub, not covered by the signature)\n\n" + r.NotesText, ChangesUrl = r.ChangesUrl, ReadmeUrl = r.ReadmeUrl };

        async Task<byte[]> Fetch(Release r) => await Download(r.ZipUrl, 256L * 1024 * 1024).ConfigureAwait(false) ?? throw new ManagerException("The package was not found on GitHub.");
        async Task<byte[]> FetchSignature(Release r) => await Download(r.SigUrl, 4096).ConfigureAwait(false);

        async Task<bool> PutMod(string task, Package pack, byte[] zip, byte[] sig, int first, int of)
        {
            var mod = pack.Mod;
            var scanner = NewScanner();
            var scan = scanner.Scan();
            if (!scan.BepInExPresent) throw new ManagerException("Install BepInEx first.");
            var installed = scan.Of(mod);
            if (installed?.Version != null && installed.MainId && pack.Version < installed.Version)
                throw new ManagerException("The package is version " + Util.Show(pack.Version) + ", older than the installed " + Util.Show(installed.Version) + " – refused. An old version can have known problems.");
            var set = new ChangeSet(game);
            foreach (var f in pack.Files) set.Write(f.Key, f.Value);
            set.Write(Scanner.PackagePath(mod), zip);
            set.Write(Scanner.PackagePath(mod) + ".sig", sig);
            RemoveOld(set, mod, installed, scanner.Kept(mod));
            var note = installed?.Disabled == true ? " The mod was turned off; it is on after this." : "";
            return await Change(task, mod.Id, set, "The signature is valid: " + mod.Name + " " + Util.Show(pack.Version) + " by the maintainer, unchanged.\n" + virusText + "\n" + GameSupport.Text(Compatibility.Load(game).With(mod.Id, pack.Version, pack.GameVersions), scan.GameVersion, scan.OtherBuildOf) + ".\n", "Install " + mod.Name,
                "Writes the mod files into the game folder and removes files of older versions. Your settings in BepInEx\\config are kept. A copy of the signed package is kept in ModManager\\packages to check the files later." + note, first, of).ConfigureAwait(false);
        }

        /// <summary>All files of the installed copy; ChangeSet.Remove leaves out those that are written anyway.</summary>
        static void RemoveOld(ChangeSet set, ModInfo mod, InstalledMod installed, Package kept)
        {
            if (installed != null) foreach (var f in installed.Files.Keys) set.Remove(f);
            if (kept != null) foreach (var f in kept.Files.Keys) { set.Remove(f); set.Remove(f + Scanner.Off); }
        }

        public async Task<bool> Uninstall(ModInfo mod, SimHub hub = null)
        {
            RequireGameClosed();
            // SimHub would keep looking for a file that is about to go
            var registered = hub != null && SimHubUndoPoint(hub) != null;
            if (registered && !await UndoSimHub(hub, 1, 3).ConfigureAwait(false)) return false;
            var scanner = NewScanner();
            var set = new ChangeSet(game);
            RemoveOld(set, mod, scanner.Scan().Of(mod), scanner.Kept(mod));
            set.Remove(Scanner.PackagePath(mod));
            set.Remove(Scanner.PackagePath(mod) + ".sig");
            return await Change("Remove " + mod.Name, mod.Id, set, "", "Remove " + mod.Name,
                "Removes the files of the mod. Your settings in BepInEx\\config and files you added yourself (such as voices) stay; only dll files in the mod's own folder go with it. The list shows every file.", registered ? 2 : 1, registered ? 3 : 2).ConfigureAwait(false);
        }

        const string OneWay = "\n\nATTENTION: these files are not proven to be original, so the Mod Manager will NOT turn them on again. Only the signed version can replace them. If you built them yourself: remove “.disabled” from the end of the file names by hand.";

        public async Task<bool> SetEnabled(ModInfo mod, bool on)
        {
            RequireGameClosed();
            var set = new ChangeSet(game);
            var present = NewScanner().Scan().Of(mod);
            if (on && present?.Proven == false) throw new ManagerException("The files of " + mod.Name + " are not proven to be original, so the Mod Manager does not turn it on. Install the signed version.");
            foreach (var f in present?.Files.Keys.ToList() ?? new List<string>())
            {
                if (f.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase)) continue;
                var off = f.EndsWith(Scanner.Off, StringComparison.OrdinalIgnoreCase);
                if (on != off || !on && !f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) continue;
                set.Write(on ? f.Substring(0, f.Length - Scanner.Off.Length) : f + Scanner.Off, File.ReadAllBytes(game.Resolve(f)));
                set.Remove(f);
            }
            var verb = on ? "Turn on " : "Turn off ";
            return await Change(verb + mod.Name, mod.Id, set, "", verb + mod.Name,
                on ? "Gives the mod's dll files their normal names back, so BepInEx loads them." : "Renames the mod's dll files to .dll.disabled, so BepInEx does not load them. Nothing is deleted." + (present?.Proven == false ? OneWay : ""), 1, 2).ConfigureAwait(false);
        }

        /// <summary>Turns one dll that is not ours on or off. Only a rename, so there is no restore point: the other button is the way back.</summary>
        public async Task<bool> SetUnknownEnabled(string file, bool on)
        {
            RequireGameClosed();
            var item = NewScanner().Scan().Installed.FirstOrDefault(i => i.Mod == null && i.Files.ContainsKey(file));
            if (item == null || item.Disabled != on) throw new ManagerException("The file changed in the meantime: " + file);
            var target = on ? file.Substring(0, file.Length - Scanner.Off.Length) : file + Scanner.Off;
            if (File.Exists(game.Resolve(target))) throw new ManagerException("There is already a file " + target + ". Remove one of the two by hand first.");
            var task = (on ? "Turn on " : "Turn off ") + item.Name;
            return await Step(new StepInfo { Task = task, Number = 1, Of = 1, Title = task,
                Details = { "RENAME   " + file.Replace('/', '\\'), "TO       " + target.Replace('/', '\\'), "SHA-256  " + item.Files[file] },
                What = on ? "Gives the dll its normal name back, so BepInEx loads it at the next start." : "Renames the dll to .dll.disabled, so BepInEx does not load it. Nothing is lost.",
                Why = (on ? "ATTENTION: this file is not signed and its origin is unknown. Turn it on only if you trust it." : "Useful to find out which mod causes a problem. You can turn it on again here.")
                    + (item.Guid == null ? " It is not a mod of its own: other mods may need it." : "") },
                () =>
                {
                    RequireGameClosed();
                    if (Util.Sha256(File.ReadAllBytes(game.Resolve(file))) != item.Files[file]) throw new ManagerException("The file changed in the meantime: " + file);
                    File.Move(game.Resolve(file), game.Resolve(target));
                    return Task.CompletedTask;
                }).ConfigureAwait(false);
        }

        /// <summary>Changes single settings of a mod. Everything else in the file stays as it is.</summary>
        public async Task<bool> ChangeSettings(InstalledMod mod, IEnumerable<KeyValuePair<ConfigFile, Dictionary<ConfigEntry, string>>> files)
        {
            RequireGameClosed(); // the running game would write its own values back
            var set = new ChangeSet(game);
            var list = new List<string>();
            foreach (var f in files.Where(f => f.Value.Count > 0))
            {
                if (!ConfigFile.IsPath(f.Key.Path)) throw new ManagerException("This is not a settings file: " + f.Key.Path);
                if (ConfigFile.Read(game, f.Key.Path).Sha256 != f.Key.Sha256) throw new ManagerException("The settings changed in the meantime. Close the settings window and open it again.");
                set.Write(f.Key.Path, f.Key.With(f.Value), f.Key.Sha256);
                list.AddRange(f.Value.Select(c => "SET      [" + c.Key.Section + "] " + c.Key.Key + ":  " + c.Key.Value + "  →  " + c.Value.Trim()));
            }
            return await Change("Change settings of " + mod.Name, ConfigFile.Subject(mod), set, "", "Change " + list.Count + (list.Count == 1 ? " setting" : " settings") + " of " + mod.Name,
                "Writes the new values into the settings file. All other lines stay as they are. The mod reads them at the next start of the game.", 1, 2, list).ConfigureAwait(false);
        }

        Scanner NewScanner() => new Scanner(game, checker, known);

        public Tuple<string, BackupInfo> UndoPoint(string subject) => ChangeSet.Newest(game, subject);

        /// <summary>Why Undo is not possible, or null if it is.</summary>
        public string UndoProblem(string subject)
        {
            var point = UndoPoint(subject);
            if (point == null) return "There is no restore point.";
            if (point.Item2.Damaged) return "The newest restore point is damaged, so the last change cannot be undone.";
            try { return NewScanner().WhyNotRestore(subject, ChangeSet.Restoring(game, point.Item1, point.Item2)); }
            catch (Exception ex) { return ex.Message; }
        }

        public async Task<bool> Undo(string subject, string name)
        {
            RequireGameClosed();
            var point = UndoPoint(subject) ?? throw new ManagerException("There is no restore point for " + name + ".");
            var problem = UndoProblem(subject);
            if (problem != null) throw new ManagerException(problem + " The copies are in " + point.Item1.Replace('/', '\\') + ".");
            var set = ChangeSet.Restoring(game, point.Item1, point.Item2);
            return await Change("Undo: " + point.Item2.Task, subject, set, "", "Go back to the state before “" + point.Item2.Task + "”",
                "Puts back the files saved on " + point.Item2.Time + " and removes files that were new then.", 1, 2).ConfigureAwait(false);
        }

        public async Task<bool> UpdateManager(Release release, Version current)
        {
            if (!release.HasSignature) throw new ManagerException("The new version of the Mod Manager is not signed – refused.");
            var task = "Update the Mod Manager to " + Util.Show(release.Version);
            byte[] zip = null;
            if (!await Step(DownloadStep(task, release), async () => { zip = await Fetch(release).ConfigureAwait(false); Verify(zip, await FetchSignature(release).ConfigureAwait(false)); }).ConfigureAwait(false)) return false;
            var pack = Package.ReadManager(zip);
            RequireVersion(pack, release);
            if (pack.Version <= current) throw new ManagerException("The package is version " + Util.Show(pack.Version) + ", not newer than this one – refused.");
            var set = new ChangeSet(game);
            foreach (var f in pack.Files) set.Write(f.Key, f.Value);
            if (!await Step(new StepInfo { Task = task, Number = 2, Of = 3, Title = "Save a restore point", Details = set.DescribeBackup(),
                What = "The signature is valid.\n" + virusText + "\nCopies the current Mod Manager to ModManager\\backup.", Why = "If the new version does not start, copy the old LFModManager.exe back from there." },
                () => { set.SaveRestorePoint("Manager", task); return Task.CompletedTask; }).ConfigureAwait(false)) return false;
            return await Step(new StepInfo { Task = task, Number = 3, Of = 3, Title = "Replace the Mod Manager and restart it", Details = set.Describe(),
                What = "Writes the new program into the ModManager folder and starts it again.", Why = "The new version is used from now on. Mods and settings stay as they are." },
                () => { Write(set); return Task.CompletedTask; }).ConfigureAwait(false);
        }

        public class SimHubUndo { public string Before { get; set; } public string Written { get; set; } }
        string SimHubUndoFile => game.Resolve(Game.DataName + "/simhub-undo.json");

        /// <summary>The saved earlier registration, if the present one is the one written by the manager.</summary>
        public SimHubUndo SimHubUndoPoint(SimHub hub)
        {
            if (!File.Exists(SimHubUndoFile)) return null;
            try
            {
                var u = Util.FromJson<SimHubUndo>(File.ReadAllText(SimHubUndoFile)); 
                if (u?.Written == null || u.Written != hub.Registered) return null;
                // only a plain path to a definition is ever written back; else the registration is just removed
                if (u.Before != null && !System.Text.RegularExpressions.Regex.IsMatch(u.Before, @"^[A-Za-z]:\\[^\x00-\x1f""<>|*?:]+\.simdef$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) u.Before = null;
                return u;
            }
            catch (Exception) { return null; }
        }

        static void RequireSimHubClosed(SimHub hub) { if (hub.Running()) throw new ManagerException("SimHub is open. Close it first; it reads the registration when it starts."); }

        static void RefuseLinks(string file)
        {
            for (var d = new DirectoryInfo(Path.GetDirectoryName(file)); d != null; d = d.Parent)
                if (d.Exists && (d.Attributes & FileAttributes.ReparsePoint) != 0) throw new ManagerException("This folder is a link to another place, refused: " + d.FullName);
            if (File.Exists(file) && (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) throw new ManagerException("This file is a link, refused: " + file);
        }

        /// <summary>
        /// The one exception to "only the game folder": one line of text for SimHub. A .simdef can name a program to start,
        /// so only the file of a signed and unchanged package is registered.
        /// </summary>
        public async Task<bool> RegisterSimHub(SimHub hub)
        {
            const string task = "Register LethalFantasy in SimHub";
            if (hub.Folder == null) throw new ManagerException("SimHub was not found on this computer.");
            RequireSimHubClosed(hub);
            var mod = Catalog.Mods.First(m => m.Id == "SimHubHaptics");
            var installed = NewScanner().Scan().Of(mod);
            if (installed?.Trust != Trust.Signed || installed.ByHand || !File.Exists(hub.PackageSimdef)) // the definition file is checked with the kept package only
                throw new ManagerException("Install the signed SimHub Haptics package first. Only its unchanged definition file is registered.");
            var before = hub.Registered;
            if (before == hub.PackageSimdef) throw new ManagerException("LethalFantasy is already registered.");
            return await Step(new StepInfo { Task = task, Number = 1, Of = 1, Title = "Write one file OUTSIDE the game folder",
                What = "Writes one line of text into SimHub's folder in your Windows profile: the path of LethalFantasy.simdef. It contains no program.",
                Why = "SimHub needs it to know the game. This is the only file the Mod Manager ever writes outside the game folder. The earlier state is saved, and “Undo registration” brings it back.",
                Details = { (before == null ? "NEW      " : "REPLACE  ") + hub.LinkFile, "CONTENT  " + hub.PackageSimdef, before == null ? "BEFORE   not registered" : "BEFORE   " + before, "SAVE     " + SimHubUndoFile } },
                () =>
                {
                    RequireSimHubClosed(hub);
                    RefuseLinks(hub.LinkFile);
                    if (hub.Registered != before) throw new ManagerException("The registration changed in the meantime.");
                    Util.WriteOwn(SimHubUndoFile, Util.ToJson(new SimHubUndo { Before = before, Written = hub.PackageSimdef }));
                    Directory.CreateDirectory(Path.GetDirectoryName(hub.LinkFile));
                    Util.WriteOwn(hub.LinkFile, hub.PackageSimdef);
                    return Task.CompletedTask;
                }).ConfigureAwait(false);
        }

        public async Task<bool> UndoSimHub(SimHub hub, int number = 1, int of = 1)
        {
            var undo = SimHubUndoPoint(hub) ?? throw new ManagerException("There is nothing to undo: the present registration was not written by the Mod Manager.");
            RequireSimHubClosed(hub);
            return await Step(new StepInfo { Task = "Undo the SimHub registration", Number = number, Of = of, Title = undo.Before == null ? "Remove the registration from SimHub" : "Put the earlier registration back",
                What = undo.Before == null ? "Deletes the one file that the Mod Manager wrote into SimHub's folder." : "Writes the earlier path back into the one file in SimHub's folder. The Mod Manager did not check that file; continue only if you know the path below.",
                Why = "SimHub is then as it was before. This file is outside the game folder.",
                Details = { (undo.Before == null ? "REMOVE   " : "REPLACE  ") + hub.LinkFile, undo.Before == null ? "BEFORE   " + undo.Written : "CONTENT  " + undo.Before } },
                () =>
                {
                    RequireSimHubClosed(hub);
                    RefuseLinks(hub.LinkFile);
                    if (hub.Registered != undo.Written) throw new ManagerException("The registration changed in the meantime.");
                    if (undo.Before == null) File.Delete(hub.LinkFile); else Util.WriteOwn(hub.LinkFile, undo.Before);
                    File.Delete(SimHubUndoFile);
                    return Task.CompletedTask;
                }).ConfigureAwait(false);
        }

        /// <summary>First start outside the game folder: put the program where all its files will be.</summary>
        public async Task<bool> PlaceManager(string exePath)
        {
            const string task = "Set up the Mod Manager";
            var set = new ChangeSet(game);
            set.Write(Package.ManagerExe, File.ReadAllBytes(exePath));
            var step = new StepInfo { Task = task, Number = 1, Of = 1, Title = "Copy the Mod Manager into the game folder", Details = set.Describe(),
                What = "Creates the folder ModManager in the game folder, copies this program there and starts it from there.",
                Why = "Its settings, backups, activity log and installation report are all kept in that folder. Nothing is installed anywhere else; delete the folder to remove the manager." };
            // the log lives in the folder this step creates: a refusal must not create it
            if (!await consent.Ask(step).ConfigureAwait(false)) return false;
            log.Add(task, step.Title, "accepted", step.What, step.Details);
            await Task.Run(() => { set.SaveRestorePoint("Manager", task); set.Apply(); }).ConfigureAwait(false);
            log.Add(task, step.Title, "done", "Finished.");
            return true;
        }
    }
}
