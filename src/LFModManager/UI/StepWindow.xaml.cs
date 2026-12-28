using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LFModManager.Core;

namespace LFModManager.UI
{
    /// <summary>Shows each step of a task; nothing runs until "Accept this step" is pressed.</summary>
    public partial class StepWindow : Window, IConsent, IProgressView
    {
        TaskCompletionSource<bool> answer;
        bool finished, result, mayStop;
        readonly System.Diagnostics.Stopwatch shown = new System.Diagnostics.Stopwatch(); // since this step, or the end, came up
        CancellationTokenSource stop = new CancellationTokenSource();

        StepWindow() { InitializeComponent(); DarkTitle.Use(this); Closing += OnClosing; }

        /// <summary>Runs a task in a modal window. True if every step was accepted and done.</summary>
        public static Task<bool> Run(Window owner, Func<IConsent, Task<bool>> task)
        {
            var w = new StepWindow { Owner = owner };
            w.Loaded += async (s, e) =>
            {
                try
                {
                    w.result = await Task.Run(() => task(w)); // checking many files would freeze the window
                    if (w.result) w.End("Done", "All steps are finished.", "Everything is listed in the installation report.");
                    else { w.finished = true; w.Close(); }
                }
                catch (Exception ex) { w.result = false; w.End("Stopped", ex.Message, "The installation report lists what was done."); }
            };
            w.ShowDialog();
            return Task.FromResult(w.result);
        }

        public Task<bool> Ask(StepInfo s) => Dispatcher.Invoke(() =>
        {
            stop = new CancellationTokenSource();
            answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            TaskText.Text = s.Task;
            TaskText.ToolTip = s.Task;
            TitleText.ToolTip = s.Title;
            Steps(s.Number, s.Of);
            Sign.Glyph = SignOf(s.Title);
            Sign.Tone = s.Title.Contains("OUTSIDE") ? "Warn" : "Accent";
            TitleText.Text = s.Title;
            Describe(s.What, s.Why);
            details = s.Details;
            Details.Children.Clear();
            foreach (var d in s.Details) Details.Children.Add(Row(d));
            DetailBox.Visibility = s.Details.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            Notes.Text = s.Notes ?? "";
            NotesBox.Visibility = s.Notes == null ? Visibility.Collapsed : Visibility.Visible;
            Link(Changes, s.ChangesUrl);
            Link(Readme, s.ReadmeUrl);
            Scroll.ScrollToHome();
            CopyButton.Content = "Copy";
            Working(false);
            No.Focus(); // Enter never accepts by accident
            shown.Restart();
            return answer.Task;
        });

        System.Collections.Generic.List<string> details = new System.Collections.Generic.List<string>();
        Brush Color(string key) => (Brush)FindResource(key);

        static string SignOf(string title)
        {
            bool Is(params string[] starts) => starts.Any(x => title.StartsWith(x, StringComparison.OrdinalIgnoreCase));
            return title.Contains("OUTSIDE") ? Badge.Warning : Is("Save a restore") ? Badge.Save : Is("Download") ? Badge.Download : Is("Check") ? Badge.Shield : Is("Turn ") ? Badge.Power
                : Is("Remove", "Uninstall") ? Badge.Delete : Is("Undo", "Put ") ? Badge.Undo : title.IndexOf("setting", StringComparison.OrdinalIgnoreCase) >= 0 ? Badge.Settings : Badge.Package;
        }

        /// <summary>One short bar for each step; the filled ones are done or shown now.</summary>
        void Steps(int number, int of)
        {
            CountText.Text = "Step " + number + " of " + of;
            Count.Children.Clear();
            for (int i = 1; i <= of; i++)
                Count.Children.Add(new Border { Width = 26, Height = 5, CornerRadius = new CornerRadius(2.5), Margin = new Thickness(5, 0, 0, 0), Background = Color(i <= number ? "Accent" : "Line") });
        }

        /// <summary>The results of checks get a sign, warnings a box of their own; everything else is plain text.</summary>
        void Describe(string what, string why)
        {
            Texts.Children.Clear();
            foreach (var line in (what ?? "").Split('\n').Select(l => l.Trim()).Where(l => l != ""))
                if (line.StartsWith("ATTENTION:")) Texts.Children.Add(Attention(line));
                else if (line.StartsWith("Virus check:")) Texts.Children.Add(Result(line, line.Contains("NOT done") ? "Warn" : "Good"));
                else if (line.StartsWith("The signature is valid") || line.StartsWith("The checksum of the download is correct")) Texts.Children.Add(Result(line, "Good"));
                else if (line.StartsWith("⚠ ") || line.StartsWith("✔ ")) Texts.Children.Add(Result(line.Substring(2), line[0] == '⚠' ? "Warn" : "Good"));
                else Texts.Children.Add(new TextBlock { Text = line, FontSize = 15, LineHeight = 22, Margin = new Thickness(0, 4, 0, 4) });
            if (string.IsNullOrEmpty(why)) return;
            Texts.Children.Add(why.StartsWith("ATTENTION:") ? Attention(why) : new TextBlock { Text = why, Style = (Style)FindResource("SoftText"), LineHeight = 21, Margin = new Thickness(0, 6, 0, 0) });
        }

        static TextBlock Glyph(string glyph, Brush color, double size) => new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = size, Foreground = color, Width = size + 11, Margin = new Thickness(0, 3, 0, 0) };

