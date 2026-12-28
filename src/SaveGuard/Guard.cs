using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using HarmonyLib;

namespace LFSaveGuard
{
    /// <summary>
    /// Copies the save of the game when it starts, before "unlock everything" is entered, and before the save is reset.
    /// Only reads the save and only adds files to ModManager\saves. An error here never stops the game.
    /// </summary>
    public static class Guard
    {
        static string source, folder, game;
        static Action<object> info, warning;

        public static void Start(string save, string copies, Action<object> logInfo, Action<object> logWarning, string gameDll = "Assembly-CSharp")
        {
            source = save; folder = copies; game = gameDll; info = logInfo; warning = logWarning;
            Copy(null);
            var harmony = new Harmony("com.epicopy.lfsaveguard");
            Hook(harmony, "ChallengeManager", "UnlockEverything", nameof(BeforeCheat));
            Hook(harmony, "Settings", "ResetSaveFile", nameof(BeforeReset));
        }

        static void Hook(Harmony harmony, string type, string method, string before)
        {
            try
            {
                var target = AccessTools.Method(Type.GetType(type + ", " + game, true), method);
                if (target == null) { warning("This version of the game has no " + type + "." + method + ": no copy is made there."); return; }
                harmony.Patch(target, new HarmonyMethod(typeof(Guard).GetMethod(before, BindingFlags.NonPublic | BindingFlags.Static)));
            }
            catch (Exception ex) { warning(type + "." + method + ": " + ex.Message); }
        }

        static void BeforeCheat() { SaveNow(); Copy("before cheat"); }
        static void BeforeReset() { SaveNow(); Copy("before reset"); }

        /// <summary>The game keeps its latest progress in memory; its own Save() writes it, so that the copy is complete.</summary>
        static void SaveNow()
        {
            try { AccessTools.Method(Type.GetType("KiriSaveSystem, " + game, true), "Save").Invoke(null, null); }
            catch (Exception ex) { warning("Save: " + ex.Message); }
        }

        static void Copy(string label)
        {
            try
            {
                if (!File.Exists(source)) return;
                var data = File.ReadAllBytes(source);
                Directory.CreateDirectory(folder);
                var newest = Directory.GetFiles(folder, "kiri_save *.json").OrderBy(f => f, StringComparer.Ordinal).LastOrDefault();
                var end = (label == null ? "" : " " + label) + ".json";
                // the same save twice only if the first copy does not carry this label
                if (newest != null && (label == null || newest.EndsWith(end, StringComparison.Ordinal)) && Hash(File.ReadAllBytes(newest)) == Hash(data)) return;
                var file = Path.Combine(folder, "kiri_save " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff") + end);
                using (var f = new FileStream(file, FileMode.CreateNew)) f.Write(data, 0, data.Length); // never overwrites
                info("Saved game copied: " + file);
            }
            catch (Exception ex) { warning("The saved game could not be copied: " + ex.Message); }
        }

        static string Hash(byte[] data) { using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(data)); }
    }
}
