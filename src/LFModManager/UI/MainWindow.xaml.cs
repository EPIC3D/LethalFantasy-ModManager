using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LFModManager.Core;
using Microsoft.Win32;

namespace LFModManager.UI
{
    public partial class MainWindow : Window
    {
        readonly Game game;
        readonly SignatureChecker checker = new SignatureChecker();
        readonly GitHub web = new GitHub();
        readonly Dictionary<string, Release> releases = new Dictionary<string, Release>(); // mod id -> latest release (null = none)
        readonly Settings settings;
        Release managerRelease;
        ScanResult scan;
        List<NewMod> newMods = new List<NewMod>(); // from the list on GitHub; only shown
        string checkProblem;
        DateTime? checkedAt; // null = not checked, or GitHub answered nothing
        Dictionary<string, string> undoProblems;
        bool settingsShown;

        public MainWindow(Game game)
        {
            this.game = game;
            InitializeComponent(); DarkTitle.Use(this);
            PathText.Text = "manager " + Util.Show(Program.Version) + "   ·   " + game.Root;
            PathText.ToolTip = game.Root; // a long one is cut off
            settings = Settings.Load(game);
            CheckBoxStart.IsEnabled = CheckBoxOffer.IsEnabled = CheckBoxSaves.IsEnabled = false; // until they show the settings
            Loaded += async (s, e) => await Start();
        }

        async Task Start()
        {
            await Refresh();
            if (settings.CheckAtStart == null)
            {
                settings.CheckAtStart = MessageWindow.Ask("Check for updates", "Should the Mod Manager look for updates on GitHub each time it opens?\n\nIt only looks. Nothing is installed without your approval. You can change this at the bottom of the window.",
                    "Yes, look for updates", "No");
                settings.Save(game);
            }
            CheckBoxStart.IsChecked = settings.CheckAtStart;
            CheckBoxOffer.IsChecked = settings.OfferUpdates;
            CheckBoxSaves.IsChecked = settings.BackupSaves == true;
            settingsShown = true;
            CheckBoxStart.IsEnabled = CheckBoxOffer.IsEnabled = CheckBoxSaves.IsEnabled = true;
            if (settings.CheckAtStart != true) return;
            await Check();
            if (!settings.OfferUpdates) return;
            if (starting || OwnedWindows.Count > 0) return;
            if (ManagerUpdate) { if (await UpdateManager()) return; }
            if (Game.IsRunning()) return;
            foreach (var m in Catalog.Mods.Where(HasSignedUpdate).ToList())
            {
                if (starting || OwnedWindows.Count > 0 || !HasSignedUpdate(m)) return; // the user is already doing something else
                await Run(t => t.InstallMod(m, releases[m.Id]));
            }
        }

        bool ManagerUpdate => managerRelease != null && managerRelease.HasSignature && managerRelease.Version > Program.Version;
        Compatibility tested = new Compatibility();
        bool Held(ModInfo m) => scan.Of(m) is InstalledMod i && releases.TryGetValue(m.Id, out var r) && r?.Version != null && i.Version != null && r.Version > i.Version
            && GameSupport.Held(i.GameVersions, tested.Of(m.Id, r.Version), scan.GameVersion);
        bool HasSignedUpdate(ModInfo m)
        {
            var i = scan.Of(m);
            return i != null && !i.Disabled && !Held(m) && releases.TryGetValue(m.Id, out var r) && r != null && r.HasSignature && r.Version != null && (i.Version == null || r.Version > i.Version)
                // what you have fits, and nothing says the new one does too: not by itself, the button is there
                && !(GameSupport.Tested(i.GameVersions, scan.GameVersion) == true && GameSupport.Tested(tested.Of(m.Id, r.Version), scan.GameVersion) != true);
        }

        async Task Refresh()
        {
            await refreshing.WaitAsync(); // two at once would write the same report
            try
            {
                reportProblem = null;
                scan = await Task.Run(() =>
                {
                    ScanResult s;
                    try { s = new Scanner(game, checker).Scan(); }
                    catch (Exception ex) { s = new ScanResult { Problem = ex.Message }; } // show why instead of an empty window
                    try { new ActivityLog(game).WriteReport(s); }
                    catch (Exception ex) { reportProblem = "The installation report could not be written: " + ex.Message; }
                    lastRun = LastRun.Read(game);
                    tested = Compatibility.Load(game);
                    logOff = LastRun.LogOff(game);
                    var t = new Tasks(game, checker, web, null);
                    undoProblems = new[] { "BepInEx" }.Concat(Catalog.Mods.Select(m => m.Id)).ToDictionary(x => x, t.UndoProblem);
                    return s;
                });
            }
            finally { refreshing.Release(); }
            Draw();
        }
        readonly System.Threading.SemaphoreSlim refreshing = new System.Threading.SemaphoreSlim(1);
        string reportProblem;
        LastRun lastRun; // null = no log
        bool logOff;
        /// <summary>Not while the game runs: it may still be starting.</summary>
        DateTime? LastStart => logOff || Game.IsRunning() ? null : settings.StartedAt();

        Version latestGame; // null = not asked yet, or not known

        async Task Check()
        {
            if (!CheckButton.IsEnabled) return; // one is running
            var focused = CheckButton.IsKeyboardFocused;
            CheckButton.IsEnabled = false;
            CheckButton.Content = "Checking…";
            checkProblem = null;
            var problems = new List<string>();
            async Task Ask(string name, string repo, Action<Release> found) // one that fails does not stop the others
            {
                try { found(await GitHub.Latest(web, repo)); }
                catch (Exception ex) { problems.Add(name + ": " + (ex is ManagerException ? ex.Message : "The answer from GitHub could not be read.")); }
            }
            var game_ = GameSupport.Latest(web);
            var news = NewMod.Latest(web);
            var tables = Compatibility.Update(game, web);
            await Task.WhenAll(Catalog.Mods.Where(m => m.BuiltInPath == null).Select(m => Ask(m.Name, m.Repo, r => releases[m.Id] = r)).Concat(new[] { Ask("Mod Manager", Catalog.ManagerRepo, r => managerRelease = r) }));
            latestGame = await game_ ?? latestGame;
            newMods = await news ?? newMods;
            await tables;
            var asked = Catalog.Mods.Count(m => m.BuiltInPath == null) + 1;
            if (problems.Count > 0) // the same reason once, with the names it is about
                checkProblem = string.Join("\n", problems.GroupBy(p => p.Substring(p.IndexOf(": ") + 2)).Select(g => (g.Count() == asked ? "" : string.Join(", ", g.Select(p => p.Substring(0, p.IndexOf(": ")))) + ": ") + g.Key));
            checkedAt = problems.Count == asked ? (DateTime?)null : DateTime.Now; // all of them and the manager failed
            CheckButton.Content = "Check for updates";
            CheckButton.IsEnabled = true;
            await Refresh(); // the tables of tested versions may be new
            if (focused && IsActive && !(System.Windows.Input.Keyboard.FocusedElement is Button)) CheckButton.Focus();
        }

