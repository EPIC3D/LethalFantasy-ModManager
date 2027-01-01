using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using LFModManager.Core;

class Yes : IConsent
{
    public List<StepInfo> Asked = new List<StepInfo>();
    public int DeclineAt = -1;
    public Task<bool> Ask(StepInfo s) { Asked.Add(s); return Task.FromResult(Asked.Count - 1 != DeclineAt); }
}

/// <summary>Accepts everything and notes the progress; can press "Cancel" when a text appears.</summary>
class Watcher : IConsent, IProgressView
{
    public List<string> Shown = new List<string>(); public string StopAt; public readonly System.Threading.CancellationTokenSource Source = new System.Threading.CancellationTokenSource();
    public Task<bool> Ask(StepInfo s) => Task.FromResult(true);
    public void Show(string text, long done, long total, bool mayStop) { Shown.Add((mayStop ? "[stop] " : "") + text); if (StopAt != null && text.StartsWith(StopAt)) Source.Cancel(); }
    public System.Threading.CancellationToken Stop => Source.Token;
}

/// <summary>Sends some data, then nothing more until it is closed.</summary>
class Stalled : MemoryStream
{
    readonly TaskCompletionSource<int> closed = new TaskCompletionSource<int>(); bool first = true;
    public override Task<int> ReadAsync(byte[] b, int o, int n, System.Threading.CancellationToken c) { if (!first) return closed.Task; first = false; return Task.FromResult(10); }
    protected override void Dispose(bool d) { closed.TrySetException(new ObjectDisposedException("s")); base.Dispose(d); }
}

class Halt : IDownloader { public Task<byte[]> Get(string url, long limit, Action<long, long?> progress = null, System.Threading.CancellationToken stop = default) { stop.ThrowIfCancellationRequested(); return Task.FromResult(new byte[1]); } }

// stand-ins for the classes of the game
static class KiriSaveSystem { public static string File_, Memory; public static void Save() { if (Memory != null) File.WriteAllText(File_, Memory); Memory = null; } }
class ChallengeManager { [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] public void UnlockEverything() => File.WriteAllText(KiriSaveSystem.File_, "cheated"); }
class Settings { [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] public void ResetSaveFile() => File.Delete(KiriSaveSystem.File_); }

/// <summary>Accepts everything; something else happens during the first question.</summary>
class Meddler : IConsent { public Action Do; public Task<bool> Ask(StepInfo s) { Do?.Invoke(); Do = null; return Task.FromResult(true); } }

class Virus : IVirusScanner { public string Check(IDictionary<string, byte[]> f) => throw new ManagerException("threat"); }

class Web : IDownloader
{
    public Dictionary<string, byte[]> Pages = new Dictionary<string, byte[]>();
    public Task<byte[]> Get(string url, long limit, Action<long, long?> progress = null, System.Threading.CancellationToken stop = default) => Task.FromResult(Pages.TryGetValue(url, out var d) ? d : null);
}

static class Tests
{
    static readonly string Data = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
    static readonly SignatureChecker Key = new SignatureChecker(File.ReadAllText(Path.Combine(Data, "test-key.txt")));
    static int failed, passed;
    static byte[] D(string n) => File.ReadAllBytes(Path.Combine(Data, n));
    static readonly ModInfo Pad = Catalog.Mods.First(m => m.Id == "Gamepad");
    const string Home = "BepInEx/plugins/LethalFantasyGamepad/";
    static readonly string Temp = Path.Combine(Path.GetTempPath(), "lfmm-tests-" + Guid.NewGuid().ToString("N"));

    static void True(bool c, string what) { if (!c) throw new Exception("expected: " + what); }
    static void Refused(Func<Task> f, string part)
    {
        try { f().GetAwaiter().GetResult(); }
        catch (ManagerException e) { True(e.Message.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0, "'" + part + "' in: " + e.Message); return; }
        throw new Exception("was not refused: " + part);
    }
    static int part, parts = 1, number;
    static void Test(string name, Action a)
    {
        if (number++ % parts != part) return; // LFMM_PART=2/4 runs every fourth test: four at once are faster
        try { a(); passed++; Console.WriteLine("ok    " + name); }
        catch (Exception e) { failed++; Console.WriteLine("FAIL  " + name + "\n      " + e); }
    }

    static Game NewGame(bool bepinex = true)
    {
        var r = Path.Combine(Temp, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(r, "LethalFantasy_Data"));
        Directory.CreateDirectory(Path.Combine(r, "MonoBleedingEdge"));
        File.WriteAllText(Path.Combine(r, "LethalFantasy.exe"), "");
        if (bepinex)
        {
            Directory.CreateDirectory(Path.Combine(r, "BepInEx", "core"));
            Directory.CreateDirectory(Path.Combine(r, "BepInEx", "plugins"));
            File.WriteAllText(Path.Combine(r, "BepInEx", "core", "BepInEx.dll"), "");
            File.WriteAllText(Path.Combine(r, "winhttp.dll"), "");
        }
        return new Game(r);
    }
    class Text : IDownloader { public string Answer; public Task<byte[]> Get(string url, long limit, Action<long, long?> progress = null, System.Threading.CancellationToken stop = default) => Task.FromResult(Answer == null ? null : System.Text.Encoding.UTF8.GetBytes(Answer)); }
    static Tasks T(Game g, Yes y = null, Web w = null, bool running = false) => new Tasks(g, Key, w ?? new Web(), y ?? new Yes(), () => running);
    static bool Install(Game g, string zip, Yes y = null) => T(g, y).InstallFile(Path.Combine(Data, zip)).GetAwaiter().GetResult();
    static InstalledMod State(Game g) => new Scanner(g, Key).Scan().Of(Pad);
    static string Snapshot(Game g) => string.Join("|", g.Files("").Select(g.Relative).Where(f => !f.StartsWith("ModManager/activity") && !f.StartsWith("ModManager/backup")).OrderBy(f => f)
        .Select(f => f + Util.Sha256(File.ReadAllBytes(g.Resolve(f)))));

