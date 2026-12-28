using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LFModManager.Core;

namespace LFModManager.UI
{
    /// <summary>Changes the settings of a mod. Nothing is written before "Save…" and its steps.</summary>
    public partial class ConfigWindow : Window
    {
        const int MostFound = 60;
        readonly Game game;
        readonly InstalledMod mod;
        readonly Func<IConsent, Tasks> tasks;
        List<ConfigFile> files = new List<ConfigFile>();
        readonly Dictionary<ConfigEntry, string> edits = new Dictionary<ConfigEntry, string>();

        public ConfigWindow(Game game, InstalledMod mod, Func<IConsent, Tasks> tasks)
        {
            this.game = game; this.mod = mod; this.tasks = tasks;
            InitializeComponent(); DarkTitle.Use(this);
            Title = Heading.Text = mod.Name + " – settings";
            Load();
            Closing += (s, e) => { if (edits.Count > 0 && !MessageWindow.Ask("Unsaved changes", "Close without saving " + Count(edits.Count) + "?", "Close without saving", "Go back", true)) e.Cancel = true; };
        }

        static string Count(int n) => n + (n == 1 ? " change" : " changes");

        void Load()
        {
            edits.Clear();
            filling = true;
            files = ConfigFile.Of(game, mod).Select(f => ConfigFile.Read(game, f)).ToList();
            Sections.Items.Clear();
            foreach (var f in files)
                foreach (var g in f.Entries.GroupBy(e => e.Section))
                    Sections.Items.Add(new ListBoxItem { Content = new TextBlock { Text = g.Key == "" ? "General" : g.Key, TextWrapping = TextWrapping.Wrap }, Tag = g.ToList(), ToolTip = f.Path.Replace('/', '\\') });
            foreach (ListBoxItem i in Sections.Items) AutomationProperties.SetName(i, ((TextBlock)i.Content).Text);
            Sections.SelectedIndex = Sections.Items.Count == 0 ? -1 : Math.Min(lastSection, Sections.Items.Count - 1);
            filling = false;
            var undo = tasks(null).UndoPoint(ConfigFile.Subject(mod));
            UndoButton.Visibility = undo == null ? Visibility.Collapsed : Visibility.Visible;
            if (undo != null) UndoButton.ToolTip = "Puts back the settings files as they were on " + undo.Item2.Time;
            ShowRows();
            Changed();
        }

        bool filling;    // the selection changes, but not by the user
        int lastSection; // shown again when the search is cleared

        void OnSection(object sender, SelectionChangedEventArgs e)
        {
            if (filling) return;
            if (Sections.SelectedIndex >= 0) lastSection = Sections.SelectedIndex;
            if (Search.Text != "") Search.Text = ""; else ShowRows();
        }

        void Mark(int section) { filling = true; Sections.SelectedIndex = section; filling = false; }

        void OnSearch(object sender, TextChangedEventArgs e) => ShowRows();

