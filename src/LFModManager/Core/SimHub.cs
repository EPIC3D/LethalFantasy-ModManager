using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using Microsoft.Win32;

namespace LFModManager.Core
{
    public enum CheckState { Done, ToDo, Problem, Manual }

    public class SetupCheck
    {
        public string Title, Text, How;
        public CheckState State;
        /// <summary>Path the user needs in this step (offered to copy), or null.</summary>
        public string CopyPath;
        /// <summary>Command that the user runs in this step (offered to copy), or null.</summary>
        public string Command;
        /// <summary>Folder to open in Explorer, or null.</summary>
        public string OpenPath;
        /// <summary>Show how and the buttons even when the step is done.</summary>
        public bool Always;
        /// <summary>A change the manager can make, with its own steps to accept.</summary>
        public string FixLabel;
        public Func<Tasks, System.Threading.Tasks.Task<bool>> Fix;
    }

    /// <summary>
    /// Setup help for SimHub Haptics. The checks only read. One file outside the game folder can be written, after the user
    /// accepts it: the line that tells SimHub where LethalFantasy.simdef is (see Tasks.RegisterSimHub).
    /// </summary>
    public class SimHub
    {
        public const string SimId = "530205f6-c531-4c7a-b079-4e73679e2910"; // UniqueId in LethalFantasy.simdef
        public const int Port = 5000;
        public const string Website = "https://www.simhubdash.com/";
        public const string Guide = "https://github.com/EPIC3D/LethalFantasy-SimHub-Haptics/blob/main/docs/INSTALL.md";
        static readonly Version Oldest = new Version(9, 11, 5, 0); // first with external sim definitions

        readonly Game game;
        readonly string localData;
        public const string Publisher = "Nicolas Guilbert";
        /// <summary>For tests: is SimHub open, and who signed it.</summary>
        public Func<bool> Running = () => Process.GetProcessesByName("SimHubWPF").Length > 0;
        public Func<string, string> Signer = Authenticode.ValidSigner;

        string Links => Path.Combine(localData, "SimHub", "ExternalSims", "Registrations");
        /// <summary>The only file outside the game folder that the manager ever writes.</summary>
        public string LinkFile => Path.Combine(Links, SimId + ".simlink");
        public string PackageSimdef => game.Resolve(Game.DataName + "/extras/SimHubHaptics/LethalFantasy.simdef");
        /// <summary>What SimHub has registered now (a path), or null.</summary>
        public string Registered => File.Exists(LinkFile) ? ReadShared(LinkFile).Trim() : null;
        public string Folder { get; }
        public Version Version { get; }
        public string Exe => Folder == null ? null : Path.Combine(Folder, "SimHubWPF.exe");

        public SimHub(Game game, string folder, Version version, string localData)
        {
            this.game = game; Folder = folder; Version = version; this.localData = localData;
        }

        public static SimHub Find(Game game)
        {
            string folder = null;
            Version version = null; // SimHubWPF.exe itself always says 1.0.0
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\SimHub"))
            {
                folder = key?.GetValue("InstallDirectory") as string;
                version = Util.ParseVersion(key?.GetValue("LastInstalledVersion")?.ToString());
            }
            var places = new[] { folder, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "SimHub"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "SimHub") };
            folder = places.FirstOrDefault(p => !string.IsNullOrEmpty(p) && File.Exists(Path.Combine(p, "SimHubWPF.exe")));
            return new SimHub(game, folder, version, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        }

        static string ReadShared(string file) // the file may be open in SimHub or the game
        {
            using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(s)) return r.ReadToEnd();
        }

        static bool IsOurs(string simdef)
        {
            try { return Util.FromJson(ReadShared(simdef)) is Dictionary<string, object> d && string.Equals(d["UniqueId"] as string, SimId, StringComparison.OrdinalIgnoreCase); }
            catch (Exception) { return false; }
        }