    /// <summary>A real dll with these [BepInPlugin(id, name, version)]; the attribute type is its own, which BepInEx accepts too.</summary>
    static byte[] Dll(params string[][] ids)
    {
        var file = "d" + Guid.NewGuid().ToString("N") + ".dll"; Directory.CreateDirectory(Temp);
        var a = AppDomain.CurrentDomain.DefineDynamicAssembly(new System.Reflection.AssemblyName("X"), System.Reflection.Emit.AssemblyBuilderAccess.Save, Temp);
        var m = a.DefineDynamicModule("X", file);
        var t = m.DefineType("BepInEx.BepInPlugin", System.Reflection.TypeAttributes.Public, typeof(Attribute));
        var c = t.DefineConstructor(System.Reflection.MethodAttributes.Public, System.Reflection.CallingConventions.Standard, new[] { typeof(string), typeof(string), typeof(string) });
        var il = c.GetILGenerator(); il.Emit(System.Reflection.Emit.OpCodes.Ldarg_0); il.Emit(System.Reflection.Emit.OpCodes.Call, typeof(Attribute).GetConstructor(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null, new Type[0], null)); il.Emit(System.Reflection.Emit.OpCodes.Ret);
        t.CreateType(); var n = 0;
        foreach (var i in ids) { var p = m.DefineType("P" + n++, System.Reflection.TypeAttributes.Public); p.SetCustomAttribute(new System.Reflection.Emit.CustomAttributeBuilder(c, i)); p.CreateType(); }
        a.Save(file); return File.ReadAllBytes(Path.Combine(Temp, file));
    }
    static void Put(Game g, string path, byte[] data) { var f = g.Resolve(path); Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllBytes(f, data); }
    static int Find(byte[] h, string s) { for (int i = 0; ; i++) if (s.Select((c, n) => h[i + n] == c).All(x => x)) return i; }
    [System.Runtime.InteropServices.DllImport("kernel32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool CreateHardLink(string name, string existing, IntPtr zero);

    static int Main(string[] args)
    {
        if (Environment.GetEnvironmentVariable("LFMM_PART")?.Split('/') is string[] x && x.Length == 2) { part = int.Parse(x[0]) - 1; parts = int.Parse(x[1]); }
        Test("ed25519: RFC 8032 vectors", () =>
        {
            byte[] X(string h) => Enumerable.Range(0, h.Length / 2).Select(i => Convert.ToByte(h.Substring(i * 2, 2), 16)).ToArray();
            True(Ed25519.Verify(X("d75a980182b10ab7d54bfed3c964073a0ee172f3daa62325af021a68f707511a"), new byte[0],
                X("e5564300c360ac729086e2cc806e828a84877f1eb8e5d974d873e065224901555fb8821590a33bacc61e39701cf9b46bd25bf5f0595bbe24655141438e7a100b")), "vector 1");
            True(Ed25519.Verify(X("3d4017c3e843895a92b70aa74d1b7ebc9c982ccf2ec4968cc0cd55f12af4660c"), X("72"),
                X("92a009a9f0d4cab8720e820b5f642540a2b27b5416503f8fb3762223ebdb69da085ac1e43e15996e458f3613d0f11d8c387b2eaeb4302aeeb00d291612bb0c00")), "vector 2");
        });
        Test("ed25519: agrees with the cryptography package, refuses changes", () =>
        {
            var order = System.Numerics.BigInteger.Pow(2, 252) + System.Numerics.BigInteger.Parse("27742317777372353535851937790883648493");
            foreach (var v in Util.FromJson<List<Dictionary<string, string>>>(File.ReadAllText(Path.Combine(Data, "vectors.json"))))
            {
                byte[] k = Convert.FromBase64String(v["Key"]), m = Convert.FromBase64String(v["Message"]), s = Convert.FromBase64String(v["Signature"]);
                True(Ed25519.Verify(k, m, s), "valid");
                for (int i = 0; i < 64; i += 9) { var b = (byte[])s.Clone(); b[i] ^= 1; True(!Ed25519.Verify(k, m, b), "changed signature " + i); }
                if (m.Length > 0) { var b = (byte[])m.Clone(); b[m.Length / 2] ^= 1; True(!Ed25519.Verify(k, b, s), "changed message"); }
                // s + L is the same number for the curve but not a canonical signature
                var big = (new System.Numerics.BigInteger(s.Skip(32).Concat(new byte[] { 0 }).ToArray()) + order).ToByteArray();
                Array.Resize(ref big, 32);
                True(!Ed25519.Verify(k, m, s.Take(32).Concat(big).ToArray()), "s + L");
            }
            True(!Ed25519.Verify(new byte[32], new byte[0], new byte[64]), "zeros");
            True(!Ed25519.Verify(new byte[31], new byte[0], new byte[63]), "wrong lengths");
        });
        Test("settings: read, checked, only the chosen lines change, undo", () =>
        {
            var g = NewGame(); True(Install(g, "pad-0.1.0.zip"), "installed");
            Directory.CreateDirectory(g.Resolve("BepInEx/config"));
            var path = "BepInEx/config/" + Pad.Guids[0] + ".cfg";
            var text = "## Settings file\r\n\r\n[A = b]\r\n\r\n## Says é.\r\n# Setting type: Boolean\r\n# Default value: true\r\nOn = true\r\n\r\n# Setting type: Single\r\n# Default value: 1\r\n# Acceptable value range: From 0 to 2.5\r\nSize = 1\r\n"
                + "\r\n[C]\r\n# Setting type: Mode\r\n# Acceptable values: Off, Low, High\r\nMode = Off\r\n# Setting type: String\r\nText = x = y\r\n# Setting type: Int32\r\nCount = 3\r\nplain=1";
            File.WriteAllText(g.Resolve(path), text);
            var mod = State(g);
            True(ConfigFile.Of(g, mod).Single() == path, "found");
            var f = ConfigFile.Read(g, path);
            ConfigEntry E(string k) => f.Entries.Single(e => e.Key == k);
            True(f.Entries.Count == 6 && E("On").Section == "A = b" && E("On").Description == "Says é." && E("Size").Max == 2.5 && E("Mode").Choices.Count == 3 && E("Text").Value == "x = y" && E("plain").Description == "", "parsed");
            True(E("Size").Problem("0.5") == null && E("Size").Problem("0,5") != null && E("Size").Problem("3") != null && E("Size").Problem("NaN") != null && E("Count").Problem("1.5") != null && E("Count").Problem("99999999999") != null && E("Mode").Problem("Mid") != null && E("Text").Problem("a\n[Evil]") != null && E("On").Problem("1") != null, "values checked");
            True(f.With(new Dictionary<ConfigEntry, string>()).SequenceEqual(File.ReadAllBytes(g.Resolve(path))), "unchanged without changes");
            var change = new Dictionary<ConfigFile, Dictionary<ConfigEntry, string>> { [f] = new Dictionary<ConfigEntry, string> { [E("Size")] = "0.5", [E("plain")] = "2" } };
            Refused(() => T(g, null, null, true).ChangeSettings(mod, change), "running");
            var before = Snapshot(g);
            var y = new Yes();
            True(T(g, y).ChangeSettings(mod, change).GetAwaiter().GetResult() && y.Asked.Count == 2, "changed in two steps");
            True(File.ReadAllText(g.Resolve(path)) == text.Replace("Size = 1", "Size = 0.5").Replace("plain=1", "plain = 2"), "only these lines");
            Refused(() => T(g).ChangeSettings(mod, change), "meantime");
            True(State(g).Trust == Trust.Signed, "mod still signed");
            var name = ConfigFile.Subject(mod);
            True(T(g).UndoProblem(name) == null && T(g).Undo(name, "x").GetAwaiter().GetResult() && Snapshot(g) == before, "undone");
            var bad = new Dictionary<ConfigFile, Dictionary<ConfigEntry, string>> { [new ConfigFile("BepInEx/config/BepInEx.cfg", File.ReadAllBytes(g.Resolve(path)))] = new Dictionary<ConfigEntry, string> { [E("Size")] = "2" } };
            Refused(() => T(g).ChangeSettings(mod, bad), "not a settings file");
            True(!ConfigFile.IsPath("BepInEx/config/../plugins/x.cfg") && !ConfigFile.IsPath("BepInEx/plugins/x.cfg") && !ConfigFile.IsPath("BepInEx/config/x.dll"), "paths");
        });
        Test("voice packs: counted, missing ones reported, never taken for the mod", () =>
        {
            var g = NewGame(); var tts = Catalog.Mods.First(m => m.Id == "TTS"); const string dir = "BepInEx/plugins/LethalFantasyTTS/";
            var mod = new InstalledMod { Mod = tts, Name = tts.Name, Files = { [dir + "LFTTS.dll"] = "" } };
            True(VoicePacks.Of(g, mod).Missing && VoicePacks.Of(g, State(g)) == null, "none");
            foreach (var f in new[] { "en/RED/a.ogg", "en/AKIPO/a.ogg", "en/AKIPO/b.ogg", "en/AKIPO/b.txt", "hu/STORY/a.ogg" }) { Directory.CreateDirectory(Path.GetDirectoryName(g.Resolve(dir + "voices/" + f))); File.WriteAllText(g.Resolve(dir + "voices/" + f), ""); }
            var v = VoicePacks.Of(g, mod);
            True(!v.Missing && v.Text == "Voices (en): Akipo 2, Red Twin 1\nVoices (hu): Audiobook 1", v.Text);
            Directory.CreateDirectory(g.Resolve("BepInEx/config")); File.WriteAllText(g.Resolve("BepInEx/config/lf-tts.cfg"), "[General]\nUseVoicePack = false\n");
            True(VoicePacks.Of(g, mod).Text.Contains("turned off"), "off");
            True(Install(g, "pad-0.1.0.zip"), "installed"); // own files beside a mod survive everything
            var own = Home + "voices/en/RED/mine.ogg"; Directory.CreateDirectory(Path.GetDirectoryName(g.Resolve(own))); File.WriteAllText(g.Resolve(own), "my voice");
            True(State(g).Trust == Trust.Signed && !State(g).Files.ContainsKey(own), "not counted as a change");
            True(Install(g, "pad-0.2.0.zip") && T(g).SetEnabled(Pad, false).GetAwaiter().GetResult() && T(g).SetEnabled(Pad, true).GetAwaiter().GetResult() && T(g).Uninstall(Pad).GetAwaiter().GetResult(), "update, off, on, remove");
            True(File.ReadAllText(g.Resolve(own)) == "my voice", "own voice kept");
            const string home = "https://github.com/EPIC3D/LethalFantasy-TTS/releases/download/v1.0.0/";
            string Asset(string n) => "{\"name\":\"" + n + "\",\"size\":5,\"browser_download_url\":\"" + home + n + "\"}";
            var w = new Web(); w.Pages["https://api.github.com/repos/" + tts.Repo + "/releases/latest"] = System.Text.Encoding.UTF8.GetBytes("{\"tag_name\":\"v1.0.0\",\"body\":\"\",\"assets\":[" + string.Join(",", new[] { "TTS-Voices-All.zip", "TTS-Voices-All.zip.sig", "TTS-plugin.zip" }.Select(Asset)) + "]}");
            var r = GitHub.Latest(w, tts.Repo).GetAwaiter().GetResult();
            True(r.ZipName == "TTS-plugin.zip" && !r.HasSignature, "the plugin zip, not the voices");
        });
        Test("voices: where they go, in order, all arrived", () =>
        {
            var g = NewGame(); const string dir = "BepInEx/plugins/T/"; var tts = new InstalledMod { Mod = Catalog.Mods.First(m => m.Id == "TTS"), Name = "TTS", Files = { [dir + "LFTTS.dll"] = "" } }; var n = 0;
            string Zip(params string[] files)
            {
                var path = Path.Combine(g.Root, "..", "voices" + n++ + ".zip");
                using (var z = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
                    foreach (var f in files) using (var s = new StreamWriter(z.CreateEntry(f).Open())) s.Write("OggS" + f.Split('/').Last());
                return path;
            }
            void Put(string f, string text = null) { var x = g.Resolve(dir + "voices/" + f); Directory.CreateDirectory(Path.GetDirectoryName(x)); File.WriteAllText(x, text ?? "OggS" + Path.GetFileName(f)); }
            string States(InstalledMod m) => string.Concat(VoicePackage.Check(g, m).Select(c => c.State.ToString()[0]));
            True(States(null) == "T" && States(tts) == "DT" && VoicePackage.Check(g, tts)[1].OpenPath == g.Resolve(dir + "voices"), "nothing yet");
            Put("en/RED/a.ogg"); Put("en/RED/b.ogg"); Put("LICENSE-VOICES.md");
            True(States(tts) == "DDD", "in order");
            var before = Snapshot(g);
            True(VoicePackage.Compare(g, tts, Zip("BepInEx/plugins/LethalFantasyTTS/voices/en/RED/a.ogg", "BepInEx/plugins/LethalFantasyTTS/voices/en/RED/b.ogg", "README.md")).Text.StartsWith("Everything arrived: all 2 files"), "all there");
            True(VoicePackage.Compare(g, tts, Zip("RED/a.ogg")).State == CheckState.Done && VoicePackage.Compare(g, tts, Zip("pack/en/RED/a.ogg")).State == CheckState.Done, "short layouts");
            var part = VoicePackage.Compare(g, tts, Zip("voices/en/RED/a.ogg", "voices/en/RED/c.ogg", "voices/hu/RED/a.ogg"));
            True(part.State == CheckState.ToDo && part.Text.Contains("Missing: 2 files") && part.Text.Contains(@"en\RED\c.ogg"), part.Text);
            Refused(() => { VoicePackage.Compare(g, tts, Zip("song.ogg", "../../x.ogg")); return Task.CompletedTask; }, "no voice files");
            var broken = Path.Combine(g.Root, "..", "broken.zip"); File.WriteAllText(broken, "no zip"); True(!VoicePackage.Looks(broken) && VoicePackage.Looks(Zip("RED/a.ogg")) && !VoicePackage.Looks(Zip("RED/a.ogg", "x.dll")), "recognised");
            Refused(() => { VoicePackage.Compare(g, tts, broken); return Task.CompletedTask; }, "damaged");
            True(Snapshot(g) == before, "nothing written");
            Put("en/RED/a.ogg", "OggSother"); True(VoicePackage.Compare(g, tts, Zip("RED/a.ogg")).Text.Contains("Different from the zip: 1 file"), "changed one");
            Put("en/RED/empty.ogg", ""); Put("AKIPO/x.ogg"); Put("en/RED/y.wav", "x");
            var order = VoicePackage.Check(g, tts)[2]; True(order.State == CheckState.Problem && order.Text.Contains("damaged: 1 file") && order.Text.Contains("find them: 2 files"), order.Text);
        });
        if (args.Length > 3) Test("a full-size voice pack is compared", () =>
        {
            var g = NewGame(); var tts = new InstalledMod { Mod = Catalog.Mods.First(m => m.Id == "TTS"), Files = { ["BepInEx/plugins/T/LFTTS.dll"] = "" } };
            Directory.CreateDirectory(Path.GetDirectoryName(g.Resolve("BepInEx/plugins/T/x"))); System.IO.Compression.ZipFile.ExtractToDirectory(args[3], Path.GetDirectoryName(g.Resolve("BepInEx/plugins/T/x")));
            var w = System.Diagnostics.Stopwatch.StartNew(); var r = VoicePackage.Compare(g, tts, args[3]); var t = w.ElapsedMilliseconds; w.Restart(); var o = VoicePackage.Check(g, tts);
            Console.WriteLine("      compare " + t + " ms, check " + w.ElapsedMilliseconds + " ms: " + r.Text + " / " + o[1].Text + " / " + o[2].Text);
            True(r.State == CheckState.Done && o.All(c => c.State == CheckState.Done), "complete");
        });
        Test("a very long path in the restore point", () =>
        {
            var g = NewGame(); var name = "BepInEx/plugins/" + new string('x', Math.Max(5, 230 - g.Root.Length - 30)) + ".txt";
            File.WriteAllText(g.Resolve(name), "old");
            var set = new ChangeSet(g); set.Write(name, new byte[] { 1 }); set.SaveRestorePoint("Test", "t"); set.Apply();
            var p = ChangeSet.Newest(g, "Test"); True(p.Item2.Entries[0].Copy != null, "short name used");
            var back = ChangeSet.Restoring(g, p.Item1, p.Item2); back.SaveRestorePoint("Test2", "t"); back.Apply(); True(File.ReadAllText(g.Resolve(name)) == "old", "restored");
        });
        Test("help for VR and gamepad", () =>
        {
            var g = NewGame(); InstalledMod M(string id) => new InstalledMod { Mod = Catalog.Mods.First(m => m.Id == id), Name = id, Files = { ["BepInEx/plugins/" + id + "/x.dll"] = "" } };
            string S(List<SetupCheck> l) => string.Concat(l.Select(c => c.State.ToString()[0]));
            var none = new ScanResult(); var all = new ScanResult { Installed = { M("VirtualReality"), M("Gamepad"), M("HandleWithCare") } };
            True(S(PlayHelp.CheckVr(g, none, null)) == "TTM" && S(PlayHelp.CheckVr(g, all, new PlayHelp.VrRuntime { File = "x", Name = "SteamVR", Exists = true, Runs = false })) == "DDTDMM", "vr");
            True(S(PlayHelp.CheckPad(g, none, new List<string>())) == "TTM" && S(PlayHelp.CheckPad(g, all, new List<string> { "DualShock 4" })) == "DDDMM", "pad");
            Directory.CreateDirectory(g.Resolve("BepInEx/config"));
            File.WriteAllText(g.Resolve("BepInEx/config/com.epicopy.lethalfantasyvr.cfg"), "[General]\n# Setting type: Boolean\nEnabled = false\n[Comfort]\nSnapTurnDegrees = 30\n"); File.WriteAllText(g.Resolve("BepInEx/config/" + Pad.Guids[0] + ".cfg"), "[General]\nSnapTurn = 45\n");
            var vr = PlayHelp.CheckVr(g, all, new PlayHelp.VrRuntime { File = "x", Exists = false }); True(S(vr) == "DPTMPM", S(vr));
            True(vr[2].Fix(T(g)).GetAwaiter().GetResult() && ConfigFile.Value(g, all.Installed[0], "General", "Enabled") == "true", "turned on");
            Console.WriteLine("      this computer: " + (PlayHelp.VrRuntime.Find()?.Name ?? "no VR") + ", running: " + PlayHelp.VrRuntime.Find()?.Runs + "; controllers: " + string.Join(", ", PlayHelp.Controllers()));
        });
        Test("live voice help: finds what is missing, turns the setting on", () =>
        {
            var g = NewGame(); var folder = Path.Combine(g.Root, "kokoro"); var tts = new InstalledMod { Mod = Catalog.Mods.First(m => m.Id == "TTS"), Name = "TTS", Files = { ["BepInEx/plugins/T/LFTTS.dll"] = "" } };
            string States(Kokoro k, InstalledMod m) => string.Concat(k.Check(g, m).Select(c => c.State == CheckState.Done ? "+" : "-"));
            True(States(new Kokoro(folder, null, u => false), null) == "------", "nothing");
            True(new Kokoro(folder, null, u => false).Check(g, tts)[2].Command == null, "no command without Python");
            True(new Kokoro(folder, @"C:\p y\python.exe", u => false).Check(g, tts)[2].Command.StartsWith("\"C:\\p y\\python.exe\" -m venv \"" + folder + "\" && "), "command");
            Directory.CreateDirectory(Path.Combine(folder, @"Lib\site-packages\kokoro")); File.WriteAllText(Path.Combine(folder, @"Lib\site-packages\soundfile.py"), ""); File.WriteAllText(Path.Combine(folder, "tts_server.py"), "");
            var step = new Kokoro(folder, "x", u => false).Check(g, tts); True(States(new Kokoro(folder, "x", u => false), tts) == "+++---" && step[3].Text.Contains("not the version") && step[4].Command == null, "another script is not started");
            string asked = null; True(States(new Kokoro(folder + "x", null, u => { asked = u; return true; }), tts) == "+++++-" && asked == "http://127.0.0.1:5123", "another setup that runs");
            True(new Kokoro(folder, "x", u => true).Check(g, tts)[5].Fix == null, "no settings yet");
            Directory.CreateDirectory(g.Resolve("BepInEx/config")); File.WriteAllText(g.Resolve("BepInEx/config/lf-tts.cfg"), "[General]\n# Setting type: Boolean\nUseServer = false\n");
            True(new Kokoro(folder, "x", u => true).Check(g, tts)[5].Fix(T(g)).GetAwaiter().GetResult() && States(new Kokoro(folder, "x", u => true), tts) == "++++++", "all done");
        });
        Test("texts to read: installed first, else only known GitHub pages", () =>
        {
            var g = NewGame();
            var docs = ModDocs.Of(g, Pad, null);
            True(docs.Count == 3 && docs.All(d => d.Url != null && ModDocs.Allowed(d.Url)), "from GitHub");
            foreach (var m in Catalog.Mods) { var c = ModDocs.Of(g, m, null).Single(ModDocs.IsChangelog); True(ModDocs.Allowed(c.Url) && c.Url.Contains(m.Repo + "/"), "changelog of " + m.Id); }
            True(!ModDocs.OfBepInEx(g).Any(ModDocs.IsChangelog), "BepInEx without its text"); File.WriteAllText(g.Resolve("changelog.txt"), "c"); True(ModDocs.Read(g, new Web(), ModDocs.OfBepInEx(g).Single(ModDocs.IsChangelog)).Result == "c", "BepInEx with it"); File.Delete(g.Resolve("changelog.txt"));
            True(!ModDocs.Allowed("https://raw.githubusercontent.com/x/y/HEAD/README.md") && !ModDocs.Allowed(docs[0].Url + "?a=b") && !ModDocs.Allowed(docs[0].Url.Replace("https", "http")), "others refused");
            Refused(() => ModDocs.Read(g, new Web(), docs[0]), "no README.md");
            var w = new Web(); w.Pages[docs[0].Url] = System.Text.Encoding.UTF8.GetBytes("a\u202eb\r\nc");
            True(ModDocs.Read(g, w, docs[0]).GetAwaiter().GetResult() == "ab\nc", "direction marks removed");
            True(Install(g, "pad-0.1.0.zip"), "installed");
            File.WriteAllText(g.Resolve(Home + "LICENSE"), "mine"); File.WriteAllText(g.Resolve(Home + "secret.json"), "x");
            docs = ModDocs.Of(g, Pad, State(g));
            True(docs.Count(ModDocs.IsLicense) == 1 && docs.Single(ModDocs.IsLicense).Path == Home + "LICENSE" && docs.All(d => !d.Name.EndsWith(".json")), "installed file first");
        });
        Test("install, update, undo, turn off/on, remove", () =>
        {
            var g = NewGame(); var y = new Yes();
            True(Install(g, "pad-0.1.0.zip", y), "installed"); True(y.Asked.Count == 3, "3 steps asked");
            True(State(g).Trust == Trust.Signed && State(g).Version == new Version(0, 1, 0, 0), "signed 0.1.0");
            Directory.CreateDirectory(g.Resolve("BepInEx/config")); File.WriteAllText(g.Resolve("BepInEx/config/x.cfg"), "mine");
            True(Install(g, "pad-0.2.0.zip"), "updated");
            True(!File.Exists(g.Resolve(Home + "old.txt")) && File.Exists(g.Resolve(Home + "new.txt")), "old file removed");
            True(State(g).Trust == Trust.Signed && State(g).Version == new Version(0, 2, 0, 0), "signed 0.2.0");
            Refused(() => T(g).InstallFile(Path.Combine(Data, "pad-0.1.0.zip")), "older");
            True(T(g).SetEnabled(Pad, false).Result, "off"); True(State(g).Disabled && State(g).Trust == Trust.Signed, "off, still signed");
            True(T(g).SetEnabled(Pad, true).Result, "on"); True(!State(g).Disabled && State(g).Trust == Trust.Signed, "on");
            True(T(g).Uninstall(Pad).Result, "removed"); True(State(g) == null && !Directory.Exists(g.Resolve("BepInEx/plugins/LethalFantasyGamepad")), "gone");
            True(File.ReadAllText(g.Resolve("BepInEx/config/x.cfg")) == "mine", "settings kept");
            True(T(g).Undo("Gamepad", "Gamepad").Result, "undo"); True(State(g).Trust == Trust.Signed, "back");
        });
        Test("a declined step changes nothing", () =>
        {
            for (int i = 0; i < 3; i++)
            {
                var g = NewGame(); Install(g, "pad-0.1.0.zip"); var before = Snapshot(g);
                True(!Install(g, "pad-0.2.0.zip", new Yes { DeclineAt = i }), "declined"); True(Snapshot(g) == before, "unchanged after decline " + i);
                True(new ActivityLog(g).Read().Last().Result == "declined", "logged");
            }
        });
        Test("bad packages are refused and write nothing", () =>
        {
            var g = NewGame(); var before = Snapshot(g);
            Refused(() => T(g).InstallFile(Path.Combine(Data, "unsigned.zip")), "signature");
            foreach (var p in new[] { "escape.zip|refused", "gamefile.zip|not allowed", "script.zip|script", "stranger.zip|not one of", "mixed.zip|something else" })
                Refused(() => T(g).InstallFile(Path.Combine(Data, p.Split('|')[0])), p.Split('|')[1]);
            var bad = Path.Combine(Temp, "bad.zip"); var d = D("pad-0.2.0.zip"); d[d.Length / 2] ^= 1;
            File.WriteAllBytes(bad, d); File.WriteAllBytes(bad + ".sig", D("pad-0.2.0.zip.sig"));
            Refused(() => T(g).InstallFile(bad), "NOT valid");
            Refused(() => T(g).InstallMod(Pad, new Release { Tag = "9", ZipUrl = "z" }), "not signed");
            Refused(() => T(g).InstallMod(Catalog.Mods[0], new Release { Tag = "9", ZipUrl = "z", SigUrl = "s" }), "not found");
            var w = new Web { Pages = { ["z"] = D("pad-0.2.0.zip"), ["s"] = D("pad-0.2.0.zip.sig") } };
            Refused(() => T(g, null, w).InstallMod(Catalog.Mods[0], new Release { Tag = "9", ZipUrl = "z", SigUrl = "s" }), "does not contain"); // signed, but another mod
            Refused(() => T(g, null, w).UpdateManager(new Release { Tag = "9", ZipUrl = "z", SigUrl = "s" }, new Version(0, 0)), "manager");
            True(Snapshot(g) == before, "nothing written");
        });
        Test("changed, extra and foreign files are shown", () =>
        {
            var g = NewGame(); Install(g, "pad-0.2.0.zip");
            File.WriteAllText(g.Resolve(Home + "extra.dll"), "x"); True(State(g).Trust == Trust.Modified, "extra dll");
            File.Delete(g.Resolve(Home + "extra.dll")); True(State(g).Trust == Trust.Signed, "clean");
            File.WriteAllText(g.Resolve("BepInEx/plugins/loose.dll"), "x");
            True(new Scanner(g, Key).Scan().Installed.Any(i => i.Mod == null && i.Trust == Trust.Unsigned), "foreign");
            File.AppendAllText(g.Resolve(Home + "LFGamepad.dll"), "x"); True(State(g).Trust == Trust.Modified, "changed");
            File.WriteAllText(g.Resolve(Scanner.PackagePath(Pad) + ".sig"), "x"); True(State(g).Trust == Trust.Unsigned, "no proof");
        });
        Test("an unsigned copy in another folder is replaced", () =>
        {
            var g = NewGame(); Directory.CreateDirectory(g.Resolve("BepInEx/plugins/Old"));
            File.WriteAllBytes(g.Resolve("BepInEx/plugins/Old/LFGamepad.dll"), Package.Unzip(D("unsigned.zip")).Values.First());
            True(State(g).Trust == Trust.Unsigned, "unsigned"); True(Install(g, "pad-0.2.0.zip"), "same version allowed");
            True(State(g).Trust == Trust.Signed && !Directory.Exists(g.Resolve("BepInEx/plugins/Old")), "replaced");
        });
        Test("old unsigned releases are recognised by checksum", () =>
        {
            var dll = Package.Unzip(D("unsigned.zip")).Values.First(); var bundle = new byte[] { 1, 2, 3 };
            var list = new KnownReleases(new List<KnownRelease> { new KnownRelease { Mod = "Gamepad", Release = "0.2.0", Files = new Dictionary<string, string> { ["LFGamepad.dll"] = Util.Sha256(dll), ["x.bundle"] = Util.Sha256(bundle), ["left-out.dll"] = "0" } } });
            var g = NewGame(); Directory.CreateDirectory(g.Resolve(Home.TrimEnd('/'))); var path = g.Resolve(Home + "LFGamepad.dll"); File.WriteAllBytes(path, dll);
            InstalledMod I(KnownReleases k = null) => new Scanner(g, Key, k ?? list).Scan().Of(Pad);
            True(I().Origin == Origin.Official && I().Proven && I().Trust == Trust.Unsigned && I().Release == "0.2.0", "official");
            File.WriteAllBytes(g.Resolve(Home + "x.bundle"), bundle); True(I().Origin == Origin.Official, "with bundle");
            File.WriteAllBytes(g.Resolve(Home + "x.bundle"), dll); True(I().Origin == Origin.Differs && !I().Proven, "changed bundle"); File.Delete(g.Resolve(Home + "x.bundle"));
            File.WriteAllText(g.Resolve(Home + "extra.dll"), "x"); True(I().Origin == Origin.Differs, "extra dll"); File.Delete(g.Resolve(Home + "extra.dll"));
            File.Move(path, path + ".disabled"); True(I().Origin == Origin.Official, "turned off"); File.Move(path + ".disabled", path);
            True(I(new KnownReleases(new List<KnownRelease>())).Origin == Origin.Unknown, "unknown version");
            True(!I().Blocked && new Scanner(g, Key, list).Scan().MayStart, "official may start");
            File.AppendAllText(path, "x"); True(I().Origin == Origin.Differs, "changed");
            True(I().Blocked && !new Scanner(g, Key, list).Scan().MayStart, "blocked"); True(T(g).SetEnabled(Pad, false).Result && !I().Blocked && new Scanner(g, Key, list).Scan().MayStart, "off: may start"); File.Move(path + ".disabled", path);
            File.WriteAllBytes(g.Resolve("BepInEx/plugins/fork.dll"), Package.Unzip(D("stranger.zip")).Values.First()); var s2 = new Scanner(g, Key, list).Scan(); True(s2.Blocked.Count == 1, "a mod with its own ID is not blocked");
            True(s2.Installed.Count(x => x.Mod == null && !string.IsNullOrEmpty(x.Guid) && x.Files.ContainsKey("BepInEx/plugins/fork.dll")) == 1, "the unknown mod is listed with its ID");
            Refused(() => T(g).InstallFile(Path.Combine(Data, "unsigned.zip")), "signature");
            True(KnownReleases.BuiltIn.Count > 30, "built-in list");
        });
        Test("an unknown mod can be turned off and on, one of ours cannot be turned on this way", () =>
        {
            var g = NewGame(); const string f = "BepInEx/plugins/fork.dll"; var data = Package.Unzip(D("stranger.zip")).Values.First();
            Directory.CreateDirectory(g.Resolve("BepInEx/plugins")); File.WriteAllBytes(g.Resolve(f), data);
            True(T(g).SetUnknownEnabled(f, false).Result && !File.Exists(g.Resolve(f)) && File.Exists(g.Resolve(f + ".disabled")), "off");
            var i = new Scanner(g, Key).Scan().Installed.Single(); True(i.Disabled && i.Guid != null, "listed as off");
            True(T(g).SetUnknownEnabled(f + ".disabled", true).Result && File.ReadAllBytes(g.Resolve(f)).SequenceEqual(data), "on, same bytes");
            Refused(() => T(g).SetUnknownEnabled(f, true), "changed");
            Refused(() => T(g, running: true).SetUnknownEnabled(f, false), "");
            File.WriteAllBytes(g.Resolve(f + ".disabled"), data); Refused(() => T(g).SetUnknownEnabled(f, false), "already"); True(File.Exists(g.Resolve(f)), "kept");
            File.Delete(g.Resolve(f)); File.WriteAllBytes(g.Resolve(f + ".disabled"), Package.Unzip(D("unsigned.zip")).Values.First());
            Refused(() => T(g).SetUnknownEnabled(f + ".disabled", true), "changed");
        });
        Test("release notes are plain text and the links are built from our repository", () =>
        {
            var r = new Release { Repo = "EPIC3D/x", Tag = "1.0", Notes = "a\r\nb\u202Ec\u0007\n" };
            True(r.NotesText == "a\nbc", "cleaned"); True(new Release().NotesText.Contains("no notes") && new Release().ChangesUrl == null, "none");
            True(new Release { Notes = new string('x', 50000) }.NotesText.Length < 20100, "limited");
            True(r.ChangesUrl == "https://github.com/EPIC3D/x/releases" && r.ReadmeUrl == "https://github.com/EPIC3D/x#readme", "links");
        });
        Test("the search looks only in the given places", () =>
        {
            var g = NewGame(); var parent = Path.GetDirectoryName(g.Root);
            True(Game.Search(new[] { parent }).Contains(g.Root, StringComparer.OrdinalIgnoreCase), "found"); True(Game.Search(new string[0]).Count == 0, "nothing given, nothing searched");
            True(Game.SearchPlaces().All(Directory.Exists), "existing places");
        });
        Test("the manager knows whether it lies in its place", () =>
        {
            var g = NewGame(); var deep = Path.Combine(g.Root, "LFModManager-0.1.1", "ModManager"); Directory.CreateDirectory(deep);
            True(Game.Around(deep) == g.Root && !Game.IsPlace(g.Root, deep) && !Game.IsPlace(g.Root, g.Root), "unzipped into its own folder: not in its place");
            True(Game.IsPlace(g.Root, g.Data) && Game.IsPlace(g.Root, g.Data.ToUpperInvariant() + "\\"), "in its place");
        });
        Test("game version and tested versions", () =>
        {
            void SetGame(Game x, string v)
            {
                var b = new List<byte>(new byte[1288]); foreach (var t in new[] { "LadyAlice", "LethalFantasy", "2022.3.62f1", "1.0", "1.0", v }) { b.AddRange(BitConverter.GetBytes(t.Length)); b.AddRange(System.Text.Encoding.ASCII.GetBytes(t)); while (b.Count % 4 != 0) b.Add(0); }
                b.AddRange(new byte[9000]); b.AddRange(BitConverter.GetBytes(5)); b.AddRange(System.Text.Encoding.ASCII.GetBytes("9.9.9")); File.WriteAllBytes(x.Resolve("LethalFantasy_Data/globalgamemanagers"), b.ToArray());
            }
            var g = NewGame(); True(GameSupport.Installed(g) == null, "no file: unknown");
            SetGame(g, "1.0.3"); True(GameSupport.Installed(g) == new Version(1, 0, 3), "read"); SetGame(g, "1.1"); True(GameSupport.Installed(g) == new Version(1, 1, 0), "short");
            True(GameSupport.Parse("# note\r\n1.0.2, 1.0.3\r\n").Count == 2 && GameSupport.Parse("1.0.3 and later").Count == 0 && GameSupport.Parse(null).Count == 0, "parse");
            SetGame(g, "1.0.3"); var y = new Yes(); True(Install(g, "pad-0.2.0.zip", y) && y.Asked.Any(a => a.What.Contains("Tested with your game version (1.0.3)")), "said before writing");
            True(GameSupport.Tested(State(g).GameVersions, new Version(1, 0, 3)) == true, "tested"); SetGame(g, "1.0.4");
            var s = new Scanner(g, Key).Scan(); True(s.MayStart && GameSupport.Text(s.Of(Pad).GameVersions, s.GameVersion).Contains("you have 1.0.4"), "only a warning");
            void Build(string id) => File.WriteAllText(g.Resolve("LethalFantasy_Data/boot.config"), "gc-max-time-slice=3\r\nbuild-guid=" + id + "\r\n");
            SetGame(g, "1.0.3"); Build("dae512c4a0514e7197877b535b3d50cd"); True(GameSupport.Installed(g) == new Version(1, 0, 3), "released build");
            Build(new string('a', 32)); s = new Scanner(g, Key).Scan(); var said = GameSupport.Text(s.Of(Pad).GameVersions, s.GameVersion, s.OtherBuildOf);
            True(s.MayStart && s.GameVersion == null && s.OtherBuildOf == new Version(1, 0, 3) && said.Contains("not the released 1.0.3") && !said.Contains("✔"), "test version with an old number");
            True(GameSupport.Untested(s.Of(Pad).GameVersions, s.GameVersion, s.OtherBuildOf) && GameSupport.Untested(GameSupport.Parse("1.0.3"), new Version(1, 0, 4), null), "marked at the mod");
            True(!GameSupport.Untested(GameSupport.Parse("1.0.3"), new Version(1, 0, 3), null) && !GameSupport.Untested(GameSupport.Parse(""), new Version(1, 0, 3), null), "tested or nothing known: not marked");
            SetGame(g, "1.0.4"); True(GameSupport.Installed(g, out var other) == new Version(1, 0, 4) && other == null, "new number: believed");
            var g2 = NewGame(); SetGame(g2, "1.0.3"); Install(g2, "pad-0.1.0.zip"); True(GameSupport.Tested(State(g2).GameVersions, new Version(1, 0, 3)) == null, "no list: not known");
            True(KnownReleases.BuiltIn.GameVersions("SimHubHaptics", "v1.2.0").Single() == new Version(1, 0, 2) && KnownReleases.BuiltIn.GameVersions("Manabound", "v0.2.1").Single() == new Version(1, 0, 3), "old releases");
        });
        Test("newest game version: only a plain number is accepted", () =>
        {
            Version L(string t) => GameSupport.Latest(new Text { Answer = t }).Result;
            True(L("{\n  \"version\": \"1.0.4\"\n}") == new Version(1, 0, 4), "read"); True(L(null) == null && L("x") == null && L("[]") == null && L("{}") == null && L("{\"version\":5}") == null, "anything else: unknown");
            True(L("{\"version\":\"1.0.4 get it at evil.example\"}") == null, "no text gets through");
            Refused(() => new GitHub().Get("https://raw.githubusercontent.com/someone/else/main/version.json", 10), "unexpected address");
        });
        Test("list of new mods: only news, only pages of the maintainer", () =>
        {
            List<NewMod> P(params string[] e) => NewMod.Parse("{\"mods\":[" + string.Join(",", e) + "]}");
            string E(string repo, string name = "X", string text = "t") => "{\"name\":\"" + name + "\",\"description\":\"" + text + "\",\"repo\":\"" + repo + "\"}";
            var one = P(E("EPIC3D/LethalFantasy-New", "New\\u202e\\nmod", "Does\\nthings")); True(one.Count == 1 && one[0].Name == "Newmod" && one[0].Description == "Doesthings" && one[0].Page == "https://github.com/EPIC3D/LethalFantasy-New", "read and cleaned");
            foreach (var bad in new[] { "Someone/Mod", "EPIC3D/../Someone", "EPIC3D/..", "EPIC3D/a/b", "EPIC3D/a?x", "EPIC3D/a#x", "EPIC3D/", "https://evil.example/EPIC3D/a", "EPIC3D/a\\n", "EPIC3D/a b", "EPIC3D@evil/a" }) True(P(E(bad)).Count == 0, bad);
            True(Catalog.Mods.All(m => P(E(m.Repo.ToLowerInvariant().Replace("epic3d/", "EPIC3D/"))).Count == 0) && P(E(Catalog.VoiceCrucibleRepo)).Count == 0, "known ones and Voice Crucible are not new");
            True(P(E("EPIC3D/a"), E("EPIC3D/A"), "5", "null", "{}", "{\"name\":5,\"repo\":\"EPIC3D/b\"}", "{\"name\":\"b\",\"repo\":[]}").Count == 1, "double and wrong entries");
            True(P(Enumerable.Range(0, 50).Select(n => E("EPIC3D/m" + n, new string('n', 500), new string('t', 5000))).ToArray()) is var many && many.Count == 20 && many[0].Name.Length == 40 && many[0].Description.Length == 200, "limits");
            foreach (var s in new[] { null, "", "x", "[]", "{}", "{\"mods\":5}" }) True((NewMod.Latest(new Text { Answer = s }).Result ?? new List<NewMod>()).Count == 0, "nothing: " + s);
            Refused(() => new GitHub().Get("https://raw.githubusercontent.com/EPIC3D/Other/main/mods.json", 10), "unexpected address");
        });
        Test("progress is shown, a download can be stopped, writing cannot", () =>
        {
            var none = System.Threading.CancellationToken.None; var data = new byte[300000]; long last = 0;
            True(GitHub.Receive(new MemoryStream(data), 400000, 300000, (d, t) => last = d, none).Result.Length == 300000 && last == 300000, "whole file");
            Refused(() => GitHub.Receive(new MemoryStream(data), 1000, null, null, none), "larger");
            var cut = new System.Threading.CancellationTokenSource(200); var stalled = false;
            try { True(GitHub.Receive(new Stalled(), 1000, null, null, cut.Token).Wait(5000), "hangs"); } catch (AggregateException ex) { stalled = ex.InnerException is OperationCanceledException; }
            True(stalled, "a stalled download can be stopped");
            True(Tasks.Size(10) == "1 KB" && Tasks.Size(3355443) == "3.2 MB", "sizes");
            Tasks W(Game x, Watcher v, string page) { var web = new Web(); web.Pages["z"] = File.ReadAllBytes(Path.Combine(Data, page)); web.Pages["s"] = File.ReadAllBytes(Path.Combine(Data, page + ".sig")); return new Tasks(x, Key, web, v, () => false); }
            var rel = new Release { Tag = "0.2.0", ZipUrl = "z", SigUrl = "s" };
            var g = NewGame(); var w = new Watcher(); True(W(g, w, "pad-0.2.0.zip").InstallMod(Pad, rel).Result, "installed");
            var order = new[] { "[stop] Connecting", "Checking the signature", "Virus check", "Saving a restore point", "Writing files… 1 / " }.Select(x => w.Shown.FindIndex(y => y.StartsWith(x))).ToList();
            True(order.All(x => x >= 0) && order.SequenceEqual(order.OrderBy(x => x)), "order: " + string.Join("; ", w.Shown)); True(!w.Shown.Any(x => x.StartsWith("[stop] W")), "no stop while writing");
            var g3 = NewGame(); True(W(g3, new Watcher { StopAt = "Writing files… 2" }, "pad-0.2.0.zip").InstallMod(Pad, rel).Result && State(g3).Trust == Trust.Signed, "writing is finished");
            var g2 = NewGame(); var cancel = new Watcher { StopAt = "Connecting" }; var before = Snapshot(g2);
            True(!new Tasks(g2, Key, new Halt(), cancel, () => false).InstallMod(Pad, rel).Result && Snapshot(g2) == before, "stopped, nothing written");
            True(new ActivityLog(g2).Read().Any(a => a.Result == "stopped"), "logged");
        });
        Test("the saved game is copied before the start, only when it changed", () =>
        {
            var g = NewGame(); var src = Path.Combine(g.Root, "outside.json"); True(SaveBackup.Make(g, src) == null && !Directory.Exists(g.Resolve(SaveBackup.Folder)), "no save yet");
            File.WriteAllText(src, "{\"entries\":[1]}"); var time = File.GetLastWriteTimeUtc(src);
            var a = SaveBackup.Make(g, src); True(a != null && File.ReadAllText(g.Resolve(a)) == File.ReadAllText(src), "copied"); True(SaveBackup.Make(g, src) == null, "unchanged: no second copy");
            File.WriteAllText(src, "{}"); System.Threading.Thread.Sleep(5); var b = SaveBackup.Make(g, src); True(b != null && File.ReadAllText(g.Resolve(a)).Contains("entries"), "after a reset the earlier copy is still there");
            True(Directory.GetFiles(g.Resolve(SaveBackup.Folder)).Length == 2 && File.ReadAllText(src) == "{}", "original untouched");
            True(SaveBackup.Source().EndsWith(@"AppData\LocalLow\LadyAlice\LethalFantasy\kiri_save.json"), "place");
        });
        Test("save guard: comes with the manager, install, off/on, undo, changed copy", () =>
        {
            var m = Catalog.Mods.Single(x => x.Id == "SaveGuard"); InstalledMod I(Game x) => new Scanner(x, Key).Scan().Of(m);
            True(Package.Plugins(m.BuiltInFile).Single().Guid == m.Guids[0] && !System.Text.Encoding.ASCII.GetString(m.BuiltInFile).Contains("Users"), "the embedded file is the plugin");
            var g = NewGame(); True(T(g).InstallBuiltIn(m).Result && I(g).Trust == Trust.Signed && new Scanner(g, Key).Scan().MayStart, "installed");
            True(T(g).SetEnabled(m, false).Result && I(g).Disabled && T(g).SetEnabled(m, true).Result && !I(g).Disabled, "off and on"); True(T(g).Undo(m.Id, m.Name).Result && I(g).Disabled, "undo");
            True(T(g).SetEnabled(m, true).Result, "on"); File.AppendAllText(g.Resolve(m.BuiltInPath), "x"); True(I(g).Blocked, "changed: blocked"); True(T(g).InstallBuiltIn(m).Result && I(g).Proven, "replaced");
            True(T(g).Uninstall(m).Result && I(g) == null, "removed");
        });
        Test("mod menu: comes with the manager and never collides with the one in RealityCheck", () =>
        {
            ModInfo Mod(string id) => Catalog.Mods.Single(x => x.Id == id); var m = Mod("ModMenu"); var rc = Mod("RealityCheck"); ScanResult S(Game x) => new Scanner(x, Key).Scan();
            True(Package.Plugins(m.BuiltInFile).Single().Guid == m.Guids[0] && Package.Plugins(Mod("SaveGuard").BuiltInFile).Single().Guid == Mod("SaveGuard").Guids[0], "each has its own file");
            True(Catalog.Mods.SelectMany(x => x.Guids.Concat(x.OldGuids)).GroupBy(x => x).All(x => x.Count() == 1), "every ID belongs to one mod");
            var g = NewGame(); True(T(g).InstallBuiltIn(m).Result && S(g).Of(m).Trust == Trust.Signed && S(g).Of(rc) == null && S(g).MayStart, "alone"); True(Catalog.Mods.Where(x => x.BuiltInPath != null).All(x => GameSupport.Parse(x.BuiltInGame).Count > 0) && S(g).Of(m).GameVersions.Contains(new Version(1, 0, 3)), "tested game versions");
            File.Copy(g.Resolve(m.BuiltInPath), g.Resolve("BepInEx/plugins/LFModMenu.dll")); True(S(g).Of(m).Proven && S(g).MayStart, "a second copy is no danger"); True(T(g).InstallBuiltIn(m).Result && !File.Exists(g.Resolve("BepInEx/plugins/LFModMenu.dll")), "and goes at the next install");
            File.AppendAllText(g.Resolve(m.BuiltInPath), "x"); True(S(g).Blocked.Single().Mod == m, "changed: blocked"); True(T(g).InstallBuiltIn(m).Result && S(g).MayStart, "replaced");
            if (args.Length < 2) return;
            foreach (var z in Directory.GetFiles(args[1], "*RealityCheck*.zip"))
            {
                var zip = File.ReadAllBytes(z); var pack = Package.Read(zip); True(pack.Mod == rc && !pack.Files.Keys.Any(k => k.Contains("LFModMenu")), "the package leaves the menu to the manager");
                var h = NewGame(); foreach (var f in Package.Unzip(zip)) { Directory.CreateDirectory(Path.GetDirectoryName(h.Resolve(f.Key))); File.WriteAllBytes(h.Resolve(f.Key), f.Value); }
                True(S(h).MayStart && S(h).Of(rc).Proven && S(h).Of(m).Proven && S(h).Of(rc).Files.Count == 1, "installed by hand: two mods, both original");
                var other = h.Resolve("BepInEx/plugins/Old/LFModMenu.dll"); Directory.CreateDirectory(Path.GetDirectoryName(other)); File.Copy(h.Resolve(m.BuiltInPath), other); File.WriteAllBytes(h.Resolve(m.BuiltInPath), m.BuiltInFile);
                True(S(h).Of(m).Proven && S(h).Of(m).Version == Package.Plugins(m.BuiltInFile).Single().Version && S(h).MayStart, "an old one elsewhere beside the new one"); File.AppendAllText(other, "x"); True(S(h).Of(m).Blocked, "unless it was changed");
                True(T(h).InstallBuiltIn(m).Result && !File.Exists(other) && S(h).Of(m).Trust == Trust.Signed && S(h).Of(rc).Proven && S(h).MayStart, "the manager's menu over it");
                True(T(h).SetEnabled(rc, false).Result && S(h).Of(rc).Disabled && !S(h).Of(m).Disabled, "off without the menu"); True(T(h).Uninstall(rc).Result && S(h).Of(rc) == null && S(h).Of(m).Trust == Trust.Signed, "removed without the menu");
            }
        });
        // LFMM_REALITY = a folder with old official zips of RealityCheck, "new" in it: a throw-away key and 0.8.0 signed with it, "signed": signed official releases that are in known_releases.json
        var reality = Environment.GetEnvironmentVariable("LFMM_REALITY");
        if (reality != null) Test("every old RealityCheck, by hand and through the manager, to a new one without the menu", () =>
        {
            var key = new SignatureChecker(File.ReadAllText(Path.Combine(reality, "new", "key.txt"))); ModInfo Mod(string id) => Catalog.Mods.Single(x => x.Id == id); var m = Mod("ModMenu"); var rc = Mod("RealityCheck");
            ScanResult S(Game x) => new Scanner(x, key).Scan(); Tasks K(Game x) => new Tasks(x, key, new Web(), new Yes(), () => false);
            void Copy(Game to, string zip) { foreach (var f in Package.Unzip(File.ReadAllBytes(zip))) { Directory.CreateDirectory(Path.GetDirectoryName(to.Resolve(f.Key))); File.WriteAllBytes(to.Resolve(f.Key), f.Value); } }
            var old = Directory.GetFiles(reality, "*.zip"); True(old.Length > 5, "old releases");
            foreach (var z in Directory.GetFiles(Path.Combine(reality, "signed"), "*.zip")) { var g = NewGame(); Copy(g, z); var i = S(g).Installed.Single(); True(i.Trust == Trust.Signed && i.ByHand && i.GameVersions.Count > 0 && S(g).MayStart, z + " by hand: " + i.TrustText); }
            foreach (var z in old) foreach (var name in new[] { "without.zip", "with.zip" })
            {
                var what = Path.GetFileName(z) + " -> " + name + ": "; var next = Path.Combine(reality, "new", name);
                var g = NewGame(); Copy(g, z); var s = S(g); True(s.MayStart && s.Of(rc).Proven && s.Of(m).Proven && s.Installed.Count == 2, what + "the old one is fine");
                var menu = File.ReadAllBytes(g.Resolve(m.BuiltInPath));
                True(K(g).InstallFile(next).Result, what + "update"); s = S(g); True(s.MayStart && s.Of(rc).Trust == Trust.Signed && s.Of(rc).Version == new Version(0, 8, 0, 0) && s.Of(m).Proven && File.ReadAllBytes(g.Resolve(m.BuiltInPath)).SequenceEqual(menu), what + "new, and the menu untouched: " + string.Join(" / ", s.Installed.Select(i => i.Name + " " + i.Version + " " + i.TrustText + " [" + string.Join(", ", i.Files.Keys) + "]")));
                True(K(g).InstallBuiltIn(m).Result && S(g).Of(m).Trust == Trust.Signed && S(g).Of(rc).Trust == Trust.Signed && S(g).MayStart, what + "menu updated");
                True(K(g).Undo(m.Id, m.Name).Result && S(g).MayStart && S(g).Of(m).Proven, what + "menu undone"); True(K(g).Undo(rc.Id, rc.Name).Result && S(g).MayStart && S(g).Of(rc).Proven && S(g).Of(m).Proven, what + "update undone");
                g = NewGame(); Copy(g, z); Copy(g, next); s = S(g); True(s.Of(m).Proven && !s.Of(m).Blocked, what + "by hand over the old one: the menu stays good");
            }
        });
        Test("save guard: copies at start, before cheat and before reset", () =>
        {
#if !SAVEGUARD
            Console.WriteLine("      (left out: no game folder with BepInEx)");
#else
            var root = NewGame().Root; var save = Path.Combine(root, "kiri_save.json"); var copies = Path.Combine(root, "ModManager", "saves"); File.WriteAllText(save, "start"); global::KiriSaveSystem.File_ = save;
            var log = new List<string>(); Action<object> l = x => log.Add(x.ToString()), w = x => log.Add("WARNING " + x);
            LFSaveGuard.Guard.Start(save, copies, l, w, "LFModManager.Tests");
            string[] Files() => Directory.GetFiles(copies).OrderBy(x => x, StringComparer.Ordinal).ToArray(); True(Files().Length == 1, "at start: " + string.Join("; ", log));
            global::KiriSaveSystem.Memory = "progress"; new global::ChallengeManager().UnlockEverything(); True(Files().Length == 2 && Files()[1].EndsWith("before cheat.json") && File.ReadAllText(Files()[1]) == "progress", "latest progress before the cheat: " + string.Join("; ", log));
            True(File.ReadAllText(save) == "cheated", "the cheat still works"); new global::Settings().ResetSaveFile(); True(Files().Length == 3 && Files()[2].EndsWith("before reset.json") && File.ReadAllText(Files()[2]) == "cheated" && !File.Exists(save), "before reset");
            True(!log.Any(x => x.StartsWith("WARNING")), string.Join("; ", log));
            LFSaveGuard.Guard.Start(save, copies, l, w, "mscorlib"); True(log.Count(x => x.StartsWith("WARNING")) == 2, "another game version: only warnings");
#endif
        });
        Test("a signed mod copied in by hand is recognised by the signed list beside it", () =>
        {
            var files = Package.Unzip(D("pad-0.3.0.zip")); var dll = Home + "LFGamepad.dll"; void Put(Game x, string f, byte[] d = null) { Directory.CreateDirectory(Path.GetDirectoryName(x.Resolve(f))); File.WriteAllBytes(x.Resolve(f), d ?? files[f]); }
            Game Hand(Game x = null) { x = x ?? NewGame(); foreach (var f in files.Keys) Put(x, f); return x; } bool Fine(Game x) => State(x).Trust == Trust.Signed && State(x).ByHand && new Scanner(x, Key).Scan().MayStart; bool Bad(Game x) => State(x).Blocked && !State(x).ByHand;
            var g = Hand(); True(Fine(g) && State(g).GameVersions.Single() == new Version(1, 0, 3) && State(g).TrustText.Contains("by hand"), "original: " + State(g).TrustText);
            True(T(g).SetEnabled(Pad, false).Result && State(g).Disabled && State(g).Proven && T(g).SetEnabled(Pad, true).Result && Fine(g), "off and on"); True(T(g).Undo("Gamepad", "Gamepad").Result && State(g).Disabled && State(g).Proven, "undo");
            g = Hand(); True(T(g).Uninstall(Pad).Result && State(g) == null && T(g).Undo("Gamepad", "Gamepad").Result && Fine(g), "removed and back"); True(Install(g, "pad-0.3.0.zip") && State(g).Trust == Trust.Signed && !State(g).ByHand, "the package over it");
            foreach (var first in new[] { "pad-0.1.0.zip", "pad-0.2.0.zip" }) { g = NewGame(); Install(g, first); Hand(g); True(Fine(g), "over an older one from the manager: " + State(g).TrustText); True(T(g).SetEnabled(Pad, false).Result && T(g).SetEnabled(Pad, true).Result && Fine(g) && Install(g, "pad-0.3.0.zip") && !State(g).ByHand, "and goes on"); }
            g = Hand(); File.AppendAllText(g.Resolve(dll), "x"); True(Bad(g) && State(g).Origin == Origin.Differs, "changed dll"); g = Hand(); File.AppendAllText(g.Resolve(Home + "a.bundle"), "x"); True(Bad(g), "changed bundle");
            g = Hand(); File.WriteAllBytes(g.Resolve(Home + "extra.dll"), new byte[] { 1 }); True(Bad(g), "a dll that is not in the list"); g = Hand(); File.WriteAllText(g.Resolve(Home + "game-versions.txt"), "9.9.9"); True(Fine(g) && State(g).GameVersions.Count == 0, "invented game version");
            g = Hand(); File.Delete(g.Resolve(dll + ".signed")); True(Bad(g) && State(g).BlockReason.Contains(".dll.signed"), "no list: says what to do");
            // forged lists
            var list = System.Text.Encoding.UTF8.GetString(files[dll + ".signed"]); var evil = files[dll].Concat(new byte[] { 1 }).ToArray();
            foreach (var forged in new[] { list.Replace(Util.Sha256(files[dll]), Util.Sha256(evil)), list.Replace("signature ", Util.Sha256(evil) + " LFGamepad.dll\nsignature "), list + Util.Sha256(evil) + " LFGamepad.dll\n", Util.Sha256(evil) + " LFGamepad.dll\n" + list, list.Substring(0, list.LastIndexOf("signature ")), "", "\nsignature ", list.Replace("com.epicopy.lethalfantasygamepad", "com.epicopy.lfpoke") })
            { g = Hand(); Put(g, dll, evil); File.WriteAllText(g.Resolve(dll + ".signed"), forged); True(Bad(g), "forged list"); }
            True(SignedList.Read(files[dll + ".signed"], Catalog.Mods[0], Key) == null && SignedList.Read(files[dll + ".signed"], Pad, new SignatureChecker()) == null && SignedList.Read(files[dll + ".signed"], Pad, Key) != null, "another mod, another key");
            g = NewGame(); Install(g, "pad-0.3.0.zip"); File.AppendAllText(g.Resolve(dll), "x"); True(State(g).Trust == Trust.Modified && State(g).Blocked, "changed after an install by the manager");
        });
        foreach (var mod in Catalog.Mods.Where(m => m.ConfigSince != null)) Test("settings of " + mod.Id + ": the old and the new file name", () =>
        {
            var g = NewGame(); var i = new InstalledMod { Mod = mod, Name = mod.Name, Version = mod.ConfigSince }; Directory.CreateDirectory(g.Resolve("BepInEx/config")); string before = mod.Guids[0] + ".cfg", now = mod.ConfigNames.Single();
            string Found() => string.Join(",", ConfigFile.Of(g, i).Select(p => p.Split('/').Last())); void Put(string n) => File.WriteAllText(g.Resolve("BepInEx/config/" + n), "[General]\n");
            True(Found() == "", "none"); Put(before); True(Found() == before, "updated, the game has not run yet"); Put(now); True(Found() == now, "both"); i.Version = null; True(Found() == now, "unknown version");
            var s = mod.ConfigSince; i.Version = s.Build > 0 ? new Version(s.Major, s.Minor, s.Build - 1, 0) : new Version(s.Major, s.Minor - 1, 9, 0); True(Found() == before, "an older version reads the old file"); File.Delete(g.Resolve("BepInEx/config/" + before)); True(Found() == "", "and not the new one");
        });
        // LFMM_RELEASES = a folder with all official zips: <mod>/old/*.zip and <mod>/new/*.zip with its .sig
        if (Environment.GetEnvironmentVariable("LFMM_RELEASES") is string official) foreach (var mod in Catalog.Mods.Where(m => m.BuiltInPath == null)) foreach (var z in Directory.GetFiles(Path.Combine(official, mod.Id, "old"), "*.zip")) Test("official release to the signed one: " + Path.GetFileName(z), () =>
        {
            var real = new SignatureChecker(); ScanResult S(Game x) => new Scanner(x, real).Scan(); Tasks K(Game x) => new Tasks(x, real, new Web(), new Yes(), () => false);
            void Copy(Game to, string zip) { foreach (var f in Package.Unzip(File.ReadAllBytes(zip))) Put(to, mod.FileMap.TryGetValue(f.Key.Split((char)47).Last(), out var p) ? p : f.Key.StartsWith("BepInEx/") ? f.Key : mod.FileMap.Count > 0 && f.Key.EndsWith(".signed") ? "BepInEx/plugins/" + f.Key : f.Key, f.Value); }
            var next = Directory.GetFiles(Path.Combine(official, mod.Id, "new"), "*.zip").Single();
            string Found(Game x) => string.Join(",", ConfigFile.Of(x, S(x).Of(mod)).Select(p => p.Split('/').Last())); string All(Game x) => string.Join(" / ", S(x).Installed.Select(i => i.Name + " " + i.Version + " " + i.TrustText + " [" + string.Join(", ", i.Files.Keys) + "]"));
            var h = NewGame(); Copy(h, next); True(S(h).MayStart && S(h).Of(mod).Trust == Trust.Signed && S(h).Of(mod).ByHand && S(h).Of(mod).GameVersions.Count > 0, "signed one by hand: " + All(h));
            {
                var what = Path.GetFileName(z) + ": "; var g = NewGame(); Copy(g, z); var s = S(g); True(s.MayStart && s.Of(mod)?.Proven == true, what + "fine before: " + All(g)); var version = s.Of(mod).Version; var dlls = s.Of(mod).Files.Keys.ToList();
                string before = mod.Guids[0] + ".cfg", now = mod.ConfigNames.Single(), folder = "BepInEx/config/"; if (mod.ConfigSince == null) before = now; Put(g, folder + before, Encoding.UTF8.GetBytes("[General]\nMine = 1\n")); True(Found(g) == before, what + "settings before");
                True(K(g).InstallFile(next).Result, what + "update"); s = S(g); True(s.MayStart && s.Of(mod).Trust == Trust.Signed && s.Of(mod).Version > version && s.Installed.Count(i => i.Mod == mod || i.Mod == null) == 1, what + "one signed copy: " + All(g));
                foreach (var d in dlls.Where(d => !s.Of(mod).Files.ContainsKey(d))) True(!File.Exists(g.Resolve(d)), what + "left behind: " + d);
                True(Found(g) == before && File.ReadAllText(g.Resolve(folder + before)).Contains("Mine = 1"), what + "settings kept");
                if (before != now) { File.Move(g.Resolve(folder + before), g.Resolve(folder + now)); True(Found(g) == now && ConfigFile.Value(g, s.Of(mod), "General", "Mine") == "1", what + "settings after the first start"); }
                True(K(g).Undo(mod.Id, mod.Name).Result && S(g).MayStart && S(g).Of(mod).Proven && S(g).Of(mod).Version == version && File.Exists(g.Resolve(folder + now)), what + "undone: " + All(g)); if (before != now) True(Found(g) == "", what + "the old version does not read the new file");
                g = NewGame(); Copy(g, z); Copy(g, next); s = S(g); True(s.MayStart && s.Of(mod).Trust == Trust.Signed && s.Of(mod).ByHand && s.Of(mod).Version > version && s.Of(mod).GameVersions.Count > 0, what + "signed one copied over it by hand: " + All(g));
                foreach (var d in s.Of(mod).Files.Keys.Where(f => f.EndsWith(".dll")).ToList()) { var good = File.ReadAllBytes(g.Resolve(d)); File.AppendAllText(g.Resolve(d), "x"); True(S(g).Of(mod).Blocked, what + "one of them changed: " + d); File.WriteAllBytes(g.Resolve(d), good); }
                True(K(g).SetEnabled(mod, false).Result && S(g).Of(mod).Disabled && K(g).SetEnabled(mod, true).Result && S(g).MayStart, what + "off and on"); True(K(g).Uninstall(mod).Result && S(g).Of(mod) == null && K(g).Undo(mod.Id, mod.Name).Result && S(g).MayStart && S(g).Of(mod).Proven, what + "removed and back: " + All(g));
                True(K(g).InstallFile(next).Result && S(g).MayStart && S(g).Of(mod).Trust == Trust.Signed && S(g).Installed.Count(i => i.Mod == mod || i.Mod == null) == 1, what + "the manager puts it right: " + All(g));
            }
        });
        Test("a failing write is undone completely", () =>
        {
            var g = NewGame(); Install(g, "pad-0.1.0.zip"); var before = Snapshot(g);
            // the last file of the set is locked: earlier ones are already written by then
            using (File.Open(g.Resolve(Scanner.PackagePath(Pad) + ".sig"), FileMode.Open, FileAccess.Read, FileShare.Read))
                Refused(() => T(g).InstallFile(Path.Combine(Data, "pad-0.2.0.zip")), "undone");
            True(Snapshot(g) == before, "as before");
        });
        Test("nothing leaves the game folder", () =>
        {
            var g = NewGame();
            foreach (var p in new[] { "../x", "a/../../x", "C:/x", "/x", "a//x", "a/x.", "a/nul", "a/x:y", "", "\\\\srv\\x" }) Refused(() => { g.Resolve(p); return Task.CompletedTask; }, "refused");
            var outside = Directory.CreateDirectory(Path.Combine(Temp, "outside")).FullName;
            Directory.CreateDirectory(g.Resolve("BepInEx/plugins"));
            using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J \"" + g.Resolve("BepInEx/plugins/LethalFantasyGamepad") + "\" \"" + outside + "\"") { UseShellExecute = false, RedirectStandardOutput = true })) p.WaitForExit();
            Refused(() => T(g).InstallFile(Path.Combine(Data, "pad-0.2.0.zip")), "link");
            True(!Directory.EnumerateFileSystemEntries(outside).Any(), "outside untouched");
        });
        Test("a threat reported by the antivirus stops the installation", () =>
        {
            var g = NewGame(); var before = Snapshot(g); var y = new Yes();
            Refused(() => new Tasks(g, Key, new Web(), y, () => false, new Virus()).InstallFile(Path.Combine(Data, "pad-0.2.0.zip")), "threat");
            True(Snapshot(g) == before && y.Asked.Count == 1, "nothing written");
            Console.WriteLine("      this computer: " + new WindowsAntivirus().Check(Package.Unzip(D("pad-0.2.0.zip"))));
        });
        Test("the game must be closed", () => { var g = NewGame(); Refused(() => T(g, null, null, true).InstallFile(Path.Combine(Data, "pad-0.2.0.zip")), "running"); });
        Test("BepInEx with a wrong checksum is refused", () =>
        {
            var g = NewGame(false); Refused(() => T(g, null, new Web { Pages = { [Catalog.BepInExUrl] = D("pad-0.2.0.zip") } }).InstallBepInEx(), "checksum");
            Refused(() => T(g).InstallFile(Path.Combine(Data, "pad-0.2.0.zip")), "BepInEx first");
        });
        if (args.Length >= 3) Test("BepInEx: original, changed, foreign and restored files", () =>
        {
            var zip = File.ReadAllBytes(args[2]); var w = new Web { Pages = { [Catalog.BepInExUrl] = zip } }; var g = NewGame(false);
            ScanResult Scan() => new Scanner(g, Key).Scan();
            bool Restore() => T(g, null, w).InstallBepInEx().GetAwaiter().GetResult();
            True(Package.Unzip(zip).Keys.Count(k => k.EndsWith(".dll")) == Catalog.BepInExFiles.Count, "list is complete");
            True(Restore() && Scan().BepInExTrust == Trust.Signed, "original");
            foreach (var f in new[] { "winhttp.dll", "BepInEx/core/0Harmony.dll", "BepInEx/core/BepInEx.dll" })
            { File.AppendAllText(g.Resolve(f), "x"); True(Scan().BepInExTrust == Trust.Modified, f); True(Restore() && Scan().BepInExTrust == Trust.Signed, "restored " + f); }
            Refused(() => T(g, null, w).Undo("BepInEx", "BepInEx"), "not proven");
            File.WriteAllText(g.Resolve("BepInEx/core/evil.dll"), "x"); True(Scan().BepInExTrust == Trust.Modified, "extra");
            True(Restore() && !File.Exists(g.Resolve("BepInEx/core/evil.dll")) && Scan().BepInExTrust == Trust.Signed, "extra removed");
            var ini = g.Resolve("doorstop_config.ini"); File.WriteAllText(ini, File.ReadAllText(ini).Replace("BepInEx.Preloader.dll", "evil.dll")); True(Scan().BepInExTrust == Trust.Modified, "start file");
            True(Restore() && Scan().BepInExTrust == Trust.Signed, "start file restored");
            File.AppendAllText(ini, "\n# my note"); True(Scan().BepInExTrust == Trust.Signed, "harmless setting");
        });
        if (Environment.GetEnvironmentVariable("LFMM_BEPINEX") is string releases) Test("BepInEx: older official versions are recognised, changed ones are not", () =>
        {
            foreach (var zip in Directory.GetFiles(releases, "5.4.*.zip"))
            {
                var v = Path.GetFileNameWithoutExtension(zip); var g = NewGame(false); foreach (var f in Package.Unzip(File.ReadAllBytes(zip))) Put(g, f.Key, f.Value);
                ScanResult S() => new Scanner(g, Key).Scan(); var s = S();
                True(s.BepInExTrust == Trust.Signed && s.MayStart && s.BepInExOff == null, v + " " + s.BepInExText + " " + s.BepInExOff); True(s.CleanPossible == v.StartsWith("5.4.23"), v + " clean run");
                foreach (var f in new[] { "winhttp.dll", "BepInEx/core/BepInEx.Preloader.dll", "BepInEx/core/BepInEx.dll" }) { var old = File.ReadAllBytes(g.Resolve(f)); File.AppendAllText(g.Resolve(f), "x"); True(!S().MayStart && !S().CleanPossible, v + " changed " + f); File.WriteAllBytes(g.Resolve(f), old); }
                var ini = g.Resolve("doorstop_config.ini"); var text = File.ReadAllText(ini); File.WriteAllText(ini, text.Replace("BepInEx.Preloader.dll", "evil.dll")); True(!S().MayStart, v + " starts another");
                File.Delete(g.Resolve("BepInEx/core/BepInEx.dll")); True(!S().MayStart, v + " loader alone starts another"); File.WriteAllText(ini, text); True(!S().BepInExPresent, v + " incomplete");
            }
        });
        Test("BepInEx without a log is no missed start", () =>
        {
            var g = NewGame(); True(!LastRun.LogOff(g), "no file"); Put(g, "BepInEx/config/BepInEx.cfg", Encoding.UTF8.GetBytes("[Logging.Console]\r\nEnabled = false\r\n[Logging.Disk]\r\nEnabled = true\r\n")); True(!LastRun.LogOff(g), "on");
            Put(g, "BepInEx/config/BepInEx.cfg", Encoding.UTF8.GetBytes("[Logging.Disk]\r\n# x\r\nEnabled = false\r\n")); True(LastRun.LogOff(g), "off");
        });
        Test("the manager reads its own release", () =>
        {
            byte[] Zip(byte[] exe) { var ms = new MemoryStream(); using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true)) using (var s = z.CreateEntry("ModManager/LFModManager.exe").Open()) s.Write(exe, 0, exe.Length); return ms.ToArray(); }
            var self = File.ReadAllBytes(typeof(Game).Assembly.Location);
            True(Package.ReadManager(Zip(self)).Version == typeof(Game).Assembly.GetName().Version, "version");
            Refused(() => { Package.ReadManager(Zip(File.ReadAllBytes(typeof(Tests).Assembly.Location))); return Task.CompletedTask; }, "not a Mod Manager");
        });
        bool Back(Game g) { var p = ChangeSet.Newest(g, "Manager"); var s = ChangeSet.Restoring(g, p.Item1, p.Item2); s.SaveRestorePoint("Manager", "back"); s.Apply(); return true; }
        Test("nothing unproven comes back through the manager", () =>
        {
            var g = NewGame(); var path = g.Resolve(Home + "LFGamepad.dll"); Install(g, "pad-0.2.0.zip");
            var told = new Yes(); File.AppendAllText(path, "x"); True(T(g, told).SetEnabled(Pad, false).Result && told.Asked.Any(s => s.What.Contains("NOT turn them on again")), "may be turned off, and says that this is one way"); Refused(() => T(g).SetEnabled(Pad, true), "not proven");
            var y = new Yes(); True(Install(g, "pad-0.2.0.zip", y) && y.Asked[1].Why.Contains("NOT put them back"), "said before"); var before = Snapshot(g);
            Refused(() => T(g).Undo("Gamepad", "Gamepad"), "not proven"); True(Snapshot(g) == before && State(g).Trust == Trust.Signed, "still the signed one");
            True(T(g).Uninstall(Pad).Result && T(g).Undo("Gamepad", "Gamepad").Result && State(g).Trust == Trust.Signed, "signed one comes back");
            // unsigned: unknown stays away, a known official release may come back
            var dll = Package.Unzip(D("unsigned.zip")).Values.First(); var list = new KnownReleases(new List<KnownRelease> { new KnownRelease { Mod = "Gamepad", Release = "0.2.0", Files = new Dictionary<string, string> { ["LFGamepad.dll"] = Util.Sha256(dll) } } });
            foreach (var official in new[] { false, true })
            {
                var h = NewGame(); Directory.CreateDirectory(h.Resolve(Home.TrimEnd('/'))); File.WriteAllBytes(h.Resolve(Home + "LFGamepad.dll"), dll);
                Tasks K() => new Tasks(h, Key, new Web(), new Yes(), () => false, null, official ? list : new KnownReleases(new List<KnownRelease>()));
                True(K().Uninstall(Pad).Result, "removed");
                if (official) True(K().Undo("Gamepad", "Gamepad").Result && File.Exists(h.Resolve(Home + "LFGamepad.dll")), "official back"); else Refused(() => K().Undo("Gamepad", "Gamepad"), "not proven");
            }
            // a tampered backup
            var b = NewGame(); Install(b, "pad-0.1.0.zip"); Install(b, "pad-0.2.0.zip"); var saved = b.Resolve(ChangeSet.Newest(b, "Gamepad").Item1 + "/files/" + Home + "LFGamepad.dll");
            File.AppendAllText(saved, "x"); Refused(() => T(b).Undo("Gamepad", "Gamepad"), "changed");
            Refused(() => T(g).Undo("Manager", "Manager"), "restore point");
        });
        Test("setup copies the manager, and a running manager can be replaced and undone", () =>
        {
            var g = NewGame(false); var ping = Path.Combine(Environment.SystemDirectory, "ping.exe");
            True(!T(g, new Yes { DeclineAt = 0 }).PlaceManager(ping).Result && !Directory.Exists(g.Data), "declined: no folder");
            True(T(g).PlaceManager(ping).Result, "placed"); var exe = g.Resolve(Package.ManagerExe);
            using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "-n 20 127.0.0.1") { UseShellExecute = false, RedirectStandardOutput = true }))
            {
                try
                {
                    var set = new ChangeSet(g); set.Write(Package.ManagerExe, new byte[] { 1, 2, 3 }); set.SaveRestorePoint("Manager", "t"); set.Apply();
                    True(File.ReadAllBytes(exe).Length == 3 && !p.HasExited, "replaced while running");
                }
                finally { if (!p.HasExited) p.Kill(); p.WaitForExit(); }
            }
            True(Back(g) && Util.Sha256(File.ReadAllBytes(exe)) == Util.Sha256(File.ReadAllBytes(ping)), "undone");
        });
        Test("log, report and terms", () =>
        {
            var g = NewGame(); Install(g, "pad-0.2.0.zip"); LFModManager.Core.Settings.AcceptTerms(g); LFModManager.Core.Settings.AcceptTerms(g);
            True(LFModManager.Core.Settings.Load(g).AcceptedTerms == Terms.Version, "accepted"); True(new ActivityLog(g).Read().Count(a => a.Task == "Terms of use") == 1, "logged once");
            True(Terms.License.Contains("zlib"), "license"); new ActivityLog(g).Add("<script>", "s", "done", "t");
            var log = new ActivityLog(g); log.WriteReport(new Scanner(g, Key).Scan()); var html = File.ReadAllText(log.ReportFile);
            True(html.Contains("LFGamepad.dll") && html.Contains("NEW") && !html.Contains("<script>"), "report");
        });
        Test("SimHub setup help", () =>
        {
            var g = NewGame(); var local = Path.Combine(g.Root, "local"); var hub = Path.Combine(g.Root, "hub"); var links = Path.Combine(local, "SimHub", "ExternalSims", "Registrations");
            CheckState S(int i, Version v = null, string signer = SimHub.Publisher) => new SimHub(g, hub, v ?? new Version(9, 13, 15, 0), local) { Signer = p => signer }.Check(null)[i].State;
            var none = new SimHub(g, null, null, local).Check(null);
            True(none.Take(5).All(c => c.State == CheckState.ToDo) && none[5].State == CheckState.Manual, "all to do");
            True(S(0) == CheckState.Done && S(0, new Version(9, 10, 0, 0)) == CheckState.Problem, "version");
            True(S(0, null, null) == CheckState.Problem && S(0, null, "Somebody") == CheckState.Problem, "signature");
            Directory.CreateDirectory(links); var def = g.Resolve("LethalFantasy.simdef"); File.WriteAllText(Path.Combine(links, SimHub.SimId + ".simlink"), def + "\r\n");
            True(S(2) == CheckState.Problem, "file missing"); File.WriteAllText(def, "{\"UniqueId\":\"other\"}"); True(S(2) == CheckState.Problem, "other id");
            File.WriteAllText(def, "{\"UniqueId\":\"" + SimHub.SimId + "\"}"); True(S(2) == CheckState.Done, "registered");
            var log = g.Resolve("BepInEx/LogOutput.log"); File.WriteAllText(log, "Loading [Epicopy + Copilot SimHub Telemetry 1.3.1]"); True(S(3) == CheckState.Problem, "nothing sent");
            File.AppendAllText(log, "\nFirst SimHub UDP telemetry packet sent (91 bytes)."); True(S(3) == CheckState.Done, "sent");
            Directory.CreateDirectory(Path.Combine(hub, "Logs")); var hl = Path.Combine(hub, "Logs", "SimHub.txt");
            File.WriteAllText(hl, "INFO - External sim definition loaded: " + SimHub.SimId + " : LethalFantasy (x)\n"); True(Game.IsRunning() || S(4) == CheckState.Done, "loaded");
            File.AppendAllText(hl, "External sim link issue: a -> b LethalFantasy.simdef\n"); True(S(4) == CheckState.Problem, "link issue");
        });
        Test("windows signature check", () =>
        {
            True(Authenticode.ValidSigner(typeof(Game).Assembly.Location) == null, "unsigned");
            var net = Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "System.Core.dll"); True(Authenticode.ValidSigner(net)?.StartsWith("Microsoft") == true, "signed");
            var bad = Path.Combine(Temp, "bad.dll"); var d = File.ReadAllBytes(net); d[d.Length / 2] ^= 1; File.WriteAllBytes(bad, d); True(Authenticode.ValidSigner(bad) == null, "changed");
        });
        Test("SimHub registration: only from a signed package, with consent and undo", () =>
        {
            var g = NewGame(); var local = Path.Combine(Temp, "local" + Guid.NewGuid().ToString("N")); var open = false;
            var hub = new SimHub(g, g.Root, new Version(9, 13, 15, 0), local) { Running = () => open };
            Refused(() => T(g).RegisterSimHub(hub), "signed"); True(!Directory.Exists(local), "nothing written");
            True(Install(g, "haptics.zip"), "installed"); True(!T(g, new Yes { DeclineAt = 0 }).RegisterSimHub(hub).Result && !Directory.Exists(local), "declined");
            open = true; Refused(() => T(g).RegisterSimHub(hub), "open"); open = false;
            True(T(g).RegisterSimHub(hub).Result && hub.Registered == hub.PackageSimdef && Directory.GetFiles(local, "*", SearchOption.AllDirectories).Length == 1, "one file");
            True(hub.Check(null)[2].State == CheckState.Done, "check agrees");
            True(T(g).UndoSimHub(hub).Result && hub.Registered == null, "undone");
            File.WriteAllText(hub.LinkFile, "D:\\old.simdef"); True(T(g).RegisterSimHub(hub).Result && T(g).UndoSimHub(hub).Result && hub.Registered == "D:\\old.simdef", "earlier one back");
            True(T(g).RegisterSimHub(hub).Result, "again"); var y = new Yes(); var mod = Catalog.Mods.First(m => m.Id == "SimHubHaptics");
            True(T(g, y).Uninstall(mod, hub).Result && y.Asked.Count == 3 && hub.Registered == "D:\\old.simdef", "taken back on removal");
            Install(g, "haptics.zip"); File.AppendAllText(hub.PackageSimdef, " "); Refused(() => T(g).RegisterSimHub(hub), "signed");
        });
        Test("damaged dlls do not break the reader", () =>
        {
            var dll = Package.Unzip(D("pad-0.2.0.zip")).First(f => f.Key.EndsWith(".dll")).Value; var rnd = new Random(1);
            True(Package.Plugins(dll).Single().Guid == Pad.Guids[0], "good dll");
            for (int i = 0; i < 3000; i++) { var b = dll.Take(rnd.Next(dll.Length)).ToArray(); Package.Plugins(b); b = (byte[])dll.Clone(); for (int j = 0; j < 8; j++) b[rnd.Next(b.Length)] = (byte)rnd.Next(256); Package.Plugins(b); }
        });
        if (args.Length >= 2) Test("real files: Voice Crucible signature and today's mod releases", () =>
        {
            var vc = File.ReadAllBytes(args[0]); var sig = File.ReadAllBytes(args[0] + ".sig");
            var key = new SignatureChecker("O2ZJW3tNabOy1DJAsr9oxIJUEzE07tpgk5MwrxN9x98="); // public key of Voice Crucible
            True(key.IsValid(vc, sig), "real signature"); vc[100] ^= 1; True(!key.IsValid(vc, sig), "changed");
            foreach (var z in Directory.GetFiles(args[1], "Lethal*.zip")) { var p = Package.Read(File.ReadAllBytes(z)); Console.WriteLine("      " + p.Mod.Name + " " + p.Version + ": " + p.Files.Count + " files"); }
        });
        Test("a damaged or foreign dll cannot hide the ID of one of our mods", () =>
        {
            var g = NewGame(); const string f = "BepInEx/plugins/x.dll"; InstalledMod I(byte[] d) { Put(g, f, d); return State(g); }
            var id = Pad.Guids[0];
            True(I(Dll(new[] { id, "Gamepad", "99.0.0" })).Blocked, "own attribute type");
            var two = Dll(new[] { id, "Gamepad", "99.0.0" }, new[] { "DECOY", "d", "1.0" }); two[Find(two, "DECOY") - 3] = 0; // its first two bytes must be 1, 0
            True(Package.Plugins(two).Count == 1 && I(two).Blocked, "damaged one beside ours");
            var broken = Dll(new[] { id, "Gamepad", "99.0.0" }); broken[Find(broken, id) - 3] = 0;
            True(I(broken).Blocked && I(broken).Version == null, "damaged itself");
            var edit = Dll(new[] { id, "Gamepad", "99.0.0" }); edit[Find(edit, "#~") + 1] = (byte)'-'; True(I(edit).Blocked, "unusual tables");
            True(I(Dll(new[] { "a.b", id, "1.0" })) == null, "our ID only mentioned: not ours");
            var w = System.Diagnostics.Stopwatch.StartNew();
            True(Package.Plugins(Dll(new[] { "a.b", new string('x', 500000), "1.0" })).Count == 0 && Package.Plugins(Dll(Enumerable.Range(0, 300).Select(i => new[] { "a" + i, "n", "1.0" }).ToArray())).Count == 0 && w.ElapsedMilliseconds < 5000, "limits");
        });
        Test("strange names and versions in foreign dlls", () =>
        {
            var g = NewGame(); Put(g, "BepInEx/plugins/a.dll", Dll(new[] { "aux.mod", "", "1.0.0" })); Put(g, "BepInEx/plugins/b.dll", Dll(new[] { "c.d", "\u202e\n ", "x" })); Put(g, "BepInEx/plugins/n.dll", Dll(new string[] { null, null, null }));
            var s = new Scanner(g, Key).Scan(); True(s.Installed.Count == 3 && s.Installed.Select(i => i.Name).OrderBy(x => x).SequenceEqual(new[] { "a.dll", "b.dll", "n.dll" }), string.Join(",", s.Installed.Select(i => i.Name)));
            foreach (var i in s.Installed) { ConfigFile.Of(g, i); ModDocs.Of(g, null, i); }
            ModDocs.Of(g, null, new InstalledMod { Files = { ["BepInEx/plugins/aux.mod/x.dll"] = "" } }); new ActivityLog(g).WriteReport(s);
        });
        Test("a locked dll or damaged own files do not stop the check", () =>
        {
            var g = NewGame(); Install(g, "pad-0.2.0.zip"); Put(g, "BepInEx/plugins/a.dll", Dll(new[] { "a.b", "n", "1.0" }));
            using (File.Open(g.Resolve("BepInEx/plugins/a.dll"), FileMode.Open, FileAccess.Read, FileShare.None)) using (File.Open(g.Resolve(Home + "LFGamepad.dll"), FileMode.Open, FileAccess.Read, FileShare.None))
            { var s = new Scanner(g, Key).Scan(); True(s.Installed.Count == 2 && s.Installed.All(i => !i.Proven) && !s.MayStart, "both listed as not proven"); }
            File.AppendAllText(g.Resolve("ModManager/activity.jsonl"), "null\n"); True(new ActivityLog(g).Read().All(a => a != null), "log");
            foreach (var bad in new[] { "{\"CheckAtStart\":\"maybe\"}", "{\"AcceptedTerms\":\"x\"}", "{\"AcceptedTerms\":99999999999}", "" }) { File.WriteAllText(g.Resolve("ModManager/settings.json"), bad); True(LFModManager.Core.Settings.Load(g).AcceptedTerms == 0, bad); }
            Install(g, "pad-0.2.0.zip"); var info = g.Resolve(ChangeSet.Newest(g, "Gamepad").Item1 + "/backup.json");
            foreach (var bad in new[] { "\0\0\0", "{\"Subject\":\"Gamepad\",\"Applied\":true,\"Entries\":null}", "{\"Subject\":\"Gamepad\",\"Applied\":true,\"Entries\":[null]}" })
            { File.WriteAllText(info, bad); True(T(g).UndoProblem("Gamepad").Contains("damaged"), "no older point offered"); Refused(() => T(g).Undo("Gamepad", "x"), "damaged"); }
        });
        Test("several mods in one folder: only the files of the mod itself are touched", () =>
        {
            const string dir = "BepInEx/plugins/MyMods/"; var dll = Package.Unzip(D("unsigned.zip")).Values.First();
            var list = new KnownReleases(new List<KnownRelease> { new KnownRelease { Mod = "Gamepad", Release = "0.2.0", Files = new Dictionary<string, string> { ["LFGamepad.dll"] = Util.Sha256(dll) } } });
            Tasks K(Game x) => new Tasks(x, Key, new Web(), new Yes(), () => false, null, list);
            foreach (var update in new[] { false, true })
            {
                var g = NewGame(); Put(g, dir + "lfgamepad.dll", dll); Put(g, dir + "Stranger.dll", Dll(new[] { "a.b", "Stranger", "1.0" })); Put(g, dir + "StrangerLib.dll", new byte[] { 1 }); Put(g, dir + "stranger.bundle", new byte[] { 2 });
                var i = new Scanner(g, Key, list).Scan().Of(Pad); True(i.Proven && i.Files.Count == 1, "still official, in any case of letters");
                True(update ? K(g).InstallFile(Path.Combine(Data, "pad-0.2.0.zip")).Result : K(g).Uninstall(Pad).Result, "done");
                True(!File.Exists(g.Resolve(dir + "lfgamepad.dll")) && File.Exists(g.Resolve(dir + "Stranger.dll")) && File.Exists(g.Resolve(dir + "StrangerLib.dll")) && File.Exists(g.Resolve(dir + "stranger.bundle")), "strangers kept");
            }
        });
        Test("turned off means: nothing of the mod is loaded", () =>
        {
            var g = NewGame(); Install(g, "pad-0.2.0.zip"); File.Delete(g.Resolve(Home + "LFGamepad.dll")); Put(g, Home + "Lib.dll", new byte[] { 1 }); Put(g, "BepInEx/patchers/LethalFantasyGamepad/P.dll", new byte[] { 1 });
            Put(g, Home + "LFGamepad.dll.disabled", Dll(new[] { Pad.Guids[0], "n", "9.0" })); var i = State(g); True(!i.Disabled && i.Blocked, "a patcher is still on");
            True(T(g).SetEnabled(Pad, false).Result && State(g).Disabled && new Scanner(g, Key).Scan().MayStart, "all off");
            var h = NewGame(); Put(h, "BepInEx/plugins/A/x.dll", Dll(new[] { Pad.Guids[0], "n", "0.1.0" })); Put(h, "BepInEx/plugins/B/x.dll.disabled", Dll(new[] { Pad.Guids[0], "n", "0.2.0" }));
            True(State(h).Version == new Version(0, 1, 0, 0), "version of the active copy");
            var two = NewGame(); Put(two, "BepInEx/plugins/x.dll", Dll(new[] { Catalog.Mods[0].Guids[0], "a", "1.0" }, new[] { Pad.Guids[0], "b", "1.0" })); var s = new Scanner(two, Key).Scan();
            True(s.Installed.Count == 2 && s.Installed.All(x => !x.Proven && x.Blocked), "two IDs in one dll"); True(T(two).SetEnabled(Catalog.Mods[0], false).Result && new Scanner(two, Key).Scan().MayStart, "both off");
        });
        Test("a folder that is a link is shown", () =>
        {
            var g = NewGame(); var outside = Directory.CreateDirectory(Path.Combine(Temp, "linked")).FullName; File.WriteAllBytes(Path.Combine(outside, "x.dll"), new byte[] { 1 });
            using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J \"" + g.Resolve("BepInEx/plugins/J") + "\" \"" + outside + "\"") { UseShellExecute = false, RedirectStandardOutput = true })) p.WaitForExit();
            var i = new Scanner(g, Key).Scan().Installed.Single(); True(i.Linked && i.Name == "J" && i.TrustText.Contains("LINK"), "listed"); ModDocs.Of(g, null, i); Directory.Delete(Path.Combine(g.Root, "BepInEx", "plugins", "J"));
        });
        Test("a forged restore point leads nowhere else", () =>
        {
            var g = NewGame(); Install(g, "pad-0.2.0.zip"); var evil = new byte[] { 1 };
            void Forge(string subject, string path, bool write)
            {
                var b = "ModManager/backup/29990101-000000-000-" + subject; if (write) Put(g, b + "/files/" + path, evil);
                Put(g, b + "/backup.json", Encoding.UTF8.GetBytes(Util.ToJson(new BackupInfo { Subject = subject, Task = "t", Time = "x", Applied = true, Entries = { new BackupEntry { Path = path, Sha256 = write ? Util.Sha256(evil) : null } } })));
                Refused(() => T(g).Undo(subject, "x"), "do not belong"); Directory.Delete(g.Resolve(b), true);
            }
            foreach (var write in new[] { true, false }) foreach (var subject in new[] { "BepInEx", "Settings-Gamepad", "Gamepad", "SaveGuard" }) Forge(subject, "LethalFantasy.exe", write);
            Forge("Gamepad", Home + "x.exe", true); Forge("BepInEx", "BepInEx/core/x.bat", true); Forge("Gamepad", "ModManager/packages/TTS.zip", true);
        });
        Test("no writing through hard links", () =>
        {
            var g = NewGame(); Install(g, "pad-0.1.0.zip"); var victim = Path.Combine(Temp, "victim.txt"); File.WriteAllText(victim, "precious");
            foreach (var f in new[] { Home + "LFGamepad.dll.lfmm-new", "ModManager/settings.json", "ModManager/Installation-report.html" }) { File.Delete(g.Resolve(f)); True(CreateHardLink(g.Resolve(f), victim, IntPtr.Zero), "link"); }
            var log = g.Resolve("ModManager/activity.jsonl"); File.Delete(log); CreateHardLink(log, victim, IntPtr.Zero);
            True(Install(g, "pad-0.2.0.zip"), "installed"); LFModManager.Core.Settings.AcceptTerms(g); new ActivityLog(g).WriteReport(new Scanner(g, Key).Scan());
            True(File.ReadAllText(victim) == "precious" && File.ReadAllText(log).StartsWith("precious") && File.ReadAllText(log).Contains("Terms"), "untouched");
        });
        Test("read-only files can be changed again and again", () =>
        {
            var g = NewGame(); Install(g, "pad-0.1.0.zip"); var f = g.Resolve(Home + "LFGamepad.dll"); File.SetAttributes(f, FileAttributes.ReadOnly);
            True(Install(g, "pad-0.2.0.zip") && (File.GetAttributes(f) & FileAttributes.ReadOnly) != 0, "mark kept"); True(Install(g, "pad-0.2.0.zip") && T(g).Uninstall(Pad).Result, "again");
            True(!g.Files("BepInEx").Any(x => x.Contains(".lfmm-")), "nothing left");
        });
        Test("a folder open in another program is no failure", () =>
        {
            var g = NewGame(); Install(g, "pad-0.2.0.zip"); var here = Environment.CurrentDirectory;
            try { Environment.CurrentDirectory = g.Resolve(Home.TrimEnd('/')); True(T(g).Uninstall(Pad).Result && State(g) == null, "removed"); } finally { Environment.CurrentDirectory = here; }
        });
        Test("restore points stay in order when the clock goes back", () =>
        {
            var g = NewGame(); Install(g, "pad-0.1.0.zip"); var p = g.Resolve(ChangeSet.Newest(g, "Gamepad").Item1); Directory.Move(p, Path.Combine(Path.GetDirectoryName(p), "25690101-000000-000-Gamepad"));
            Install(g, "pad-0.2.0.zip"); True(ChangeSet.Newest(g, "Gamepad").Item2.Task.Contains("0.2.0"), "newest");
        });
        Test("doorstop: other start files in every spelling", () =>
        {
            const string good = "target_assembly=BepInEx\\core\\BepInEx.Preloader.dll"; if (args.Length < 3) return;
            var g = NewGame(false); foreach (var f in Package.Unzip(File.ReadAllBytes(args[2]))) Put(g, f.Key, f.Value); True(new Scanner(g, Key).Scan().BepInExTrust == Trust.Signed, "original");
            var ini = g.Resolve("doorstop_config.ini"); var original = File.ReadAllText(ini);
            foreach (var bad in new[] { original.Replace("dll_search_path_override =", "dll_search_path_override = evil"), "[General]\r\n# x\rtarget_assembly=evil.dll\r\n" + good, "[X]\n" + good + "\n[General]\nTARGET_ASSEMBLY = evil.dll" })
            { True(bad != original, "changed"); File.WriteAllText(ini, bad); True(new Scanner(g, Key).Scan().BepInExTrust == Trust.Modified, bad); }
            File.WriteAllBytes(ini, Encoding.Unicode.GetBytes(good)); True(new Scanner(g, Key).Scan().BepInExTrust == Trust.Modified, "other encoding");
            var h = NewGame(false); var w = new Web { Pages = { [Catalog.BepInExUrl] = File.ReadAllBytes(args[2]) } }; True(T(h, null, w).InstallBepInEx().Result && T(h).Undo("BepInEx", "BepInEx").Result && !File.Exists(h.Resolve("winhttp.dll")), "a new installation can be undone");
        });
        Test("settings as BepInEx writes them on this kind of computer", () =>
        {
            ConfigEntry E(string t) => new ConfigFile("BepInEx/config/x.cfg", Encoding.UTF8.GetBytes(t)).Entries.Last();
            var e = E("# Setting type: Single\n# Acceptable value range: From 0,7 to 1,3\nA = 1"); True(e.Min == 0.7 && e.Max == 1.3 && e.Problem("5") != null && e.Problem("0.9") == null, "decimal comma");
            True(E("# Setting type: Single\n# Acceptable values: 0,5, 1, 1,5\nA = 1").Choices.SequenceEqual(new[] { "0.5", "1", "1.5" }), "list");
            bool Ok(string type, string v) => E("# Setting type: " + type + "\nA = 1").Problem(v) == null;
            True(Ok("Int16", "-32768") && Ok("UInt16", "40000") && Ok("UInt32", "3000000000") && Ok("UInt64", "18446744073709551615") && Ok("Int32", "-2147483648"), "allowed"); True(!Ok("SByte", "200") && !Ok("Single", "1e40") && !Ok("Decimal", "1e-3") && !Ok("Byte", "-1") && !Ok("Int32", "2147483648"), "refused");
            True(Ok("String", @"C:\voices\new") && Ok("String", @"\\\\server\\new") && !Ok("String", @"\\server\new") && !Ok("String", @"voices\new"), "backslashes");
            var two = new ConfigFile("BepInEx/config/x.cfg", Encoding.UTF8.GetBytes("[A]\nK = 1\nK = 2")); True(two.Entries.Single().Value == "2" && Encoding.UTF8.GetString(two.With(new Dictionary<ConfigEntry, string> { [two.Entries[0]] = "3" })) == "[A]\nK = 1\nK = 3", "the last one counts");
            True(E("# Setting type: F\n# Default value: 0\n# Acceptable values: X, Y\n# Multiple values can be set\nA = X").Problem("0") == null, "default of flags");
        });
        Test("settings that change while the user is asked are not overwritten", () =>
        {
            var g = NewGame(); Install(g, "pad-0.1.0.zip"); var path = "BepInEx/config/" + Pad.Guids[0] + ".cfg"; Put(g, path, Encoding.UTF8.GetBytes("A = 1\nOther = old"));
            var c = ConfigFile.Change(g, State(g), "", "A", "2"); Refused(() => new Tasks(g, Key, new Web(), new Meddler { Do = () => File.WriteAllText(g.Resolve(path), "A = 1\nOther = new") }, () => false).ChangeSettings(State(g), c), "meantime");
            True(File.ReadAllText(g.Resolve(path)).EndsWith("new"), "kept");
        });
        Test("an old package under a new name, and answers that never come", () =>
        {
            var g = NewGame(); var w = new Web { Pages = { ["z"] = D("pad-0.1.0.zip"), ["s"] = D("pad-0.1.0.zip.sig") } };
            Refused(() => T(g, null, w).InstallMod(Pad, new Release { Tag = "v9.0.0", ZipUrl = "z", SigUrl = "s" }), "the package in it is version 0.1.0");
            Refused(() => GitHub.InTime(stop => GitHub.Receive(new Stalled(), 1000, null, null, stop), 1), "in time");
        });
        Test("a game version that is no plain number is unknown", () =>
        {
            var g = NewGame(); foreach (var v in new[] { "1.0.4b", "1.0.3.1", "v1.0.4", "1.0.10" })
            {
                var b = new List<byte>(new byte[1288]); foreach (var t in new[] { "2022.3.62f1", "1.0", "1.0", v }) { b.AddRange(BitConverter.GetBytes(t.Length)); b.AddRange(Encoding.ASCII.GetBytes(t.PadRight((t.Length + 3) / 4 * 4, '\0'))); }
                File.WriteAllBytes(g.Resolve("LethalFantasy_Data/globalgamemanagers"), b.ToArray()); True(GameSupport.Installed(g) == (v == "1.0.10" ? new Version(1, 0, 10) : null), v);
            }
        });
        Test("the texts of mods never freeze the window", () =>
        {
            var show = typeof(Game).Assembly.GetType("LFModManager.UI.Markdown").GetMethod("Show"); Exception problem = null; var log = new List<string>();
            string R(string s, int n) => string.Concat(Enumerable.Repeat(s, n));
            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    var body = new System.Windows.Controls.StackPanel(); foreach (var k in new[] { "Back", "Soft", "Text", "Accent", "Line", "Warn" }) body.Resources[k] = System.Windows.Media.Brushes.Black;
                    show.Invoke(null, new object[] { body, "# Title\n\nText **bold** [a](https://x.example)\n\n- item\n\n|a|b|\n|-|-|\n|1|2|" }); True(body.Children.Count == 4 && !(body.Children[0] is System.Windows.Controls.TextBox), "normal text");
                    foreach (var t in new[] { R("<!--", 70000), "# a" + new string(' ', 200000) + "a", R("[", 200000), "[" + R("[a]", 60000), R("**", 100000), R("![", 100000), "|" + R("a|", 100000), R("a\n", 140000), R("# a\n", 60000), R("x", 2000000) })
                    { body.Children.Clear(); var w = System.Diagnostics.Stopwatch.StartNew(); show.Invoke(null, new object[] { body, t }); log.Add(w.ElapsedMilliseconds + ""); True(w.ElapsedMilliseconds < 5000 && body.Children.Count > 0, t.Substring(0, 6) + " took " + w.ElapsedMilliseconds + " ms"); }
                }
                catch (Exception ex) { problem = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA); thread.Start(); thread.Join(); Console.WriteLine("      ms: " + string.Join(", ", log)); if (problem != null) throw problem;
        });
        Test("SimHub: only a plain path is written back", () =>
        {
            var g = NewGame(); var hub = new SimHub(g, g.Root, new Version(9, 13, 15, 0), Path.Combine(Temp, "local" + Guid.NewGuid().ToString("N"))) { Running = () => false }; Install(g, "haptics.zip"); T(g).RegisterSimHub(hub).Wait();
            File.WriteAllText(g.Resolve("ModManager/simhub-undo.json"), Util.ToJson(new Tasks.SimHubUndo { Before = @"\\\\evil\\share\\x.simdef", Written = hub.PackageSimdef })); True(T(g).SimHubUndoPoint(hub).Before == null && T(g).UndoSimHub(hub).Result && hub.Registered == null, "only removed");
        });
        Test("compatibility table of a mod", () =>
        {
            var t = Compatibility.Parse("# Compatibility\r\n\r\n| Mod version | Works with game | Notes |\r\n|---|---|---|\r\n| v0.2.0 | 1.0.3, 1.0.4 | ok |\r\n| 0.1.0 | 1.0.2 |  |\r\n| 0.3.0 | not yet | x |\r\n| 0.4 evil | 1.0.3 | |\r\n");
            True(Compatibility.Parse("| 1.0 | \u0661.\u0660.\u0663 | |\n| 0.2.0 | 1.0.3 |\n| 0.2.0 | 1.0.4 | x") is var odd && odd.Count == 1 && odd[new Version(0, 2, 0, 0)].Count == 2, "other digits, two rows, no last bar");
            True(t.Count == 2 && t[new Version(0, 2, 0, 0)].Count == 2 && Compatibility.Parse(null).Count == 0 && Compatibility.Parse("|||\n|").Count == 0, "only good rows");
            var g = NewGame(); Install(g, "pad-0.2.0.zip"); True(!State(g).GameVersions.Contains(new Version(1, 0, 9)), "not in the package");
            var w = new Web { Pages = { [Compatibility.Address(Pad)] = System.Text.Encoding.UTF8.GetBytes("| 0.2.0 | 1.0.9 | |\n| 9.0.0 | 1.0.8 | |") } };
            Compatibility.Update(g, w).Wait(); var i = State(g); True(i.GameVersions.Contains(new Version(1, 0, 9)) && i.GameVersions.Count > 1 && i.Trust == Trust.Signed, "added to the signed list");
            Compatibility.Update(g, new Web()).Wait(); True(State(g).GameVersions.Contains(new Version(1, 0, 9)), "no answer: the older one stays");
            True(Compatibility.Load(g).Of(Pad.Id, new Version(9, 0, 0, 0)).Single() == new Version(1, 0, 8), "a release that is not downloaded yet");
            List<Version> G(string v) => GameSupport.Parse(v); var mine = new Version(1, 0, 3);
            True(GameSupport.Held(G("1.0.3"), G("1.0.4"), mine) && !GameSupport.Held(G("1.0.3"), G("1.0.3, 1.0.4"), mine) && !GameSupport.Held(G("1.0.3"), G(""), mine) && !GameSupport.Held(G("1.0.2"), G("1.0.4"), mine), "held back only if the installed one fits better");
            var menu = Catalog.Mods.First(m => m.Id == "ModMenu"); var inside = Compatibility.Address(menu); True(inside.Contains(Catalog.ManagerRepo + "/"), "built in: the manager's own table");
            Compatibility.Update(g, new Web { Pages = { [inside] = System.Text.Encoding.UTF8.GetBytes("| Mod Menu 0.3.1 | 1.0.7 | |\n| Save Guard 0.1.0 | 1.0.8 | |\n| 0.3.1 | 1.0.9 | |") } }).Wait(); var c = Compatibility.Load(g);
            bool Has(string id, Version v, int game) => c.Of(id, v).Contains(new Version(1, 0, game)); Version menuV = new Version(0, 3, 1, 0), guardV = new Version(0, 1, 0, 0);
            True(Has("ModMenu", menuV, 7) && !Has("ModMenu", menuV, 9) && Has("SaveGuard", guardV, 8) && !Has("SaveGuard", guardV, 7) && Has(Pad.Id, new Version(0, 2, 0, 0), 9), "each finds its own rows");
            File.WriteAllText(g.Resolve("ModManager/compatibility.json"), "{x"); True(State(g).Trust == Trust.Signed, "damaged file");
            True(Compatibility.Allowed(Compatibility.Address(Pad)) && !Compatibility.Allowed("https://raw.githubusercontent.com/x/y/HEAD/COMPATIBILITY.md"), "addresses");
        });
        Test("notes of the table, and the problem report", () =>
        {
            var g = NewGame(); Install(g, "pad-0.2.0.zip");
            Compatibility.Update(g, new Web { Pages = { [Compatibility.Address(Pad)] = System.Text.Encoding.UTF8.GetBytes("| 0.2.0 | 1.0.3 | One part\tis off. |\n| 0.1.0 | 1.0.3 | |\n| 0.3.0 | | Works with none |") } }).Wait(); var c = Compatibility.Load(g);
            True(c.Note(Pad.Id, new Version(0, 2, 0, 0)) == "One partis off." && c.Note(Pad.Id, new Version(0, 1, 0, 0)) == null && c.Note(Pad.Id, new Version(0, 3, 0, 0)) == "Works with none" && c.Note("x", new Version(1, 0)) == null, "note");
            var i = State(g); var log = "[Message:   BepInEx] Preloader started\n[Info   :   BepInEx] Loading [" + i.LogName + " 0.2.0]\n[Message:   BepInEx] Chainloader startup complete\n[Error  :" + i.LogName + "] no file " + g.Root + "\\x and C:\\Users\\Somebody Else\\y\n";
            var t = ProblemReport.Text(new Scanner(g, Key).Scan(), LastRun.Parse(new StringReader(log), DateTime.Now.AddDays(1)), g);
            True(t.Contains(i.Name + " 0.2.0: 1 problem") && t.Contains("no file <game>\\x") && !t.Contains(g.Root) && !t.Contains("Somebody"), t);
            True(!System.Text.RegularExpressions.Regex.IsMatch(t, @"(?<!\w)" + System.Text.RegularExpressions.Regex.Escape(Environment.UserName) + @"(?!\w)", System.Text.RegularExpressions.RegexOptions.IgnoreCase), "no user name");
            True(ProblemReport.Text(new Scanner(g, Key).Scan(), null, g).Contains("no log"), "never run");
            string V(string x) => ProblemReport.Private(x, @"D:\Games\My Folder\LF", "johns");
            foreach (var x in new[] { @"D:\\Games\\My Folder\\LF\\a.dll", "file:///D:/Games/My%20Folder/LF/a.dll", @"d:/games\my folder/LF/a.dll" }) True(V(x).StartsWith("<game>") && V(x).EndsWith("a.dll") && !V(x).ToLowerInvariant().Contains("folder"), V(x));
            foreach (var x in new[] { @"no E:\Anna private\voices\a.wav", @"C:\Users\johns\OneDrive - Anna Kft\x", @"C:\\Users\\Anna\\x", @"D:\GAMES\ANNA~1\LF\a.dll", @"\\ANNA-PC\share\x", @"D:\Anna Smith_backup\x.txt is gone", @"C:\Users\johnson Anna\x", @"D:\Anna Kovacs stu", @"D:\Games\My Folder\LF2 Anna\x" }) True(!V(x).Contains("Anna") && !V(x).Contains("ANNA") && V(x).Contains("<path>"), x + " -> " + V(x));
            True(V("server http://127.0.0.1:5123 [a] B: c") == "server http://127.0.0.1:5123 [a] B: c" && V("open 'E:\\x y\\a.wav' failed") == "open '<path>\\a.wav' failed" && V("by johns.") == "by <user>.", "the rest stays");
            True(ProblemReport.Text(new ScanResult { Problem = "a link" }, null, g) is var bad && bad.Contains("could not be checked: a link") && !bad.Contains("not installed"), "failed scan");
            var half = ProblemReport.Text(new Scanner(g, Key).Scan(), LastRun.Parse(new StringReader(log.Substring(0, log.IndexOf("[Message:   BepInEx] Chain"))), DateTime.Now.AddDays(1)), g); True(half.Contains("began to load"), half);
        });
        Test("what the last run says about one mod", () =>
        {
            var g = NewGame(); Install(g, "pad-0.2.0.zip"); var i = State(g); True(i.LogName != null, "name in the log");
            LastRun P(string inside, string after = "", string version = "0.2.0", int days = 1) => LastRun.Parse(new StringReader("[Message:   BepInEx] Preloader started\n[Info   :   BepInEx] Loading [" + i.LogName + " " + version + "]\n" + inside
                + "[Info   :   BepInEx] Loading [Other Mod 1.0.0]\n[Message:   BepInEx] Chainloader startup complete\n" + after), DateTime.Now.AddDays(days));
            const string miss = "[Warning:  HarmonyX] AccessTools.DeclaredMethod: Could not find method for type A and name B and parameters \n";
            True(P("").ProblemsOf(i, g).Count == 0, "ran fine"); True(P("", "", "0.1.0").ProblemsOf(i, g) == null && P("", "", "0.2.0", -1).ProblemsOf(i, g) == null, "another version, or before it was installed: not known");
            True(P(miss).ProblemsOf(i, g).Count == 1 && P(miss).Problems.Count == 1, "a missing target belongs to the mod being loaded"); True(P("", miss).Problems.Count == 0, "later it belongs to nobody");
            foreach (var x in new[] { "[Error  :  HarmonyX] Failed to patch void A::B(): x\n", "[Warning:  HarmonyX] AccessTools.DeclaredProperty: Could not find property for type A and name B\n" }) True(P(x).ProblemsOf(i, g).Count == 1 && P("", x).ProblemsOf(i, g).Count == 0, x);
            True(P("[Warning:  HarmonyX] AccessTools.Method: Could not find method for type A and name B\n").ProblemsOf(i, g).Count == 0, "mods also look for optional things");
            LastRun At(DateTime t, string f) => LastRun.Parse(new StringReader("[Message:   BepInEx] BepInEx 5.4.23.5 - LethalFantasy (" + t.ToString(f, System.Globalization.CultureInfo.InvariantCulture) + ")\n[Message:   BepInEx] Preloader started\n[Info   :   BepInEx] Loading [" + i.LogName + " 0.2.0]\n[Message:   BepInEx] Chainloader startup complete\n"), DateTime.Now.AddDays(1));
            var exe = File.GetLastWriteTime(g.Resolve(Game.Exe)); foreach (var f in new[] { "yyyy. MM. dd. H:mm:ss", "M/d/yyyy h:mm:ss tt", "dd.MM.yyyy HH:mm:ss" }) True(At(exe, f).ProblemsOf(i, g)?.Count == 0 && At(exe.AddSeconds(-7), f).ProblemsOf(i, g) == null, "the exe of that run: " + f);
            var field = "[Warning:" + i.LogName + "] [x] System.MissingFieldException: Field not found: Y\n"; True(P("", field + field).ProblemsOf(i, g).Count == 1, "a warning about a missing field, once");
            True(P("", "[Warning:" + i.LogName + "] only a hint\n[Error  :Other Mod] broken\n").ProblemsOf(i, g).Count == 0, "other warnings and other mods do not count");
            True(!LastRun.Text(P(miss), null).Contains("No errors") && LastRun.Text(P(miss), null).Contains("Not everything worked: " + i.LogName), LastRun.Text(P(miss), null));
        });
        Test("does BepInEx start: doorstop settings and the log of the last run", () =>
        {
            var g = NewGame(); var ini = g.Resolve("doorstop_config.ini"); const string good = "[General]\nenabled = true\ntarget_assembly=BepInEx\\core\\BepInEx.Preloader.dll\n[UnityMono]\ndebug_enabled = false\n";
            string Off() => new Scanner(g, Key).Scan().BepInExOff; True(Off().Contains("missing"), "missing");
            File.WriteAllText(ini, good); True(Off() == null, "on"); File.WriteAllText(ini, good.Replace("enabled = true", "Enabled=FALSE")); True(Off().Contains("enabled = false"), "off"); File.WriteAllText(ini, "[General]\nenabled=true"); True(Off() != null, "no target");
            LastRun P(string s) => LastRun.Parse(new StringReader(s), new DateTime(2026, 1, 2, 3, 4, 0));
            const string start = "[Message:   BepInEx] Preloader started\n", end = "[Message:   BepInEx] Chainloader startup complete\n";
            string L(string n) => "[Info   :   BepInEx] Loading [" + n + "]\n";
            var r = P(start + L("A 1.0") + L("B 2.0") + "[Info   :A] ready\n" + end); True(r.Fine && r.Loaded == 2 && LastRun.Text(r, null) == "Last run with BepInEx (2026-01-02 03:04): 2 mods loaded.\nNo errors in the log.", LastRun.Text(r, null));
            r = P(start + L("A 1.0") + "[Error  :   BepInEx] Error loading [A 1.0] : Could not load file\n  at X\n[Error  :   BepInEx] Could not load [C 1.0] because it has missing dependencies: d.e\n" + L("B 1.0") + end + "[Error  : Unity Log] NullReferenceException\n[Error  : Unity Log] again\n[Warning:B] w");
            True(!r.Fine && r.Loaded == 1 && r.Failed.Count == 2 && r.Failed[0] == "A 1.0: Could not load file" && r.Errors.Single().Key == "Unity Log" && r.Errors["Unity Log"] == 2, LastRun.Text(r, null));
            True(!P(start + L("A 1.0")).Complete && P(start + L("A 1.0") + "[Error  :   BepInEx] Error loading [A 1.0] : x\n" + start + L("B 1.0") + end).Fine, "unfinished; only the last start counts");
            True(LastRun.Missed(r, new DateTime(2026, 1, 3)) && !LastRun.Missed(r, new DateTime(2026, 1, 1)) && !LastRun.Missed(null, null) && LastRun.Missed(null, new DateTime(2026, 1, 1)), "did not start");
            True(P(new string('[', 100000) + "\n" + new string('x', 3000000)).Loaded == 0 && LastRun.Read(g) == null, "odd text, no log");
            var s = new LFModManager.Core.Settings(); s.Started(new DateTime(2026, 5, 6, 7, 8, 9)); s.Save(g); True(LFModManager.Core.Settings.Load(g).StartedAt() == new DateTime(2026, 5, 6, 7, 8, 9) && new LFModManager.Core.Settings { LastStart = "x" }.StartedAt() == null, "start time kept");
            var day = new DateTime(2026, 5, 6); s.Started(day, true); s.Save(g); s = LFModManager.Core.Settings.Load(g); True(s.StartedAt() == null && s.CleanAt() == day, "a start without mods is not a missed one");
            True(!LastRun.Text(r, null, day).Contains("has run since") && LastRun.Text(r, null, new DateTime(2026, 1, 1)).Contains("has run since"), "mods loaded although it was a start without them");
            s.Started(day); True(s.StartedAt() == day && s.CleanAt() == null, "with mods again");
        });
        try { Directory.Delete(Temp, true); } catch (Exception) { }
        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed;
    }
}
