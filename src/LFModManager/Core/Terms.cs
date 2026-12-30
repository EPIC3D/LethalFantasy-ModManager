using System.IO;
using System.Reflection;

namespace LFModManager.Core
{
    /// <summary>What the user reads and accepts before anything else. Raise Version when the meaning changes: it is asked again.</summary>
    public static class Terms
    {
        public const int Version = 1;

        /// <summary>heading, text</summary>
        public static readonly string[][] Security =
        {
            new[] { "Mods are programs", "A mod runs with the same rights as the game and as you. A harmful mod could read or delete your files, or send data over the internet. BepInEx does not isolate mods. Install only mods whose origin you trust." },
            new[] { "What the signature tells you", "“Signed” means: this package comes from the maintainer (EPIC3D) and was not changed since. It does not mean that the mod is free of bugs, or that it works with every version of the game." },
            new[] { "What “NOT signed” means", "Where the files come from cannot be proven. That is not proof of something harmful, but be careful. Our older releases have no signature either; the Mod Manager recognises them by their checksums and says so. The Mod Manager shows such mods but never installs or updates them. You can turn an unknown mod off and on again; it warns you first. It never turns on a changed copy of one of our mods, and does not start the game with a mod that uses the ID of one of our mods but differs from it. There is no way around this in the program." },
            new[] { "What the virus check tells you", "Before anything is written, the files are passed to the antivirus of your computer. “No threat reported” means that no known threat was found. It is not a guarantee." },
            new[] { "Where to download", "Get the Mod Manager and the mods only from github.com/EPIC3D. Be careful with copies on other sites, in chats, or in “all mods” packs. Do not turn off your antivirus for a mod, and do not start a mod as administrator." },
            new[] { "Back up your saves", "Mods can cause crashes or damage saved games. If you allow it, the Mod Manager copies the save of the game each time you press “Start game”. Progress that a mod keeps elsewhere is not included." },
            new[] { "Limits of the Mod Manager", "It checks files when it runs, not while you play. It cannot protect a computer that is already infected, and it does not control what a mod does when the game runs." },
        };

        public static readonly string[][] Use =
        {
            new[] { "Only the game folder", "The Mod Manager writes only inside the LethalFantasy folder. The only exception is optional: for SimHub Haptics it can write one line of text into SimHub's folder, and it asks first. It describes every installation step and waits for you to accept it. Its log, report, and backups are in the ModManager folder." },
            new[] { "Internet", "It connects only to GitHub, to look for and download releases, to read a short list of new mods by EPIC3D (only shown, never installed from), to show the read me, changelog or license of a mod when you open it, and to read the newest version number of the game. GitHub sees your IP address, as with any website. No other data is sent." },
            new[] { "Unofficial", "This is a fan-made project. It is not affiliated with the creator of LethalFantasy or with BepInEx. Do not report problems of a modded game to the game's creator; remove the mods and try again first." },
            new[] { "Licenses of others", "BepInEx and each mod have their own licenses. You find them on their pages." },
            new[] { "At your own risk", "The Mod Manager is free and comes without any warranty, as the zlib license below says." },
        };

        public static string License
        {
            get
            {
                using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("LICENSE"))) return r.ReadToEnd();
            }
        }
    }
}
