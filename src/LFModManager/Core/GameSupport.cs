using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace LFModManager.Core
{
    /// <summary>
    /// The version of the game, and the versions a mod was tested with. Only information: a mismatch is no security problem, so nothing is blocked.
    /// </summary>
    public static class GameSupport
    {
        /// <summary>A mod package may hold one such file, for example "1.0.2, 1.0.3". The signature of the package covers it.</summary>
        public const string FileName = "game-versions.txt";
        static readonly Regex Plain = new Regex(@"^\d{1,4}\.\d{1,4}(\.\d{1,4})?$");
        static readonly Regex Like = new Regex(@"^v?\d{1,4}\.\d{1,4}[A-Za-z0-9._ \-]*$");

        /// <summary>Versions from such a text; empty if anything in it is not a version.</summary>
        public static List<Version> Parse(string text)
        {
            var words = (text ?? "").TrimStart('\uFEFF').Split('\n').Where(l => !l.TrimStart().StartsWith("#")).SelectMany(l => l.Split(',', ' ', '\t', '\r')).Where(w => w.Length > 0).ToList();
            return words.Count > 100 || !words.All(Plain.IsMatch) ? new List<Version>() : words.Select(w => Same(new Version(w))).Distinct().OrderBy(v => v).ToList();
        }

        public static List<Version> Of(IDictionary<string, byte[]> package)
        {
            var found = package.Where(f => f.Key.Split('/').Last().Equals(FileName, StringComparison.OrdinalIgnoreCase)).ToList();
            return found.Count == 1 && found[0].Value.Length <= 4096 ? Parse(Encoding.UTF8.GetString(found[0].Value)) : new List<Version>();
        }

        static Version Same(Version v) => new Version(v.Major, v.Minor, Math.Max(0, v.Build));

        /// <summary>
        /// The version from the player settings of the game (read only), or null. Unity stores texts as length + characters;
        /// the version of the game is the last plain version among the settings at the start of the file.
        /// </summary>
        public static Version Installed(Game game)
        {
            try
            {
                var data = new byte[8192];
                int size = 0;
                using (var f = File.OpenRead(game.Resolve("LethalFantasy_Data/globalgamemanagers")))
                    for (int n; size < data.Length && (n = f.Read(data, size, data.Length - size)) > 0;) size += n;
                Version last = null;
                for (int i = 0; i + 4 < size; i += 4)
                {
                    int length = BitConverter.ToInt32(data, i);
                    if (length < 3 || length > 14 || i + 4 + length > size) continue;
                    var text = Encoding.ASCII.GetString(data, i + 4, length);
                    if (Like.IsMatch(text)) last = Plain.IsMatch(text) ? Same(new Version(text)) : null; // 1.0.4b: rather unknown than wrong
                }
                return last;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ManagerException) { return null; }
        }

        /// <summary>The file of the game's developer that the game itself asks for its newest version.</summary>
        public const string LatestUrl = "https://raw.githubusercontent.com/ladyalicer18/LethalFantasyVersionChecker/refs/heads/main/version.json";

        /// <summary>Newest version of the game, or null if it cannot be found out. Only shown; nothing is downloaded because of it.</summary>
        public static async Task<Version> Latest(IDownloader web)
        {
            try
            {
                var data = await GitHub.InTime(stop => web.Get(LatestUrl, 4096, null, stop)).ConfigureAwait(false);
                var json = data == null ? null : Util.FromJson(Encoding.UTF8.GetString(data)) as Dictionary<string, object>;
                return json != null && json.TryGetValue("version", out var v) && v is string s && Plain.IsMatch(s) ? Same(new Version(s)) : null;
            }
            catch (Exception) { return null; } // not important enough to stop the search for updates
        }

        public static string Show(Version v) => v == null ? "unknown" : v.ToString(3);

        /// <summary>True = tested, false = not tested with this version, null = not known.</summary>
        public static bool? Tested(List<Version> with, Version game) => game == null || with == null || with.Count == 0 ? (bool?)null : with.Contains(Same(game));

        public static string Text(List<Version> with, Version game)
        {
            var tested = Tested(with, game);
            return tested == true ? "✔ Tested with your game version (" + Show(game) + ")"
                : tested == false ? "⚠ Tested with game version " + string.Join(", ", with.Select(Show)) + ", you have " + Show(game) + ": it may not work"
                : game == null ? "Your game version could not be read" : "Not known whether it was tested with your game version (" + Show(game) + ")";
        }
    }
}
