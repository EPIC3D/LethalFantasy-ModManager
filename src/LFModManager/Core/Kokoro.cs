using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using Microsoft.Win32;

namespace LFModManager.Core
{
    /// <summary>
    /// Setup help for the optional live voice of Text to Speech. The checks only read; the user runs the commands. Python and
    /// Kokoro live outside the game folder, so the manager neither installs nor starts them.
    /// </summary>
    public class Kokoro
    {
        public const string PythonSite = "https://www.python.org/downloads/windows/";
        public const string KokoroSite = "https://github.com/hexgrad/kokoro";
        public const string Guide = "https://github.com/EPIC3D/LethalFantasy-TTS#optional-live-kokoro-tts-for-lines-without-a-voice-file";
        // one exact version of the server script, known by checksum
        public const string Script = "https://raw.githubusercontent.com/EPIC3D/LethalFantasy-TTS/a31245efe358ba97ed1179041764f2794d97b9f9/server/tts_server.py";
        public const string ScriptSha256 = "ce5da9817e04a17c6057b6f4da7dcd3706c5b379e17d6b3290532653b2a4bf41";
        const string DefaultUrl = "http://127.0.0.1:5123";

        public readonly string Folder;
        readonly string python; // null = not found
        readonly Func<string, bool> answers;

        public Kokoro(string folder, string python, Func<string, bool> answers) { Folder = folder; this.python = python; this.answers = answers; }

        public static Kokoro Find() => new Kokoro(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "lf-kokoro"), FindPython(), Answers);

        /// <summary>A Python that Kokoro works with (3.10 to 3.12), as registered in Windows; the newest one.</summary>
        static string FindPython()
        {
            foreach (var version in new[] { "3.12", "3.11", "3.10" })
                foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                    try
                    {
                        using (var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                        using (var key = root.OpenSubKey(@"SOFTWARE\Python\PythonCore\" + version + @"\InstallPath"))
                        {
                            var exe = key?.GetValue("ExecutablePath") as string ?? (key?.GetValue("") is string d ? Path.Combine(d, "python.exe") : null);
                            if (exe != null && File.Exists(exe)) return exe;
                        }
                    }
                    catch (Exception ex) when (ex is System.Security.SecurityException || ex is UnauthorizedAccessException || ex is ArgumentException) { }
            return null;
        }

        /// <summary>Asks the server on this computer whether it is ready. Never another computer.</summary>
        static bool Answers(string url)
        {
            if (!Uri.TryCreate(url.TrimEnd('/') + "/health", UriKind.Absolute, out var uri) || uri.Scheme != "http" || !uri.IsLoopback) return false;
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(uri);
                request.Timeout = 1500; request.Proxy = null; request.AllowAutoRedirect = false;
                using (var r = (HttpWebResponse)request.GetResponse()) return r.StatusCode == HttpStatusCode.OK;
            }
            catch (WebException) { return false; }
        }

        static string Sha256(string file) { try { return Util.Sha256(File.ReadAllBytes(file)); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return null; } }
        static string Quote(string s) => "\"" + s + "\"";
        string Own(string file) => Path.Combine(Folder, file);

        public List<SetupCheck> Check(Game game, InstalledMod tts)
        {
            var list = new List<SetupCheck>();
            SetupCheck Add(string title, bool done, string text, string how, string command = null)
            {
                var c = new SetupCheck { Title = title, State = done ? CheckState.Done : CheckState.ToDo, Text = text, How = how, Command = command };
                list.Add(c);
                return c;
            }
            var url = (tts == null ? null : VoicePacks.Setting(game, tts, "ServerUrl")) ?? DefaultUrl;
            var ownPython = Own(@"Scripts\python.exe");
            var running = answers(url);
            // an own setup in another folder works too: if the server answers, the steps before it are done
            var hasPython = running || python != null || File.Exists(ownPython);
            var packages = Own(@"Lib\site-packages");
            var hasKokoro = running || Directory.Exists(Path.Combine(packages, "kokoro")) && File.Exists(Path.Combine(packages, "soundfile.py"));
            var file = Own("tts_server.py");
            var otherScript = File.Exists(file) && Sha256(file) != ScriptSha256;
            var hasScript = running || File.Exists(file) && !otherScript;

            Add("Text to Speech is installed", tts != null, tts != null ? "Version " + Util.Show(tts.Version) + "." : "The mod is missing.", "Install Text to Speech in the Mod Manager first.");
            Add("Python 3.10, 3.11 or 3.12", hasPython, running ? "The server already runs." : python != null ? "Found: " + python : "Not found. Kokoro does not work with Python 3.13 or newer.",
                "Get a 64-bit Python 3.12 from python.org (button below), install it, then press “Check again”.");
            Add("Kokoro in a folder of its own", hasKokoro, hasKokoro ? "Ready." : "Missing in " + Folder,
                hasPython ? "Open the Command Prompt (type cmd in the Start menu), paste this command and press Enter. It makes the folder and downloads Kokoro and what it needs from pypi.org, about 300 MB. The signature of the Mod Manager does not cover them; they come from their own makers. To remove it all later, delete the folder."
                    : "The command appears here when Python is installed.",
                hasPython ? (File.Exists(ownPython) ? "" : Quote(python ?? "") + " -m venv " + Quote(Folder) + " && ") + Quote(ownPython) + " -m pip install kokoro==0.9.4 soundfile==0.14.0" : null);
            Add("The small server script", hasScript, running ? "Ready." : hasScript ? "Ready, and exactly the version this Mod Manager knows." : otherScript ? "The tts_server.py in that folder is not the version this Mod Manager knows. If you did not change it yourself, download it again." : "tts_server.py is not in that folder yet.",
                "Paste this into the Command Prompt after the step before. It downloads one readable text file from the mod's GitHub page. “Check again” then compares its checksum.",
                "curl -L -o " + Quote(Own("tts_server.py")) + " " + Script);
            Add("The server runs", running, running ? "It answers at " + url + "." : "No answer at " + url + ".",
                "Paste this into the Command Prompt before you play, and keep that window open; close it to stop the voice. The first start also downloads the voice model from huggingface.co, about 310 MB. It is ready when “Kokoro ready” appears.",
                hasScript ? Quote(ownPython) + " " + Quote(file) : null);
            var on = tts != null && string.Equals(VoicePacks.Setting(game, tts, "UseServer"), "true", StringComparison.OrdinalIgnoreCase);
            var last = Add("The mod uses the server", on, on ? "UseServer = true." : "UseServer is off in the settings of the mod.", "Turn it on here or in the settings of the mod. If the settings file does not exist yet, start the game once with the mod.");
            if (tts != null && !on && VoicePacks.Setting(game, tts, "UseServer") != null) { last.FixLabel = "Turn on for me"; last.Fix = t => t.ChangeSettings(tts, ConfigFile.Change(game, tts, "General", "UseServer", "true")); }
            return list;
        }
    }
}
