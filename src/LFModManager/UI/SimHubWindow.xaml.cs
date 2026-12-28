using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using LFModManager.Core;

namespace LFModManager.UI
{
    /// <summary>Step by step help for SimHub Haptics, with live checks.</summary>
    public partial class SimHubWindow : Window
    {
        readonly Game game;
        readonly SignatureChecker checker;
        readonly IDownloader web;
        InstalledMod mod;
        SimHub simHub;

        public SimHubWindow(Game game, SignatureChecker checker, IDownloader web)
        {
            this.game = game; this.checker = checker; this.web = web;
            InitializeComponent(); DarkTitle.Use(this);
            Loaded += async (s, e) => await Check();
        }

        async Task Check()
        {
            var focused = IsKeyboardFocusWithin;
            AgainButton.IsEnabled = StartButton.IsEnabled = Steps.IsEnabled = false;
            Heading.Text = "Checking…";
            List<SetupCheck> checks;
            try
            {
                checks = await Task.Run(() => // checking the files would freeze the window
                {
                    simHub = SimHub.Find(game);
                    mod = new Scanner(game, checker).Scan().Of(Catalog.Mods.First(m => m.Id == "SimHubHaptics"));
                    return simHub.Check(mod);
                });
            }
            catch (Exception ex) when (ex is ManagerException || ex is IOException || ex is UnauthorizedAccessException) { checks = new List<SetupCheck> { new SetupCheck { Title = "The check did not finish", State = CheckState.Problem, Text = ex.Message, How = "" } }; }
            StartButton.IsEnabled = simHub?.Exe != null;
            AgainButton.IsEnabled = Steps.IsEnabled = true;
            if (focused && IsActive) AgainButton.Focus();
            var open = checks.Count(c => c.State == CheckState.ToDo || c.State == CheckState.Problem);
            Heading.Text = open == 0 ? "Everything that can be checked is ready" : open + (open == 1 ? " step is open" : " steps are open");
            Steps.Children.Clear();
            for (int i = 0; i < checks.Count; i++) Draw(i + 1, checks[i]);
        }

        void Draw(int number, SetupCheck c)
        {
            var body = SetupView.Draw(Steps, number, c);
            if (number == 3) DrawRegistration(body);
        }

        void DrawRegistration(StackPanel body)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            if (simHub.Folder != null && simHub.Registered != simHub.PackageSimdef)
            {
                var signed = mod?.Trust == Trust.Signed && !mod.ByHand;
                var b = new Button { Content = "Register for me", IsEnabled = signed, Style = (Style)FindResource("Primary") };
                b.Click += async (s, e) => await Run(t => t.RegisterSimHub(simHub));
                row.Children.Add(b);
                if (!signed) row.Children.Add(new TextBlock { Text = "Available when the signed mod package is installed.", Style = (Style)FindResource("SoftText"), VerticalAlignment = VerticalAlignment.Center });
            }
            if (new Tasks(game, checker, web, null).SimHubUndoPoint(simHub) != null)
            {
                var b = new Button { Content = "Undo registration" };
                b.Click += async (s, e) => await Run(t => t.UndoSimHub(simHub));
                row.Children.Add(b);
            }
            if (row.Children.Count > 0) body.Children.Add(row);
        }

        async Task Run(Func<Tasks, Task<bool>> task)
        {
            await StepWindow.Run(this, c => task(new Tasks(game, checker, web, c)));
            await Check();
        }

        async void OnCheck(object sender, RoutedEventArgs e) => await Check();
        void OnWebsite(object sender, RoutedEventArgs e) => Process.Start(SimHub.Website);
        void OnGuide(object sender, RoutedEventArgs e) => Process.Start(SimHub.Guide);
        void OnStart(object sender, RoutedEventArgs e) => Process.Start(new ProcessStartInfo(simHub.Exe) { WorkingDirectory = simHub.Folder });
    }
}
