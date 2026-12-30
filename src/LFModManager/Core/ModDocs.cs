using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LFModManager.Core
{
    /// <summary>A text to read: a file of the installed mod, or a page of its GitHub repository.</summary>
    public class ModDoc
    {
        public string Name, Path, Url;
        public string Source => Path != null ? "Installed file: " + Path.Replace('/', '\\') : "From GitHub, not covered by the signature: " + Url;
        public bool IsMarkdown => Name.EndsWith(".md", StringComparison.OrdinalIgnoreCase);
    }

    public static class ModDocs
    {
        const string Raw = "https://raw.githubusercontent.com/";
        public const string BepInExRepo = "BepInEx/BepInEx";
        static readonly string[] Online = { "README.md", "LICENSE", "CHANGELOG.md" };
        static readonly string[] First = { "readme", "license", "licence", "copying", "changelog" };
        const int Limit = 2 * 1024 * 1024;

        /// <summary>The only GitHub pages that may be fetched for reading.</summary>
        public static bool Allowed(string url) => Catalog.Mods.Where(m => m.BuiltInPath == null).Select(m => m.Repo).Concat(new[] { BepInExRepo }).Any(r => Online.Any(f => url == Address(r, f))) || url == Address(Catalog.ManagerRepo, Online[2]);
        static string Address(string repo, string file) => Raw + repo + "/HEAD/" + file;

        public static bool IsReadme(ModDoc d) => d.Name.StartsWith("readme", StringComparison.OrdinalIgnoreCase);
        public static bool IsChangelog(ModDoc d) => d.Name.StartsWith("changelog", StringComparison.OrdinalIgnoreCase);
        public static bool IsLicense(ModDoc d) => new[] { "license", "licence", "copying" }.Any(n => d.Name.StartsWith(n, StringComparison.OrdinalIgnoreCase));

        public static List<ModDoc> Of(Game game, ModInfo mod, InstalledMod installed)
        {
            var folders = new List<string>();
            if (mod?.BuiltInPath != null) folders.Add(Game.DataName);
            else if (installed != null)
            {
                if (mod != null) folders.Add(Game.DataName + "/extras/" + mod.Id);
                // the mod's own folder; a loose dll in plugins has none
                folders.AddRange(installed.Files.Keys.Select(f => f.Split('/')).Where(p => p.Length > 3 && p[0].Equals("BepInEx", StringComparison.OrdinalIgnoreCase)).Select(p => string.Join("/", p.Take(3))));
            }
            var docs = folders.Distinct(StringComparer.OrdinalIgnoreCase).SelectMany(f => FilesOf(game, f)).Where(IsText).Select(f => new ModDoc { Name = System.IO.Path.GetFileName(f), Path = game.Relative(f) }).ToList();
            if (mod != null && mod.BuiltInPath == null) AddOnline(docs, mod.Repo);
            if (mod != null && !docs.Any(IsChangelog)) docs.Add(new ModDoc { Name = Online[2], Url = Address(mod.Repo, Online[2]) }); // the plugins inside the manager are in its own changelog
            return docs.OrderBy(d => { var i = Array.FindIndex(First, n => d.Name.StartsWith(n, StringComparison.OrdinalIgnoreCase)); return i < 0 ? 99 : i; }).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static List<ModDoc> OfBepInEx(Game game)
        {
            var d = new List<ModDoc>(); AddOnline(d, BepInExRepo);
            try { if (File.Exists(game.Resolve("changelog.txt"))) d.Add(new ModDoc { Name = "changelog.txt", Path = "changelog.txt" }); } // comes in its zip
            catch (ManagerException) { } // a link
            return d;
        }

        static void AddOnline(List<ModDoc> docs, string repo)
        {
            if (!docs.Any(IsReadme)) docs.Add(new ModDoc { Name = Online[0], Url = Address(repo, Online[0]) });
            if (!docs.Any(IsLicense)) docs.Add(new ModDoc { Name = Online[1], Url = Address(repo, Online[1]) });
        }

        static string[] FilesOf(Game game, string folder)
        {
            try { var d = game.Resolve(folder); return Directory.Exists(d) ? Directory.GetFiles(d) : new string[0]; }
            catch (Exception ex) when (ex is ManagerException || ex is System.IO.IOException || ex is UnauthorizedAccessException) { return new string[0]; } // a strange folder name
        }

        static bool IsText(string file)
        {
            var name = System.IO.Path.GetFileName(file);
            var ext = System.IO.Path.GetExtension(file).ToLowerInvariant();
            return (ext == ".md" || (ext == "" || ext == ".txt") && First.Concat(new[] { "third", "notice" }).Any(n => name.StartsWith(n, StringComparison.OrdinalIgnoreCase))) && new FileInfo(file).Length <= Limit;
        }

        public static async Task<string> Read(Game game, IDownloader web, ModDoc doc)
        {
            byte[] data;
            if (doc.Path != null) data = await Task.Run(() => File.ReadAllBytes(game.Resolve(doc.Path))).ConfigureAwait(false);
            else data = await GitHub.InTime(stop => web.Get(doc.Url, Limit, null, stop)).ConfigureAwait(false) ?? throw new ManagerException("There is no " + doc.Name + " on GitHub.");
            // invisible and direction-changing characters could make a text look different from what it is
            var text = Encoding.UTF8.GetString(data).Replace("\r\n", "\n");
            return new string(text.Where(c => c == '\n' || c == '\t' || !char.IsControl(c) && (c == '\u200d' || char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format)).ToArray());
        }
    }
}