        async Task<bool> Run(Func<Tasks, Task<bool>> task)
        {
            var ok = await StepWindow.Run(this, c => task(new Tasks(game, checker, web, c)));
            await Refresh();
            return ok;
        }

        async Task<bool> UpdateManager()
        {
            var ok = await StepWindow.Run(this, c => new Tasks(game, checker, web, c).UpdateManager(managerRelease, Program.Version));
            if (ok) { Process.Start(game.Resolve(Package.ManagerExe)); Close(); } else await Refresh();
            return ok;
        }

        // ---------- drawing ----------
        Brush Color(string key) => (Brush)FindResource(key);

        /// <summary>The sign in a column of its own, so all texts start at the same place.</summary>
        FrameworkElement SummaryLine(string line, Button button)
        {
            var sign = line.Substring(0, 1);
            var at = line.IndexOf('|');
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var icon = new TextBlock { Text = sign, Width = 26, Foreground = Color(sign == "⛔" ? "Bad" : sign == "✔" ? "Good" : sign == "ⓘ" || sign == "⬆" ? "Accent" : "Warn") };
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);
            if (button != null)
            {
                DockPanel.SetDock(button, Dock.Right);
                row.Children.Add(button);
            }
            var text = new TextBlock { TextWrapping = TextWrapping.Wrap };
            text.Inlines.Add(new System.Windows.Documents.Run(line.Substring(1, at - 1) + ":  ") { FontWeight = FontWeights.SemiBold });
            text.Inlines.Add(new System.Windows.Documents.Run(line.Substring(at + 1).Replace("\r", "").Replace('\n', ' ')) { Foreground = Color("Soft") });
            row.Children.Add(text);
            return row;
        }

        Button SmallButton(string text, string tip, Action action)
        {
            var b = new Button { Content = text, ToolTip = tip, FontSize = 12, Padding = new Thickness(9, 1, 9, 2), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
            b.Click += (s, e) => { action(); Draw(); };
            return b;
        }
        List<string> warnings = new List<string>(); // all of them, hidden or not: asked about before the game starts
        int newUpdates; // mods, and the manager itself, with a newer release on GitHub
        HashSet<string> hidden; // the messages when "Hide" was pressed; null = all are shown. On purpose not saved: every start shows them again

        /// <summary>The hidden messages in one line: how many of each kind.</summary>
        FrameworkElement Counts(List<string> lines)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var show = SmallButton("Show", "Shows the messages again.", () => hidden = null);
            DockPanel.SetDock(show, Dock.Right);
            row.Children.Add(show);
            var text = new TextBlock();
            void Kind(char sign, string color, string one, string more, int? count = null)
            {
                var n = count ?? lines.Count(l => l[0] == sign);
                if (n == 0) return;
                text.Inlines.Add(new System.Windows.Documents.Run(sign + "  ") { Foreground = Color(color) });
                text.Inlines.Add(new System.Windows.Documents.Run(n + " " + (n == 1 ? one : more) + "        ") { FontWeight = sign == '⛔' ? FontWeights.SemiBold : FontWeights.Normal });
            }
            Kind('⛔', "Bad", "critical", "critical");
            Kind('⚠', "Warn", "warning", "warnings");
            Kind('⬆', "Accent", "new update", "new updates", newUpdates);
            Kind('ⓘ', "Accent", "info", "info");
            Kind('✔', "Good", "OK", "OK");
            row.Children.Add(text);
            return row;
        }

        /// <summary>Name, version and checksums: a note about mods comes back when one of them changes.</summary>
        static string Exactly(IEnumerable<InstalledMod> mods) => string.Join("|", mods.Select(m => m.Name + " " + m.Version + " " + m.Disabled + " " + string.Join(",", m.Files.Values)));

        static string Names(List<InstalledMod> mods) => string.Join(", ", mods.Take(5).Select(m => m.Name + (m.Disabled ? " (off)" : ""))) + (mods.Count > 5 ? " and " + (mods.Count - 5) + " more" : "");

        /// <summary>Remembers which button has the keyboard, and gives it back after everything was drawn again.</summary>
        Action KeepFocus()
        {
            IEnumerable<Button> In(Panel p) => p.Children.OfType<Panel>().SelectMany(row => row.Children.OfType<Button>());
            string Name(Button b) => System.Windows.Automation.AutomationProperties.GetName(b);
            if (!(System.Windows.Input.Keyboard.FocusedElement is Button had)) return () => { };
            var tile = tiles.FirstOrDefault(t => t.Value.Item1 == had).Key;
            var message = In(Summary).Contains(had);
            if (tile == null && !message && !In(Actions).Contains(had)) return () => { }; // that one stays
            var name = Name(had);
            return () =>
            {
                var to = message ? In(Summary).FirstOrDefault() : tile == null ? In(Actions).FirstOrDefault(b => b.IsEnabled && Name(b) == name) : null;
                if (to == null && tiles.TryGetValue(tile ?? selected ?? "", out var t)) to = t.Item1;
                (to ?? CheckButton).Focus();
            };
        }

