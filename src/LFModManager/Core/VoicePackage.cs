using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace LFModManager.Core
{
    /// <summary>
    /// Help with voice files, which the player copies by hand: where they go, whether they are in order, and whether everything
    /// from a voice pack arrived. Only reads.
    /// </summary>
    public static class VoicePackage
    {
        static readonly string[] Speakers = { "AKIPO", "RED", "BLUE", "STORY" };
        static bool IsOgg(string n) => n.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase);

        /// <summary>A zip with sounds and without a plugin.</summary>
        public static bool Looks(string zipPath)
        {
            try { using (var z = ZipFile.OpenRead(zipPath)) return z.Entries.Any(e => IsOgg(e.FullName)) && !z.Entries.Any(e => e.FullName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)); }
            catch (Exception ex) when (ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException) { return false; }
        }

        /// <summary>The voices folder beside the plugin.</summary>
        public static string Folder(InstalledMod tts)
        {
            var dll = tts.Files.Keys.First(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".dll" + Scanner.Off, StringComparison.OrdinalIgnoreCase));
            return dll.Substring(0, dll.LastIndexOf('/')) + "/voices";
        }

        /// <summary>Only for reading, so the folder may be a link to another drive.</summary>
        static string Full(Game game, InstalledMod tts) => Path.Combine(game.Root, Folder(tts).Replace('/', '\\'));

        /// <summary>Place of a file of the zip below "voices" (for example en/AKIPO/x.ogg); null = no voice, or not clear.</summary>
        static string Place(string name)
        {
            var p = name.Replace('\\', '/').Split('/');
            if (!IsOgg(name) || p.Any(x => x == ".." || x.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)) return null;
            var voices = Array.FindIndex(p, x => x.Equals("voices", StringComparison.OrdinalIgnoreCase));
            if (voices >= 0) return voices < p.Length - 2 ? string.Join("/", p.Skip(voices + 1)) : null;
            var speaker = p.Length - 2; // zipped from inside: en/AKIPO/x.ogg, or only AKIPO/x.ogg = English
            if (speaker < 0 || !Speakers.Contains(p[speaker], StringComparer.OrdinalIgnoreCase)) return null;
            return (speaker > 0 && System.Text.RegularExpressions.Regex.IsMatch(p[speaker - 1], "^[A-Za-z]{2}([-_][A-Za-z]{2,4})?$") ? p[speaker - 1] : "en") + "/" + p[speaker] + "/" + p.Last();
        }

        static string Examples(List<string> files) => string.Join("\n", files.Take(5).Select(f => "   " + f.Replace('/', '\\'))) + (files.Count > 5 ? "\n   … and " + (files.Count - 5) + " more" : "");
        static string Count(int n) => n + (n == 1 ? " file" : " files");

        /// <summary>Is every sound of the zip in the voices folder, and the same?</summary>
        public static SetupCheck Compare(Game game, InstalledMod tts, string zipPath)
        {
            var result = new SetupCheck { Title = "Compared with " + Path.GetFileName(zipPath) };
            var missing = new List<string>(); var different = new List<string>(); int same = 0, unclear = 0;
            var root = Full(game, tts);
            try
            {
                using (var z = ZipFile.OpenRead(zipPath))
                    foreach (var e in z.Entries.Where(e => IsOgg(e.FullName)))
                    {
                        var place = Place(e.FullName);
                        if (place == null) { unclear++; continue; }
                        var file = Path.Combine(root, place.Replace('/', '\\'));
                        if (!File.Exists(file)) missing.Add(place);
                        else if (new FileInfo(file).Length != e.Length || !Same(e, file)) different.Add(place);
                        else same++;
                    }
            }
            catch (InvalidDataException ex) { throw new ManagerException("The zip file is damaged. Download or make it again.", ex); }
            if (same + missing.Count + different.Count == 0) throw new ManagerException("There are no voice files in this zip, or its folders are not like voices\\en\\AKIPO.");
            result.State = missing.Count > 0 ? CheckState.ToDo : CheckState.Done;
            result.Text = missing.Count == 0 && different.Count == 0 ? "Everything arrived: all " + Count(same) + " are in place and the same."
                : Count(same) + " in place and the same." + (missing.Count > 0 ? "\nMissing: " + Count(missing.Count) + "\n" + Examples(missing) : "") + (different.Count > 0 ? "\nDifferent from the zip: " + Count(different.Count) + ". That is fine if you replaced them yourself.\n" + Examples(different) : "");
            if (unclear > 0) result.Text += "\nNot checked, because their folder is not clear: " + Count(unclear) + ".";
            result.How = missing.Count == same + missing.Count + different.Count ? "Nothing of this zip is there yet. Copy its files as described above, then compare again." : "Copy the zip again: the copy was probably interrupted.";
            return result;
        }

        static bool Same(ZipArchiveEntry e, string file)
        {
            using (var a = new BufferedStream(e.Open(), 65536)) using (var b = new BufferedStream(File.OpenRead(file), 65536))
                for (int x; ;) { x = a.ReadByte(); if (x != b.ReadByte()) return false; if (x < 0) return true; }
        }

        public static List<SetupCheck> Check(Game game, InstalledMod tts)
        {
            var list = new List<SetupCheck> { new SetupCheck { Title = "Text to Speech is installed", State = tts != null ? CheckState.Done : CheckState.ToDo, Text = tts != null ? "Version " + Util.Show(tts.Version) + "." : "The mod is missing.", How = "Install Text to Speech in the Mod Manager first." } };
            if (tts == null) return list;
            var full = Full(game, tts);
            var packs = VoicePacks.Of(game, tts);
            var own = !string.IsNullOrEmpty(VoicePacks.Setting(game, tts, "VoicePackDir"));
            list.Add(new SetupCheck
            {
                Title = "Copy the voices here", State = own ? CheckState.Problem : packs.Missing ? CheckState.ToDo : CheckState.Done, CopyPath = full, OpenPath = full, Always = true,
                Text = own ? "The mod is set to use another folder (VoicePackDir in its settings), so it does not look here." : packs.Text,
                How = "The place is:\n" + full + "\n\nInside it: a folder for the language, then one for the speaker, for example en\\AKIPO, en\\RED, en\\BLUE, en\\STORY."
                    + "\n• The English demo pack: unzip it into the game folder; its folders are already right."
                    + "\n• Voices made with Voice Crucible: copy the contents of its output\\voices folder here."
            });
            if (!Directory.Exists(full)) return list;
            var damaged = new List<string>(); var lost = new List<string>(); int good = 0;
            foreach (var f in Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories))
            {
                var below = f.Substring(full.Length + 1);
                var ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext != ".ogg") { if (ext == ".wav" || ext == ".mp3" || ext == ".flac" || ext == ".zip") lost.Add(below); continue; }
                var depth = below.Count(c => c == '\\');
                if (depth == 0 || depth > 2 || below.StartsWith("voices\\", StringComparison.OrdinalIgnoreCase) || Speakers.Contains(below.Split('\\')[0], StringComparer.OrdinalIgnoreCase)) lost.Add(below);
                else if (IsSound(f)) good++;
                else damaged.Add(below);
            }
            if (good + damaged.Count + lost.Count == 0) return list;
            var fine = damaged.Count + lost.Count == 0;
            list.Add(new SetupCheck
            {
                Title = "The files are in order", State = fine ? CheckState.Done : CheckState.Problem,
                Text = Count(good) + " in the right place and readable as Ogg." + (damaged.Count > 0 ? "\nEmpty or damaged: " + Count(damaged.Count) + "\n" + Examples(damaged) : "") + (lost.Count > 0 ? "\nWhere or how the mod does not find them: " + Count(lost.Count) + "\n" + Examples(lost) : ""),
                How = (damaged.Count > 0 ? "Copy the damaged files again. " : "") + (lost.Count > 0 ? "Only .ogg files in folders like en\\AKIPO are played." : "")
            });
            return list;
        }

        static bool IsSound(string file)
        {
            var b = new byte[4];
            try { using (var s = File.OpenRead(file)) return s.Read(b, 0, 4) == 4 && b[0] == 'O' && b[1] == 'g' && b[2] == 'g' && b[3] == 'S'; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return false; }
        }
    }
}