        /// <summary>A file of the mod package in the game folder, or null.</summary>
        string PackageFile(string name) => new[] { Game.DataName + "/extras/SimHubHaptics/" + name, name }.Select(game.Resolve).FirstOrDefault(File.Exists);

        public List<SetupCheck> Check(InstalledMod mod)
        {
            var simdef = PackageFile("LethalFantasy.simdef");
            var profile = PackageFile("LethalFantasy-HF8.siprofile");
            return new List<SetupCheck> { CheckSimHub(), CheckMod(mod), CheckDefinition(simdef), CheckGame(), CheckReceiver(), new SetupCheck
            {
                Title = "Import the haptic profile and choose your motors", State = CheckState.Manual, CopyPath = profile,
                Text = "This depends on your device, so it cannot be checked here.",
                How = (profile == null ? "The example profile comes with the signed mod package.\n" : "")
                    + "1. In SimHub open ShakeIt Motors and import the profile LethalFantasy-HF8.siprofile.\n2. Open each of the two effects and choose the physical motor for every output.\n"
                    + "3. Bass shaker: use ShakeIt Bass Shakers with [GameRawData.Custom_BassShaker] and its own sound output, not your headphones."
            } };
        }

        SetupCheck CheckSimHub()
        {
            var c = new SetupCheck { Title = "Install SimHub", How = "Download it from the official site, install it, and start it once. The Mod Manager does not install it for you." };
            if (Folder == null) { c.State = CheckState.ToDo; c.Text = "SimHub was not found on this computer."; }
            else if (Version != null && Version < Oldest) { c.State = CheckState.Problem; c.Text = "SimHub " + Util.Show(Version) + " is too old. Version 9.11.5 or newer is needed."; }
            else if (Signer(Exe) is var signer && signer != Publisher)
            {
                c.State = CheckState.Problem;
                c.Text = signer == null ? "The Windows signature of SimHubWPF.exe is missing or not valid. This may not be the original program: " + Folder
                    : "SimHubWPF.exe is signed by “" + signer + "”, not by the known publisher " + Publisher + ".";
                c.How = "Install SimHub again from the official site.";
            }
            else { c.State = CheckState.Done; c.Text = "Signed by " + Publisher + ", signature valid.\nSimHub" + (Version == null ? "" : " " + Util.Show(Version)) + " in " + Folder; }
            return c;
        }

        static SetupCheck CheckMod(InstalledMod mod)
        {
            var c = new SetupCheck { Title = "Install the SimHub Haptics mod", How = "Choose SimHub Haptics in the main window and press “Install”." };
            c.State = mod == null || mod.Disabled ? CheckState.ToDo : CheckState.Done;
            c.Text = mod == null ? "The mod is not installed." : mod.Disabled ? "The mod is turned off." : "Installed: version " + Util.Show(mod.Version) + ".";
            return c;
        }

        SetupCheck CheckDefinition(string simdef)
        {
            var c = new SetupCheck { Title = "Register the game in SimHub", CopyPath = simdef, How =
                (simdef == null ? "The file LethalFantasy.simdef comes with the signed mod package.\n" : "")
                + "1. In SimHub: Settings > Global, turn on the game definition authoring tools.\n2. Open the game definition editor in the left menu, and open LethalFantasy.simdef (Copy path).\n"
                + "3. Register the definition. Do not generate or save a new one: that gives it another ID.\n4. Choose LethalFantasy in the game list and activate it.\n"
                + "SimHub remembers only the path, so do not move or delete the file afterwards." };
            // the SimHub manual names both endings
            var link = new[] { ".simlink", ".shlink" }.Select(e => Path.Combine(Links, SimId + e)).FirstOrDefault(File.Exists);
            if (link == null)
            {
                var dropped = Path.Combine(localData, "SimHub", "ExternalSims", "Definitions");
                var found = Directory.Exists(dropped) ? Directory.GetDirectories(dropped).SelectMany(d => Directory.GetFiles(d, "*.simdef")).FirstOrDefault(IsOurs) : null;
                c.State = found != null ? CheckState.Done : CheckState.ToDo;
                c.Text = found != null ? "Registered: " + found : "LethalFantasy is not registered in SimHub.";
                return c;
            }
            string target;
            try { target = ReadShared(link).Trim(); } catch (IOException) { target = ""; }
            if (target == "" || !File.Exists(target)) { c.State = CheckState.Problem; c.Text = "SimHub looks for a file that no longer exists: " + target + "\nRegister the definition again."; }
            else if (!IsOurs(target)) { c.State = CheckState.Problem; c.Text = "The registered file is not the original definition (its ID differs): " + target + "\nRegister the original file again."; }
            else
            {
                c.State = CheckState.Done;
                c.Text = "Registered: " + target;
                if (!target.StartsWith(game.Root + "\\", StringComparison.OrdinalIgnoreCase)) c.Text += "\nThis file is in another folder. That works as long as it stays there.";
            }
            return c;
        }