        void Draw()
        {
            var giveBack = KeepFocus();
            var bad = scan.Installed.Where(i => !i.Proven).ToList();
            var old = scan.Installed.Where(i => i.Proven && i.Trust != Trust.Signed).ToList();
            var lines = new List<string>();
            var notes = new Dictionary<string, string>(); // line -> what it is about; so a hidden one comes back when that changes
            void Note(string line, string about = "") { lines.Add(line); notes[line] = line + "\n" + about; }
            // sign, short heading | text; what stops the game comes first, and a mod is named once with its most important reason
            var changed = scan.BepInExPresent && scan.BepInExTrust == Trust.Modified;
            var off = scan.BepInExPresent && scan.BepInExOff != null;
            var missed = LastRun.Missed(lastRun, LastStart);
            var trouble = scan.BepInExPresent && !off && (missed || lastRun != null && !lastRun.Fine);
            var blocked = scan.Blocked;
            var unknown = bad.Where(i => !i.Blocked).ToList();
            if (scan.Problem != null) lines.Add("⛔Game folder not checked|" + scan.Problem);
            else if (!scan.BepInExPresent) lines.Add("⚠BepInEx is missing|Install it first; the mods need it.");
            if (changed) lines.Add("⛔BepInEx was changed|The start is blocked. Choose BepInEx and press “Restore original”.");
            if (blocked.Count > 0) lines.Add("⛔Start blocked|" + Names(blocked) + ". They differ from the official releases: turn them off or replace them.");
            if (scan.BepInExPresent && scan.BepInExTrust == Trust.Unsigned) Note("⚠BepInEx cannot be checked|This version is not known to the Mod Manager, so it cannot tell whether it is the original.", scan.BepInEx?.ToString());
            if (off) Note("⚠BepInEx is turned off|The game starts without mods. “Restore original” turns it on.", scan.BepInExOff);
            if (trouble) Note(missed ? "⚠BepInEx did not start last time|Choose BepInEx for details." : lastRun.Failed.Count > 0 ? "⚠Not loaded last time|" + string.Join(", ", lastRun.Failed.Take(5).Select(f => f.Split(':')[0])) + ". Choose BepInEx for the reason." : "⚠Mods not fully loaded last time|Choose BepInEx for details.", missed ? settings.LastStart : string.Join("|", lastRun.Failed));
            if (unknown.Count > 0) Note("⚠Origin not proven|" + Names(unknown) + ".", Exactly(unknown));
            if (old.Count > 0) Note("ⓘOfficial, not signed yet|" + Names(old) + ". Nothing to do.", Exactly(old));
            if (bad.Count > 0 || old.Count > 0) { }
            else if (scan.Installed.Count > 0) lines.Add("✔Files checked|All installed mods are signed and unchanged.");
            else if (scan.BepInExPresent) lines.Add("ⓘNo mods yet|Choose one below and press “Install”.");
            if (checkProblem != null) lines.AddRange(checkProblem.Split('\n').Select(l => "⚠Updates not checked|" + l));
            newUpdates = 0;
            if (checkedAt != null)
            {
                var held = scan.Installed.Where(i => i.Mod != null && Held(i.Mod)).ToList();
                var newer = scan.Installed.Where(i => i.Mod != null && !held.Contains(i) && releases.TryGetValue(i.Mod.Id, out var r) && r?.Version != null && (i.Version == null || r.Version > i.Version))
                    .Select(i => (Name: i.Name, Release: releases[i.Mod.Id])).ToList();
                if (managerRelease != null && managerRelease.Version > Program.Version) newer.Insert(0, ("Mod Manager", managerRelease));
                newUpdates = newer.Count;
                string List(bool signed) => string.Join(", ", newer.Where(n => n.Release.HasSignature == signed).Select(n => n.Name + " " + Util.Show(n.Release.Version)));
                void Checked(string line) { var l = line + " Checked at " + checkedAt.Value.ToString("HH:mm") + "."; lines.Add(l); notes[l] = line; } // a new time alone does not bring a hidden one back
                if (List(true) != "") Checked("⬆Updates available|" + List(true) + ". Choose it below and press “Update”.");
                if (List(false) != "") Checked("⬆Newer, but not signed yet|" + List(false) + ". Cannot be installed until it is signed.");
                if (held.Count > 0) Checked("ⓘNewer, but for another game version|" + Names(held) + ". What you have fits your game " + GameSupport.Show(scan.GameVersion) + ".");
                if (newer.Count == 0 && held.Count == 0) Checked(checkProblem == null ? "✔No updates|Nothing newer on GitHub for what you have installed." : "ⓘNo updates found|But not everything could be checked.");
            }
            if (newMods.Count > 0) Note("ⓘNew from EPIC3D|" + string.Join(", ", newMods.Take(5).Select(n => n.Name)) + (newMods.Count > 5 ? " and " + (newMods.Count - 5) + " more" : "") + ". Choose it below to see its page.");
            var waiting = Catalog.Mods.Where(m => scan.Of(m) == null && releases.TryGetValue(m.Id, out var r) && r != null && !r.HasSignature).Select(m => m.Name).ToList();
            if (waiting.Count > 0 && scan.Problem == null) Note("ⓘNot signed yet|" + (waiting.Count > 5 ? waiting.Count + " mods" : string.Join(", ", waiting)) + " cannot be installed until a signed release is out.");
            if (reportProblem != null) lines.Add("⚠Report|" + reportProblem);
            if (latestGame != null && scan.GameVersion != null && latestGame > scan.GameVersion)
            {
                var notYet = scan.Installed.Where(i => i.Mod != null && !i.Disabled && GameSupport.Tested(i.GameVersions, latestGame) != true).ToList();
                lines.Add("ⓘNew game version|" + GameSupport.Show(latestGame) + " (you have " + GameSupport.Show(scan.GameVersion) + ")."
                    + (notYet.Count == 0 ? "" : " Not known to be tested with it: " + string.Join(", ", notYet.Select(i => i.Name)) + "."));
            }
            var failing = scan.Installed.Where(i => i.Mod != null && !i.Disabled && lastRun?.ProblemsOf(i, game)?.Count > 0).ToList();
            if (failing.Count > 0) Note("ⓘErrors last run|" + Names(failing) + ". Choose the mod for details.", Exactly(failing));
            var untested = scan.Installed.Where(i => i.Mod != null && !i.Disabled && GameSupport.Tested(i.GameVersions, scan.GameVersion) == false).ToList();
            if (untested.Count > 0) Note("⚠Not tested with game " + GameSupport.Show(scan.GameVersion) + "|" + Names(untested) + ".", Exactly(untested));
            var onOther = scan.OtherBuildOf == null ? new List<InstalledMod>() : scan.Installed.Where(i => i.Mod != null && !i.Disabled).ToList();
            if (onOther.Count > 0) Note("⚠Unknown build of the game|It calls itself " + GameSupport.Show(scan.OtherBuildOf) + ", but is not the released " + GameSupport.Show(scan.OtherBuildOf) + ", perhaps a test version. Not tested with it: " + Names(onOther) + ".", Exactly(onOther));
            PathText.Text = "LethalFantasy " + GameSupport.Show(scan.GameVersion, scan.OtherBuildOf) + "   ·   manager " + Util.Show(Program.Version) + "   ·   " + game.Root;
            warnings = lines.Where(l => l[0] == '⚠').Select(l => l.Substring(1).Replace("|", ": ")).ToList();
            CleanButton.IsEnabled = scan.CleanPossible || changed; // changed: the button says why not
            CleanButton.ToolTip = CleanButton.IsEnabled ? "Starts the game once without mods, for example to find out whether a problem comes from a mod. Nothing is turned off or changed." : NoClean;
            Summary.Children.Clear();
            string About(string l) => notes.TryGetValue(l, out var n) ? n : l;
            if (hidden != null && !lines.All(l => hidden.Contains(About(l)))) hidden = null; // something new: show it
            if (hidden != null) Summary.Children.Add(Counts(lines));
            else
                foreach (var line in lines)
                    Summary.Children.Add(SummaryLine(line, line != lines.Last() || lines.Count == 1 ? null : SmallButton("Hide", "Shrinks these messages to one line until something new comes up or the manager is opened again. What blocks the start still blocks it, and warnings are still asked about before the game starts.",
                        () => hidden = new HashSet<string>(lines.Select(About)))));
            SummaryBox.BorderBrush = Color(lines.Any(l => l[0] == '⛔') ? "Bad" : lines.Any(l => l[0] == '⚠') ? "Warn" : bad.Count > 0 || off || trouble ? "Line" : "Good"); // the same whether the messages are shown or hidden

            Cards.Children.Clear();
            tiles.Clear();
            if (ManagerUpdate)
                Tile("manager", "Manager", false, "⬆ Update", "Accent", "Mod Manager", "Version " + Util.Show(managerRelease.Version) + " is available", "Accent", "You have " + Util.Show(Program.Version) + ".", ActionButton("Update", true, async () => await UpdateManager()));
            DrawBepInEx();
            foreach (var m in Catalog.Mods) Safely("mod:" + m.Id, m.Name, () => DrawMod(m));
            if (newMods.Count > 0)
            {
                Separate("New from EPIC3D");
                foreach (var n in newMods) Safely("new:" + n.Repo, n.Name, () =>
                    Tile("new:" + n.Repo, null, false, "ⓘ New", "Accent", n.Name, "ⓘ This version of the Mod Manager cannot install it yet", "Accent",
                        (n.Description == "" ? "" : n.Description + "\n") + "Its page on GitHub tells how to install it by hand. A newer Mod Manager may already know it.",
                        ActionButton("Open page", true, () => { Process.Start(n.Page); return Task.CompletedTask; })));
            }
            var others = scan.Installed.Where(i => i.Mod == null).ToList();
            if (others.Count > 0)
            {
                Separate("Unknown mods and files");
                // the same key whether it is on or off, so it stays selected; if there are both, the one that is off gets its own
                string KeyOf(InstalledMod o)
                {
                    var file = o.Files.Keys.First();
                    var on = o.Disabled ? file.Substring(0, file.Length - Scanner.Off.Length) : file;
                    return "file:" + (o.Disabled && others.Any(x => x.Files.ContainsKey(on)) ? file : on).ToLowerInvariant();
                }
                foreach (var o in others) Safely(KeyOf(o), o.Name, () =>
                {
                    var buttons = new List<Button>();
                    if (!o.Linked) buttons.Add(ActionButton(o.Disabled ? "Turn on" : "Turn off", false, async () => await Run(t => t.SetUnknownEnabled(o.Files.Keys.First(), o.Disabled))));
                    AddReading(buttons, o.Name, o, ModDocs.Of(game, null, o));
                    Tile(KeyOf(o), null, o.Disabled, o.Disabled ? "⚠ Off" : o.Linked ? "⚠ Link" : "⚠ Not signed", "Warn", o.Name + (o.Version == null ? "" : "  " + Util.Show(o.Version)), "⚠ " + o.TrustText, "Warn", (o.Linked ? "This folder lies somewhere else on your computer. BepInEx loads what is in it; the Mod Manager neither checks nor changes it." : o.Guid == null ? "Not a BepInEx plugin: a library or a patcher" : "ID: " + o.Guid) + (o.Disabled ? "   ·   turned off" : "") + "\n" + string.Join("\n", o.Files.Keys.Select(k => k.Replace('/', '\\'))), buttons.ToArray());
                });
            }
            Select(tiles.ContainsKey(selected ?? "") ? selected : null);
            giveBack();
        }

