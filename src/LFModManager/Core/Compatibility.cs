using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LFModManager.Core
{
    /// <summary>
    /// COMPATIBILITY.md in the repository of each mod (for the plugins inside this program: in its own, with their name before the version): a table of mod versions and the game versions they were tested with. It can be extended
    /// after a release, when a newer game was tested. Not signed, so it is only information: nothing is installed, allowed or blocked because of it.
    /// </summary>
    public class Compatibility
    {
        public const string FileName = "COMPATIBILITY.md";
        const int Limit = 64 * 1024, MostRows = 500;
        /// <summary>Mod id -> mod version -> tested game versions.</summary>
        readonly Dictionary<string, Dictionary<Version, List<Version>>> all = new Dictionary<string, Dictionary<Version, List<Version>>>();

        readonly Dictionary<string, Dictionary<Version, string>> notes = new Dictionary<string, Dictionary<Version, string>>();
        /// <summary>What the table says about this version besides the numbers, such as a part that does not work; or null.</summary>
        public string Note(string mod, Version version) => version != null && notes.TryGetValue(mod, out var n) && n.TryGetValue(version, out var text) ? text : null;

        static IEnumerable<ModInfo> Mods => Catalog.Mods;
        /// <summary>"Save Guard (optional)" -> "Save Guard "; nothing for a mod with a repository of its own.</summary>
        static string Before(string id) => Catalog.Mods.FirstOrDefault(m => m.Id == id && m.BuiltInPath != null)?.Name.Split('(')[0].Trim() + " ";
        public static string Address(ModInfo m) => "https://raw.githubusercontent.com/" + m.Repo + "/HEAD/" + FileName;
        public static bool Allowed(string url) => Mods.Any(m => url == Address(m));

        /// <summary>Rows like "| 0.11.1 | 1.0.3, 1.0.4 | any note |". Everything else is text for people.</summary>
        public static Dictionary<Version, List<Version>> Parse(string text, string before = "") => Parse(text, before, null);

        static Dictionary<Version, List<Version>> Parse(string text, string before, Dictionary<Version, string> notes)
        {
            var found = new Dictionary<Version, List<Version>>();
            foreach (var line in (text ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("|")))
            {
                var cells = line.Split('|').Select(c => c.Trim()).ToArray();
                if (cells.Length < 3 || found.Count >= MostRows) continue;
                if (!cells[1].StartsWith(before, StringComparison.OrdinalIgnoreCase)) continue;
                cells[1] = cells[1].Substring(before.Length).Trim();
                var name = cells[1].StartsWith("v", StringComparison.OrdinalIgnoreCase) ? cells[1].Substring(1) : cells[1];
                var games = GameSupport.Parse(cells[2]);
                if (name.Length > 0 && name.All(c => c == '.' || c >= '0' && c <= '9') && Util.ParseVersion(name) is Version v)
                {
                    if (games.Count > 0) found[v] = found.TryGetValue(v, out var before_) ? before_.Concat(games).Distinct().OrderBy(x => x).ToList() : games; // two rows for one version
                    if (notes != null && cells.Length > 3 && notes.Count < MostRows && Util.Clean(cells[3], 200) is string note) notes[v] = note; // also when it works with no version
                }
            }
            return found;
        }

        /// <summary>What the last check for updates brought.</summary>
        public static Compatibility Load(Game game)
        {
            var c = new Compatibility();
            try
            {
                var file = game.Resolve(Game.DataName + "/compatibility.json");
                if (File.Exists(file) && new FileInfo(file).Length < 16 * 1024 * 1024) // all tables at their limit, escaped
                    foreach (var t in Util.FromJson<Dictionary<string, string>>(File.ReadAllText(file)) ?? new Dictionary<string, string>())
                        try { c.all[t.Key] = Parse(t.Value, Before(t.Key).TrimStart(), c.notes[t.Key] = new Dictionary<Version, string>()); } catch (Exception) { /* the others still count */ }
            }
            catch (Exception) { /* damaged or locked: as if nothing was asked yet */ }
            return c;
        }

        /// <summary>Asks GitHub for the tables of all mods and keeps them. One that cannot be read keeps its older answer.</summary>
        public static async Task Update(Game game, IDownloader web)
        {
            var answers = await Task.WhenAll(Mods.Select(async m =>
            {
                try { var data = await GitHub.InTime(stop => web.Get(Address(m), Limit, null, stop)).ConfigureAwait(false); return new { m.Id, Text = data == null ? null : Encoding.UTF8.GetString(data) }; }
                catch (Exception) { return new { m.Id, Text = (string)null }; } // not important enough for a warning
            })).ConfigureAwait(false);
            if (answers.All(a => a.Text == null)) return;
            try
            {
                var file = game.Resolve(Game.DataName + "/compatibility.json");
                Dictionary<string, string> kept = null;
                try { if (File.Exists(file)) kept = Util.FromJson<Dictionary<string, string>>(File.ReadAllText(file)); } catch (Exception) { }
                kept = kept ?? new Dictionary<string, string>();
                foreach (var a in answers.Where(a => a.Text != null)) kept[a.Id] = a.Text;
                Directory.CreateDirectory(game.Data);
                Util.WriteOwn(file, Util.ToJson(kept));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ManagerException) { }
        }

        /// <summary>The table together with what is known already, such as the signed list in the package.</summary>
        public List<Version> With(string mod, Version version, IEnumerable<Version> known) =>
            (version != null && all.TryGetValue(mod, out var table) && table.TryGetValue(version, out var games) ? known.Concat(games) : known).Distinct().OrderBy(v => v).ToList();

        /// <summary>For a release that is not downloaded yet.</summary>
        public List<Version> Of(string mod, Version version) => With(mod, version, KnownReleases.BuiltIn.GameVersions(mod, version));
    }
}
