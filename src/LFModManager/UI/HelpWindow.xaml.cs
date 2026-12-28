using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using LFModManager.Core;
using Microsoft.Win32;

namespace LFModManager.UI
{
    /// <summary>Step by step setup help with live checks: voices, live voice, virtual reality, gamepad.</summary>
    public partial class HelpWindow : Window
    {
        /// <summary>A separate program for making voices. Only linked, never installed.</summary>
        public const string VoiceCrucible = "https://github.com/" + Catalog.VoiceCrucibleRepo;
        readonly Func<IConsent, Tasks> tasks;
        readonly Func<ScanResult> scan;
        readonly Func<ScanResult, List<SetupCheck>> checks;
        Func<ScanResult, string, SetupCheck> compare;
        string zip; // the voice pack to compare with

        HelpWindow(string title, string intro, Func<ScanResult> scan, Func<IConsent, Tasks> tasks, Func<ScanResult, List<SetupCheck>> checks)
        {
            this.scan = scan; this.tasks = tasks; this.checks = checks;
            InitializeComponent(); DarkTitle.Use(this);
            Title = title;
            Intro.Text = intro;
            Loaded += async (s, e) => await Check();
        }

        public void ShowOver(Window owner) { Owner = owner; ShowDialog(); }

        void Link(string text, string url) => LinkTo(text, () => Process.Start(url));
        void LinkTo(string text, Action action)
        {
            var b = new Button { Content = text };
            b.Click += (s, e) => action();
            Links.Children.Add(b);
        }

        static InstalledMod Tts(ScanResult s) => s.Of(Catalog.Mods.First(m => m.Id == "TTS"));

        public static HelpWindow Voices(Game game, Func<ScanResult> scan, Func<IConsent, Tasks> tasks, string zip = null)
        {
            var w = new HelpWindow("Voices for Text to Speech", "The voices are your own files. You copy them yourself; the Mod Manager shows the place and checks whether everything arrived. It never changes them.", scan, tasks, s => VoicePackage.Check(game, Tts(s)))
            { zip = zip, compare = (s, z) => Tts(s) == null ? null : VoicePackage.Compare(game, Tts(s), z) };
            w.LinkTo("Compare with a zip…", async () =>
            {
                var d = new OpenFileDialog { Title = "Choose the voice pack you copied", Filter = "Voice pack (*.zip)|*.zip" };
                if (d.ShowDialog(w) == true) { w.zip = d.FileName; await w.Check(); }
            });
            w.Link("Demo voices", "https://github.com/EPIC3D/LethalFantasy-TTS/releases");
            w.Link("Voice Crucible", VoiceCrucible);
            return w;
        }

        public static HelpWindow LiveVoice(Game game, Func<ScanResult> scan, Func<IConsent, Tasks> tasks)
        {
            var w = new HelpWindow("Live voice (Kokoro) setup", "Optional. Kokoro is a free voice engine that reads lines without a voice file, in English, on your own computer. It is a program of others, outside the game folder: you install it yourself, and this window only checks what is ready.",
                scan, tasks, s => Kokoro.Find().Check(game, Tts(s)));
            w.Link("Python website", Kokoro.PythonSite);
            w.Link("Kokoro website", Kokoro.KokoroSite);
            w.Link("Full guide", Kokoro.Guide);
            return w;
        }

        public static HelpWindow Vr(Game game, Func<ScanResult> scan, Func<IConsent, Tasks> tasks)
        {
            var w = new HelpWindow("Virtual Reality setup", "Shows what is ready for playing in a headset and what is missing.", scan, tasks, s => PlayHelp.CheckVr(game, s, PlayHelp.VrRuntime.Find()));
            w.Link("Full guide", "https://github.com/EPIC3D/LethalFantasy-VirtualReality#readme");
            return w;
        }

        public static HelpWindow Pad(Game game, Func<ScanResult> scan, Func<IConsent, Tasks> tasks)
        {
            var w = new HelpWindow("Gamepad setup", "Shows whether the mod would find your controller.", scan, tasks, s => PlayHelp.CheckPad(game, s, PlayHelp.Controllers()));
            w.Link("Full guide", "https://github.com/EPIC3D/LethalFantasy-Gamepad#readme");
            return w;
        }

        async Task Check()
        {
            var focused = IsKeyboardFocusWithin;
            AgainButton.IsEnabled = Links.IsEnabled = false;
            Heading.Text = "Checking…";
            List<SetupCheck> list;
            try
            {
                list = await Task.Run(() =>
                {
                    var s = scan();
                    var l = checks(s);
                    if (zip == null || compare == null) return l;
                    try { var c = compare(s, zip); if (c != null) l.Add(c); }
                    catch (Exception ex) when (ex is ManagerException || ex is IOException || ex is UnauthorizedAccessException) { l.Add(new SetupCheck { Title = "Compared with " + Path.GetFileName(zip), State = CheckState.Problem, Text = ex.Message, How = "" }); }
                    return l;
                });
            }
            catch (Exception ex) when (ex is ManagerException || ex is IOException || ex is UnauthorizedAccessException) { list = new List<SetupCheck> { new SetupCheck { Title = "The check did not finish", State = CheckState.Problem, Text = ex.Message, How = "" } }; }
            var open = list.Count(c => c.State == CheckState.ToDo || c.State == CheckState.Problem);
            Heading.Text = open == 0 ? "Everything that can be checked is ready" : open + (open == 1 ? " step is open" : " steps are open");
            Steps.Children.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                var body = SetupView.Draw(Steps, i + 1, c);
                if (c.State == CheckState.Done || c.Fix == null) continue;
                var b = new Button { Content = c.FixLabel, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0), Style = (Style)FindResource("Primary") };
                b.Click += async (s, e) => { await StepWindow.Run(this, x => c.Fix(tasks(x))); await Check(); };
                body.Children.Add(b);
            }
            AgainButton.IsEnabled = Links.IsEnabled = true;
            if (focused && IsActive) AgainButton.Focus();
        }

        async void OnCheck(object sender, RoutedEventArgs e) => await Check();
    }
}