        /// <summary>A strange file must not keep the others from being shown.</summary>
        void Safely(string key, string title, Action draw)
        {
            try { draw(); }
            catch (Exception ex) { Tile(key, null, false, "⚠ Problem", "Warn", title ?? "?", "⚠ Could not be shown", "Warn", ex.Message); }
        }

        void DrawBepInEx()
        {
            var pinned = new Version(Catalog.BepInExVersion);
            var buttons = new List<Button>();
            if (!scan.BepInExPresent) buttons.Add(ActionButton("Install", true, async () => await Run(t => t.InstallBepInEx())));
            else if (scan.BepInExTrust == Trust.Modified || scan.BepInExOff != null) buttons.Add(ActionButton("Restore original", true, async () => await Run(t => t.InstallBepInEx())));
            else if (scan.BepInEx != null && scan.BepInEx.Major == 5 && scan.BepInEx < pinned) buttons.Add(ActionButton("Update to " + pinned, true, async () => await Run(t => t.InstallBepInEx())));
            AddUndo(buttons, "BepInEx", "BepInEx");
            AddReading(buttons, "BepInEx", null, ModDocs.OfBepInEx(game));
            AddPage(buttons, Catalog.BepInExPage);
            if (lastRun != null)
            {
                var log = ActionButton("Open log", false, () => { Process.Start(System.IO.Path.Combine(Environment.SystemDirectory, "notepad.exe"), "\"" + game.Resolve(LastRun.LogPath) + "\""); return Task.CompletedTask; });
                log.ToolTip = "What BepInEx and the mods wrote in the last run. Useful when you report a problem.";
                log.Tag = "read";
                buttons.Add(log);
            }
            var wrong = scan.BepInExPresent && scan.BepInEx != null && scan.BepInEx.Major != 5;
            var trust = scan.BepInExTrust;
            var off = scan.BepInExPresent && scan.BepInExOff != null;
            var fine = scan.BepInExPresent && !wrong && !off && trust == Trust.Signed;
            Tile("BepInEx", "BepInEx", !scan.BepInExPresent, fine ? "✔ On" : !scan.BepInExPresent ? "Install first" : wrong ? "⚠ Wrong version" : trust == Trust.Modified ? "⚠ Changed" : off ? "⚠ Turned off" : "⚠ Not checked", fine ? "Good" : scan.BepInExPresent && !wrong && trust == Trust.Modified ? "Bad" : "Warn",
                "BepInEx", wrong ? "⚠ The mods need version 5" : !scan.BepInExPresent ? "Not installed" : trust == Trust.Signed ? "✔ Original and unchanged" : trust == Trust.Modified ? "⚠ CHANGED" : "⚠ Cannot be checked",
                !wrong && scan.BepInExPresent && trust == Trust.Modified ? "Bad" : wrong || !scan.BepInExPresent || trust != Trust.Signed ? "Warn" : "Good",
                "Loads the mods. Status: " + scan.BepInExText + "." + (off ? "\n⚠ Turned off: " + scan.BepInExOff + ". The game starts without mods. “Restore original” turns it on again." : "") + (scan.BepInExPresent ? "\n" + LastRun.Text(lastRun, off ? null : LastStart, settings.CleanAt()) : ""), buttons.ToArray());
        }

