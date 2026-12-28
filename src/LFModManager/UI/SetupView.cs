using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LFModManager.Core;

namespace LFModManager.UI
{
    /// <summary>Draws one step of a setup help window.</summary>
    static class SetupView
    {
        public static StackPanel Draw(Panel steps, int number, SetupCheck c)
        {
            var state = c.State == CheckState.Done ? "✔ Done" : c.State == CheckState.Problem ? "⚠ Problem" : c.State == CheckState.ToDo ? "To do" : "Do it yourself";
            var color = c.State == CheckState.Done ? "Good" : c.State == CheckState.Problem ? "Bad" : c.State == CheckState.ToDo ? "Warn" : "Accent";
            Brush Color(string k) => (Brush)steps.FindResource(k);
            var head = new DockPanel();
            var badge = new TextBlock { Text = state, Foreground = Color(color), Margin = new Thickness(12, 0, 0, 0) };
            DockPanel.SetDock(badge, Dock.Right);
            head.Children.Add(badge);
            head.Children.Add(new TextBlock { Text = number + ". " + c.Title, FontSize = 16, FontWeight = FontWeights.SemiBold });
            var body = new StackPanel();
            body.Children.Add(head);
            body.Children.Add(new TextBlock { Text = c.Text, Margin = new Thickness(0, 4, 0, 0) });
            if (c.State != CheckState.Done || c.Always)
            {
                if (!string.IsNullOrEmpty(c.How)) body.Children.Add(new TextBlock { Text = c.How, Style = (Style)steps.FindResource("SoftText"), Margin = new Thickness(0, 6, 0, 0) });
                if (c.Command != null)
                    body.Children.Add(new Border { Background = Color("Back"), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 8, 0, 0),
                        Child = new TextBlock { Text = c.Command, FontFamily = new FontFamily("Consolas"), FontSize = 12.5, Foreground = Color("Soft"), TextWrapping = TextWrapping.Wrap } });
                if (c.OpenPath != null)
                {
                    var open = new Button { Content = "Open the folder", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
                    open.Click += (s, e) =>
                    {
                        var d = c.OpenPath;
                        while (!System.IO.Directory.Exists(d) && System.IO.Path.GetDirectoryName(d) != null) d = System.IO.Path.GetDirectoryName(d); // the voices folder may not exist yet
                        System.Diagnostics.Process.Start("explorer.exe", "\"" + d + "\"");
                    };
                    body.Children.Add(open);
                }
                if (c.CopyPath != null) body.Children.Add(Copy("Copy path", c.CopyPath, "Copy path of " + System.IO.Path.GetFileName(c.CopyPath)));
                if (c.Command != null) body.Children.Add(Copy("Copy command", c.Command, "Copy the command of step " + number));
            }
            steps.Children.Add(new Border { Background = Color("Card"), BorderBrush = Color("Line"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 0, 8, 8), Child = body });
            return body;
        }

        static Button Copy(string label, string text, string name)
        {
            var copy = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0), ToolTip = text };
            AutomationProperties.SetName(copy, name);
            copy.Click += (s, e) =>
            {
                try { Clipboard.SetText(text); copy.Content = "Copied"; }
                catch (System.Runtime.InteropServices.ExternalException) { copy.Content = "Try again"; } // another program holds the clipboard
            };
            return copy;
        }
    }
}
