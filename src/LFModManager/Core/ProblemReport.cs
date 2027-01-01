using System;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LFModManager.Core
{
    /// <summary>A short text for a bug report. It is only shown and copied: the manager sends nothing. Names of folders and of the user are left out.</summary>
    public static class ProblemReport
    {
        public static string Text(ScanResult scan, LastRun run, Game game)
        {
            var s = new StringBuilder();
            s.AppendLine("LethalFantasy " + GameSupport.Show(scan.GameVersion, scan.OtherBuildOf) + ", Mod Manager " + Util.Show(typeof(ProblemReport).Assembly.GetName().Version));
            if (scan.Problem != null) return Private(s.AppendLine("The game folder could not be checked: " + scan.Problem).ToString(), game.Root, Environment.UserName);
            s.AppendLine("BepInEx: " + scan.BepInExText + (scan.BepInExOff == null ? "" : ", turned off: " + scan.BepInExOff));
            s.AppendLine(run == null ? "Last run: no log" : "Last run: " + run.Time.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) + ", " + run.Loaded + " loaded" + (run.Complete ? "" : ", loading did not finish"));
            s.AppendLine().AppendLine("Mods:");
            foreach (var i in scan.Installed)
            {
                var problems = run?.ProblemsOf(i, game);
                s.AppendLine("- " + i.Name + " " + Util.Show(i.Version) + (i.Disabled ? " (off)" : "") + (i.Proven ? "" : " (" + i.TrustText + ")")
                    + (i.Disabled ? "" : i.LogName == null ? "" : problems == null ? (run?.Complete == false && run.Versions.ContainsKey(i.LogName) ? ": began to load, loading did not finish" : ": not known from the last log") : problems.Count == 0 ? ": no problem in the log" : ": " + problems.Count + (problems.Count == 1 ? " problem" : " problems")));
                foreach (var p in problems ?? Enumerable.Empty<string>()) s.AppendLine("    " + p);
            }
            if (run?.Failed.Count > 0) { s.AppendLine().AppendLine("Not loaded:"); foreach (var f in run.Failed) s.AppendLine("- " + f); }
            return Private(s.ToString(), game.Root, Environment.UserName);
        }

        /// <summary>A path on a drive, in the network or as file: address; it ends at a quote or at the end of the line, because folders may have spaces.</summary>
        static readonly Regex AnyPath = new Regex(@"(?:file:[\\/]*)?(?:(?<![A-Za-z])[A-Za-z]:[\\/]|(?<![\w>:\\/])\\\\(?=[^\\/\s]))[^""'<>|\r\n]*", RegexOptions.IgnoreCase);

        /// <summary>Only the name of a file stays of a path, and what lies inside the game folder.</summary>
        public static string Private(string text, string root, string user)
        {
            var parts = (root ?? "").Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries).Select(x => Regex.Escape(x).Replace("\\ ", "(?: |%20)")).ToArray();
            if (parts.Length > 1) text = Regex.Replace(text, @"(?:file:[\\/]*)?" + string.Join(@"[\\/]+", parts) + @"(?=[\\/""'\s]|$)", "<game>", RegexOptions.IgnoreCase | RegexOptions.Multiline);
            text = AnyPath.Replace(text, m =>
            {
                var last = m.Value.Substring(m.Value.LastIndexOfAny(new[] { '\\', '/' }) + 1);
                return Regex.IsMatch(last, @"^[^.]*\.[A-Za-z0-9]{1,6}(?![A-Za-z0-9])") ? @"<path>\" + last : "<path>"; // without an ending it may be a folder, or cut off
            });
            return string.IsNullOrEmpty(user) || user.Length < 3 ? text : Regex.Replace(text, @"(?<!\w)" + Regex.Escape(user) + @"(?!\w)", "<user>", RegexOptions.IgnoreCase);
        }
    }
}
