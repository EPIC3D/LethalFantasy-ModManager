using System;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace LFModManager.UI
{
    /// <summary>Draws the usual parts of a Markdown text. No HTML, no pictures, nothing is loaded; a link opens the browser when clicked.</summary>
    static class Markdown
    {
        static readonly Regex Inline = new Regex(@"!\[(?<alt>[^\]]*)\]\([^)]*\)|\[(?<text>(?:[^\[\]]|\[[^\]]*\])+)\]\((?<url>[^)\s]+)[^)]*\)|`(?<code>[^`]+)`|\*\*(?<bold>.+?)\*\*|(?<![\w*])[*_](?<it>[^*_\s][^*_]*)[*_](?!\w)|<(?<auto>https://[^>\s]+)>|(?<bare>https://[^\s<>)\]]+[^\s<>)\].,;:])", RegexOptions.None, TimeSpan.FromMilliseconds(300));

        const int MaxLength = 300 * 1024, MaxParts = 5000, MaxTime = 2000;
        /// <summary>For every search in a text; such patterns can take very long on a hostile one.</summary>
        static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(300);

        /// <summary>A text that is too large or takes too long to draw is shown as it is.</summary>
        public static void Show(Panel body, string text)
        {
            if (text.Length <= MaxLength)
                try { Draw(body, text); return; }
                catch (RegexMatchTimeoutException) { }
            body.Children.Clear();
            body.Children.Add(new TextBox { Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = (Brush)body.FindResource("Soft") });
        }

        static void Draw(Panel body, string text)
        {
            var time = Stopwatch.StartNew();
            Brush Color(string k) => (Brush)body.FindResource(k);
            TextBlock Add(string line, string color, Thickness margin, double size = 14, bool bold = false)
            {
                var t = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Color(color), Margin = margin, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, LineHeight = size * 1.45 };
                Fill(t.Inlines, line, Color);
                body.Children.Add(t);
                return t;
            }
            void Mono(string block) => body.Children.Add(new Border { Background = Color("Back"), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 6, 0, 8),
                Child = new TextBlock { Text = block, FontFamily = new FontFamily("Consolas"), FontSize = 12.5, Foreground = Color("Soft"), TextWrapping = TextWrapping.Wrap } });

            text = Regex.Replace(text, @"<!--.*?-->", "", RegexOptions.Singleline, Patience);
            var lines = text.Split('\n');
            var paragraph = new System.Text.StringBuilder();
            void End() { var p = paragraph.ToString().Trim(); paragraph.Clear(); if (p != "") Add(p, "Soft", new Thickness(0, 4, 0, 6)); }
            for (int i = 0; i < lines.Length; i++)
            {
                if (time.ElapsedMilliseconds > MaxTime || body.Children.Count > MaxParts) throw new RegexMatchTimeoutException();
                var l = lines[i].TrimEnd();
                var fence = Regex.Match(l, @"^\s*(```+|~~~+)", RegexOptions.None, Patience);
                if (fence.Success)
                {
                    End();
                    var block = new System.Text.StringBuilder();
                    while (++i < lines.Length && !lines[i].TrimStart().StartsWith(fence.Groups[1].Value)) block.Append(lines[i]).Append('\n');
                    Mono(block.ToString().TrimEnd());
                    continue;
                }
                l = Regex.Replace(l, @"</?[a-zA-Z][^<>]*>", m => m.Value.StartsWith("<https://") ? m.Value : "", RegexOptions.None, Patience);
                if (l.Trim() == "") { End(); continue; }
                var head = Regex.Match(l, @"^\s{0,3}(#{1,6})\s+(.*?)\s*#*$", RegexOptions.None, Patience);
                if (head.Success)
                {
                    End();
                    var n = head.Groups[1].Length;
                    Add(head.Groups[2].Value, n <= 2 ? "Text" : "Accent", new Thickness(0, body.Children.Count == 0 ? 0 : n <= 2 ? 18 : 12, 0, 4), n == 1 ? 22 : n == 2 ? 18 : 15, true);
                    continue;
                }
                if (Regex.IsMatch(l, @"^\s*([-*_])(\s*\1){2,}\s*$", RegexOptions.None, Patience)) { End(); body.Children.Add(new Border { Height = 1, Background = Color("Line"), Margin = new Thickness(0, 10, 0, 10) }); continue; }
                if (l.TrimStart().StartsWith("|"))
                {
                    End();
                    var rows = new System.Collections.Generic.List<string[]>();
                    for (; i < lines.Length && lines[i].TrimStart().StartsWith("|"); i++)
                        if (!Regex.IsMatch(lines[i], @"^[\s|:\-]+$")) rows.Add(Regex.Split(lines[i].Trim().Trim('|'), @"(?<!\\)\|", RegexOptions.None, Patience));
                    i--;
                    var cells = 0;
                    foreach (var r in rows) cells += r.Length;
                    if (cells > MaxParts) throw new RegexMatchTimeoutException();
                    Table(body, rows, Color);
                    continue;
                }
                var item = Regex.Match(l, @"^(\s*)([-*+]|\d+[.)])\s+(.*)$", RegexOptions.None, Patience);
                if (item.Success)
                {
                    End();
                    var content = item.Groups[3].Value;
                    while (i + 1 < lines.Length && Regex.IsMatch(lines[i + 1], @"^\s+\S") && !Regex.IsMatch(lines[i + 1], @"^\s*([-*+]|\d+[.)])\s|^\s*(```|\|)")) content += " " + lines[++i].Trim();
                    var row = new DockPanel { Margin = new Thickness(6 + item.Groups[1].Length * 7, 2, 0, 2) };
                    var dot = new TextBlock { Text = char.IsDigit(item.Groups[2].Value[0]) ? item.Groups[2].Value : "•", Foreground = Color("Accent"), MinWidth = 18, LineHeight = 20.3 };
                    DockPanel.SetDock(dot, Dock.Left);
                    row.Children.Add(dot);
                    var t = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Color("Soft"), LineHeight = 20.3 };
                    Fill(t.Inlines, content, Color);
                    row.Children.Add(t);
                    body.Children.Add(row);
                    continue;
                }
                if (l.StartsWith(">")) { End(); Add(Regex.Replace(l.TrimStart('>', ' '), @"^\[!(\w+)\]$", "$1"), "Warn", new Thickness(12, 2, 0, 2)); continue; }
                paragraph.Append(l.Trim()).Append(' ');
            }
            End();
        }

        static void Table(Panel body, System.Collections.Generic.List<string[]> rows, Func<string, Brush> color)
        {
            if (rows.Count == 0) return;
            var grid = new Grid { Margin = new Thickness(0, 6, 0, 10) };
            var columns = 0;
            foreach (var r in rows) columns = Math.Max(columns, r.Length);
            for (int c = 0; c < columns; c++)
            {
                double longest = 4;
                foreach (var r in rows) if (c < r.Length) longest = Math.Max(longest, Math.Min(40, r[c].Trim().Length));
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(longest, GridUnitType.Star) });
            }
            for (int y = 0; y < rows.Count; y++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (int x = 0; x < rows[y].Length; x++)
                {
                    var t = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = color(y == 0 ? "Text" : "Soft"), FontWeight = y == 0 ? FontWeights.SemiBold : FontWeights.Normal, FontSize = 13 };
                    Fill(t.Inlines, rows[y][x].Trim().Replace("\\|", "|"), color);
                    var cell = new Border { BorderBrush = color("Line"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 5, 12, 5), Child = t };
                    Grid.SetRow(cell, y); Grid.SetColumn(cell, x);
                    grid.Children.Add(cell);
                }
            }
            body.Children.Add(grid);
        }

        static void Fill(InlineCollection to, string text, Func<string, Brush> color)
        {
            text = System.Net.WebUtility.HtmlDecode(text);
            var at = 0;
            foreach (Match m in Inline.Matches(text))
            {
                if (m.Index > at) to.Add(new Run(text.Substring(at, m.Index - at)));
                at = m.Index + m.Length;
                if (m.Groups["alt"].Success) continue; // a picture
                if (m.Groups["code"].Success) to.Add(new Run(m.Groups["code"].Value) { FontFamily = new FontFamily("Consolas"), Foreground = color("Text") });
                else if (m.Groups["bold"].Success) { var b = new Bold { Foreground = color("Text") }; Fill(b.Inlines, m.Groups["bold"].Value, color); to.Add(b); }
                else if (m.Groups["it"].Success) to.Add(new Italic(new Run(m.Groups["it"].Value)));
                else
                {
                    var url = m.Groups["url"].Success ? m.Groups["url"].Value : m.Groups["auto"].Success ? m.Groups["auto"].Value : m.Groups["bare"].Value;
                    var label = m.Groups["text"].Success ? Regex.Replace(m.Groups["text"].Value, @"!\[([^\]]*)\]\([^)]*\)|[`*]", "$1", RegexOptions.None, Patience) : url;
                    if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https") { to.Add(new Run(label)); continue; } // a link inside the repository
                    var link = new Hyperlink(new Run(label)) { Foreground = color("Accent"), ToolTip = uri.AbsoluteUri };
                    link.Click += (s, e) => Process.Start(uri.AbsoluteUri);
                    to.Add(link);
                }
            }
            if (at < text.Length) to.Add(new Run(text.Substring(at)));
        }
    }
}
