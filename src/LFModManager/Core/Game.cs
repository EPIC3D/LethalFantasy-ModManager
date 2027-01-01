using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace LFModManager.Core
{
    /// <summary>The game folder. Every write of the manager goes through <see cref="Resolve"/>.</summary>
    public class Game
    {
        public const string Exe = "LethalFantasy.exe";
        /// <summary>Tells the loader of BepInEx (Doorstop) to stay off for this one start. No file is changed.</summary>
        public const string WithoutMods = "--doorstop-enabled false";
        public const string DataName = "ModManager";
        public string Root { get; }
        public string Data => Path.Combine(Root, DataName);

        public Game(string root)
        {
            var problem = Problem(root);
            if (problem != null) throw new ManagerException(problem);
            Root = Path.GetFullPath(root);
            if (Root != Path.GetPathRoot(Root)) Root = Root.TrimEnd('\\', '/'); // a drive letter alone would mean another folder
        }

        /// <summary>Why this folder is not a usable game folder, or null if it is.</summary>
        public static string Problem(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return "The folder does not exist.";
            if (!File.Exists(Path.Combine(folder, Exe))) return Exe + " is not in this folder.";
            if (!Directory.Exists(Path.Combine(folder, "LethalFantasy_Data"))) return "The LethalFantasy_Data folder is missing next to " + Exe + ".";
            if (!Directory.Exists(Path.Combine(folder, "MonoBleedingEdge"))) return "This version of the game cannot run BepInEx 5 (no MonoBleedingEdge folder).";
            return null;
        }

        /// <summary>Names that Windows does not allow for files, such as aux.txt.</summary>
        public static bool IsReserved(string name) => Reserved.IsMatch(name);
        static readonly Regex Reserved = new Regex(@"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)", RegexOptions.IgnoreCase);

        /// <summary>Full path of a file in the game folder. Refuses everything that would end up outside it.</summary>
        public string Resolve(string relative)
        {
            var parts = (relative ?? "").Replace('\\', '/').Split('/');
            foreach (var p in parts)
                if (p.Length == 0 || p == "." || p == ".." || p.EndsWith(".") || p.EndsWith(" ")
                    || p.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || Reserved.IsMatch(p))
                    throw new ManagerException("Unsafe file path refused: " + relative);
            var path = Root;
            foreach (var p in parts)
            {
                path = Path.Combine(path, p);
                // a link inside the game folder could lead outside of it
                if ((File.Exists(path) || Directory.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new ManagerException("This path is a link to another place, refused: " + path);
            }
            return path;
        }

        public string Relative(string full) => full.Substring(Root.EndsWith("\\") ? Root.Length : Root.Length + 1).Replace('\\', '/');

        /// <summary>Files below a folder of the game; links are not followed but added to <paramref name="links"/>.</summary>
        public IEnumerable<string> Files(string relativeFolder, List<string> links = null)
        {
            var todo = new Stack<string>();
            todo.Push(Path.Combine(Root, relativeFolder.Replace('/', '\\')));
            while (todo.Count > 0)
            {
                var dir = new DirectoryInfo(todo.Pop());
                if (!dir.Exists) continue;
                foreach (var f in dir.GetFiles()) yield return f.FullName;
                foreach (var d in dir.GetDirectories()) if ((d.Attributes & FileAttributes.ReparsePoint) == 0) todo.Push(d.FullName); else links?.Add(d.FullName);
            }
        }

        public static bool IsRunning()
        {
            var found = Process.GetProcessesByName("LethalFantasy");
            foreach (var p in found) p.Dispose();
            return found.Length > 0;
        }

        /// <summary>The game folder this program lies in, or null.</summary>
        public static string Around(string exeFolder)
        {
            for (var d = new DirectoryInfo(exeFolder); d != null; d = d.Parent)
                if (Problem(d.FullName) == null) return d.FullName;
            return null;
        }

        /// <summary>Is this the folder ModManager directly in the game folder? The program can also lie deeper, when the download was unzipped into a folder of its own there.</summary>
        public static bool IsPlace(string root, string exeFolder) =>
            string.Equals(Path.GetFullPath(exeFolder).TrimEnd('\\', '/'), Path.Combine(Path.GetFullPath(root), DataName), StringComparison.OrdinalIgnoreCase);

        /// <summary>The usual places that exist here. Shown to the user before <see cref="Search"/> looks into them.</summary>
        public static List<string> SearchPlaces()
        {
            var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var starts = new List<string> { Path.Combine(user, "Downloads"), Path.Combine(user, "Games"),
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
            foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
            {
                starts.Add(drive.Name);
                starts.Add(Path.Combine(drive.Name, "Games"));
                starts.Add(Path.Combine(drive.Name, "SteamLibrary", "steamapps", "common"));
                starts.Add(Path.Combine(drive.Name, "Program Files (x86)", "Steam", "steamapps", "common"));
            }
            return starts.Where(s => s.Length > 0 && Directory.Exists(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Looks (read only) in these places, two folders deep. Only after the user agreed.</summary>
        public static List<string> Search(IEnumerable<string> places)
        {
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in places) Look(s, 2, found);
            return found.OrderByDescending(f => File.GetLastWriteTime(Path.Combine(f, Exe))).ToList();
        }

        static void Look(string folder, int depth, HashSet<string> found)
        {
            try
            {
                if (Problem(folder) == null) { found.Add(folder); return; }
                if (depth == 0) return;
                foreach (var d in new DirectoryInfo(folder).GetDirectories())
                    if ((d.Attributes & (FileAttributes.ReparsePoint | FileAttributes.System)) == 0) Look(d.FullName, depth - 1, found);
            }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }
    }
}
