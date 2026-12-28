using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace LFModManager.Core
{
    /// <summary>
    /// The game has one save file and overwrites it. This copies it into ModManager\saves before the game starts, if the user wants it.
    /// The save of the game is only read, never changed; copies are never deleted.
    /// </summary>
    public static class SaveBackup
    {
        public const string Folder = Game.DataName + "/saves";
        const string Prefix = "kiri_save ";

        [DllImport("shell32.dll", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

        /// <summary>The save file of the game: AppData\LocalLow\LadyAlice\LethalFantasy\kiri_save.json. All versions of the game share it.</summary>
        public static string Source()
        {
            var result = SHGetKnownFolderPath(new Guid("A520A1A4-1780-4FF6-BD18-167343C5AF16"), 0, IntPtr.Zero, out var p);
            try { return result == 0 ? Path.Combine(Marshal.PtrToStringUni(p), "LadyAlice", "LethalFantasy", "kiri_save.json") : null; }
            finally { Marshal.FreeCoTaskMem(p); }
        }

        /// <summary>Copies the save. Returns the new file, or null if there is no save or the newest copy is the same.</summary>
        public static string Make(Game game, string source)
        {
            if (source == null || !File.Exists(source)) return null;
            byte[] data;
            using (var f = File.OpenRead(source)) data = Util.ReadAll(f, 64 * 1024 * 1024);
            var hash = Util.Sha256(data);
            var folder = game.Resolve(Folder);
            Directory.CreateDirectory(folder);
            var newest = Directory.GetFiles(folder, Prefix + "*.json").OrderBy(x => x, StringComparer.Ordinal).LastOrDefault();
            if (newest != null && Util.Sha256(File.ReadAllBytes(newest)) == hash) return null;
            var name = Folder + "/" + Prefix + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff", System.Globalization.CultureInfo.InvariantCulture) + ".json";
            using (var f = new FileStream(game.Resolve(name), FileMode.CreateNew)) f.Write(data, 0, data.Length); // never overwrites
            if (Util.Sha256(File.ReadAllBytes(game.Resolve(name))) != hash) throw new ManagerException("The copy of the saved game could not be verified.");
            new ActivityLog(game).Add("Start game", "Back up the saved game", "done", "Copied the save of the game before the start. You turned this on; the original was only read.",
                new[] { "READ     " + source, "CREATE   " + name.Replace('/', '\\'), "SHA-256  " + hash });
            return name;
        }
    }
}