        void DrawMod(ModInfo m)
        {
            var i = scan.Of(m);
            var known = releases.TryGetValue(m.Id, out var r);
            var newer = r != null && (i?.Version == null || r.Version > i.Version);
            var buttons = new List<Button>();
            var text = m.Description;
            if (i != null) text += "\nInstalled: " + Util.Show(i.Version) + (i.Disabled ? " (turned off)" : "");
            var waits = i == null && r != null && !r.HasSignature;
            if (waits) text += "\nThe newest release (" + Util.Show(r.Version) + ") is not signed yet, and the Mod Manager installs signed releases only. An “Install” button appears here when there is one.";
            else if (i == null && !known && m.BuiltInPath == null) text += "\nⓘ Press “Check for updates” to see whether it can be installed.";
            else if (known) text += (i == null ? "\n" : "   ·   ") + (r == null ? "No release on GitHub" : "Latest: " + Util.Show(r.Version) + (r.HasSignature ? " (signature is checked before installing)" : " (not signed yet – cannot be installed)"));
            var held = Held(m);
            if (newer && r.HasSignature && r.Version != null) // before the download: from the table in its repository, or the list in this program
            {
                var said = GameSupport.Text(tested.Of(m.Id, r.Version), scan.GameVersion, scan.OtherBuildOf);
                var sign = said[0] == '✔' || said[0] == '⚠' ? said.Substring(0, 2) : "";
                text += "\n" + sign + "Version " + Util.Show(r.Version) + ": " + said.Substring(sign.Length) + (held ? ". The version you have fits." : "");
                if (tested.Note(m.Id, r.Version) is string about) text += "\nⓘ Known about " + Util.Show(r.Version) + ": " + about;
            }
            if (i != null) text += "\n" + GameSupport.Text(i.GameVersions, scan.GameVersion, scan.OtherBuildOf);
            if (i != null && i.Proven && tested.Note(m.Id, i.Version) is string known_) text += "\nⓘ Known: " + known_;
            var ran = i == null ? null : lastRun?.ProblemsOf(i, game); // null = not known
            if (ran?.Count > 0) text += "\n⚠ The last run shows " + (ran.Count == 1 ? "a problem" : ran.Count + " problems") + " with this mod, part of it may not work. In the log: " + (ran[0].Length > 200 ? ran[0].Substring(0, 200) + "…" : ran[0]);
            else if (ran != null) text += "\nIt ran the last time without a problem in the log. That does not prove that everything works.";
            var voices = VoicePacks.Of(game, i);
            if (voices != null) text += "\n" + voices.Text;
            if (m.Note != null) text += "\n" + m.Note;
            if (r != null && r.HasSignature && r.Version != null && (newer || (i.Trust != Trust.Signed || i.ByHand && m.Id == "SimHubHaptics") && r.Version == i.Version))
                buttons.Add(ActionButton(i == null ? "Install" : held ? "Update anyway" : newer ? "Update" : "Replace with signed", !held, async () => await Run(t => t.InstallMod(m, r)), scan.BepInExPresent));
            if (i == null && !known && m.BuiltInPath == null)
            {
                Button find = null;
                find = ActionButton("Check for updates", true, async () => { if (!CheckButton.IsEnabled) return; find.IsEnabled = false; find.Content = "Checking…"; System.Windows.Automation.AutomationProperties.SetName(find, "Checking…"); await Check(); }); // becomes “Install” when there is a signed release
                buttons.Add(find);
            }
            if (m.BuiltInPath != null && i?.Trust != Trust.Signed) buttons.Add(ActionButton(i == null ? "Install" : i.Proven ? "Update" : "Replace", true, async () => await Run(t => t.InstallBuiltIn(m)), scan.BepInExPresent));
            if (i != null)
            {
                var turn = ActionButton(i.Disabled ? "Turn on" : "Turn off", false, async () => await Run(t => t.SetEnabled(m, i.Disabled)), !i.Disabled || i.Proven);
                if (!turn.IsEnabled) { turn.ToolTip = "These files are not proven to be original, so the Mod Manager does not turn them on. Install the signed version, or rename the files by hand if you built them yourself."; ToolTipService.SetShowOnDisabled(turn, true); }
                buttons.Add(turn);
                buttons.Add(ActionButton("Remove", false, async () => await Run(t => t.Uninstall(m, m.Id == "SimHubHaptics" ? SimHub.Find(game) : null))));
            }
            AddUndo(buttons, m.Id, m.Name);
            if (m.Id == "SimHubHaptics") buttons.Add(ActionButton("Setup help", i != null, () => { new SimHubWindow(game, checker, web) { Owner = this }.ShowDialog(); return Refresh(); }));
            var docs = ModDocs.Of(game, m, i);
            void Help(string label, Func<HelpWindow> window)
            {
                var b = ActionButton(label, false, () => { var w = window(); w.Owner = this; w.ShowDialog(); return Refresh(); });
                b.IsEnabled = i != null;
                buttons.Add(b);
            }
            if (m.Id == "TTS") { Help("Voices…", () => HelpWindow.Voices(game, Scan, NewTasks)); Help("Live voice…", () => HelpWindow.LiveVoice(game, Scan, NewTasks)); }
            if (m.Id == PlayHelp.Vr) Help("Setup help", () => HelpWindow.Vr(game, Scan, NewTasks));
            if (m.Id == PlayHelp.Pad) Help("Setup help", () => HelpWindow.Pad(game, Scan, NewTasks));
            AddReading(buttons, m.Name, i, docs);
            AddPage(buttons, m.Page);
            if (m.Id == "TTS")
            {
                var guide = docs.FirstOrDefault(d => d.Name.Equals("VOICE_PACKS.md", StringComparison.OrdinalIgnoreCase));
                if (guide != null)
                {
                    var make = ActionButton("Make voices", false, () => { new DocumentWindow(game, web, m.Name, docs, guide) { Owner = this }.ShowDialog(); return Task.CompletedTask; });
                    make.ToolTip = "How to make your own voice files";
                    make.Tag = "read";
                    buttons.Add(make);
                }
                var crucible = ActionButton("Voice Crucible", false, () => { Process.Start(HelpWindow.VoiceCrucible); return Task.CompletedTask; });
                crucible.ToolTip = "A separate program for making your own voices. Opens its GitHub page in your browser.";
                crucible.Tag = "read";
                buttons.Add(crucible);
            }
            var good = i?.Trust == Trust.Signed;
            var update = i != null && newer && r.HasSignature && !held;
            var untested = i != null && !i.Disabled && i.Proven && !update && voices?.Missing != true && GameSupport.Untested(i.GameVersions, scan.GameVersion, scan.OtherBuildOf);
            var failing = i != null && !i.Disabled && i.Proven && !update && voices?.Missing != true && ran?.Count > 0;
            var brief = failing ? "⚠ Errors last run" : untested ? (ran != null ? "⚠ Untested, ran OK" : "⚠ Untested") : i == null ? (waits ? "Not signed yet" : "Not installed") : update ? "⬆ Update" : i.Disabled ? (i.Proven ? "Off" : "⚠ Off") : i.Blocked ? "⛔ Blocked" : voices?.Missing == true ? "⚠ No voices" : good ? "✔ On" : i.Proven ? "ⓘ On" : "⚠ Not signed";
            Tile(m.Id, m.Id, i == null || i.Disabled, brief, failing || untested ? "Warn" : i == null || i.Disabled && !update && i.Proven ? "Soft" : update ? "Accent" : i.Proven && !i.Disabled && voices?.Missing == true ? "Warn" : good ? "Good" : i.Proven ? "Accent" : i.Blocked && !i.Disabled ? "Bad" : "Warn", m.Name, i == null ? (waits ? "ⓘ Cannot be installed yet" : "Not installed") : (good ? "✔ " : i.Proven ? "ⓘ " : i.Blocked ? "⛔ BLOCKED: " : "⚠ ") + i.TrustText, i == null ? "Soft" : good ? "Good" : i.Proven ? "Accent" : i.Blocked ? "Bad" : "Warn", text, buttons.ToArray());
        }