        void ShowRows()
        {
            Rows.Children.Clear();
            Scroll.ScrollToHome();
            var words = Search.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            Mark(words.Length > 0 ? -1 : Math.Min(lastSection, Sections.Items.Count - 1));
            if (words.Length == 0) { foreach (var e in (Sections.SelectedItem as ListBoxItem)?.Tag as List<ConfigEntry> ?? new List<ConfigEntry>()) Row(e, false); return; }
            var found = files.SelectMany(f => f.Entries).Where(e => words.All(w => (e.Section + " " + e.Key + " " + e.Description).IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            foreach (var e in found.Take(MostFound)) Row(e, true);
            if (found.Count == 0 || found.Count > MostFound)
                Rows.Children.Add(new TextBlock { Text = found.Count == 0 ? "Nothing found." : "… and " + (found.Count - MostFound) + " more. Type more to narrow it down.", Style = (Style)FindResource("SoftText"), Margin = new Thickness(0, 10, 0, 10) });
        }

        void Row(ConfigEntry e, bool withSection)
        {
            var value = edits.TryGetValue(e, out var edited) ? edited : e.Value;
            var problem = new TextBlock { Foreground = (Brush)FindResource("Bad"), FontSize = 12.5, Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Right };
            var reset = new Button { Content = "Default", FontSize = 12.5, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Default: " + (e.Default == "" ? "(empty)" : e.Default), VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(reset, "Default value of " + e.Key);
            var name = new TextBlock { Text = (withSection ? e.Section + " · " : "") + e.Key, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };

            void Set(string v)
            {
                if (v == e.Value) edits.Remove(e); else edits[e] = v;
                var p = v == e.Value ? null : e.Problem(v.Trim());
                problem.Text = p ?? "";
                problem.Visibility = p == null ? Visibility.Collapsed : Visibility.Visible;
                name.Foreground = (Brush)FindResource(edits.ContainsKey(e) ? "Accent" : "Text");
                reset.Visibility = e.Default == null || v.Equals(e.Default, StringComparison.OrdinalIgnoreCase) ? Visibility.Hidden : Visibility.Visible;
                Changed();
            }

            FrameworkElement editor;
            Action<string> put;
            if (e.IsSwitch)
            {
                var box = new CheckBox { IsChecked = value.Equals("true", StringComparison.OrdinalIgnoreCase), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0) };
                box.Click += (s, a) => Set(box.IsChecked == true ? "true" : "false");
                put = v => { box.IsChecked = v.Equals("true", StringComparison.OrdinalIgnoreCase); Set(v); };
                editor = box;
            }
            else if (e.Choices.Count > 0 && !e.Several)
            {
                var list = new ComboBox { Width = 200, ItemsSource = e.Choices.Contains(value) ? e.Choices : new[] { value }.Concat(e.Choices).ToList(), SelectedItem = value };
                list.SelectionChanged += (s, a) => { if (list.SelectedItem != null) Set((string)list.SelectedItem); };
                put = v => { if (e.Choices.Contains(v)) list.SelectedItem = v; };
                editor = list;
            }
            else
            {
                var text = new TextBox { Text = value, Width = e.Type == "String" || e.Several ? 260 : 130 };
                text.TextChanged += (s, a) => Set(text.Text);
                put = v => text.Text = v;
                editor = text;
            }
            AutomationProperties.SetName(editor, e.Key);
            reset.Click += (s, a) => put(e.Default);

            var side = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            side.Children.Add(editor);
            side.Children.Add(reset);
            var head = new DockPanel();
            DockPanel.SetDock(side, Dock.Right);
            head.Children.Add(side);
            head.Children.Add(name);
            var row = new StackPanel();
            row.Children.Add(head);
            row.Children.Add(problem);
            var about = e.Description + (e.Min != null ? "\nFrom " + e.Min.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + " to " + e.Max.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "") + (e.Several ? "\nPossible values, separated by commas: " + string.Join(", ", e.Choices) : "");
            if (about.Trim() != "") row.Children.Add(new TextBlock { Text = about.Trim(), Style = (Style)FindResource("SoftText"), FontSize = 13, Margin = new Thickness(0, 4, 0, 0) });
            Rows.Children.Add(new Border { BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 10, 0, 11), Child = row });
            Set(value);
        }

        void Changed()
        {
            var bad = edits.Where(e => e.Key.Problem(e.Value.Trim()) != null).Select(e => e.Key.Section + " · " + e.Key.Key).ToList();
            var wrong = bad.Count;
            SaveButton.IsEnabled = edits.Count > 0 && wrong == 0;
            State.Text = wrong > 0 ? wrong + (wrong == 1 ? " value cannot be used: " : " values cannot be used: ") + string.Join(", ", bad.Take(3)) + (wrong > 3 ? " …" : "") : edits.Count > 0 ? Count(edits.Count) + ", not saved yet." : files.Count == 0 ? "No settings file." : "Changes take effect at the next start of the game.";
            State.Foreground = (Brush)FindResource(wrong > 0 ? "Bad" : edits.Count > 0 ? "Accent" : "Soft");
        }

        async void OnSave(object sender, RoutedEventArgs e)
        {
            var changes = files.ToDictionary(f => f, f => edits.Where(x => f.Entries.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value.Trim()));
            if (await StepWindow.Run(this, c => tasks(c).ChangeSettings(mod, changes))) Reload();
        }

        async void OnUndo(object sender, RoutedEventArgs e)
        {
            if (edits.Count > 0 && !MessageWindow.Ask("Unsaved changes", "Undo the last saved change and drop " + Count(edits.Count) + " not saved yet?", "Undo", "Go back", true)) return;
            if (await StepWindow.Run(this, c => tasks(c).Undo(ConfigFile.Subject(mod), "the settings of " + mod.Name))) Reload();
        }

        void Reload()
        {
            try { Load(); }
            catch (Exception ex) when (ex is ManagerException || ex is IOException) { edits.Clear(); MessageWindow.Tell("Settings", ex.Message, true); Close(); }
        }
    }
}
