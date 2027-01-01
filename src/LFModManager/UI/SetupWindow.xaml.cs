using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using LFModManager.Core;
using Microsoft.Win32;

namespace LFModManager.UI
{
    /// <summary>First start outside the folder ModManager of a game: find or choose it, then place the manager there.</summary>
    public partial class SetupWindow : Window
    {
        /// <param name="around">The game folder this program was unzipped into, or null.</param>
        public SetupWindow(string around = null)
        {
            InitializeComponent(); DarkTitle.Use(this);
            Places.Text = "“Search these places” looks for LethalFantasy.exe here, two folders deep." + Environment.NewLine
                + "It only reads folder names. Nothing is changed, kept or sent." + Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, places);
            if (around == null) return;
            Found.Items.Add(around);
            ShowFound();
            Found.SelectedItem = around;
            Status.Text = "This program lies in this game folder, but not in its place yet. Press Continue.";
        }

        readonly List<string> places = Game.SearchPlaces();

        /// <summary>The search runs only when the user presses the button below the list of places.</summary>
        async void OnSearch(object sender, RoutedEventArgs e)
        {
            SearchButton.IsEnabled = false;
            Status.Text = "Searching…";
            var found = await Task.Run(() => Game.Search(places));
            ShowFound();
            foreach (var f in found) if (!Found.Items.Contains(f)) Found.Items.Add(f);
            Status.Text = found.Count == 0 ? "Not found. Please choose the folder." : "Found " + found.Count + ". Select the right one, then press Continue.";
            SearchButton.IsEnabled = true;
        }

        void ShowFound() { Places.Visibility = Visibility.Collapsed; Found.Visibility = Visibility.Visible; }

        void OnSelect(object sender, RoutedEventArgs e) => Next.IsEnabled = Found.SelectedItem != null;

        void OnBrowse(object sender, RoutedEventArgs e)
        {
            var d = new OpenFileDialog { Title = "Choose LethalFantasy.exe", Filter = "LethalFantasy.exe|LethalFantasy.exe" };
            if (d.ShowDialog(this) != true) return;
            var folder = Path.GetDirectoryName(d.FileName);
            var problem = Game.Problem(folder);
            Status.Text = problem ?? "Folder chosen.";
            if (problem != null) return;
            if (!Found.Items.Contains(folder)) Found.Items.Insert(0, folder);
            ShowFound();
            Found.SelectedItem = folder;
        }

        async void OnNext(object sender, RoutedEventArgs e)
        {
            var game = new Game((string)Found.SelectedItem);
            var target = game.Resolve(Package.ManagerExe);
            var there = File.Exists(target) ? Util.ParseVersion(FileVersionInfo.GetVersionInfo(target).FileVersion) ?? new Version(0, 0) : null;
            var same = there != null && Util.Sha256(File.ReadAllBytes(target)) == Util.Sha256(File.ReadAllBytes(Program.ExePath));
            // only its version number is known, and that is easy to fake: the user decides
            if (!same && there != null && there > Program.Version && !MessageWindow.Ask("A newer Mod Manager is already there", "This game folder already contains a Mod Manager with the version number " + Util.Show(there) + ". This program is " + Util.Show(Program.Version) + " and cannot check whether the other one is genuine.\n\nStart it only if you put it there yourself.", "Start it", "Cancel", true)) return;
            if (same || there != null && there > Program.Version)
            {
                Settings.AcceptTerms(game);
                Start(target);
                return;
            }
            var done = await StepWindow.Run(this, c => new Tasks(game, new SignatureChecker(), null, c).PlaceManager(Program.ExePath));
            if (!done) { Status.Text = "Nothing was copied."; return; }
            Settings.AcceptTerms(game); // accepted at the start of this program
            Start(target);
        }

        void Start(string exe) { Process.Start(exe); Close(); }
    }
}
