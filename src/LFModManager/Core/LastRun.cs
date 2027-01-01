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

        /// <summary>Mods that BepInEx began to load or refused -> the version.</summary>
        public Dictionary<string, string> Versions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Name in the log -> different lines that say something of this mod does not work.</summary>
        public Dictionary<string, List<string>> Problems = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        /// <summary>What .NET and Harmony say when a mod looks for something this version of the game does not have. Mods often report it as a mere warning.</summary>
        static readonly Regex Misfit = new Regex(@"Missing(Field|Method|Member)Exception|TypeLoadException|Undefined target method|Patching exception in method", RegexOptions.None, TimeSpan.FromSeconds(1));

        void Problem(string name, string text)
        {
            if (!Problems.TryGetValue(name, out var list)) { if (Problems.Count >= 200) return; Problems[name] = list = new List<string>(); }
            text = Util.Clean(text, 400) ?? "error";
            if (list.Count < 20 && !list.Contains(text)) list.Add(text);
        }

        /// <summary>BepInEx begins its log with the time of the game's exe, written as on that computer: the numbers in it. Null = not there.</summary>
        List<int> exeTime;
        /// <summary>Another exe than in that run, whatever its file time: the game was updated since.</summary>
        bool OtherExe(DateTime t) => exeTime?.Count >= 6 && !new[] { t.Month, t.Day, t.Minute, t.Second }.All(exeTime.Contains);

        /// <summary>
        /// What the last run says about this mod: empty = it ran and the log shows no problem, null = nothing is known, because
        /// this version of it has not run yet with the game that is here now. No problem in the log is no proof that everything works.
        /// </summary>
        public List<string> ProblemsOf(InstalledMod mod, Game game)
        {
            if (mod?.LogName == null || mod.Disabled || !Versions.TryGetValue(mod.LogName, out var version) || Util.ParseVersion(version) is Version v && mod.Version != null && Util.Show(v) != Util.Show(mod.Version)) return null;
            try
            {
                foreach (var f in mod.Files.Keys.Concat(new[] { Game.Exe }).Select(game.Resolve))
                    if (File.GetLastWriteTime(f) > Time || File.GetCreationTime(f) > Time) return null; // newer than that run
                if (OtherExe(File.GetLastWriteTime(game.Resolve(Game.Exe)))) return null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ManagerException) { return null; }
            if (Problems.TryGetValue(mod.LogName, out var found)) return found;
            return Complete ? new List<string>() : null;
        }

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
            string current = null; // the mod that is being loaded
            List<int> built = null;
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
                    if (Regex.Match(text, @"^BepInEx [0-9.]+\S* - .*\((?<built>[^()]*)\)$") is Match first && first.Success) built = Regex.Matches(first.Groups["built"].Value, "[0-9]{1,4}").Cast<Match>().Select(x => int.Parse(x.Value)).ToList();
                    if (text == "Preloader started") { run = new LastRun { Time = time, exeTime = built }; loading = 0; current = null; } // BepInEx can be set to keep the logs of earlier starts
                    else if (text == "Chainloader startup complete") { run.Complete = true; current = null; }
                    else if (text.StartsWith("Loading [")) { loading++; current = run.Announce(text.Substring(9).TrimEnd(']')); }
                    var failed = level != "Error" && level != "Fatal" ? null : Regex.Match(text, @"^(?<load>Error loading|Could not load) \[(?<name>.+?)\](?<why>.*)$");
                    if (failed?.Success == true)
                    {
                        if (failed.Groups["load"].Value == "Error loading") loading--; // it was announced before
                        if (run.Failed.Count < 50) run.Failed.Add((Util.Clean(failed.Groups["name"].Value) ?? "?") + ": " + (Util.Clean(failed.Groups["why"].Value.TrimStart(' ', ':')) ?? "error"));
                        var name = run.Announce(failed.Groups["name"].Value);
                        if (name != null) run.Problem(name, "Not loaded: " + failed.Groups["why"].Value.TrimStart(' ', ':'));
                        run.Loaded = Math.Max(0, loading);
                        continue;
                    }
                }
                run.Loaded = Math.Max(0, loading);
                if (source == "HarmonyX" && current != null && (level != "Warning" ? level == "Error" || level == "Fatal" : Regex.IsMatch(text, @"^AccessTools\.Declared[A-Za-z]+: Could not find"))) run.Problem(current, text); // a patch without its target, or one that failed
                else if (source != "BepInEx" && (level == "Error" || level == "Fatal" || level == "Warning" && IsMisfit(text))) run.Problem(source, text);
                if (level != "Error" && level != "Fatal") continue;
                source = Util.Clean(source) ?? "?";
                if (run.Errors.ContainsKey(source) || run.Errors.Count < 50) run.Errors[source] = (run.Errors.TryGetValue(source, out var n) ? n : 0) + 1;
            }
            return run;
        }

        static bool IsMisfit(string text) { try { return Misfit.IsMatch(text); } catch (RegexMatchTimeoutException) { return false; } }

        /// <summary>"Name 1.0.0" -> keeps both, returns the name.</summary>
        string Announce(string text)
        {
            var at = text.LastIndexOf(' ');
            if (at < 1 || Versions.Count >= 1000) return null;
            Versions[text.Substring(0, at)] = text.Substring(at + 1);
            return text.Substring(0, at);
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
            var partly = run.Problems.Where(p => run.Versions.ContainsKey(p.Key) && !p.Value.All(t => t.StartsWith("Not loaded: "))).Select(p => Util.Clean(p.Key) ?? "?").ToList();
            if (partly.Count > 0) lines.Add("⚠ Not everything worked: " + string.Join(", ", partly.Take(10)) + ".");
            lines.Add(run.Errors.Count == 0 ? (run.Failed.Count == 0 && partly.Count == 0 ? "No errors in the log." : "") : "Errors in the log: " + string.Join(", ", run.Errors.OrderByDescending(e => e.Value).Take(5).Select(e => e.Key + " (" + e.Value + ")")) + ". They do not always matter.");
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
