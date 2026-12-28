using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace LFModManager.Core
{
    /// <summary>What BepInEx\LogOutput.log says about the last start of the game. Only reads.</summary>
    public class LastRun
    {
        public const string LogPath = "BepInEx/LogOutput.log";
        const int MostText = 32 * 1024 * 1024;
        static readonly Regex Line = new Regex(@"^\[(?<level>\w+)\s*:\s*(?<source>[^\]]*)\] ?(?<text>.*)$", RegexOptions.None, TimeSpan.FromSeconds(1));

        /// <summary>When the log was last written: about the end of that game.</summary>
        public DateTime Time;
        public bool Complete;
        public int Loaded;
        /// <summary>Mods that BepInEx could not load, with the reason.</summary>
        public List<string> Failed = new List<string>();
        /// <summary>Who reported errors while the game ran -> how many.</summary>
        public SortedDictionary<string, int> Errors = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public bool Fine => Complete && Failed.Count == 0;

        /// <summary>Null = there is no log, or it cannot be read.</summary>
        public static LastRun Read(Game game)
        {
            try
            {
                var file = game.Resolve(LogPath);
                if (!File.Exists(file)) return null;
                using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) // the game may have it open
                using (var r = new StreamReader(f)) return Parse(r, File.GetLastWriteTime(file));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ManagerException) { return null; }
        }

        public static LastRun Parse(TextReader log, DateTime time)
        {
            var run = new LastRun { Time = time };
            int size = 0, loading = 0;
            for (string l; (l = log.ReadLine()) != null && (size += l.Length) < MostText;)
            {
                if (l.Length > 2000) l = l.Substring(0, 2000);
                Match m;
                try { m = Line.Match(l); } catch (RegexMatchTimeoutException) { continue; }
                if (!m.Success) continue;
                var level = m.Groups["level"].Value;
                var source = m.Groups["source"].Value.Trim();
                var text = m.Groups["text"].Value;
                if (source == "BepInEx")
                {
                    if (text == "Preloader started") { run = new LastRun { Time = time }; loading = 0; } // BepInEx can be set to keep the logs of earlier starts
                    else if (text == "Chainloader startup complete") run.Complete = true;
                    else if (text.StartsWith("Loading [")) loading++;
                    var failed = level != "Error" && level != "Fatal" ? null : Regex.Match(text, @"^(?<load>Error loading|Could not load) \[(?<name>.+?)\](?<why>.*)$");
                    if (failed?.Success == true)
                    {
                        if (failed.Groups["load"].Value == "Error loading") loading--; // it was announced before
                        if (run.Failed.Count < 50) run.Failed.Add((Util.Clean(failed.Groups["name"].Value) ?? "?") + ": " + (Util.Clean(failed.Groups["why"].Value.TrimStart(' ', ':')) ?? "error"));
                        run.Loaded = Math.Max(0, loading);
                        continue;
                    }
                }
                run.Loaded = Math.Max(0, loading);
                if (level != "Error" && level != "Fatal") continue;
                source = Util.Clean(source) ?? "?";
                if (run.Errors.ContainsKey(source) || run.Errors.Count < 50) run.Errors[source] = (run.Errors.TryGetValue(source, out var n) ? n : 0) + 1;
            }
            return run;
        }

        static string Mods(int n) => n + (n == 1 ? " mod" : " mods");

        /// <param name="started">When the manager last started the game with mods, or null.</param>
        /// <param name="clean">When the manager last started the game without mods, if that was the last start, or null.</param>
        public static string Text(LastRun run, DateTime? started, DateTime? clean = null)
        {
            if (clean != null) return "Last start without mods: " + Show(clean.Value) + "."
                + (run != null && run.Time >= clean.Value ? " BepInEx has run since then. If you did not start the game in another way, it restarted itself with mods." : "") + "\n" + Text(run, null);
            if (Missed(run, started)) return "⚠ BepInEx did not start with the game on " + Show(started.Value) + ". Look whether your antivirus removed winhttp.dll.";
            if (run == null) return "The game has not run with BepInEx yet.";
            var lines = new List<string> { "Last run with BepInEx (" + Show(run.Time) + "): " + Mods(run.Loaded) + " loaded" + (run.Complete ? "." : ", but loading did not finish.") };
            foreach (var f in run.Failed.Take(5)) lines.Add("⚠ Not loaded: " + f);
            if (run.Failed.Count > 5) lines.Add("… and " + (run.Failed.Count - 5) + " more");
            lines.Add(run.Errors.Count == 0 ? (run.Failed.Count == 0 ? "No errors in the log." : "") : "Errors in the log: " + string.Join(", ", run.Errors.OrderByDescending(e => e.Value).Take(5).Select(e => e.Key + " (" + e.Value + ")")) + ". They do not always matter.");
            return string.Join("\n", lines.Where(l => l != ""));
        }

        /// <summary>The manager started the game, but BepInEx has written nothing since.</summary>
        public static bool Missed(LastRun run, DateTime? started) => started != null && (run == null || run.Time < started.Value);

        /// <summary>BepInEx can be told to write no log; then its absence says nothing.</summary>
        public static bool LogOff(Game game)
        {
            try
            {
                var section = "";
                foreach (var l in File.ReadLines(game.Resolve("BepInEx/config/BepInEx.cfg")).Select(x => x.Trim()))
                    if (l.StartsWith("[")) section = l;
                    else if (section.Equals("[Logging.Disk]", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(l, @"^Enabled\s*=\s*false$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ManagerException) { }
            return false;
        }

        static string Show(DateTime t) => t.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
    }
}