        void AddUndo(List<Button> buttons, string subject, string name)
        {
            var point = ChangeSet.Newest(game, subject);
            if (point == null) return;
            var b = ActionButton("Undo", false, async () => await Run(t => t.Undo(subject, name)));
            var problem = undoProblems[subject];
            b.IsEnabled = problem == null;
            b.ToolTip = "Undo: " + point.Item2.Task + " (" + point.Item2.Time + ")" + (problem == null ? "" : "\n" + problem);
            ToolTipService.SetShowOnDisabled(b, true);
            buttons.Add(b);
        }

        Button ActionButton(string text, bool primary, Func<Task> action, bool enabled = true)
        {
            var b = new Button { Content = text, IsEnabled = enabled };
            if (primary) b.Style = (Style)FindResource("Primary");
            b.Click += async (s, e) => await action();
            return b;
        }

        readonly Dictionary<string, Tuple<Button, Action>> tiles = new Dictionary<string, Tuple<Button, Action>>(); // key -> tile, how to show its details
        string selected;

        /// <summary>A thin line in the row of icons: what comes after it is not from the built-in list.</summary>
        void Separate(string what)
        {
            var line = new Border { Width = 2, CornerRadius = new CornerRadius(1), Background = Color("Line"), Margin = new Thickness(5, 14, 7, 14), ToolTip = what };
            System.Windows.Automation.AutomationProperties.SetName(line, what);
            Cards.Children.Add(line);
        }

