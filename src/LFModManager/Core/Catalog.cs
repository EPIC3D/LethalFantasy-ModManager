using System;
using System.Collections.Generic;
using System.Linq;

namespace LFModManager.Core
{
    public class ModInfo
    {
        public string Id, Name, Description, Repo, Note;
        /// <summary>First = the mod itself (its version counts); the others come in the same package.</summary>
        public string[] Guids;
        /// <summary>Ids of older versions of the same mod: found copies are replaced on install.</summary>
        public string[] OldGuids = new string[0];
        /// <summary>Settings files with a name of their own, before the usual ID.cfg.</summary>
        public string[] ConfigNames = new string[0];
        /// <summary>The first version that uses ConfigNames; older ones use ID.cfg. null = all versions.</summary>
        public Version ConfigSince;
        /// <summary>For packages without the BepInEx folder layout: file in the zip -> place in the game folder.</summary>
        public Dictionary<string, string> FileMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>A plugin that comes inside this program (and is covered by its signature): its place in the game folder; null = a normal mod.</summary>
        public string BuiltInPath;
        /// <summary>The versions of the game this file was tested with, written as in game-versions.txt.</summary>
        public string BuiltInGame;
        /// <summary>What it does, shown before it is written.</summary>
        public string BuiltInText;
        /// <summary>The Id of a mod whose releases bring this plugin too; those copies are known to be original.</summary>
        public string AlsoIn;
        byte[] builtIn;
        public byte[] BuiltInFile
        {
            get
            {
                if (BuiltInPath == null) return null;
                if (builtIn == null) using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(BuiltInPath.Split('/').Last())) builtIn = Util.ReadAll(s, 1 << 20);
                return builtIn;
            }
        }
        public string Page => "https://github.com/" + Repo;
        public bool Owns(string guid) => Guids.Contains(guid) || OldGuids.Contains(guid);
    }

    /// <summary>
    /// The mods this manager installs. Built into the (signed) program on purpose: no list from the internet can add one.
    /// </summary>
    public static class Catalog
    {
        public const string ManagerRepo = "EPIC3D/LethalFantasy-ModManager";
        /// <summary>An independent tool: only linked, never offered as a mod.</summary>
        public const string VoiceCrucibleRepo = "EPIC3D/LethalFantasy-VoiceCrucible";

        // BepInEx is not signed by us, so one tested version is pinned by its SHA-256.
        public const string BepInExVersion = "5.4.23.5";
        public const string BepInExPage = "https://github.com/BepInEx/BepInEx";
        public const string BepInExUrl = "https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.5/BepInEx_win_x64_5.4.23.5.zip";
        public const string BepInExSha256 = "82f9878551030f54657792c0740d9d51a09500eeae1fba21106b0c441e6732c4";

        /// <summary>The program files in that zip, to tell whether an installed BepInEx is the original.</summary>
        public static readonly Dictionary<string, string> BepInExFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["winhttp.dll"] = "8c6cdbc38836dee87e3368f5de1994d7c0ccebf29e4ce7aba3c0981f9375412c",
            ["BepInEx/core/0Harmony.dll"] = "1a21cc03424fc82c3dd1346905d16494536b9595ae4162228d99fb7c285c1031",
            ["BepInEx/core/0Harmony20.dll"] = "c755a5ab2712915a32f9a850d580a8c1b70ff1653bc76600f2767aa8ffccc663",
            ["BepInEx/core/BepInEx.dll"] = "8255b28902886085c578b9e427d3073c97002db85176d2090cdeda90ef14ce70",
            ["BepInEx/core/BepInEx.Harmony.dll"] = "00c8f2ac48593e4d45ce4eb26ce4e68b18113c5c489b38b8bf0850f65830d601",
            ["BepInEx/core/BepInEx.Preloader.dll"] = "55d3895351a9d16b63b6f35f1c01b44ac650979e853d0bd3a442b92a082af64f",
            ["BepInEx/core/HarmonyXInterop.dll"] = "7ce1342d3afa0334b59a3e38c0aed15e162b9abe9d46f95f34be44af47f3b493",
            ["BepInEx/core/Mono.Cecil.dll"] = "7ae470288fff4a402899c254d0a76cefef55877f5c54f96e83c797cc5bb6e2f6",
            ["BepInEx/core/Mono.Cecil.Mdb.dll"] = "5896d1898f616701fff18f3b2c71e6b844d2390ef9f41e1c5fccce8cb27c698e",
            ["BepInEx/core/Mono.Cecil.Pdb.dll"] = "174db44a067f58561510af746f3caeb032037762c57a31c8d9ee32db25174984",
            ["BepInEx/core/Mono.Cecil.Rocks.dll"] = "54ac539fb5ddc8b44c0e9acd0fcb7324f89d1a072edf8ebc1b06dd691e3d3927",
            ["BepInEx/core/MonoMod.RuntimeDetour.dll"] = "40e49bb314391cd7bddc2644f8553eeba92c194b940836b103df16955c464e0c",
            ["BepInEx/core/MonoMod.Utils.dll"] = "9d1495f147ac93c4f81f84538c1a326e8f8a6aefc78d6289d798f3ce1162c5e9",
        };

        /// <summary>Older official versions (x64) from the BepInEx page on GitHub: version -> all program files. Only recognised, never installed. The file lists what differs from the pinned version.</summary>
        public static readonly Dictionary<string, Dictionary<string, string>> OlderBepInEx = LoadOlder();
        static Dictionary<string, Dictionary<string, string>> LoadOlder()
        {
            using (var r = new System.IO.StreamReader(System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("bepinex_versions.json")))
                return Util.FromJson<Dictionary<string, Dictionary<string, string>>>(r.ReadToEnd()).ToDictionary(v => v.Key, v =>
                {
                    var files = new Dictionary<string, string>(BepInExFiles, StringComparer.OrdinalIgnoreCase);
                    foreach (var f in v.Value) files[f.Key] = f.Value;
                    return files;
                });
        }

        public static readonly ModInfo[] Mods =
        {
            new ModInfo { Id = "HandleWithCare", Name = "Handle With Care", Repo = "EPIC3D/LethalFantasy-HandleWithCare",
                Description = "Poke, pat and tickle in the lobby.", Guids = new[] { "com.epicopy.lfpoke" }, ConfigNames = new[] { "HandleWithCare.cfg" }, ConfigSince = new Version(0, 11, 1) },
            new ModInfo { Id = "Manabound", Name = "Manabound", Repo = "EPIC3D/LethalFantasy-Manabound",
                Description = "A small hidden story during a run.", Guids = new[] { "com.epicopy.manabound" }, ConfigNames = new[] { "manabound.cfg" }, ConfigSince = new Version(0, 2, 2) },
            new ModInfo { Id = "RealityCheck", Name = "RealityCheck", Repo = "EPIC3D/LethalFantasy-RealityCheck",
                Description = "Real sizes and physics.", Guids = new[] { "com.epicopy.realitycheck" }, ConfigNames = new[] { "realitycheck.cfg" }, ConfigSince = new Version(0, 7, 1),
                Note = "The MODS tab in the game's settings is a mod of its own here: Mod Menu." },
            new ModInfo { Id = "LetItSnow", Name = "Let It Snow", Repo = "EPIC3D/LethalFantasy-LetItSnow",
                Description = "Adds snow to the levels.", Guids = new[] { "com.epicopy.letitsnow" }, ConfigNames = new[] { "letitsnow.cfg" }, ConfigSince = new Version(0, 3, 1) },
            new ModInfo { Id = "TTS", Name = "Text to Speech", Repo = "EPIC3D/LethalFantasy-TTS",
                Description = "Voices the dialogue.", Guids = new[] { "com.epicopy.claude.lethalfantasytts" }, ConfigNames = new[] { "lf-tts.cfg" },
                OldGuids = new[] { "com.epicopy.copilot.lethalfantasytts" },
                Note = "The voices are your own files; the Mod Manager never changes them." },
            new ModInfo { Id = "Gamepad", Name = "Gamepad", Repo = "EPIC3D/LethalFantasy-Gamepad",
                Description = "Controller support.", Guids = new[] { "com.epicopy.lethalfantasygamepad" }, ConfigNames = new[] { "gamepad.cfg" }, ConfigSince = new Version(0, 1, 2) },
            new ModInfo { Id = "VirtualReality", Name = "Virtual Reality", Repo = "EPIC3D/LethalFantasy-VirtualReality",
                Description = "Play in VR through OpenXR.", Guids = new[] { "com.epicopy.lethalfantasyvr" }, ConfigNames = new[] { "virtualreality.cfg" }, ConfigSince = new Version(0, 1, 3),
                Note = "Needs an OpenXR headset. The mod adds its own runtime files to the game when the game starts; the manager does not track those." },
            new ModInfo { Id = "SimHubHaptics", Name = "SimHub Haptics", Repo = "EPIC3D/LethalFantasy-SimHub-Haptics",
                Description = "Haptic feedback through SimHub.", Guids = new[] { "com.epicopy.copilot.simhubtelemetry" }, ConfigNames = new[] { "simhubhaptics.cfg" }, ConfigSince = new Version(1, 4, 0),
                FileMap = { ["SimHubTelemetry.dll"] = "BepInEx/plugins/SimHubTelemetry.dll" },
                Note = "Needs SimHub. Setup help shows what is still missing." },
            new ModInfo { Name = "Mod Menu", Id = "ModMenu", Repo = ManagerRepo, Guids = new[] { "com.epicopy.lfmodmenu" }, ConfigNames = new[] { "modmenu.cfg" }, ConfigSince = new Version(0, 3, 1), BuiltInPath = "BepInEx/plugins/LFModMenu/LFModMenu.dll", AlsoIn = "RealityCheck", BuiltInGame = "1.0.3, 1.0.4",
                Description = "Adds a MODS tab to the game's settings, where you change the settings of your mods while you play.",
                BuiltInText = "Writes one plugin into the game folder. When the game runs, it adds the MODS tab to the settings and writes the settings you change there. You can turn it off or remove it at any time; the other mods do not need it.",
                Note = "Comes with this Mod Manager; nothing is downloaded. RealityCheck up to 0.7.0 brought the same plugin; a copy from there keeps working." },
            new ModInfo { Name = "Save Guard (optional)", Id = "SaveGuard", Repo = ManagerRepo, Guids = new[] { "com.epicopy.lfsaveguard" }, BuiltInPath = "BepInEx/plugins/SaveGuard/LFSaveGuard.dll", BuiltInGame = "1.0.3, 1.0.4",
                Description = "Copies your saved game to ModManager\\saves: at each game start, before the cheat code unlocks everything, and before the game resets the save.",
                BuiltInText = "Writes one plugin into the game folder. When the game runs, it reads your saved game and adds copies to ModManager\\saves. It never changes or deletes a save. You can turn it off or remove it at any time.",
                Note = "Comes with this Mod Manager; nothing is downloaded." },
        };

        public static ModInfo ByGuid(string guid) => Mods.FirstOrDefault(m => m.Owns(guid));
    }
}
