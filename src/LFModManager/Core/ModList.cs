using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace LFModManager.Core
{
    /// <summary>
    /// News only: mods of the maintainer that this version does not know yet. The list is not signed, so nothing is ever installed because of it;
    /// it can only show a short text and a page of the maintainer on GitHub.
    /// </summary>
    public class NewMod
    {
        public const string ListUrl = "https://raw.githubusercontent.com/EPIC3D/Lethal-Fantasy-Projects/main/mods.json";
        const int Most = 20;
        static readonly Regex OwnRepo = new Regex(@"^EPIC3D/[A-Za-z0-9_\-][A-Za-z0-9._\-]{0,99}\z");

        public string Name, Description, Repo;
        public string Page => "https://github.com/" + Repo;

        /// <summary>The mods in the list that are not in the catalog. Entries that are not right are left out.</summary>
        public static List<NewMod> Parse(string json)
        {
            var found = new List<NewMod>();
            if (!(Util.FromJson((json ?? "").TrimStart('\uFEFF')) is Dictionary<string, object> root) || !root.TryGetValue("mods", out var list) || !(list is object[] entries)) return found;
            foreach (var e in entries.OfType<Dictionary<string, object>>())
            {
                string Get(string key, int most) => e.TryGetValue(key, out var v) && v is string s ? Util.Clean(s, most) : null;
                var repo = e.TryGetValue("repo", out var r) ? r as string : null;
                var name = Get("name", 40);
                if (name == null || repo == null || !OwnRepo.IsMatch(repo) || found.Count >= Most) continue;
                bool Same(string other) => repo.Equals(other, StringComparison.OrdinalIgnoreCase);
                if (Same(Catalog.ManagerRepo) || Same(Catalog.VoiceCrucibleRepo) || Catalog.Mods.Any(m => Same(m.Repo)) || found.Any(f => Same(f.Repo))) continue;
                found.Add(new NewMod { Name = name, Description = Get("description", 200) ?? "", Repo = repo });
            }
            return found;
        }

        /// <summary>Null = there is no list or it cannot be read; not important enough for a warning.</summary>
        public static async Task<List<NewMod>> Latest(IDownloader web)
        {
            try
            {
                var data = await GitHub.InTime(stop => web.Get(ListUrl, 64 * 1024, null, stop)).ConfigureAwait(false);
                return data == null ? null : Parse(Encoding.UTF8.GetString(data));
            }
            catch (Exception) { return null; }
        }
    }
}