        FrameworkElement Result(string text, string color)
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            row.Children.Add(Glyph(color == "Good" ? Badge.Done : Badge.Warning, Color(color), 15));
            row.Children.Add(new TextBlock { Text = text });
            return row;
        }

        FrameworkElement Attention(string text)
        {
            var row = new DockPanel();
            row.Children.Add(Glyph(Badge.Warning, Color("Warn"), 18));
            text = text.Substring("ATTENTION:".Length).Trim();
            row.Children.Add(new TextBlock { Text = char.ToUpperInvariant(text[0]) + text.Substring(1), LineHeight = 21 });
            return new Border { Child = row, BorderBrush = Color("Warn"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 10, 14, 11), Margin = new Thickness(0, 10, 0, 2),
                Background = new SolidColorBrush(((SolidColorBrush)Color("Warn")).Color) { Opacity = 0.08 } };
        }

        static readonly Regex Entry = new Regex(@"^(?<tag>[A-Z][A-Z0-9\-]+) {2,}(?<text>.*?)(?:   \((?<more>.*)\))?$", RegexOptions.Singleline);

        /// <summary>"NEW      path   (size, checksum)" as a coloured word, the path, and the rest small below it. Anything else is shown as it is.</summary>
        FrameworkElement Row(string line)
        {
            var m = Entry.Match(line);
            if (!m.Success) return new TextBlock { Text = line, Style = (Style)FindResource("SoftText"), Margin = new Thickness(0, 3, 0, 5) };
            var tag = m.Groups["tag"].Value;
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 5) };
            row.Children.Add(new TextBlock { Text = tag, Width = 84, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 1, 0, 0), Foreground = Color(tag == "NEW" || tag == "CREATE" ? "Good" : tag == "REMOVE" ? "Bad" : tag == "REPLACE" || tag == "CHANGE" ? "Warn" : "Accent") });
            var body = new StackPanel();
            body.Children.Add(new TextBlock { Text = m.Groups["text"].Value, FontSize = tag == "SHA-256" ? 12 : 13.5 });
            if (m.Groups["more"].Success) body.Children.Add(new TextBlock { Text = m.Groups["more"].Value, Style = (Style)FindResource("SoftText"), FontSize = 11.5 });
            row.Children.Add(body);
            return row;
        }

        void OnCopy(object sender, RoutedEventArgs e)
        {
            try { Clipboard.SetText(TaskText.Text + " – " + TitleText.Text + Environment.NewLine + string.Join(Environment.NewLine, details)); CopyButton.Content = "Copied"; }
            catch (System.Runtime.InteropServices.ExternalException) { CopyButton.Content = "Not copied"; } // another program holds the clipboard
        }

        static void Link(System.Windows.Controls.Button b, string url)
        {
            b.Tag = url;
            b.Visibility = url == null ? Visibility.Collapsed : Visibility.Visible;
        }

        void OnLink(object sender, RoutedEventArgs e) => System.Diagnostics.Process.Start((string)((FrameworkElement)sender).Tag); // only opens the browser

        void Working(bool on)
        {
            mayStop = false;
            BusyText.Text = "Working…";
            Bar.IsIndeterminate = on;
            Busy.Visibility = on ? Visibility.Visible : Visibility.Hidden;
            Yes.IsEnabled = No.IsEnabled = !on;
        }

        public CancellationToken Stop => stop.Token;

        public void Show(string text, long done, long total, bool stoppable) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (finished || Yes.IsEnabled || stop.IsCancellationRequested) return; // came too late
            mayStop = No.IsEnabled = stoppable;
            BusyText.Text = text;
            Bar.IsIndeterminate = total <= 0;
            if (total > 0) { Bar.Maximum = total; Bar.Value = Math.Min(done, total); }
        }));

        void StopDownload()
        {
            if (!mayStop) return;
            mayStop = No.IsEnabled = false;
            BusyText.Text = "Stopping…";
            Bar.IsIndeterminate = true;
            stop.Cancel();
        }

        void End(string title, string what, string why)
        {
            finished = true;
            answer = null;
            Working(false);
            TitleText.Text = title;
            TitleText.ToolTip = null;
            Describe(what, why);
            CountText.Text = "";
            Count.Children.Clear();
            Sign.Glyph = result ? Badge.Done : Badge.Stopped;
            Sign.Tone = result ? "Good" : "Bad";
            Busy.Visibility = Visibility.Collapsed;
            DetailBox.Visibility = NotesBox.Visibility = No.Visibility = Changes.Visibility = Readme.Visibility = Visibility.Collapsed;
            Yes.Content = "Close";
            Yes.IsCancel = true; // Esc
            Yes.Focus();
            shown.Restart();
            // only as high as the few lines need, around the same middle
            WindowState = WindowState.Normal;
            var before = ActualHeight;
            MinHeight = 0;
            MaxHeight = before; // a long text scrolls
            SizeToContent = SizeToContent.Height;
            UpdateLayout();
            Top += Math.Max(0, (before - ActualHeight) / 2);
        }

        void OnYes(object sender, RoutedEventArgs e)
        {
            if (shown.ElapsedMilliseconds < 700) { if (!finished) No.Focus(); return; } // the second click of a double click must not accept a step nobody has read
            if (finished) { Close(); return; }
            if (answer == null) return;
            Working(true);
            answer.TrySetResult(true);
        }

        void OnNo(object sender, RoutedEventArgs e) { if (mayStop) StopDownload(); else answer?.TrySetResult(false); }

        void OnClosing(object sender, CancelEventArgs e)
        {
            if (finished) return;
            e.Cancel = true;                     // a running step is finished first; a waiting one is declined
            StopDownload();
            if (Yes.IsEnabled) answer?.TrySetResult(false);
        }
    }
}