        /// <summary>A tile with icon, name and short state. Choosing it shows the full state, the text and the buttons on the right.</summary>
        void Tile(string key, string icon, bool faint, string brief, string briefColor, string title, string state, string stateColor, string text, params Button[] buttons)
        {
            var image = ModIcon(icon, title, 62);
            image.Opacity = faint ? 0.55 : 1;
            var picture = new Border { Child = image, BorderBrush = Color(briefColor == "Soft" ? "Line" : briefColor), BorderThickness = new Thickness(3), Padding = new Thickness(3), CornerRadius = new CornerRadius(20), HorizontalAlignment = HorizontalAlignment.Center };
            var body = new StackPanel();
            body.Children.Add(picture);
            body.Children.Add(new TextBlock { Text = title, Foreground = Color("Text"), FontWeight = FontWeights.SemiBold, FontSize = 12, Height = 33, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 6, 0, 2) });
            body.Children.Add(new TextBlock { Text = brief, Foreground = Color(briefColor), FontSize = 11.5, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis });
            var tile = new Button { Content = body, Style = (Style)FindResource("Tile"), Padding = new Thickness(2, 7, 2, 7), Margin = new Thickness(0, 0, 2, 2), ToolTip = title + "\n" + brief, Tag = title + ", " + brief };
            tile.Click += (s, e) =>
            {
                if (moved.IsRunning && moved.ElapsedMilliseconds < 400 && (relaid || selected == key)) return; // the second click of a double click
                Select(selected == key ? null : key);
            };
            Cards.Children.Add(tile);
            foreach (var b in buttons)
            {
                System.Windows.Automation.AutomationProperties.SetName(b, b.Content + " " + title);
                b.Margin = new Thickness(0, 0, 6, 6);
                b.Padding = new Thickness(6, 7, 6, 7);
            }
            tiles[key] = Tuple.Create(tile, (Action)(() =>
            {
                Details.Children.Clear();
                Actions.Children.Clear();
                DetailIcon.Child = ModIcon(icon, title, 64);
                DetailTitle.Text = title;
                Details.Children.Add(new TextBlock { Text = state, Foreground = Color(stateColor), Margin = new Thickness(0, 6, 0, 0) });
                foreach (var line in text.Split('\n'))
                {
                    var t = new TextBlock { Text = line, Style = (Style)FindResource("SoftText"), FontSize = 13, Margin = new Thickness(0, 6, 0, 0) };
                    if (line.StartsWith("ⓘ", StringComparison.Ordinal)) { t.Foreground = Color("Accent"); t.FontWeight = FontWeights.SemiBold; } // what to do next
                    if (line.StartsWith("⚠", StringComparison.Ordinal)) t.Foreground = Color("Warn");
                    Details.Children.Add(t);
                }
                Buttons(buttons.Where(b => b.Tag == null).ToList(), 0);
                var reading = buttons.Where(b => b.Tag != null).ToList();
                if (reading.Count > 0 && reading.Count < buttons.Length) Actions.Children.Add(new Border { Height = 1, Background = Color("Line"), Margin = new Thickness(0, 4, 0, 10) });
                Buttons(reading, 0);
            }));
        }

        /// <summary>Two in a row; the main one and a lonely one get the full width.</summary>
        void Buttons(List<Button> buttons, double space)
        {
            var row = new Grid { Margin = new Thickness(0, space, -6, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition());
            int x = 0, y = 0;
            for (int i = 0; i < buttons.Count; i++)
            {
                var b = buttons[i];
                (b.Parent as Panel)?.Children.Remove(b); // it may still be in the row shown before
                var wide = b.Style == (Style)FindResource("Primary") || x == 0 && i == buttons.Count - 1;
                if (wide && x == 1) { x = 0; y++; }
                while (row.RowDefinitions.Count <= y) row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(b, y); Grid.SetColumn(b, x); Grid.SetColumnSpan(b, wide ? 2 : 1);
                row.Children.Add(b);
                if (wide || x == 1) { x = 0; y++; } else x = 1;
            }
            Actions.Children.Add(row);
        }

        /// <summary>Many messages scroll instead of taking the room of the mods.</summary>
        void OnWindowSize(object sender, SizeChangedEventArgs e) => SummaryScroll.MaxHeight = Math.Max(110, ActualHeight / 4);
        void OnMiddleSize(object sender, SizeChangedEventArgs e) => FitTiles();

        /// <summary>Tiles as large as the room beside the details allows, in rows about equally long. If there are too many even for small ones, they scroll.</summary>
        void FitTiles()
        {
            if (tiles.Count == 0 || Middle.ActualWidth == 0) return;
            const int around = 8, least = 72, biggest = 140; // around = margin, padding and border of a tile
            int Texts(double w) => w < 120 ? 108 : 92; // height of a tile without its icon; the state needs two lines on a narrow one
            var lines = Cards.Children.OfType<Border>().Count() * 14;
            var room = Middle.ActualWidth - 12 - lines - (selected == null ? 0 : DetailBox.Width + DetailBox.Margin.Left); // 12 = scroll bar
            int Rows(double w) { var n = Math.Max(1, (int)(room / (w + around))); return (tiles.Count + n - 1) / n; }
            var height = Math.Max(least + Texts(least), Middle.ActualHeight - (selected == null ? 40 : 0)); // 40 = the hint below
            double width = biggest + 14;
            while (width > least && Rows(width) * (width - 14 + Texts(width)) > height) width -= 2;
            var rows = Rows(width);
            foreach (var t in tiles.Values)
            {
                var body = (StackPanel)t.Item1.Content;
                body.Width = width;
                var icon = (FrameworkElement)((Border)body.Children[0]).Child;
                icon.Width = icon.Height = Math.Min(biggest, width - 14);
            }
            Cards.MaxWidth = (tiles.Count + rows - 1) / rows * (width + around) + lines;
            Strip.MaxHeight = height;
        }

        /// <summary>Settings and texts of a mod: they only open a window.</summary>
        void AddReading(List<Button> buttons, string name, InstalledMod installed, List<ModDoc> docs)
        {
            if (installed != null && (installed.Mod != null || installed.Guid != null))
            {
                var has = ConfigFile.Of(game, installed).Count > 0;
                var b = ActionButton("Settings", false, async () =>
                {
                    ConfigWindow w;
                    try { w = new ConfigWindow(game, installed, c => new Tasks(game, checker, web, c)) { Owner = this }; }
                    catch (Exception ex) when (ex is ManagerException || ex is IOException) { MessageWindow.Tell("Settings", ex.Message, true); return; }
                    w.ShowDialog();
                    await Refresh();
                }, has);
                if (!has) { b.ToolTip = "The mod writes its settings file at the first start of the game."; ToolTipService.SetShowOnDisabled(b, true); }
                b.Tag = "read";
                buttons.Add(b);
            }
            void Read(string label, ModDoc doc)
            {
                if (doc == null) return;
                var b = ActionButton(label, false, () => { new DocumentWindow(game, web, name, docs, doc) { Owner = this }.ShowDialog(); return Task.CompletedTask; });
                b.ToolTip = doc.Source;
                b.Tag = "read";
                buttons.Add(b);
            }
            Read("Read me", docs.FirstOrDefault(ModDocs.IsReadme));
            Read("Changelog", docs.FirstOrDefault(ModDocs.IsChangelog));
            Read("License", docs.FirstOrDefault(ModDocs.IsLicense));
        }

        void AddPage(List<Button> buttons, string page)
        {
            var b = ActionButton("GitHub page", false, () => { Process.Start(page); return Task.CompletedTask; });
            b.ToolTip = "Opens " + page + " in your browser.";
            b.Tag = "read";
            buttons.Add(b);
        }

        readonly Stopwatch moved = new Stopwatch(); // since another tile, or none, was chosen
        bool relaid; // the tiles changed their places then: another one may be under the mouse

        /// <summary>Opens the details of a tile; null closes them and gives the whole room to the tiles.</summary>
        void Select(string key)
        {
            if (selected != key) { relaid = selected == null || key == null; moved.Restart(); }
            selected = key;
            DetailBox.Visibility = key == null ? Visibility.Collapsed : Visibility.Visible;
            Hint.Visibility = key == null ? Visibility.Visible : Visibility.Collapsed;
            FitTiles();
            foreach (var t in tiles)
            {
                t.Value.Item1.Background = t.Key == key ? new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString("#332C4F")) : Brushes.Transparent;
                System.Windows.Automation.AutomationProperties.SetName(t.Value.Item1, t.Value.Item1.Tag + (t.Key == key ? ", details open" : ""));
            }
            if (key == null) return;
            tiles[key].Item2();
            Middle.UpdateLayout();
            tiles[key].Item1.BringIntoView();
        }

        void OnCloseDetails(object sender, RoutedEventArgs e) => CloseDetails();
        void OnKey(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key != System.Windows.Input.Key.Escape || selected == null) return;
            CloseDetails();
            e.Handled = true;
        }
        void CloseDetails()
        {
            var tile = tiles[selected].Item1;
            Select(null);
            tile.Focus(); // the keyboard goes on from there
        }

        /// <summary>The built-in picture of a known mod, of BepInEx and of the manager; the first letter for everything else, so a stranger never looks like an official mod.</summary>
        FrameworkElement ModIcon(string id, string title, double size)
        {
            if (id == "BepInEx") // its own logo, unchanged, on the ground of the other icons
            {
                var logo = new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/UI/bepinex_logo.png")), Margin = new Thickness(size * 0.09) };
                RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
                return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x19, 0x15, 0x28)), BorderBrush = Color("Line"), BorderThickness = new Thickness(1), Child = logo };
            }
            if (id != null)
            {
                var brush = new ImageBrush(new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/UI/mods/" + id + ".png")));
                RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
                return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(14), Background = brush, BorderBrush = Color("Line"), BorderThickness = new Thickness(1) };
            }
            return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(14), Background = Color("Back"), BorderBrush = Color("Line"), BorderThickness = new Thickness(1),
                Child = new TextBlock { Text = System.Globalization.StringInfo.GetNextTextElement(title + " ").ToUpperInvariant(), FontSize = size * 0.42, Foreground = Color("Soft"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        }

        // ---------- buttons ----------
        async void OnCheck(object sender, RoutedEventArgs e)
        {
            hidden = null; // who asks gets to see the answer
            await Check();
        }

        async void OnPlay(object sender, RoutedEventArgs e)
        {
            await Alone(Play);
        }
        bool starting;

        /// <summary>While a start is prepared, nothing else in this window can be pressed: no change may run when the game starts.</summary>
        async Task Alone(Func<Task> start)
        {
            if (starting) return; // a double click
            starting = true;
            var focus = System.Windows.Input.Keyboard.FocusedElement;
            ((UIElement)Content).IsEnabled = false;
            try { await start(); }
            finally
            {
                starting = false;
                ((UIElement)Content).IsEnabled = true;
                focus?.Focus();
            }
        }

        async void OnClean(object sender, RoutedEventArgs e)
        {
            await Alone(PlayClean);
        }

        /// <summary>One start without mods. Mods that block the normal start do not matter here, because none is loaded; a changed BepInEx does, because its loader has to obey.</summary>
        async Task PlayClean()
        {
            if (!await Ready()) return;
            if (!scan.CleanPossible) { MessageWindow.Tell("Clean run", NoClean); return; }
            if (!MessageWindow.Ask("Start without mods?", "The game starts once without BepInEx and without any mod. Nothing is turned off, removed or changed: the next “Start game” uses your mods again.\n\nThe game uses the same saved game as always. If a mod changed something in it, it may look different without that mod.",
                "Start without mods", "Do not start")) return;
            if (!await BackUpSave()) return;
            Launch(true, null);
        }

        string NoClean => !scan.BepInExPresent || scan.BepInExOff != null ? "BepInEx is missing or turned off, so “Start game” already starts without mods."
            : "This needs BepInEx " + Catalog.BepInExVersion + ". The installed version cannot leave the mods out for one start. Choose BepInEx to update it.";

        /// <summary>What must be right for every start. Looks at the files as they are now.</summary>
        async Task<bool> Ready()
        {
            if (Game.IsRunning()) { MessageWindow.Tell("Start game", "The game is already running."); return false; }
            await Refresh();
            if (scan.Problem != null) { MessageWindow.Tell("Start blocked", "The game folder could not be checked:\n\n" + scan.Problem, true); return false; }
            if (scan.BepInExPresent && scan.BepInExTrust == Trust.Modified)
            {
                MessageWindow.Tell("Start blocked", "The game is not started, because BepInEx differs from the original:\n\n" + scan.BepInExProblem + "\n\nPress “Restore original” first.", true);
                return false;
            }
            return true;
        }

        void Launch(bool clean, List<string> accepted)
        {
            var time = DateTime.Now;
            try { Process.Start(new ProcessStartInfo(game.Resolve(Game.Exe), clean ? Game.WithoutMods : "") { WorkingDirectory = game.Root }); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is IOException) { MessageWindow.Tell("Start game", "Windows did not start the game:\n\n" + ex.Message, true); return; }
            settings.Started(time, clean); // only what really happened is written down
            settings.Save(game);
            if (accepted?.Count > 0) new ActivityLog(game).Add("Start game", "Warnings", "accepted", "You accepted these warnings and started the game.", accepted);
            if (clean) new ActivityLog(game).Add("Start game", "Clean run", "accepted", "You started the game once without mods. No mod file was changed.");
            Close(); // the manager never runs beside the game
        }

        async Task Play()
        {
            if (!await Ready()) return;
            var blocked = scan.Blocked;
            if (blocked.Count > 0)
            {
                var text = "The game is not started with these mods:\n\n" + string.Join("\n\n", blocked.Select(b => b.Name + "\n" + b.BlockReason)) + "\n\nTurn them off now? You see and accept each step. The Mod Manager cannot turn these files on again; only the signed version can replace them.";
                if (!MessageWindow.Ask("Start blocked", text, "Turn them off", "Not now", true)) return;
                foreach (var b in blocked)
                    if (scan.Of(b.Mod)?.Blocked == true && !await Run(t => t.SetEnabled(b.Mod, false))) return; // one file can belong to two of them
                if (!scan.MayStart) { MessageWindow.Tell("Start blocked", "The game is still not started: " + (scan.Blocked.Count > 0 ? string.Join(", ", scan.Blocked.Select(b => b.Name)) + " could not be turned off." : "the files changed in the meantime."), true); return; }
            }
            var accepted = warnings.ToList();
            if (accepted.Count > 0)
            {
                if (!MessageWindow.Ask("Start with warnings?", "Nothing blocks the start, but there is something to know:\n\n" + string.Join("\n\n", accepted.Select(w => "⚠  " + w)), "Accept and start", "Do not start", true)) return;
            }
            if (!await BackUpSave()) return;
            Launch(false, accepted);
        }

        /// <summary>False = the copy failed and the user does not want to start without it.</summary>
        async Task<bool> BackUpSave()
        {
            var source = SaveBackup.Source();
            if (settings.BackupSaves == null && source != null && File.Exists(source))
            {
                settings.BackupSaves = MessageWindow.Ask("Back up the saved game", "The game has only one saved game and overwrites it.\n\nShould the Mod Manager copy it to ModManager\\saves each time before it starts the game?\n\nThe save itself is only read:\n" + source + "\n\nYou can change this at the bottom of the window.",
                    "Yes, back it up", "No");
                settings.Save(game);
                CheckBoxSaves.IsChecked = settings.BackupSaves;
            }
            if (settings.BackupSaves != true) return true;
            try { await Task.Run(() => SaveBackup.Make(game, source)); return true; }
            catch (Exception ex) when (ex is ManagerException || ex is IOException || ex is UnauthorizedAccessException)
            {
                return MessageWindow.Ask("Back up the saved game", "The saved game could not be copied:\n\n" + ex.Message + "\n\nStart the game anyway?", "Start anyway", "Do not start", true);
            }
        }

        ScanResult Scan() => new Scanner(game, checker).Scan();
        Tasks NewTasks(IConsent c) => new Tasks(game, checker, web, c);

        async void OnFile(object sender, RoutedEventArgs e)
        {
            var d = new OpenFileDialog { Title = "Choose a signed mod package (its .sig file must be next to it) or a voice pack", Filter = "Mod package or voice pack (*.zip)|*.zip" };
            if (d.ShowDialog(this) != true) return;
            if (!VoicePackage.Looks(d.FileName)) { await Run(t => t.InstallFile(d.FileName)); return; }
            HelpWindow.Voices(game, Scan, NewTasks, d.FileName).ShowOver(this); // voices are copied by hand
            await Refresh();
        }

        async void OnProblems(object sender, RoutedEventArgs e)
        {
            await Refresh(); // the game may have run since
            var text = ProblemReport.Text(scan, lastRun, game);
            if (!MessageWindow.Ask("Report problems", "Copy this text and paste it into your report, for example on the GitHub page of the mod. The names of your folders and of your user are left out, and nothing is sent.\n\n" + text, "Copy", "Close")) return;
            try { Clipboard.SetText(text); }
            catch (Exception) { MessageWindow.Tell("Report problems", "The clipboard is in use by another program. Try again.", true); }
        }
        async void OnReport(object sender, RoutedEventArgs e) { await Refresh(); Process.Start(new ActivityLog(game).ReportFile); }
        void OnSupport(object sender, RoutedEventArgs e) => new SupportWindow { Owner = this }.ShowDialog();
        void OnSecurity(object sender, RoutedEventArgs e) => new TermsWindow(true) { Owner = this }.ShowDialog();
        void OnChangelog(object sender, RoutedEventArgs e)
        {
            var docs = ModDocs.Of(game, Catalog.Mods.First(m => m.BuiltInPath != null), null); // its plugins are described in the manager's own texts
            new DocumentWindow(game, web, "Mod Manager " + Util.Show(Program.Version), docs, docs.First(ModDocs.IsChangelog)) { Owner = this }.ShowDialog();
        }
        void OnFolder(object sender, RoutedEventArgs e) => Process.Start("explorer.exe", "\"" + game.Root + "\"");

        void OnSettings(object sender, RoutedEventArgs e)
        {
            if (!settingsShown) return; // the boxes are being filled in, not clicked
            settings.CheckAtStart = CheckBoxStart.IsChecked == true;
            settings.OfferUpdates = CheckBoxOffer.IsChecked == true;
            if (sender == CheckBoxSaves) settings.BackupSaves = CheckBoxSaves.IsChecked == true;
            settings.Save(game);
        }
    }
}