        SetupCheck CheckGame()
        {
            var c = new SetupCheck { Title = "Start the game once", How = "Start SimHub first, then the game. Come back here and press Check again." };
            var log = game.Resolve("BepInEx/LogOutput.log");
            var text = File.Exists(log) ? ReadShared(log) : null;
            if (text == null) { c.State = CheckState.ToDo; c.Text = "The game has not run with BepInEx yet."; }
            else if (!text.Contains("SimHub Telemetry")) { c.State = CheckState.ToDo; c.Text = "The mod was not loaded when the game last ran."; }
            else if (text.Contains("no game event patches were installed")) { c.State = CheckState.Problem; c.Text = "This version of the mod does not support this version of the game."; }
            else if (text.Contains("SimHub telemetry initialization failed") || text.Contains("UDP telemetry send failed"))
            { c.State = CheckState.Problem; c.Text = "The mod reported an error. See " + log; }
            else if (!text.Contains("First SimHub UDP telemetry packet sent")) { c.State = CheckState.Problem; c.Text = "The mod was loaded but sent nothing to SimHub. See " + log; }
            else { c.State = CheckState.Done; c.Text = "The game sent haptic data (last run: " + File.GetLastWriteTime(log).ToString("yyyy-MM-dd HH:mm") + ")."; }
            return c;
        }

        SetupCheck CheckReceiver()
        {
            var c = new SetupCheck { Title = "SimHub receives the game", How = "If the game is running and nothing arrives: in SimHub choose the LethalFantasy external game. Hide an older hand-made LethalFantasy entry, if there is one." };
            var log = Folder == null ? null : Path.Combine(Folder, "Logs", "SimHub.txt");
            string last = null;
            if (log != null && File.Exists(log))
                last = ReadShared(log).Split('\n').LastOrDefault(l => l.Contains(SimId) && (l.Contains("External sim definition loaded") || l.Contains("mismatch") || l.Contains("definition unloaded"))
                    || l.Contains("External sim link issue") && l.Contains("LethalFantasy"));
            if (last == null) { c.State = CheckState.ToDo; c.Text = "SimHub has not loaded the LethalFantasy definition yet. Start or restart SimHub."; }
            else if (!last.Contains("External sim definition loaded")) { c.State = CheckState.Problem; c.Text = "SimHub reports: " + last.Trim(); }
            else
            {
                c.State = CheckState.Done;
                c.Text = "SimHub loaded the LethalFantasy definition.";
                if (Game.IsRunning())
                {
                    var listening = IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(e => e.Port == Port);
                    var started = Running();
                    if (!started) { c.State = CheckState.ToDo; c.Text += "\nThe game is running, but SimHub is not. Start SimHub."; }
                    else if (!listening) { c.State = CheckState.Problem; c.Text += "\nThe game and SimHub are running, but nothing listens on port 5000."; }
                    else c.Text += "\nThe game and SimHub are running, and port 5000 is open.";
                }
            }
            return c;
        }
    }
}
