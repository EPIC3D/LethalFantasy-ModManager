using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LFModManager.Core
{
    /// <summary>One setting of a BepInEx .cfg file, with what the file itself says about it.</summary>
    public class ConfigEntry
    {
        public string Section, Key, Value, Description = "", Type = "", Default;
        public List<string> Choices = new List<string>(); // empty = free
        public bool Several;                              // more than one choice at once
        public double? Min, Max;
        internal int Line;

        public bool IsSwitch => Type == "Boolean";

        /// <summary>Why this value cannot be used, or null.</summary>
        public string Problem(string value)
        {
            if (value.Any(char.IsControl)) return "One line of plain text only.";
            var number = Type == "Single" || Type == "Double" || Type == "Decimal";
            var whole = Regex.IsMatch(Type, "^U?Int(16|32|64)$|^S?Byte$");
            if (value == Value) return null; // as it is in the file now
            if (IsSwitch) return bool.TryParse(value, out _) ? null : "true or false";
            if (number || whole)
            {
                if (!double.TryParse(value, whole ? NumberStyles.AllowLeadingSign : NumberStyles.Float, CultureInfo.InvariantCulture, out var n) || double.IsNaN(n) || double.IsInfinity(n))
                    return whole ? "A whole number is needed." : "A number is needed, with a point: 0.5";
                if (!Fits(value)) return Type == "Decimal" ? "A plain number is needed: 0.5" : "This number is too large or too small.";
                if (Min != null && n < Min || Max != null && n > Max) return "Between " + Show(Min) + " and " + Show(Max) + ".";
            }
            if (Type == "String" && value.Contains("\\") && !Regex.IsMatch(value, @"^""?\w:\\(?!\\)(?!.+\\\\)") && value.Replace(@"\\", "").Contains("\\"))
                return @"BepInEx reads \ as a special sign here. Write it twice (\\\\server\\folder), or use a path like C:\Voices.";
            if (Choices.Count > 0 && value != Default && !(Several ? value.Split(',').Select(v => v.Trim()) : new[] { value }).All(Choices.Contains)) return "Not one of the possible values.";
            return null;
        }

        bool Fits(string v)
        {
            var c = CultureInfo.InvariantCulture;
            const NumberStyles i = NumberStyles.AllowLeadingSign;
            switch (Type)
            {
                case "SByte": return sbyte.TryParse(v, i, c, out _);
                case "Byte": return byte.TryParse(v, i, c, out _);
                case "Int16": return short.TryParse(v, i, c, out _);
                case "UInt16": return ushort.TryParse(v, i, c, out _);
                case "Int32": return int.TryParse(v, i, c, out _);
                case "UInt32": return uint.TryParse(v, i, c, out _);
                case "Int64": return long.TryParse(v, i, c, out _);
                case "UInt64": return ulong.TryParse(v, i, c, out _);
                case "Single": return float.TryParse(v, NumberStyles.Float, c, out var f) && !float.IsInfinity(f);
                case "Decimal": return decimal.TryParse(v, i | NumberStyles.AllowDecimalPoint, c, out _);
                default: return true;
            }
        }

        static string Show(double? n) => n?.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>A settings file in BepInEx\config. Changing a setting changes its line and nothing else in the file.</summary>
    public class ConfigFile
    {
        const string Folder = "BepInEx/config/";
        public readonly string Path;
        public readonly List<ConfigEntry> Entries = new List<ConfigEntry>();
        public readonly string Sha256;
        readonly string[] lines; // each still with its \r
        readonly bool mark;      // byte order mark

        public ConfigFile(string path, byte[] data)
        {
            Path = path;
            Sha256 = Util.Sha256(data);
            mark = data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF;
            string text;
            try { text = new UTF8Encoding(false, true).GetString(data, mark ? 3 : 0, data.Length - (mark ? 3 : 0)); }
            catch (DecoderFallbackException ex) { throw new ManagerException("This settings file is not plain text: " + path, ex); }
            lines = text.Split('\n');
            var section = "";
            var next = new ConfigEntry();
            for (int i = 0; i < lines.Length; i++)
            {
                var l = lines[i].Trim();
                if (l.StartsWith("##")) next.Description = (next.Description + "\n" + l.Substring(2).Trim()).Trim();
                else if (l.StartsWith("# Setting type:")) next.Type = After(l);
                else if (l.StartsWith("# Default value:")) next.Default = After(l);
                else if (l.StartsWith("# Acceptable values:")) next.Choices = (next.Type == "Single" || next.Type == "Double" || next.Type == "Decimal" // written with the decimal comma of the computer
                    ? After(l).Split(new[] { ", " }, StringSplitOptions.None).Select(v => v.Trim().Replace(',', '.')) : After(l).Split(',').Select(v => v.Trim())).Where(v => v != "").ToList();
                else if (l.StartsWith("# Multiple values can be set")) next.Several = true;
                else if (l.StartsWith("# Acceptable value range:"))
                {
                    var m = Regex.Match(l, @"From (\S+) to (\S+)$");
                    if (m.Success && double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var a) && double.TryParse(m.Groups[2].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var b)) { next.Min = a; next.Max = b; }
                }
                else if (l.StartsWith("#")) { }
                else if (l.StartsWith("[") && l.EndsWith("]")) { section = l.Substring(1, l.Length - 2); next = new ConfigEntry(); }
                else if (l.Contains("="))
                {
                    var at = l.IndexOf('=');
                    next.Section = section; next.Key = l.Substring(0, at).Trim(); next.Value = l.Substring(at + 1).Trim(); next.Line = i;
                    Entries.RemoveAll(e => e.Section == next.Section && e.Key == next.Key); // BepInEx uses the last one
                    Entries.Add(next);
                    next = new ConfigEntry();
                }
            }
        }

        static string After(string l) => l.Substring(l.IndexOf(':') + 1).Trim();

        /// <summary>The file with these settings changed.</summary>
        public byte[] With(IDictionary<ConfigEntry, string> changes)
        {
            var result = (string[])lines.Clone();
            foreach (var c in changes)
            {
                if (!Entries.Contains(c.Key)) throw new InvalidOperationException("not a setting of this file");
                var problem = c.Key.Problem(c.Value);
                if (problem != null) throw new ManagerException(c.Key.Key + ": " + problem);
                result[c.Key.Line] = c.Key.Key + " = " + c.Value.Trim() + (lines[c.Key.Line].EndsWith("\r") ? "\r" : "");
            }
            return (mark ? new byte[] { 0xEF, 0xBB, 0xBF } : new byte[0]).Concat(new UTF8Encoding(false).GetBytes(string.Join("\n", result))).ToArray();
        }

        /// <summary>The settings files of a mod that exist now. They appear after the first start of the game with the mod.</summary>
        public static List<string> Of(Game game, InstalledMod mod)
        {
            // an older version of the mod does not know the new name, even if such a file is there from a newer one
            var older = mod.Mod?.ConfigSince != null && mod.Version != null && mod.Version < mod.Mod.ConfigSince;
            var names = mod.Mod == null ? new[] { mod.Guid + ".cfg" } : (older ? new string[0] : mod.Mod.ConfigNames).Concat(mod.Mod.Guids.Select(g => g + ".cfg"));
            var found = names.Where(IsName).Select(n => Folder + n).Where(p => File.Exists(System.IO.Path.Combine(game.Root, p.Replace('/', '\\')))).ToList();
            // a file name of its own replaces the one made from the ID
            return mod.Mod != null && mod.Mod.ConfigNames.Length > 0 ? found.Take(1).ToList() : found;
        }

        /// <summary>The name comes from inside a dll, so it is not trusted.</summary>
        static bool IsName(string n) => Regex.IsMatch(n, @"^[A-Za-z0-9_][A-Za-z0-9_.\-]{0,120}\.cfg$") && !Game.IsReserved(n) && !n.Equals("BepInEx.cfg", StringComparison.OrdinalIgnoreCase);
        public static bool IsPath(string p) => p.StartsWith(Folder, StringComparison.OrdinalIgnoreCase) && IsName(p.Substring(Folder.Length));

        public static ConfigFile Read(Game game, string path)
        {
            var full = game.Resolve(path);
            if (new FileInfo(full).Length > 8 * 1024 * 1024) throw new ManagerException("This settings file is too large: " + path);
            return new ConfigFile(path, File.ReadAllBytes(full));
        }

        /// <summary>The present value of a setting; null = no file or no such setting.</summary>
        public static string Value(Game game, InstalledMod mod, string section, string key)
        {
            try { return Of(game, mod).Select(f => Read(game, f)).SelectMany(f => f.Entries).FirstOrDefault(e => e.Section == section && e.Key == key)?.Value; }
            catch (Exception ex) when (ex is ManagerException || ex is IOException) { return null; }
        }

        /// <summary>One change, for Tasks.ChangeSettings.</summary>
        public static Dictionary<ConfigFile, Dictionary<ConfigEntry, string>> Change(Game game, InstalledMod mod, string section, string key, string value)
        {
            foreach (var f in Of(game, mod).Select(f => Read(game, f)))
            {
                var e = f.Entries.FirstOrDefault(x => x.Section == section && x.Key == key);
                if (e != null) return new Dictionary<ConfigFile, Dictionary<ConfigEntry, string>> { [f] = new Dictionary<ConfigEntry, string> { [e] = value } };
            }
            throw new ManagerException("There is no settings file yet. Start the game once with the mod.");
        }

        public const string UndoPrefix = "Settings-";
        public static string Subject(InstalledMod mod) => UndoPrefix + (mod.Mod?.Id ?? mod.Guid);
    }
}
