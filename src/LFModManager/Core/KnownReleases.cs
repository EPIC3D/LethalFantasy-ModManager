using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace LFModManager.Core
{
    public class KnownRelease
    {
        public string Mod { get; set; }
        public string Release { get; set; }
        public string Zip { get; set; }
        public string ZipSha256 { get; set; }
        public bool Signed { get; set; } // released with a signature
        public string Game { get; set; } // tested with, from the changelog
        public Dictionary<string, string> Files { get; set; } // file name -> SHA-256
    }

    /// <summary>
    /// The maintainer's releases that were out before this version of the program, by checksum. The list is part of the (signed) program. It only tells
    /// what an installed unsigned mod is; it does not make an unsigned package installable.
    /// </summary>
    public class KnownReleases
    {
        readonly List<KnownRelease> all;
        public KnownReleases(List<KnownRelease> all) => this.all = all;
        public int Count => all.Count;

        public static readonly KnownReleases BuiltIn = Load();
        static KnownReleases Load()
        {
            using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("known_releases.json")))
                return new KnownReleases(Util.FromJson<List<KnownRelease>>(r.ReadToEnd()));
        }

        /// <summary>Compares the installed files (path -> SHA-256: dlls, and the bundles beside them) with the releases of the mod.</summary>
        public Origin Find(string mod, Version version, IDictionary<string, string> installed, out string release)
        {
            release = null;
            var mine = all.Where(k => k.Mod == mod).ToList();
            foreach (var k in mine)
            {
                // every installed file must be the one of this release; a part the user left out (Mod Menu) does not matter
                if (installed.Count == 0 || !installed.All(f => k.Files.Any(x => x.Key.Equals(FileName(f.Key), StringComparison.OrdinalIgnoreCase) && x.Value == f.Value))) continue;
                release = k.Release;
                return Origin.Official;
            }
            var same = version == null ? null : mine.FirstOrDefault(k => Util.ParseVersion(k.Release) == version);
            if (same == null) return Origin.Unknown;
            release = same.Release;
            return Origin.Differs;
        }

        /// <summary>Is this the name of a file that any known release of the mod has?</summary>
        public bool HasFile(string mod, string path) => all.Any(k => k.Mod == mod && k.Files.Keys.Any(x => x.Equals(FileName(path), StringComparison.OrdinalIgnoreCase)));

        public List<Version> GameVersions(string mod, string release) => GameSupport.Parse(all.FirstOrDefault(k => k.Mod == mod && k.Release == release)?.Game);

        public List<Version> GameVersions(string mod, Version version) => GameSupport.Parse(version == null ? null : all.FirstOrDefault(k => k.Mod == mod && Util.ParseVersion(k.Release) == version)?.Game);

        public bool Signed(string mod, string release) => all.Any(k => k.Mod == mod && k.Release == release && k.Signed);

        static string FileName(string path)
        {
            var name = path.Split('/').Last();
            return name.EndsWith(Scanner.Off, StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - Scanner.Off.Length) : name;
        }
    }

    /// <summary>What is known of an unsigned mod.</summary>
    public enum Origin { Unknown, Official, Differs }
}
