using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace LFModManager.Core
{
    /// <summary>
    /// "name.dll.signed" beside the dll of a mod: the checksums of all files of its package, signed by the maintainer. It lies in the
    /// package, so a mod that was copied in by hand can be told from a changed one without the package and without the internet.
    ///   lethalfantasy-mod-files 1
    ///   (ID of the mod)
    ///   (SHA-256) (path in the package)      one line for each file
    ///   signature (base64, over everything before this line)
    /// </summary>
    public class SignedList
    {
        public const string Ending = ".signed";
        const string Head = "lethalfantasy-mod-files 1";
        readonly HashSet<string> files; // "name|SHA-256"
        SignedList(HashSet<string> files) => this.files = files;

        /// <summary>Null = not a list for this mod, or the signature is not valid.</summary>
        public static SignedList Read(byte[] data, ModInfo mod, SignatureChecker checker)
        {
            if (data == null || data.Length > 1024 * 1024) return null;
            var text = Encoding.UTF8.GetString(data);
            var at = text.LastIndexOf("\nsignature ", StringComparison.Ordinal) + 1;
            if (at == 0) return null;
            var body = text.Substring(0, at);
            var lines = body.Split('\n');
            if (lines.Length < 4 || lines[0] != Head || lines[1] != mod.Guids[0]) return null;
            if (!checker.IsValid(Encoding.UTF8.GetBytes(body), Encoding.UTF8.GetBytes(text.Substring(at + "signature ".Length)))) return null;
            return new SignedList(new HashSet<string>(lines.Skip(2).Where(l => l.Length > 65).Select(l => Entry(l.Substring(65), l.Substring(0, 64)))));
        }

        static string Entry(string path, string sha)
        {
            var name = path.Replace('\\', '/').Split('/').Last().ToLowerInvariant();
            return (name.EndsWith(Scanner.Off) ? name.Substring(0, name.Length - Scanner.Off.Length) : name) + "|" + sha; // a mod that is turned off is the same mod
        }

        /// <summary>Is this file, by name and content, one of the package? The folder does not matter: some players sort their mods in their own way.</summary>
        public bool Has(string path, string sha) => files.Contains(Entry(path, sha));
        public bool HasAll(IDictionary<string, string> installed) => installed.Count > 0 && installed.All(f => Has(f.Key, f.Value));
    }
}
