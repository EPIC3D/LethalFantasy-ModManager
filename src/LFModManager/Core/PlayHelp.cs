using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace LFModManager.Core
{
    /// <summary>Setup help for Virtual Reality and Gamepad. The checks only read.</summary>
    public static class PlayHelp
    {
        public const string Vr = "VirtualReality", Pad = "Gamepad";

        static SetupCheck Installed(InstalledMod mod, string name) => new SetupCheck
        {
            Title = name + " is installed and on", State = mod != null && !mod.Disabled ? CheckState.Done : CheckState.ToDo,
            Text = mod == null ? "The mod is missing." : "Version " + Util.Show(mod.Version) + (mod.Disabled ? ", turned off." : "."), How = mod == null ? "Install it in the Mod Manager first." : "Turn it on in the Mod Manager."
        };

        static SetupCheck Enabled(Game game, InstalledMod mod)
        {
            var now = ConfigFile.Value(game, mod, "General", "Enabled");
            var on = !string.Equals(now, "false", StringComparison.OrdinalIgnoreCase);
            return new SetupCheck { Title = "Turned on in the settings of the mod", State = on ? CheckState.Done : CheckState.ToDo, Text = now == null ? "There is no settings file yet. The mod writes it at the first start of the game, and is on by default." : on ? "General.Enabled = true." : "General.Enabled = false.",
                How = "The mod does nothing while this is off.", FixLabel = "Turn on for me", Fix = on ? null : (Func<Tasks, System.Threading.Tasks.Task<bool>>)(t => t.ChangeSettings(mod, ConfigFile.Change(game, mod, "General", "Enabled", "true"))) };
        }

        static string Key(Game game, InstalledMod mod, string section, string key, string normal) => (mod == null ? null : ConfigFile.Value(game, mod, section, key)) ?? normal;

        /// <summary>The program that shows pictures in the headset, as registered in Windows.</summary>
        public class VrRuntime
        {
            public string File, Name;
            public bool Exists;
            /// <summary>Null = not known how to tell.</summary>
            public bool? Runs;

            public static VrRuntime Find()
            {
                string file = Environment.GetEnvironmentVariable("XR_RUNTIME_JSON");
                try
                {
                    if (string.IsNullOrEmpty(file))
                        using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)) using (var key = root.OpenSubKey(@"SOFTWARE\Khronos\OpenXR\1")) file = key?.GetValue("ActiveRuntime") as string;
                }
                catch (Exception ex) when (ex is System.Security.SecurityException || ex is UnauthorizedAccessException) { }
                if (string.IsNullOrEmpty(file)) return null;
                bool Has(string text) => file.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
                var steam = Has("steamxr") || Has("SteamVR"); var meta = Has("oculus"); var desktop = Has("virtualdesktop") || Has("Virtual Desktop");
                var process = steam ? "vrserver" : meta ? "OVRServer_x64" : desktop ? "VirtualDesktop.Server" : null;
                return new VrRuntime { File = file, Exists = System.IO.File.Exists(file), Name = steam ? "SteamVR" : meta ? "Meta Quest Link" : desktop ? "Virtual Desktop" : Has("MixedReality") ? "Windows Mixed Reality" : Path.GetFileNameWithoutExtension(file),
                    Runs = process == null ? (bool?)null : IsRunning(process) };
            }

            static bool IsRunning(string name) { var p = Process.GetProcessesByName(name); foreach (var x in p) x.Dispose(); return p.Length > 0; }
        }

        public static List<SetupCheck> CheckVr(Game game, ScanResult scan, VrRuntime runtime)
        {
            var mod = scan.Installed.FirstOrDefault(i => i.Mod?.Id == Vr);
            var pad = scan.Installed.FirstOrDefault(i => i.Mod?.Id == Pad && !i.Disabled);
            var hands = scan.Installed.Any(i => i.Mod?.Id == "HandleWithCare" && !i.Disabled);
            var list = new List<SetupCheck> { Installed(mod, "Virtual Reality") };
            list.Add(new SetupCheck { Title = "A VR program is chosen in Windows (OpenXR)", State = runtime == null ? CheckState.ToDo : runtime.Exists ? CheckState.Done : CheckState.Problem,
                Text = runtime == null ? "None is set." : runtime.Exists ? "Active: " + runtime.Name + "." : "Set to " + runtime.File + ", but this file does not exist.",
                How = "Set the one that your headset uses:\n• SteamVR: Settings → OpenXR → “Set SteamVR as OpenXR Runtime”.\n• Meta Quest Link: Settings → General → “Set Meta Quest Link as active”." });
            if (runtime != null && runtime.Exists)
                list.Add(new SetupCheck { Title = "Start " + runtime.Name + " before the game", State = runtime.Runs == true ? CheckState.Done : runtime.Runs == false ? CheckState.ToDo : CheckState.Manual,
                    Text = runtime.Runs == true ? runtime.Name + " is running." : runtime.Runs == false ? runtime.Name + " is not running." : "Cannot be checked here.",
                    How = "Turn on the headset and start its program first, then the game. Otherwise the game may run on the flat screen or show a gray picture." });
            if (mod != null) list.Add(Enabled(game, mod));
            if (hands) list.Add(new SetupCheck { Title = "Handle With Care is on too", State = CheckState.Manual, Text = "It is not made for VR yet.", How = "Its 3D hands and view effects may look wrong in the headset. If something disturbs you, turn it off for VR." });
            double Turn(string value) => double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0;
            if (mod != null && pad != null && Turn(Key(game, mod, "Comfort", "SnapTurnDegrees", "0")) > 0 && Turn(Key(game, pad, "General", "SnapTurn", "0")) > 0)
                list.Add(new SetupCheck { Title = "Only one snap turn", State = CheckState.Problem, Text = "Snap turn is set in both Virtual Reality and Gamepad.", How = "Set Comfort.SnapTurnDegrees of Virtual Reality or SnapTurn of Gamepad to 0." });
            list.Add(new SetupCheck { Title = "Before you play", State = CheckState.Manual, Text = "This VR mod is an early, experimental version.",
                How = "• Read the safety notes of your headset. Stop at once if you feel unwell.\n• Sit down, keep the space around you clear, and take a break at least every 30 minutes.\n• Set the distance of your eyes (IPD) in the headset.\n• Look straight ahead and press " + Key(game, mod, "General", "RecenterKey", "F8") + " to center the view.\n• Keyboard and mouse or a controller are needed; VR hand controllers are not supported." });
            return list;
        }

        // ---------- controllers ----------
        [StructLayout(LayoutKind.Sequential)] struct XState { public uint Packet; public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
        [DllImport("xinput1_4.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int XInputGetState(int i, out XState s);
        [StructLayout(LayoutKind.Sequential)] struct JoyInfo { public int Size, Flags, X, Y, Z, R, U, V, Buttons, Number, Pov, Reserved1, Reserved2; }
        [DllImport("winmm.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int joyGetPosEx(int id, ref JoyInfo info);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct JoyCaps
        {
            public ushort Maker, Product;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 19)] public int[] Limits;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string RegKey;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Driver;
        }
        [DllImport("winmm.dll", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int joyGetDevCapsW(IntPtr id, out JoyCaps caps, int size);

        /// <summary>The controllers that the mod would find, in the same two ways.</summary>
        public static List<string> Controllers()
        {
            var found = new List<string>();
            try { for (int i = 0; i < 4; i++) if (XInputGetState(i, out _) == 0) found.Add("Xbox type (XInput)"); } catch (DllNotFoundException) { }
            if (found.Count > 0) return found; // the same pad also shows up below
            for (int i = 0; i < 16; i++)
            {
                var info = new JoyInfo { Size = Marshal.SizeOf(typeof(JoyInfo)), Flags = 0xFF };
                if (joyGetPosEx(i, ref info) != 0 || joyGetDevCapsW((IntPtr)i, out var c, Marshal.SizeOf(typeof(JoyCaps))) != 0) continue;
                found.Add(Name(c.Maker, c.Product));
            }
            return found;
        }

        internal static string Name(int maker, int product) => maker != 0x054C ? "Other controller" : product == 0x05C4 || product == 0x09CC || product == 0x0BA0 ? "DualShock 4" : product == 0x0CE6 || product == 0x0DF2 ? "DualSense" : "PlayStation controller";

        public static List<SetupCheck> CheckPad(Game game, ScanResult scan, List<string> controllers)
        {
            var mod = scan.Installed.FirstOrDefault(i => i.Mod?.Id == Pad);
            var list = new List<SetupCheck> { Installed(mod, "Gamepad") };
            list.Add(new SetupCheck { Title = "A controller is connected", State = controllers.Count > 0 ? CheckState.Done : CheckState.ToDo, Text = controllers.Count > 0 ? "Found: " + string.Join(", ", controllers) + "." : "None found.",
                How = "Connect it with a USB cable and turn it on, then press “Check again”.\n• Steam Controller, Steam Deck and others: start the game from Steam with Steam Input on." });
            if (mod != null) list.Add(Enabled(game, mod));
            if (controllers.Any(c => c != "Xbox type (XInput)")) list.Add(new SetupCheck { Title = "PlayStation controllers: use the cable", State = CheckState.Manual, Text = "Rumble and touchpad work over USB only, not over Bluetooth.", How = "" });
            list.Add(new SetupCheck { Title = "Good to know", State = CheckState.Manual, Text = "Tested only with a DualShock 4 over USB. Other controllers should work, but nobody has confirmed it yet.",
                How = "• Left stick moves, right stick turns, A / Cross jumps, X / Square interacts, Start pauses. The full table is in the read me.\n• Strength of the rumble, turn speed and dead zone are in the settings of the mod.\n• If a PlayStation controller acts twice, another program (DS4Windows, Steam Input) also passes it on: use only one of them." });
            return list;
        }
    }
}
