using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LFModManager.Core
{
    /// <summary>Which voice files the Text to Speech mod has. Only counts them.</summary>
    public class VoicePacks
    {
        static readonly Dictionary<string, string> Speakers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["AKIPO"] = "Akipo", ["RED"] = "Red Twin", ["BLUE"] = "Blue Twin", ["STORY"] = "Audiobook" };
        public bool Missing;
        public string Text;

        /// <summary>A zip with voices is not the mod itself.</summary>
        public static bool IsVoiceZip(string name) => name.IndexOf("voices", StringComparison.OrdinalIgnoreCase) >= 0;

        internal static string Setting(Game game, InstalledMod mod, string key) => ConfigFile.Value(game, mod, "General", key);

        /// <summary>Null for every other mod.</summary>
        public static VoicePacks Of(Game game, InstalledMod mod)
        {
            if (mod?.Mod?.Id != "TTS") return null;
            string Setting(string key) => VoicePacks.Setting(game, mod, key);
            if (string.Equals(Setting("UseVoicePack"), "false", StringComparison.OrdinalIgnoreCase)) return new VoicePacks { Text = "Voices: turned off in the settings (UseVoicePack)" };
            if (!string.IsNullOrEmpty(Setting("VoicePackDir"))) return new VoicePacks { Text = "Voices: from a folder of your own (VoicePackDir)" };
            var languages = new List<string>();
            foreach (var root in mod.Files.Keys.Where(f => f.IndexOf(".dll", StringComparison.OrdinalIgnoreCase) > 0).Select(f => Path.Combine(Path.GetDirectoryName(game.Resolve(f)), "voices")).Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists))
                foreach (var language in Directory.GetDirectories(root))
                {
                    var loose = Directory.EnumerateFiles(language, "*.ogg").Count();
                    var parts = Directory.GetDirectories(language).Select(d => new { Name = Path.GetFileName(d), Count = Directory.EnumerateFiles(d, "*.ogg").Count() }).Where(d => d.Count > 0)
                        .OrderBy(d => Speakers.Keys.ToList().FindIndex(k => k.Equals(d.Name, StringComparison.OrdinalIgnoreCase)) & 0xFF)
                        .Select(d => (Speakers.TryGetValue(d.Name, out var n) ? n : d.Name) + " " + d.Count).ToList();
                    if (loose > 0) parts.Add("other " + loose);
                    if (parts.Count > 0) languages.Add("Voices (" + Path.GetFileName(language) + "): " + string.Join(", ", parts));
                }
            return languages.Count > 0 ? new VoicePacks { Text = string.Join("\n", languages) }
                : new VoicePacks { Missing = true, Text = "⚠ No voice files found, so the mod stays silent. Press “Voices…”." };
        }
    }
}
