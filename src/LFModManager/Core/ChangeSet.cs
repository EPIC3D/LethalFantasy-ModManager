using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LFModManager.Core
{
    public class BackupEntry { public string Path { get; set; } public string Sha256 { get; set; } /* null = the file did not exist */
        /// <summary>Name of the copy when its usual path would be too long for Windows, else null.</summary>
        public string Copy { get; set; } }
    public class BackupInfo
    {
        public string Subject { get; set; }
        public string Task { get; set; }
        public string Time { get; set; }
        public bool Applied { get; set; }
        public List<BackupEntry> Entries { get; set; } = new List<BackupEntry>();
        /// <summary>backup.json cannot be read.</summary>
        [System.Web.Script.Serialization.ScriptIgnore] public bool Damaged;
    }

    /// <summary>A set of file changes inside the game folder. Restore point first; all changes succeed or none stay.</summary>
    public class ChangeSet
    {
        readonly Game game;
        readonly SortedDictionary<string, byte[]> changes = new SortedDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase); // null = remove
        string backupFolder;
        BackupInfo backup;
        public ChangeSet(Game game) => this.game = game;

        readonly Dictionary<string, string> expected = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public void Write(string relative, byte[] content) { game.Resolve(relative); changes[relative] = content; }
        /// <summary>The same, but only if the present file still has this SHA-256 when the user has accepted.</summary>
        public void Write(string relative, byte[] content, string presentSha256) { Write(relative, content); expected[relative] = presentSha256; }
        public void Remove(string relative) { if (File.Exists(game.Resolve(relative)) && !changes.ContainsKey(relative)) changes[relative] = null; }
        /// <summary>Files that would be written, with their contents.</summary>
        public Dictionary<string, byte[]> Written => changes.Where(c => c.Value != null).ToDictionary(c => c.Key, c => c.Value, StringComparer.OrdinalIgnoreCase);
        public List<string> Removed => changes.Where(c => c.Value == null).Select(c => c.Key).ToList();
        public bool Removes(string relative) => changes.TryGetValue(relative, out var c) && c == null;
        public string BackupFolder => backupFolder;

        public List<string> Describe() => changes.Select(c =>
            (c.Value == null ? "REMOVE   " : File.Exists(game.Resolve(c.Key)) ? "REPLACE  " : "NEW      ") + c.Key.Replace('/', '\\')
            + (c.Value == null ? "" : "   (" + Math.Max(1, c.Value.Length / 1024) + " KB, SHA-256 " + Util.Sha256(c.Value) + ")")).ToList();

        public List<string> DescribeBackup()
        {
            var saved = changes.Keys.Where(k => File.Exists(game.Resolve(k))).Select(k => "SAVE     " + k.Replace('/', '\\')).ToList();
            return saved.Count > 0 ? saved : new List<string> { "No existing file is affected. Only the list of new files is saved, so they can be removed again." };
        }

        /// <summary>Copies the affected files to ModManager\backup\... and checks the copies.</summary>
        public void SaveRestorePoint(string subject, string task)
        {
            var name = Stamp() + "-" + subject;
            backupFolder = Game.DataName + "/backup/" + name;
            backup = new BackupInfo { Subject = subject, Task = task, Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") };
            foreach (var key in changes.Keys)
            {
                var source = game.Resolve(key);
                var entry = new BackupEntry { Path = key };
                if (File.Exists(source))
                {
                    var data = File.ReadAllBytes(source);
                    entry.Sha256 = Util.Sha256(data);
                    if (expected.TryGetValue(key, out var sha) && sha != entry.Sha256) throw new ManagerException("A file changed in the meantime: " + key + ". Nothing was changed.");
                    if (game.Resolve(backupFolder + "/files/" + key).Length > 240) entry.Copy = backup.Entries.Count + ".bin";
                    var copy = game.Resolve(CopyPath(backupFolder, entry));
                    Directory.CreateDirectory(Path.GetDirectoryName(copy));
                    File.WriteAllBytes(copy, data);
                    if (Util.Sha256(File.ReadAllBytes(copy)) != entry.Sha256) throw new ManagerException("The backup could not be verified. Nothing was changed.");
                }
                backup.Entries.Add(entry);
            }
            SaveInfo();
        }

        const string StampFormat = "yyyyMMdd-HHmmss-fff";
        /// <summary>The time, but always later than the newest restore point: the clock may have been set back.</summary>
        string Stamp()
        {
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            var time = DateTime.Now;
            var root = game.Resolve(Game.DataName + "/backup");
            if (Directory.Exists(root))
                foreach (var d in Directory.GetDirectories(root).Select(Path.GetFileName).Where(d => d.Length > StampFormat.Length))
                    if (DateTime.TryParseExact(d.Substring(0, StampFormat.Length), StampFormat, culture, System.Globalization.DateTimeStyles.None, out var t) && t >= time && t.Year < 9999) time = t.AddMilliseconds(1);
            return time.ToString(StampFormat, culture);
        }

        void SaveInfo()
        {
            var file = game.Resolve(backupFolder + "/backup.json");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, Util.ToJson(backup));
        }

        /// <summary>Makes the changes; on any error the restore point is put back.</summary>
        public void Apply(Action<int, int> progress = null)
        {
            if (backup == null) throw new InvalidOperationException("no restore point");
            var touched = new List<string>();
            try
            {
                foreach (var c in changes)
                {
                    progress?.Invoke(touched.Count + 1, changes.Count);
                    var target = game.Resolve(c.Key);
                    var current = File.Exists(target) ? Util.Sha256(File.ReadAllBytes(target)) : null;
                    if (current != backup.Entries.First(e => e.Path == c.Key).Sha256)
                        throw new ManagerException("A file changed in the meantime: " + c.Key);
                    touched.Add(c.Key);
                    Put(target, c.Value);
                }
                backup.Applied = true;
                SaveInfo();
            }
            catch (Exception ex)
            {
                var failed = new List<string>();
                foreach (var key in Enumerable.Reverse(touched))
                    try
                    {
                        var target = game.Resolve(key);
                        var entry = backup.Entries.First(e => e.Path == key);
                        var current = File.Exists(target) ? Util.Sha256(File.ReadAllBytes(target)) : null;
                        if (current != entry.Sha256) Put(target, Saved(game, backupFolder, entry)); // the failed file itself is mostly unchanged
                    }
                    catch (Exception) { failed.Add(key); }
                foreach (var key in touched) RemoveEmptyFolders(Path.GetDirectoryName(game.Resolve(key)));
                var state = failed.Count == 0 ? "All changes were undone."
                    : "These files could not be put back: " + string.Join(", ", failed) + ". Their copies are in " + backupFolder + ".";
                throw new ManagerException("The change failed: " + ex.Message + " " + state, ex);
            }
            foreach (var c in changes.Where(c => c.Value == null)) RemoveEmptyFolders(Path.GetDirectoryName(game.Resolve(c.Key)));
        }

        /// <summary>Writes beside the target, then swaps: a crash never leaves half a file. Works for the running manager too.</summary>
        static void Put(string target, byte[] content)
        {
            var fresh = target + ".lfmm-new";
            var old = target + ".lfmm-old";
            var moved = false;
            var locked = false; // a read-only mark is kept: some players protect their settings with it
            try
            {
                if (content != null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    Delete(fresh); // never written through: it could be a link to a file elsewhere
                    using (var f = new FileStream(fresh, FileMode.CreateNew)) f.Write(content, 0, content.Length);
                    if (Util.Sha256(File.ReadAllBytes(fresh)) != Util.Sha256(content)) throw new IOException("Written file differs: " + target);
                }
                if (File.Exists(target))
                {
                    Delete(old);
                    locked = (File.GetAttributes(target) & FileAttributes.ReadOnly) != 0;
                    File.Move(target, old);
                    moved = true;
                }
                if (content != null) File.Move(fresh, target);
                if (content != null && locked) File.SetAttributes(target, FileAttributes.ReadOnly);
            }
            catch
            {
                if (moved && !File.Exists(target)) File.Move(old, target);
                Delete(fresh);
                throw;
            }
            try { Delete(old); }
            catch (UnauthorizedAccessException) { /* the running manager: removed at the next start */ }
            catch (IOException) { }
        }

        static void Delete(string file)
        {
            if (!File.Exists(file)) return;
            if ((File.GetAttributes(file) & FileAttributes.ReadOnly) != 0) File.SetAttributes(file, FileAttributes.Normal);
            File.Delete(file);
        }

        void RemoveEmptyFolders(string folder)
        {
            var keep = new[] { game.Root, game.Data, Path.Combine(game.Root, "BepInEx"), Path.Combine(game.Root, "BepInEx", "plugins"), Path.Combine(game.Root, "BepInEx", "patchers") };
            while (!keep.Contains(folder, StringComparer.OrdinalIgnoreCase) && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
            {
                try { Directory.Delete(folder); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return; } // open in another program: an empty folder does no harm
                folder = Path.GetDirectoryName(folder);
            }
        }

        static string CopyPath(string folder, BackupEntry e) => folder + "/files/" + (e.Copy ?? e.Path);

        static byte[] Saved(Game game, string folder, BackupEntry e)
        {
            if (e.Sha256 == null) return null;
            var data = File.ReadAllBytes(game.Resolve(CopyPath(folder, e)));
            if (Util.Sha256(data) != e.Sha256) throw new ManagerException("The saved copy of " + e.Path + " was changed – not restored.");
            return data;
        }

        /// <summary>The newest applied restore point of a mod as (folder, info), or null.</summary>
        public static Tuple<string, BackupInfo> Newest(Game game, string subject)
        {
            var root = game.Resolve(Game.DataName + "/backup");
            if (!Directory.Exists(root)) return null;
            foreach (var d in Directory.GetDirectories(root, "*-" + subject).OrderByDescending(d => d, StringComparer.Ordinal))
            {
                var file = Path.Combine(d, "backup.json");
                if (!File.Exists(file)) continue;
                BackupInfo info;
                try { info = Util.FromJson<BackupInfo>(File.ReadAllText(file)); }
                catch (Exception) { info = null; }
                // an older one must not pass for the last change
                if (info?.Entries == null || info.Entries.Any(e => e?.Path == null)) return Tuple.Create(game.Relative(d), new BackupInfo { Subject = subject, Task = "unknown change", Time = "unknown", Damaged = true });
                if (info.Applied && info.Subject == subject) return Tuple.Create(game.Relative(d), info);
            }
            return null;
        }

        public static ChangeSet Restoring(Game game, string folder, BackupInfo info)
        {
            var set = new ChangeSet(game);
            foreach (var e in info.Entries)
                if (e.Sha256 == null) set.Remove(e.Path); else set.Write(e.Path, Saved(game, folder, e));
            return set;
        }

        public bool Empty => changes.Count == 0;
    }
}
